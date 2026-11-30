using System.Windows;
using Microsoft.Win32;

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

    // Where Explorer draws things inside one icon cell (DIPs), measured on Windows 11
    // with medium icons: the icon starts this far below the top of the cell,
    // and the label text starts this far below the icon.
    public const double IconTopMargin = 5.6;
    public const double LabelGap = 2;

    /// <summary>Desktop icon size in DIPs (View → Large / Medium / Small icons, or Ctrl+wheel). Read-only.</summary>
    public static double GetIconSize()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\Shell\Bags\1\Desktop");
            if (key?.GetValue("IconSize") is int size && size is >= 16 and <= 256)
                return size;
        }
        catch
        {
            // Fall through to the default.
        }
        return 48; // "Medium icons".
    }

    /// <summary>
    /// Nearest position on the desktop icon grid for a widget of <paramref name="cellsX"/>×<paramref name="cellsY"/> cells.
    /// Like Explorer's "Align icons to grid", the grid starts at the top-left corner of the work area.
    /// </summary>
    public static Point SnapToGrid(Point topLeft, Rect workArea, Size cell, int cellsX = 2, int cellsY = 2)
    {
        int maxCol = Math.Max(0, (int)Math.Floor(workArea.Width / cell.Width) - cellsX);
        int maxRow = Math.Max(0, (int)Math.Floor(workArea.Height / cell.Height) - cellsY);

        int col = Math.Clamp((int)Math.Round((topLeft.X - workArea.Left) / cell.Width), 0, maxCol);
        int row = Math.Clamp((int)Math.Round((topLeft.Y - workArea.Top) / cell.Height), 0, maxRow);

        return new Point(workArea.Left + col * cell.Width, workArea.Top + row * cell.Height);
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
