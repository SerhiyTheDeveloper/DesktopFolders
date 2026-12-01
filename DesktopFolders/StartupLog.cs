using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;

namespace DesktopFolders;

/// <summary>
/// Timeline of the last start, written to %APPDATA%\DesktopFolders\startup.log
/// (overwritten on every start, only the first two minutes). Used to see where time goes
/// when the widgets appear late after logon. Contains timings and folder names only.
/// Each line: wall clock, time since the process was created, CPU time used so far.
/// </summary>
internal static class StartupLog
{
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(2);
    private static readonly DateTime ProcessStart = SafeProcessStart();
    private static readonly List<string> Lines = new();
    private static readonly string FilePath = Path.Combine(ConfigStore.DataDir, "startup.log");
    private static bool _enabled;

    /// <summary>The very first managed code that runs: everything before it is the .NET host and runtime.</summary>
    [ModuleInitializer]
    internal static void OnModuleLoaded() => Mark("managed code started (.NET runtime ready)");

    public static void Mark(string what)
    {
        var now = DateTime.Now;
        if (now - ProcessStart > Window)
            return;

        EnsureHeader();
        double cpu = 0;
        try { cpu = Process.GetCurrentProcess().TotalProcessorTime.TotalMilliseconds; } catch { }
        Lines.Add($"{now:yyyy-MM-dd HH:mm:ss.fff}  +{(now - ProcessStart).TotalMilliseconds,6:F0} ms  cpu {cpu,5:F0} ms  {what}");
        Flush();
    }

    /// <summary>
    /// Adds what the launcher (DesktopFolders.exe) reported through the DESKTOPFOLDERS_LAUNCHER
    /// environment variable: "start;tiles shown;tile count" as UTC ticks. These happen before this
    /// process was created, so they show up first, with negative times.
    /// </summary>
    public static void AddLauncherInfo(string? info)
    {
        var parts = info?.Split(';');
        if (parts is not { Length: 3 } || !long.TryParse(parts[0], out var started))
            return;

        EnsureHeader();
        Insert(new DateTime(started, DateTimeKind.Utc).ToLocalTime(), "launcher started");
        if (long.TryParse(parts[1], out var shown) && shown > 0)
            Insert(new DateTime(shown, DateTimeKind.Utc).ToLocalTime(), $"launcher showed {parts[2]} empty tile(s)");
        else
            Insert(new DateTime(started, DateTimeKind.Utc).ToLocalTime(), "launcher had no saved tiles to show");
        Flush();
    }

    private static void Insert(DateTime time, string what)
    {
        var line = $"{time:yyyy-MM-dd HH:mm:ss.fff}  {(time - ProcessStart).TotalMilliseconds,7:+0;-0} ms  launcher    {what}";
        int index = Lines.FindIndex(l => string.CompareOrdinal(l, 0, line, 0, 23) > 0);
        Lines.Insert(index < 0 ? Lines.Count : index, line);
    }

    private static void EnsureHeader()
    {
        if (Lines.Count == 0)
            Lines.Add($"{ProcessStart:yyyy-MM-dd HH:mm:ss.fff}  +     0 ms  cpu     0 ms  app process created");
    }

    /// <summary>
    /// Start writing to disk. Called once this process is the running instance, so a second
    /// launch (or --uninstall) never overwrites the log of the instance that is already running.
    /// </summary>
    public static void Enable()
    {
        _enabled = true;
        Flush();
    }

    /// <summary>No more writing, ever (used when the app removes its data folder).</summary>
    public static void Stop() => _enabled = false;

    private static void Flush()
    {
        if (!_enabled)
            return;
        try
        {
            Directory.CreateDirectory(ConfigStore.DataDir);
            File.WriteAllLines(FilePath, Lines);
        }
        catch
        {
            // Diagnostics must never break the app.
        }
    }

    /// <summary>When Explorer (the desktop) started, relative to our process — to tell our delay from Explorer's.</summary>
    public static string ExplorerStartInfo()
    {
        try
        {
            var explorer = Process.GetProcessesByName("explorer").MinBy(p => p.StartTime);
            if (explorer is null)
                return "explorer not running";
            double ms = (explorer.StartTime - ProcessStart).TotalMilliseconds;
            return $"explorer started at {(ms >= 0 ? "+" : "")}{ms:F0} ms";
        }
        catch
        {
            return "explorer start unknown";
        }
    }

    private static DateTime SafeProcessStart()
    {
        try { return Process.GetCurrentProcess().StartTime; }
        catch { return DateTime.Now; }
    }
}
