using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ComDataObject = System.Runtime.InteropServices.ComTypes.IDataObject;
using FORMATETC = System.Runtime.InteropServices.ComTypes.FORMATETC;
using STGMEDIUM = System.Runtime.InteropServices.ComTypes.STGMEDIUM;
using DVASPECT = System.Runtime.InteropServices.ComTypes.DVASPECT;
using TYMED = System.Runtime.InteropServices.ComTypes.TYMED;

namespace DesktopFolders;

/// <summary>
/// Dragging the way File Explorer does it, so the picture under the mouse is the real icon
/// of the shortcut with its name, wherever it goes (desktop, Explorer, our own windows).
/// Runs only while something is being dragged.
/// </summary>
internal static class ShellDragDrop
{
    public const int DropEffectMove = 2;

    /// <summary>
    /// Drags a file using the Windows shell's own data object, which carries the Explorer-style
    /// drag image. <paramref name="markerFormat"/> is added so our own windows recognise the drag.
    /// Returns the drop effect; throws when the shell can't do it (the caller then falls back).
    /// </summary>
    public static int DragFile(Window source, string path, string markerFormat, int allowedEffects,
        BitmapSource? image = null, Point imageOffset = default)
    {
        SHCreateItemFromParsingName(path, IntPtr.Zero, typeof(IShellItem).GUID, out var item);
        object? dataObject = null;
        try
        {
            var bhid = BHID_DataObject;
            var iid = typeof(ComDataObject).GUID;
            Marshal.ThrowExceptionForHR(item.BindToHandler(IntPtr.Zero, ref bhid, ref iid, out var ptr));
            dataObject = Marshal.GetObjectForIUnknown(ptr);
            Marshal.Release(ptr);
            var data = (ComDataObject)dataObject;

            AddMarker(data, markerFormat);
            if (image is not null)
            {
                try { SetDragImage(data, image, imageOffset); }
                catch { /* The shell then draws its own picture; the drag itself still works. */ }
            }

            var hwnd = new WindowInteropHelper(source).Handle;
            Marshal.ThrowExceptionForHR(SHDoDragDrop(hwnd, data, IntPtr.Zero, allowedEffects, out int effect));
            return effect;
        }
        finally
        {
            if (dataObject is not null)
                Marshal.FinalReleaseComObject(dataObject);
            Marshal.FinalReleaseComObject(item);
        }
    }

    /// <summary>A small text entry in our own registered format; only its presence matters.</summary>
    private static void AddMarker(ComDataObject data, string markerFormat)
    {
        var format = new FORMATETC
        {
            cfFormat = (short)DataFormats.GetDataFormat(markerFormat).Id,
            dwAspect = DVASPECT.DVASPECT_CONTENT,
            lindex = -1,
            tymed = TYMED.TYMED_HGLOBAL,
        };
        var medium = new STGMEDIUM
        {
            tymed = TYMED.TYMED_HGLOBAL,
            unionmember = Marshal.StringToHGlobalUni("DesktopFolders"),
        };
        data.SetData(ref format, ref medium, true); // The data object now owns the memory.
    }

    /// <summary>
    /// Our own picture under the mouse. Left to itself the shell renders the temporary shortcut
    /// without transparency (a white square), so the app draws the icon and name and hands
    /// them over ready-made. The shell keeps the bitmap and frees it when the drag ends.
    /// </summary>
    private static void SetDragImage(ComDataObject data, BitmapSource image, Point offset)
    {
        var converted = image.Format == PixelFormats.Pbgra32
            ? image
            : new FormatConvertedBitmap(image, PixelFormats.Pbgra32, null, 0);
        int width = converted.PixelWidth, height = converted.PixelHeight, stride = width * 4;
        var pixels = new byte[stride * height];
        converted.CopyPixels(pixels, stride, 0);

        var header = new BITMAPINFOHEADER
        {
            biSize = (uint)Marshal.SizeOf<BITMAPINFOHEADER>(),
            biWidth = width,
            biHeight = height, // Bottom-up, the classic layout the drag image code expects.
            biPlanes = 1,
            biBitCount = 32,
        };
        IntPtr bitmap = CreateDIBSection(IntPtr.Zero, ref header, 0, out var bits, IntPtr.Zero, 0);
        if (bitmap == IntPtr.Zero)
            return;
        for (int y = 0; y < height; y++)
            Marshal.Copy(pixels, y * stride, bits + (height - 1 - y) * stride, stride);

        var dragImage = new SHDRAGIMAGE
        {
            sizeDragImage = new SIZE { cx = width, cy = height },
            ptOffset = new POINT { X = (int)offset.X, Y = (int)offset.Y },
            hbmpDragImage = bitmap,
            crColorKey = unchecked((int)0xFFFFFFFF), // CLR_NONE: use the alpha channel.
        };

        var helper = (IDragSourceHelper2)Activator.CreateInstance(Type.GetTypeFromCLSID(CLSID_DragDropHelper)!)!;
        try
        {
            helper.SetFlags(DSH_ALLOWDROPDESCRIPTIONTEXT); // "Move to Desktop" under the icon, like Explorer.
            helper.InitializeFromBitmap(ref dragImage, data);
        }
        catch
        {
            DeleteObject(bitmap); // Not taken over by the shell.
            throw;
        }
        finally
        {
            Marshal.FinalReleaseComObject(helper);
        }
    }

