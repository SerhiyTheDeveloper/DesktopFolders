using System.IO;

namespace DesktopFolders;

/// <summary>
/// Keeps the folder's own copies of shortcuts in %APPDATA%\DesktopFolders\Shortcuts.
/// Like on a phone, an app "moved" into a folder keeps working even after its shortcut
/// is deleted from the desktop. Programs themselves (.exe) and folders are referenced in place.
/// </summary>
public static class ShortcutStore
{
    private static readonly HashSet<string> ShortcutExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".lnk", ".url", ".appref-ms",
    };

    public static string Dir { get; } = Path.Combine(ConfigStore.DataDir, "Shortcuts");

    public static bool IsOwned(string path) =>
        path.StartsWith(Dir + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    /// <summary>Copies a shortcut into the store and returns the copy's path; anything else is returned as is.</summary>
    public static string Adopt(string path)
    {
        if (IsOwned(path) || !ShortcutExtensions.Contains(Path.GetExtension(path)) || !File.Exists(path))
            return path;

        try
        {
            Directory.CreateDirectory(Dir);
            var copy = Path.Combine(Dir, Guid.NewGuid().ToString("N") + Path.GetExtension(path));
            File.Copy(path, copy);
            return copy;
        }
        catch
        {
            return path; // Fall back to the original location.
        }
    }

    /// <summary>Deletes the folder's own copy when an app is removed. Never touches files outside the store.</summary>
    public static void Release(AppEntry app)
    {
        if (!IsOwned(app.Path))
            return;
        try { File.Delete(app.Path); } catch { }
    }

    /// <summary>
    /// For configs made before the store existed: copy every shortcut that still exists.
    /// Returns true when something changed.
    /// </summary>
    public static bool AdoptExisting(Config config)
    {
        bool changed = false;
        foreach (var app in config.Folders.SelectMany(f => f.Apps))
        {
            app.SourcePath ??= app.Path;
            var adopted = Adopt(app.Path);
            if (!string.Equals(adopted, app.Path, StringComparison.OrdinalIgnoreCase))
            {
                app.Path = adopted;
                changed = true;
            }
        }
        return changed;
    }
}
