using System.IO;

namespace DesktopFolders;

/// <summary>Diagnostics written only when the DESKTOPFOLDERS_DEBUG=1 environment variable is set.</summary>
internal static class DebugLog
{
    private static readonly bool Enabled = Environment.GetEnvironmentVariable("DESKTOPFOLDERS_DEBUG") == "1";

    public static void Write(string message)
    {
        if (!Enabled)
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