    // ---- Showing the drag image over our own windows ---------------------------------------------
    //
    // Windows only draws the drag image over windows that ask for it. File Explorer does;
    // these calls make our widget and opened folder do the same, also for files dragged in from Explorer.

    private static IDropTargetHelper? _helper;
    private static bool _helperFailed;

    private static IDropTargetHelper? Helper
    {
        get
        {
            if (_helper is null && !_helperFailed)
            {
                try { _helper = (IDropTargetHelper)Activator.CreateInstance(Type.GetTypeFromCLSID(CLSID_DragDropHelper)!)!; }
                catch { _helperFailed = true; }
            }
            return _helper;
        }
    }

    public static void ImageEnter(Window window, DragEventArgs e)
    {
        try
        {
            if (Helper is { } helper && e.Data is ComDataObject data)
            {
                var point = ScreenPoint(window, e);
                helper.DragEnter(new WindowInteropHelper(window).Handle, data, ref point, (int)e.Effects);
            }
        }
        catch { }
    }

    public static void ImageOver(Window window, DragEventArgs e)
    {
        try
        {
            if (Helper is { } helper)
            {
                var point = ScreenPoint(window, e);
                helper.DragOver(ref point, (int)e.Effects);
            }
        }
        catch { }
    }

    public static void ImageLeave()
    {
        try { Helper?.DragLeave(); }
        catch { }
    }

    public static void ImageDrop(Window window, DragEventArgs e)
    {
        try
        {
            if (Helper is { } helper && e.Data is ComDataObject data)
            {
                var point = ScreenPoint(window, e);
                helper.Drop(data, ref point, (int)e.Effects);
            }
        }
        catch { }
    }

    private static POINT ScreenPoint(Window window, DragEventArgs e)
    {
        var p = window.PointToScreen(e.GetPosition(window));
        return new POINT { X = (int)p.X, Y = (int)p.Y };
    }

    // ---- Windows API -----------------------------------------------------------------------------

    private static readonly Guid BHID_DataObject = new("B8C0BD9F-ED24-455C-83E6-D5390C4FE8C4");
    private static readonly Guid CLSID_DragDropHelper = new("4657278A-411B-11D2-839A-00C04FD918D0");

    private const int DSH_ALLOWDROPDESCRIPTIONTEXT = 0x1;

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SIZE
    {
        public int cx;
        public int cy;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SHDRAGIMAGE
    {
        public SIZE sizeDragImage;
        public POINT ptOffset;
        public IntPtr hbmpDragImage;
        public int crColorKey;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFOHEADER
    {
        public uint biSize;
        public int biWidth;
        public int biHeight;
        public ushort biPlanes;
        public ushort biBitCount;
        public uint biCompression;
        public uint biSizeImage;
        public int biXPelsPerMeter;
        public int biYPelsPerMeter;
        public uint biClrUsed;
        public uint biClrImportant;
    }

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPINFOHEADER bmi, uint usage, out IntPtr bits, IntPtr section, uint offset);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr obj);

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("83E07D0D-0C5F-4163-BF1A-60B274051E40")]
    private interface IDragSourceHelper2
    {
        void InitializeFromBitmap(ref SHDRAGIMAGE dragImage, ComDataObject dataObject);
        void InitializeFromWindow(IntPtr hwnd, ref POINT point, ComDataObject dataObject);
        void SetFlags(int flags);
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
    private static extern void SHCreateItemFromParsingName(
        [MarshalAs(UnmanagedType.LPWStr)] string path, IntPtr bindCtx,
        [MarshalAs(UnmanagedType.LPStruct)] Guid riid, out IShellItem item);

    [DllImport("shell32.dll")]
    private static extern int SHDoDragDrop(IntPtr hwnd, ComDataObject data, IntPtr dropSource, int allowedEffects, out int effect);

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe")]
    private interface IShellItem
    {
        [PreserveSig]
        int BindToHandler(IntPtr bindCtx, ref Guid bhid, ref Guid riid, out IntPtr ppv);
        void GetParent(out IShellItem parent);
        void GetDisplayName(uint sigdn, out IntPtr name);
        void GetAttributes(uint mask, out uint attributes);
        void Compare(IShellItem other, uint hint, out int order);
    }

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("4657278B-411B-11D2-839A-00C04FD918D0")]
    private interface IDropTargetHelper
    {
        void DragEnter(IntPtr hwndTarget, ComDataObject dataObject, ref POINT point, int effect);
        void DragLeave();
        void DragOver(ref POINT point, int effect);
        void Drop(ComDataObject dataObject, ref POINT point, int effect);
        void Show([MarshalAs(UnmanagedType.Bool)] bool show);
    }
}
