using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DesktopFolders;

/// <summary>
/// Loads large, crisp icons for any file, shortcut or folder through the Windows shell
/// (the same icons Explorer shows). Read-only: files are never modified.
/// </summary>
public static class IconLoader
{
    private const int IconSize = 128;
    private static readonly Dictionary<string, ImageSource?> Cache = new(StringComparer.OrdinalIgnoreCase);

    public static ImageSource? Get(string path)
    {
        if (Cache.TryGetValue(path, out var cached))
            return cached;

        // Only successes are cached: a missing file may come back (restored shortcut, drive plugged in).
        var image = Load(path);
        if (image is not null)
            Cache[path] = image;
        return image;
    }

    private static ImageSource? Load(string path)
    {
        IntPtr hBitmap = IntPtr.Zero;
        try
        {
            Native.SHCreateItemFromParsingName(path, IntPtr.Zero, typeof(Native.IShellItemImageFactory).GUID, out var factory);
            try
            {
                var size = new Native.SIZE { cx = IconSize, cy = IconSize };
                int hr = factory.GetImage(size, Native.SIIGBF.IconOnly | Native.SIIGBF.BiggerSizeOk, out hBitmap);
                if (hr != 0 || hBitmap == IntPtr.Zero)
                    return null;
            }
            finally
            {
                Marshal.ReleaseComObject(factory);
            }

            return ToBitmapSource(hBitmap);
        }
        catch
        {
            return null; // Missing file, unreachable drive, etc.
        }
        finally
        {
            if (hBitmap != IntPtr.Zero)
                Native.DeleteObject(hBitmap);
        }
    }

    /// <summary>
    /// Copies a 32-bit DIB section (premultiplied alpha) into a WPF bitmap without losing transparency,
    /// which Imaging.CreateBitmapSourceFromHBitmap does not handle well.
    /// </summary>
    private static BitmapSource ToBitmapSource(IntPtr hBitmap)
    {
        if (Native.GetObject(hBitmap, Marshal.SizeOf<Native.DIBSECTION>(), out var dib) == 0
            || dib.dsBm.bmBits == IntPtr.Zero
            || dib.dsBm.bmBitsPixel != 32)
        {
            var fallback = Imaging.CreateBitmapSourceFromHBitmap(hBitmap, IntPtr.Zero, Int32Rect.Empty,
                BitmapSizeOptions.FromEmptyOptions());
            fallback.Freeze();
            return fallback;
        }

        int width = dib.dsBm.bmWidth;
        int height = Math.Abs(dib.dsBm.bmHeight);
        int stride = dib.dsBm.bmWidthBytes;
        var pixels = new byte[stride * height];
        Marshal.Copy(dib.dsBm.bmBits, pixels, 0, pixels.Length);

        // Positive height in the header means the rows are stored bottom-up.
        if (dib.dsBmih.biHeight > 0)
        {
            var flipped = new byte[pixels.Length];
            for (int y = 0; y < height; y++)
                Buffer.BlockCopy(pixels, y * stride, flipped, (height - 1 - y) * stride, stride);
            pixels = flipped;
        }

        bool hasAlpha = false;
        for (int i = 3; i < pixels.Length; i += 4)
        {
            if (pixels[i] != 0) { hasAlpha = true; break; }
        }

        var format = hasAlpha ? PixelFormats.Pbgra32 : PixelFormats.Bgr32;
        var bitmap = BitmapSource.Create(width, height, 96, 96, format, null, pixels, stride);
        bitmap.Freeze();
        return bitmap;
    }
}
