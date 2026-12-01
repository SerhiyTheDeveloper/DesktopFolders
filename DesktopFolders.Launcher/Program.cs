using System.Diagnostics;
using System.Runtime.InteropServices;
using static DesktopFolders.Launcher.Win32;

namespace DesktopFolders.Launcher;

/// <summary>
/// DesktopFolders.exe — what autostart runs.
///
/// Loading .NET and WPF takes several seconds right after logon (the system is busy scanning
/// and starting everything). This launcher is compiled to native code, so it starts at once:
///  1. it starts the real app, DesktopFolders.App.exe;
///  2. meanwhile it shows the pictures of the widgets the app saved last time
///     (%APPDATA%\DesktopFolders\snapshots), at the same place, at the bottom of the window order;
///  3. when the app signals that its widgets are on screen, it removes the pictures and exits.
/// Clicks on the pictures do nothing; they are only there for the few seconds of loading.
/// </summary>
internal static unsafe class Program
{
    private const string AppExeName = "DesktopFolders.App.exe";
    private const string AppMutexName = @"Local\DesktopFolders.SingleInstance";
    private const string ReadyEventName = @"Local\DesktopFolders.WidgetsReady";
    private const int SnapshotMagic = 0x31534644; // "DFS1", see SnapshotStore in the app
    private const uint MaxWaitMs = 60_000;
    private const uint DesktopWaitMs = 20_000;

    private static readonly List<nint> Windows = new();

    [STAThread]
    private static int Main(string[] args)
    {
        string appPath = Path.Combine(AppContext.BaseDirectory, AppExeName);
        if (!File.Exists(appPath))
        {
            MessageBox(0, Ukrainian()
                ? $"Не знайдено {AppExeName} поруч з DesktopFolders.exe.\n\nПеревстановіть програму."
                : $"{AppExeName} was not found next to DesktopFolders.exe.\n\nPlease reinstall the program.",
                "DesktopFolders", 0x10);
            return 1;
        }

        // Arguments (e.g. --uninstall) go straight to the app, without pictures.
        if (args.Length > 0)
        {
            StartApp(appPath, args)?.Dispose();
            return 0;
        }

        // Already running: the app allows only one copy anyway, nothing to do.
        if (IsAppRunning())
            return 0;

        // Created before the app starts, so its "ready" signal can't be missed.
        nint readyEvent = CreateEvent(0, true, false, ReadyEventName);

        try
        {
            long startedUtc = SafeProcessStartUtc();

            // Tiles first: they are what the user is waiting to see.
            bool shown = WaitForDesktop() && ShowSnapshots() > 0;

            // For the app's startup.log: when we started and when the tiles were up (UTC ticks).
            string timeline = $"{startedUtc};{(shown ? DateTime.UtcNow.Ticks : 0)};{Windows.Count}";
            using var app = StartApp(appPath, args, timeline);
            if (app is null)
                return 1;

            if (shown)
                WaitUntilAppIsReady(app, readyEvent);
        }
        finally
        {
            foreach (var hwnd in Windows)
                DestroyWindow(hwnd);
            if (readyEvent != 0)
                CloseHandle(readyEvent);
        }
        return 0;
    }

    private static bool IsAppRunning()
    {
        nint mutex = OpenMutex(SYNCHRONIZE, false, AppMutexName);
        if (mutex == 0)
            return false;
        CloseHandle(mutex);
        return true;
    }

    private static long SafeProcessStartUtc()
    {
        try { return Process.GetCurrentProcess().StartTime.ToUniversalTime().Ticks; }
        catch { return DateTime.UtcNow.Ticks; }
    }

    private static Process? StartApp(string appPath, string[] args, string? timeline = null)
    {
        try
        {
            var info = new ProcessStartInfo(appPath)
            {
                UseShellExecute = false,
                WorkingDirectory = AppContext.BaseDirectory,
            };
            foreach (var arg in args)
                info.ArgumentList.Add(arg);
            if (timeline is not null)
                info.Environment["DESKTOPFOLDERS_LAUNCHER"] = timeline;
            return Process.Start(info);
        }
        catch (Exception ex)
        {
            MessageBox(0, Ukrainian()
                ? $"Не вдалося запустити {AppExeName}.\n\n{ex.Message}"
                : $"Couldn't start {AppExeName}.\n\n{ex.Message}",
                "DesktopFolders", 0x10);
            return null;
        }
    }

