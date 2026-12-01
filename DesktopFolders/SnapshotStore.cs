using System.IO;
using System.Threading;

namespace DesktopFolders;

/// <summary>
/// Pictures of the widgets for the launcher (DesktopFolders.exe). At logon the launcher shows
/// them right away, while .NET and WPF are still loading, and removes them once the real
/// widgets are on screen (<see cref="SignalReady"/>).
///
/// One file per widget in %APPDATA%\DesktopFolders\snapshots\{folder id}.bin:
///   int32 magic "DFS1", int32 left, top, width, height (physical screen pixels),
///   then width × height × 4 bytes of premultiplied BGRA, top row first.
/// </summary>
public static class SnapshotStore
{
    public const int Magic = 0x31534644; // "DFS1"
    public const string ReadyEventName = @"Local\DesktopFolders.WidgetsReady";

    public static string Dir { get; } = Path.Combine(ConfigStore.DataDir, "snapshots");

    private static EventWaitHandle? _readyEvent;

    public static void Save(IEnumerable<FolderWidget> widgets)
    {
        Directory.CreateDirectory(Dir);
        var written = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var widget in widgets)
        {
            var snapshot = widget.RenderSnapshot();
            if (snapshot is null)
                continue;

            var (left, top, width, height, pixels) = snapshot.Value;
            var path = Path.Combine(Dir, widget.Folder.Id + ".bin");
            var tmp = path + ".tmp";
            using (var writer = new BinaryWriter(File.Create(tmp)))
            {
                writer.Write(Magic);
                writer.Write(left);
                writer.Write(top);
                writer.Write(width);
                writer.Write(height);
                writer.Write(pixels);
            }
            File.Move(tmp, path, overwrite: true);
            written.Add(path);
        }

        // Folders that no longer exist.
        foreach (var file in Directory.EnumerateFiles(Dir, "*.bin"))
        {
            if (!written.Contains(file))
            {
                try { File.Delete(file); } catch { }
            }
        }
    }

    /// <summary>Tells the launcher that the real widgets are on screen, so it can remove its pictures.</summary>
    public static void SignalReady()
    {
        try
        {
            // Kept open for the app's lifetime: a launcher started later still sees "ready".
            _readyEvent ??= new EventWaitHandle(false, EventResetMode.ManualReset, ReadyEventName);
            _readyEvent.Set();
        }
        catch
        {
            // The launcher gives up waiting on its own after a while.
        }
    }
}
