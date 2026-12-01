using System.IO;

namespace DesktopFolders;

/// <summary>Diagnostics written only when the DESKTOPFOLDERS_DEBUG=1 environment variable is set.</summary>
internal static class DebugLog
{
    private static bool _enabled = Environment.GetEnvironmentVariable("DESKTOPFOLDERS_DEBUG") == "1";

    /// <summary>No more writing, ever (used when the app removes its data folder).</summary>
    public static void Stop() => _enabled = false;

    public static void Write(string message)
    {
        if (!_enabled)
            return;
        try
        {
            Directory.CreateDirectory(ConfigStore.DataDir);
            File.AppendAllText(Path.Combine(ConfigStore.DataDir, "debug.log"),
                $"{DateTime.Now:HH:mm:ss.fff} {message}\n");
        }
        catch { }
    }
}
