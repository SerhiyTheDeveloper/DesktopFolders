using System.Windows;

namespace DesktopFolders;

/// <summary>
/// Read-only helpers that look at the Explorer desktop: where it is and how big one icon cell is.
/// </summary>
public static class DesktopHost
{
    public static IntPtr FindProgman() => Native.FindWindow("Progman", null);

    /// <summary>True once Explorer has created the desktop and its icon list.</summary>
    public static bool IsDesktopReady => FindProgman() != IntPtr.Zero && FindDesktopListView() != IntPtr.Zero;

    /// <summary>
    /// Size of one desktop icon cell in device-independent pixels (depends on icon size and display scale).
    /// </summary>
    public static Size GetIconCellSize()
    {
        var listView = FindDesktopListView();
        if (listView != IntPtr.Zero)
        {
            long spacing = Native.SendMessage(listView, Native.LVM_GETITEMSPACING, IntPtr.Zero, IntPtr.Zero).ToInt64();
            int cx = (int)(spacing & 0xFFFF);
            int cy = (int)((spacing >> 16) & 0xFFFF);
            uint dpi = Native.GetDpiForWindow(listView);
            double scale = dpi > 0 ? dpi / 96.0 : 1.0;

            if (cx > 0 && cy > 0)
                return new Size(cx / scale, cy / scale);
        }

        return new Size(76, 100); // Typical "medium icons" cell at 100% scaling.
    }

    private static IntPtr FindDesktopListView()
    {
        // Usually Progman > SHELLDLL_DefView > SysListView32, but after a wallpaper slideshow
        // the DefView can live inside one of the top-level WorkerW windows instead.
        IntPtr defView = Native.FindWindowEx(FindProgman(), IntPtr.Zero, "SHELLDLL_DefView", null);

        IntPtr worker = IntPtr.Zero;
        while (defView == IntPtr.Zero)
        {
            worker = Native.FindWindowEx(IntPtr.Zero, worker, "WorkerW", null);
            if (worker == IntPtr.Zero)
                break;
            defView = Native.FindWindowEx(worker, IntPtr.Zero, "SHELLDLL_DefView", null);
        }

        return defView == IntPtr.Zero
            ? IntPtr.Zero
            : Native.FindWindowEx(defView, IntPtr.Zero, "SysListView32", null);
    }
}