    /// <summary>
    /// The app's language setting ("Language": "uk" in config.json). Read as plain text:
    /// the launcher stays tiny and only needs to know this for its two error messages.
    /// </summary>
    private static bool Ukrainian()
    {
        try
        {
            string config = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DesktopFolders", "config.json");
            if (!File.Exists(config))
                return false;
            // Plain text search instead of a JSON or Regex library, which would make the launcher bigger.
            string text = File.ReadAllText(config);
            int key = text.IndexOf("\"Language\"", StringComparison.Ordinal);
            if (key < 0)
                return false;
            int colon = text.IndexOf(':', key);
            int quote = colon < 0 ? -1 : text.IndexOf('"', colon);
            return quote >= 0 && string.CompareOrdinal(text, quote, "\"uk\"", 0, 4) == 0;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>The pictures belong to the desktop window, like the real widgets.</summary>
    private static bool WaitForDesktop()
    {
        var sw = Stopwatch.StartNew();
        while (FindWindow("Progman", null) == 0)
        {
            if (sw.ElapsedMilliseconds > DesktopWaitMs)
                return false;
            Thread.Sleep(30);
        }
        return true;
    }

    // ---- Pictures -----------------------------------------------------------------------------

    private static nint _windowClass;

    private static int ShowSnapshots()
    {
        string dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DesktopFolders", "snapshots");
        if (!Directory.Exists(dir))
            return 0;

        nint progman = FindWindow("Progman", null);
        foreach (var file in Directory.EnumerateFiles(dir, "*.bin"))
        {
            try
            {
                ShowSnapshot(file, progman);
            }
            catch
            {
                // A broken or half-written picture is skipped; the real widget comes anyway.
            }
        }
        return Windows.Count;
    }

    private static void ShowSnapshot(string file, nint owner)
    {
        byte[] data = File.ReadAllBytes(file);
        if (data.Length < 20)
            return;

        int magic = BitConverter.ToInt32(data, 0);
        int left = BitConverter.ToInt32(data, 4);
        int top = BitConverter.ToInt32(data, 8);
        int width = BitConverter.ToInt32(data, 12);
        int height = BitConverter.ToInt32(data, 16);
        if (magic != SnapshotMagic || width <= 0 || height <= 0 || width > 4096 || height > 4096
            || data.Length != 20 + width * height * 4)
            return;

        nint hwnd = CreateWindowEx(WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE, WindowClass(),
            "DesktopFolders", WS_POPUP, left, top, width, height, owner, 0, GetModuleHandle(0), 0);
        if (hwnd == 0)
            return;
        Windows.Add(hwnd);

        nint screenDc = GetDC(0);
        nint memDc = CreateCompatibleDC(screenDc);
        var header = new BITMAPINFOHEADER
        {
            biSize = (uint)sizeof(BITMAPINFOHEADER),
            biWidth = width,
            biHeight = -height, // top row first, like the saved pixels
            biPlanes = 1,
            biBitCount = 32,
        };
        void* bits;
        nint bitmap = CreateDIBSection(screenDc, &header, 0, &bits, 0, 0);
        try
        {
            if (bitmap == 0)
                return;
            Marshal.Copy(data, 20, (nint)bits, width * height * 4);
            nint old = SelectObject(memDc, bitmap);

            var dst = new POINT { X = left, Y = top };
            var src = new POINT();
            var size = new SIZE { Cx = width, Cy = height };
            var blend = new BLENDFUNCTION { BlendOp = AC_SRC_OVER, SourceConstantAlpha = 255, AlphaFormat = AC_SRC_ALPHA };
            UpdateLayeredWindow(hwnd, screenDc, &dst, &size, memDc, &src, 0, &blend, ULW_ALPHA);

            SelectObject(memDc, old);
        }
        finally
        {
            if (bitmap != 0)
                DeleteObject(bitmap);
            DeleteDC(memDc);
            ReleaseDC(0, screenDc);
        }

        ShowWindow(hwnd, SW_SHOWNOACTIVATE);
        SetWindowPos(hwnd, HWND_BOTTOM, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
    }

    private static nint WindowClass()
    {
        if (_windowClass != 0)
            return _windowClass;

        nint name = Marshal.StringToHGlobalUni("DesktopFolders.Snapshot"); // Lives for the whole process.
        var wc = new WNDCLASSEXW
        {
            cbSize = (uint)sizeof(WNDCLASSEXW),
            lpfnWndProc = (nint)(delegate* unmanaged<nint, uint, nint, nint, nint>)&WndProc,
            hInstance = GetModuleHandle(0),
            lpszClassName = name,
        };
        ushort atom = RegisterClassEx(&wc);
        _windowClass = atom != 0 ? (nint)atom : name;
        return _windowClass;
    }

    [UnmanagedCallersOnly]
    private static nint WndProc(nint hwnd, uint msg, nint wParam, nint lParam)
    {
        switch (msg)
        {
            case WM_WINDOWPOSCHANGING:
                // Always on the wallpaper, under every other window — like the real widgets.
                var pos = (WINDOWPOS*)lParam;
                if ((pos->flags & SWP_NOZORDER) == 0)
                    pos->hwndInsertAfter = HWND_BOTTOM;
                break;
            case WM_MOUSEACTIVATE:
                return MA_NOACTIVATE;
        }
        return DefWindowProc(hwnd, msg, wParam, lParam);
    }

    // ---- Waiting for the app ------------------------------------------------------------------

    private static void WaitUntilAppIsReady(Process app, nint readyEvent)
    {
        var sw = Stopwatch.StartNew();
        nuint timer = SetTimer(0, 0, 40, 0);
        MSG msg;
        while (GetMessage(&msg, 0, 0, 0) > 0)
        {
            if (msg.message == WM_TIMER && msg.hwnd == 0)
            {
                bool ready = readyEvent != 0 && WaitForSingleObject(readyEvent, 0) == WAIT_OBJECT_0;
                if (ready || app.HasExited || sw.ElapsedMilliseconds > MaxWaitMs)
                    break;
                continue;
            }
            TranslateMessage(&msg);
            DispatchMessage(&msg);
        }
        KillTimer(0, timer);
    }
}
