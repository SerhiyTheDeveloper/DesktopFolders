using System.Diagnostics;
using System.IO;
using System.Text.Json;

namespace DesktopFolders;

public sealed class AppEntry
{
    /// <summary>What gets launched: for shortcuts this is the folder's own copy (see <see cref="ShortcutStore"/>).</summary>
    public string Path { get; set; } = "";
    public string Name { get; set; } = "";

    /// <summary>Where the item originally came from (e.g. a shortcut on the desktop). Used to spot duplicates.</summary>
    public string? SourcePath { get; set; }

    public static AppEntry FromPath(string path)
    {
        return new AppEntry { Path = path, SourcePath = path, Name = GuessName(path) };
    }

    public bool CameFrom(string path) =>
        string.Equals(Path, path, StringComparison.OrdinalIgnoreCase)
        || string.Equals(SourcePath, path, StringComparison.OrdinalIgnoreCase);

    private static string GuessName(string path)
    {
        if (Directory.Exists(path))
            return new DirectoryInfo(path).Name;

        if (string.Equals(System.IO.Path.GetExtension(path), ".exe", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                var description = FileVersionInfo.GetVersionInfo(path).FileDescription?.Trim();
                if (!string.IsNullOrEmpty(description) && description.Length <= 40)
                    return description;
            }
            catch
            {
                // Fall back to the file name.
            }
        }

        return System.IO.Path.GetFileNameWithoutExtension(path);
    }
}

public sealed class FolderModel
{
    public const int MaxApps = 9;

    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "Folder";

    /// <summary>Widget position in device-independent pixels (virtual screen coordinates).</summary>
    public double Left { get; set; } = double.NaN;
    public double Top { get; set; } = double.NaN;

    public List<AppEntry> Apps { get; set; } = new();

    /// <summary>Tile colour as "#RRGGBB"; null = the standard graphite.</summary>
    public string? TileColor { get; set; }

    /// <summary>Tile transparency from 0 (solid) to 0.9; null = the standard 31 %.</summary>
    public double? TileTransparency { get; set; }

    /// <summary>The horizontal position is fixed: the widget can only be dragged up and down.</summary>
    public bool LockHorizontal { get; set; }

    /// <summary>The vertical position is fixed: the widget can only be dragged left and right.</summary>
    public bool LockVertical { get; set; }

    /// <summary>Locked in place: can't be dragged at all (clicks still open the folder).</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsLocked => LockHorizontal && LockVertical;

    /// <summary>Reads the single "IsLocked" flag of older versions; never written back.</summary>
    [System.Text.Json.Serialization.JsonPropertyName("IsLocked")]
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public bool? LegacyIsLocked
    {
        get => null;
        set
        {
            if (value == true)
                LockHorizontal = LockVertical = true;
        }
    }

    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsFull => Apps.Count >= MaxApps;
}

public sealed class Config
{
    public List<FolderModel> Folders { get; set; } = new();

    /// <summary>Widgets snap to the desktop icon grid when dropped (on by default).</summary>
    public bool SnapToGrid { get; set; } = true;

    /// <summary>Interface language: "en" (default) or "uk".</summary>
    public string Language { get; set; } = Loc.English;
}

/// <summary>
/// Stores everything in %APPDATA%\DesktopFolders\config.json. Nothing else on disk is touched.
/// </summary>
public static class ConfigStore
{
    public static string DataDir { get; } =
        System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DesktopFolders");

    private static string ConfigPath => System.IO.Path.Combine(DataDir, "config.json");

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        AllowTrailingCommas = true,
        NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowNamedFloatingPointLiterals,
    };

    public static Config Load()
    {
        try
        {
            if (File.Exists(ConfigPath))
                return JsonSerializer.Deserialize<Config>(File.ReadAllText(ConfigPath), Options) ?? new Config();
        }
        catch
        {
            // A broken config should never stop the app; keep a copy and start fresh.
            try { File.Copy(ConfigPath, ConfigPath + ".broken", overwrite: true); } catch { }
        }
        return new Config();
    }

    public static void Save(Config config)
    {
        Directory.CreateDirectory(DataDir);
        var tmp = ConfigPath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(config, Options));
        File.Move(tmp, ConfigPath, overwrite: true);
    }
}
