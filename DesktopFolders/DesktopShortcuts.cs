using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;

namespace DesktopFolders;

/// <summary>
/// Moving apps between the desktop and a folder, like on a phone:
/// a shortcut dropped into a folder leaves the desktop (it goes to the Recycle Bin, so it can be restored),
/// and an app dragged out of a folder becomes a shortcut wherever it is dropped.
/// </summary>
public static class DesktopShortcuts
{
    private static readonly HashSet<string> ShortcutExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".lnk", ".url", ".appref-ms",
    };

    private static string UserDesktop => Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
    private static string SharedDesktop => Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory);

    /// <summary>A shortcut lying directly on the desktop (yours or the one shared by all users).</summary>
    public static bool IsDesktopShortcut(string path)
    {
        if (!ShortcutExtensions.Contains(Path.GetExtension(path)))
            return false;
        var dir = Path.GetDirectoryName(path);
        return SamePath(dir, UserDesktop) || SamePath(dir, SharedDesktop);
    }

    /// <summary>Sends a file to the Recycle Bin without any dialogs. False if Windows refused (e.g. no rights).</summary>
    public static bool MoveToRecycleBin(string path)
    {
        var op = new SHFILEOPSTRUCT
        {
            wFunc = FO_DELETE,
            pFrom = path + "\0", // The list must end with two nulls; the marshaller adds the second.
            fFlags = FOF_ALLOWUNDO | FOF_NOCONFIRMATION | FOF_SILENT | FOF_NOERRORUI,
        };
        int result = SHFileOperation(ref op);
        return result == 0 && !op.fAnyOperationsAborted && !File.Exists(path);
    }

    /// <summary>
    /// A temporary shortcut with the app's display name, to drag out of a folder.
    /// Never the folder's own file and never the program itself, so whatever the drop target
    /// does with it can't harm anything. Null when the app's file no longer exists.
    /// </summary>
    public static string? PrepareDragOut(AppEntry app)
    {
        bool isFile = File.Exists(app.Path);
        if (!isFile && !Directory.Exists(app.Path))
            return null;

        var dir = Path.Combine(Path.GetTempPath(), "DesktopFolders", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var name = SafeFileName(app.Name);
        var ext = Path.GetExtension(app.Path);

        try
        {
            if (isFile && ShortcutExtensions.Contains(ext))
            {
                var copy = Path.Combine(dir, name + ext);
                File.Copy(app.Path, copy);
                return copy;
            }

            var link = Path.Combine(dir, name + ".lnk");
            CreateShortcut(link, app.Path);
            return link;
        }
        catch
        {
            CleanupDragOut(dir);
            return null;
        }
    }

    /// <summary>Removes the temporary folder of a drag (whatever is left in it).</summary>
    public static void CleanupDragOut(string? fileOrDir)
    {
        if (fileOrDir is null)
            return;
        var dir = Directory.Exists(fileOrDir) ? fileOrDir : Path.GetDirectoryName(fileOrDir);
        try
        {
            if (dir is not null && Directory.Exists(dir))
                Directory.Delete(dir, recursive: true);
        }
        catch
        {
            // Windows cleans the temp folder eventually.
        }
    }

    private static void CreateShortcut(string linkPath, string target)
    {
        var link = (IShellLinkW)new ShellLink();
        try
        {
            link.SetPath(target);
            var workingDir = File.Exists(target) ? Path.GetDirectoryName(target) : target;
            if (!string.IsNullOrEmpty(workingDir))
                link.SetWorkingDirectory(workingDir);
            ((IPersistFile)link).Save(linkPath, true);
        }
        finally
        {
            Marshal.FinalReleaseComObject(link);
        }
    }

    private static string SafeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var safe = new string(name.Select(c => invalid.Contains(c) ? '_' : c).ToArray()).Trim().TrimEnd('.');
        return safe.Length == 0 ? "App" : safe;
    }

    private static bool SamePath(string? a, string? b) =>
        !string.IsNullOrEmpty(a) && !string.IsNullOrEmpty(b) &&
        string.Equals(Path.TrimEndingDirectorySeparator(a), Path.TrimEndingDirectorySeparator(b), StringComparison.OrdinalIgnoreCase);

    // ---- Windows API -----------------------------------------------------------------------------

    private const uint FO_DELETE = 3;
    private const ushort FOF_SILENT = 0x0004;
    private const ushort FOF_NOCONFIRMATION = 0x0010;
    private const ushort FOF_ALLOWUNDO = 0x0040;
    private const ushort FOF_NOERRORUI = 0x0400;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHFILEOPSTRUCT
    {
        public IntPtr hwnd;
        public uint wFunc;
        public string pFrom;
        public string? pTo;
        public ushort fFlags;
        [MarshalAs(UnmanagedType.Bool)] public bool fAnyOperationsAborted;
        public IntPtr hNameMappings;
        public string? lpszProgressTitle;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHFileOperation(ref SHFILEOPSTRUCT op);

    [ComImport]
    [Guid("00021401-0000-0000-C000-000000000046")]
    private class ShellLink
    {
    }

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("000214F9-0000-0000-C000-000000000046")]
    private interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int maxPath, IntPtr findData, int flags);
        void GetIDList(out IntPtr idList);
        void SetIDList(IntPtr idList);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder name, int maxName);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string name);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder dir, int maxPath);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string dir);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder args, int maxPath);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string args);
        void GetHotkey(out short hotkey);
        void SetHotkey(short hotkey);
        void GetShowCmd(out int showCmd);
        void SetShowCmd(int showCmd);
        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder iconPath, int maxPath, out int iconIndex);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string iconPath, int iconIndex);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string relativePath, int reserved);
        void Resolve(IntPtr hwnd, int flags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string file);
    }
}
