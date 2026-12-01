using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;

namespace DesktopFolders;

public partial class App : Application
{
    private const string MutexName = @"Local\DesktopFolders.SingleInstance";

    private Mutex? _mutex;
    private Config _config = new();
    private readonly Dictionary<string, FolderWidget> _widgets = new();
    private FolderPanel? _panel;
    private TrayIcon? _tray;
    private bool _exiting;
    private int _widgetsLoading;
    private bool _readySignaled;
    private bool _uninstalling;
    private DispatcherTimer? _snapshotTimer;

    public static new App Current => (App)Application.Current;

    public App()
    {
        StartupLog.Mark("WPF application object created");
    }

    // ---- Startup / shutdown ---------------------------------------------------------------

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        if (e.Args.Any(a => a.Equals("--uninstall", StringComparison.OrdinalIgnoreCase)))
        {
            RunUninstall(alreadyRunningCheck: true);
            Shutdown();
            return;
        }

        _mutex = new Mutex(initiallyOwned: true, MutexName, out bool createdNew);
        if (!createdNew)
        {
            // Already running in the tray — nothing to do.
            Shutdown();
            return;
        }

        DispatcherUnhandledException += OnUnhandledException;
        StartupLog.Enable();
        StartupLog.AddLauncherInfo(Environment.GetEnvironmentVariable("DESKTOPFOLDERS_LAUNCHER"));
        StartupLog.Mark("WPF started, running app code");

        _config = ConfigStore.Load();
        _config.Folders.RemoveAll(f => f is null);
        if (_config.Folders.Count == 0)
            _config.Folders.Add(new FolderModel { Name = "Папка" });
        ShortcutStore.AdoptExisting(_config);
        StartupLog.Mark($"config loaded ({_config.Folders.Count} folders)");

        WhenDesktopReady(() =>
        {
            StartupLog.Mark($"desktop ready; {StartupLog.ExplorerStartInfo()}");

            // The launcher's pictures stay until every widget is on screen with its icons
            // (or 15 s at most, so a stuck widget can't leave them behind).
            _widgetsLoading = _config.Folders.Count;
            var safety = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
            safety.Tick += (_, _) => { safety.Stop(); SignalReadyOnce(); };
            safety.Start();

            foreach (var folder in _config.Folders.ToList())
            {
                ShowWidget(folder);
                StartupLog.Mark($"widget '{folder.Name}' shown");
            }

            SaveConfig();

            _tray = new TrayIcon();
            StartupLog.Mark("tray icon created");
            SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;

            // Autostart enabled by an older version (Run key) → move it to Task Scheduler. Not on the hot path.
            Dispatcher.BeginInvoke(AutoStart.MigrateFromRunKey, DispatcherPriority.ApplicationIdle);
        });
    }

    /// <summary>
    /// Started from Task Scheduler at logon, the app can be up before Explorer has drawn the desktop.
    /// Widgets need the desktop window (their owner) and its icon grid (their size), so wait for it.
    /// </summary>
    private void WhenDesktopReady(Action action)
    {
        if (DesktopHost.IsDesktopReady)
        {
            action();
            return;
        }

        StartupLog.Mark($"waiting for desktop (desktop window: {DesktopHost.FindProgman() != IntPtr.Zero})");
        bool sawProgman = DesktopHost.FindProgman() != IntPtr.Zero;
        var started = DateTime.Now;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
        timer.Tick += (_, _) =>
        {
            if (!sawProgman && DesktopHost.FindProgman() != IntPtr.Zero)
            {
                sawProgman = true;
                StartupLog.Mark("desktop window appeared, waiting for its icon list");
            }
            if (!DesktopHost.IsDesktopReady && DateTime.Now - started < TimeSpan.FromMinutes(2))
                return;
            timer.Stop();
            action();
        };
        timer.Start();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
        _tray?.Dispose();
        if (_mutex is not null)
        {
            try { _mutex.ReleaseMutex(); } catch { }
            _mutex.Dispose();
        }
        base.OnExit(e);
    }

    public void ExitApp()
    {
        _exiting = true;
        _panel?.Close();
        foreach (var widget in _widgets.Values.ToList())
        {
            widget.ClosingIntentionally = true;
            widget.Close();
        }
        Shutdown();
    }

    private void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        e.Handled = true;
        if (_uninstalling)
            return;
        try
        {
            Directory.CreateDirectory(ConfigStore.DataDir);
            File.AppendAllText(Path.Combine(ConfigStore.DataDir, "error.log"),
                $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {e.Exception}\n\n");
        }
        catch { }
        e.Handled = true;
    }

    // ---- Widgets ---------------------------------------------------------------------------

    private void ShowWidget(FolderModel folder)
    {
        var widget = new FolderWidget(folder);

        if (double.IsNaN(folder.Left) || double.IsNaN(folder.Top) || !IsOnScreen(folder, widget))
        {
            var spot = FindFreeSpot(widget.Width, widget.Height, except: folder);
            if (_config.SnapToGrid)
                spot = DesktopHost.SnapToGrid(spot, SystemParameters.WorkArea, DesktopHost.GetIconCellSize());
            folder.Left = spot.X;
            folder.Top = spot.Y;
        }

        widget.Left = folder.Left;
        widget.Top = folder.Top;
        widget.Closed += (_, _) => OnWidgetClosed(folder, widget);
        widget.IconsLoaded += (_, _) => OnWidgetIconsLoaded();

        _widgets[folder.Id] = widget;
        widget.Show();
    }

    private void OnWidgetIconsLoaded()
    {
        if (!_readySignaled && --_widgetsLoading <= 0)
        {
            // Give the compositor a moment to put the final frame on screen before the
            // launcher removes its pictures, so the swap is invisible.
            var delay = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
            delay.Tick += (_, _) => { delay.Stop(); SignalReadyOnce(); };
            delay.Start();
        }
        else
        {
            ScheduleSnapshots(); // A widget added or recreated later.
        }
    }

    private void SignalReadyOnce()
    {
        if (_readySignaled)
            return;
        _readySignaled = true;
        SaveSnapshotsNow();
        SnapshotStore.SignalReady();
        StartupLog.Mark("all widgets ready, launcher pictures removed");
    }

    /// <summary>Refreshes the launcher's pictures a moment after something visible changed.</summary>
    private void ScheduleSnapshots()
    {
        if (_uninstalling)
            return;
        if (_snapshotTimer is null)
        {
            _snapshotTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
            _snapshotTimer.Tick += (_, _) => { _snapshotTimer.Stop(); SaveSnapshotsNow(); };
        }
        _snapshotTimer.Stop();
        _snapshotTimer.Start();
    }

    private void SaveSnapshotsNow()
    {
        if (_uninstalling)
            return;
        try
        {
            SnapshotStore.Save(_widgets.Values.ToList());
        }
        catch (Exception ex)
        {
            try
            {
                File.AppendAllText(Path.Combine(ConfigStore.DataDir, "error.log"),
                    $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] snapshots: {ex}\n\n");
            }
            catch { }
        }
    }

    private void OnWidgetClosed(FolderModel folder, FolderWidget widget)
    {
        if (_widgets.TryGetValue(folder.Id, out var current) && ReferenceEquals(current, widget))
            _widgets.Remove(folder.Id);

        if (_exiting || widget.ClosingIntentionally || !_config.Folders.Contains(folder))
            return;

        // The window was destroyed from outside — typically Explorer restarted and took its
        // owned windows with it. Bring the widget back once the desktop exists again.
        StartupLog.Mark($"widget '{folder.Name}' was closed from outside, will recreate");
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick += (_, _) =>
        {
            if (_exiting || !_config.Folders.Contains(folder) || _widgets.ContainsKey(folder.Id))
            {
                timer.Stop();
                return;
            }
            if (DesktopHost.FindProgman() == IntPtr.Zero)
                return; // Explorer not back yet — try again next tick.

            timer.Stop();
            ShowWidget(folder);
            StartupLog.Mark($"widget '{folder.Name}' recreated");
        };
        timer.Start();
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e)
    {
        Dispatcher.BeginInvoke(() =>
        {
            foreach (var widget in _widgets.Values)
                widget.UpdateSize();
            ScheduleSnapshots();
        }, DispatcherPriority.Background);
    }

    private static bool IsOnScreen(FolderModel folder, Window widget)
    {
        var screen = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
            SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
        var rect = new Rect(folder.Left, folder.Top, widget.Width, widget.Height);
        rect.Inflate(-widget.Width / 3, -widget.Height / 3); // At least the middle must be visible.
        return screen.IntersectsWith(rect);
    }

    /// <summary>First free spot from the top-right corner of the primary work area, going left then down.</summary>
    private Point FindFreeSpot(double width, double height, FolderModel? except)
    {
        var area = SystemParameters.WorkArea;
        const double margin = 24, gap = 8;

        var taken = _config.Folders
            .Where(f => f != except && !double.IsNaN(f.Left) && !double.IsNaN(f.Top))
            .Select(f => new Rect(f.Left, f.Top, width, height))
            .ToList();

        for (double y = area.Top + margin; y + height <= area.Bottom; y += height + gap)
        {
            for (double x = area.Right - margin - width; x >= area.Left; x -= width + gap)
            {
                var candidate = new Rect(x, y, width, height);
                if (!taken.Any(t => t.IntersectsWith(candidate)))
                    return new Point(x, y);
            }
        }

        return new Point(area.Right - margin - width, area.Top + margin);
    }

    // ---- Panel -----------------------------------------------------------------------------

    public void OpenPanel(FolderModel folder, bool rename = false)
    {
        if (!_widgets.TryGetValue(folder.Id, out var widget))
            return;

        _panel?.CloseImmediately();
        _panel = new FolderPanel(folder, widget.TileScreenRect, widget.WorkAreaRect, rename);
        _panel.Closed += (s, _) => { if (ReferenceEquals(_panel, s)) _panel = null; };
        _panel.Show();
        bool activated = _panel.Activate();
        DebugLog.Write($"panel opened for '{folder.Name}', activated={activated}");
    }

    // ---- Folder operations -------------------------------------------------------------------

    public void CreateFolder()
    {
        var folder = new FolderModel { Name = UniqueName("Нова папка") };
        _config.Folders.Add(folder);
        ShowWidget(folder);
        SaveConfig();
        OpenPanel(folder, rename: true);
    }

    public void DeleteFolder(FolderModel folder)
    {
        if (folder.Apps.Count > 0)
        {
            var answer = MessageBox.Show(
                $"Видалити папку «{folder.Name}»?\n\nСамі програми не видаляються — зникне лише папка з робочого столу.",
                "DesktopFolders", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (answer != MessageBoxResult.Yes)
                return;
        }

        _config.Folders.Remove(folder);
        foreach (var app in folder.Apps)
            ShortcutStore.Release(app);
        ScheduleSnapshots();
        if (_panel?.Folder == folder)
            _panel.CloseImmediately();
        if (_widgets.Remove(folder.Id, out var widget))
        {
            widget.ClosingIntentionally = true;
            widget.Close();
        }
        SaveConfig();
    }

    public void RenameFolder(FolderModel folder, string name)
    {
        name = name.Trim();
        if (name.Length == 0 || name == folder.Name)
            return;
        folder.Name = name.Length > 40 ? name[..40] : name;
        SaveConfig();
        Refresh(folder);
    }

    /// <summary>Adds files/shortcuts/folders, respecting the 9-app limit. Returns how many were added.</summary>
    public int AddApps(FolderModel folder, IEnumerable<string> paths)
    {
        if (_uninstalling)
            return 0; // Would copy shortcuts into the folder being deleted.
        int added = 0;
        bool hitLimit = false;

        foreach (var raw in paths)
        {
            var path = raw.Trim();
            if (path.Length == 0 || (!File.Exists(path) && !Directory.Exists(path)))
                continue;
            if (folder.Apps.Any(a => a.CameFrom(path)))
                continue;
            if (folder.IsFull)
            {
                hitLimit = true;
                break;
            }

            // Shortcuts are copied into the folder, so deleting them from the desktop later is fine.
            var app = AppEntry.FromPath(path);
            app.Path = ShortcutStore.Adopt(path);
            folder.Apps.Add(app);
            added++;
        }

        if (added > 0)
        {
            SaveConfig();
            Refresh(folder);
        }

        if (hitLimit)
        {
            MessageBox.Show($"У папці може бути не більше {FolderModel.MaxApps} програм.",
                "DesktopFolders", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        return added;
    }

    public void RemoveApp(FolderModel folder, AppEntry app)
    {
        if (folder.Apps.Remove(app))
        {
            ShortcutStore.Release(app);
            SaveConfig();
            Refresh(folder);
        }
    }

    public bool SnapToGrid => _config.SnapToGrid;

    /// <summary>Global "align to grid" switch. Turning it on lines up every widget that isn't locked.</summary>
    public void SetSnapToGrid(bool enabled)
    {
        _config.SnapToGrid = enabled;
        if (enabled)
        {
            foreach (var widget in _widgets.Values.Where(w => !w.Folder.IsLocked))
                widget.SnapToGrid();
        }
        SaveConfig();
    }

    public void SetLock(FolderModel folder, bool horizontal, bool vertical)
    {
        folder.LockHorizontal = horizontal;
        folder.LockVertical = vertical;
        SaveConfig();
    }

    public void SaveWidgetPosition(FolderModel folder, double left, double top)
    {
        folder.Left = left;
        folder.Top = top;
        SaveConfig();
        ScheduleSnapshots();
    }

    public static bool Launch(AppEntry app)
    {
        try
        {
            var info = new ProcessStartInfo(app.Path) { UseShellExecute = true };
            var dir = Path.GetDirectoryName(app.Path);
            if (File.Exists(app.Path) && !string.IsNullOrEmpty(dir))
                info.WorkingDirectory = dir;
            Process.Start(info);
            return true;
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Не вдалося запустити «{app.Name}».\n\n{ex.Message}",
                "DesktopFolders", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
    }

    public static string[] PickApps()
    {
        var startMenu = Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms);
        var dialog = new OpenFileDialog
        {
            Title = "Виберіть програму або ярлик",
            Filter = "Програми та ярлики (*.exe;*.lnk;*.url;*.appref-ms)|*.exe;*.lnk;*.url;*.appref-ms|Усі файли (*.*)|*.*",
            Multiselect = true,
            DereferenceLinks = false, // Keep .lnk files as they are — that's what Start menu entries are.
            InitialDirectory = Directory.Exists(startMenu)
                ? startMenu
                : Environment.GetFolderPath(Environment.SpecialFolder.Programs),
        };
        return dialog.ShowDialog() == true ? dialog.FileNames : Array.Empty<string>();
    }

    private void Refresh(FolderModel folder)
    {
        if (_widgets.TryGetValue(folder.Id, out var widget))
            widget.Refresh();
        if (_panel?.Folder == folder)
            _panel.Refresh();
        ScheduleSnapshots();
    }

    private string UniqueName(string baseName)
    {
        var name = baseName;
        for (int i = 2; _config.Folders.Any(f => f.Name == name); i++)
            name = $"{baseName} {i}";
        return name;
    }

    private void SaveConfig()
    {
        if (_uninstalling)
            return;
        try
        {
            ConfigStore.Save(_config);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Не вдалося зберегти налаштування.\n\n{ex.Message}",
                "DesktopFolders", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    // ---- Uninstall ---------------------------------------------------------------------------

    /// <summary>
    /// Removes everything the app ever created: the autostart entry and %APPDATA%\DesktopFolders.
    /// </summary>
    public void RunUninstall(bool alreadyRunningCheck)
    {
        if (alreadyRunningCheck && Mutex.TryOpenExisting(MutexName, out var existing))
        {
            existing.Dispose();
            MessageBox.Show("DesktopFolders зараз запущено.\n\nСпершу закрийте його: значок у треї → «Вийти», а потім повторіть.",
                "DesktopFolders", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var answer = MessageBox.Show(
            "Прибрати DesktopFolders з цього ПК?\n\n" +
            "• вимкнеться автозапуск;\n" +
            $"• видалиться папка з налаштуваннями ({ConfigStore.DataDir}).\n\n" +
            "Ваші програми не зачіпаються. Саму папку з програмою DesktopFolders після цього можна просто видалити.",
            "DesktopFolders", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (answer != MessageBoxResult.Yes)
            return;

        // From here on nothing may write to disk again — no settings, tiles or logs —
        // or a timer firing during the "done" message could recreate what we delete.
        _uninstalling = true;
        _exiting = true;
        _snapshotTimer?.Stop();
        StartupLog.Stop();
        DebugLog.Stop();

        try { AutoStart.Set(false); } catch { }
        try
        {
            if (Directory.Exists(ConfigStore.DataDir))
                Directory.Delete(ConfigStore.DataDir, recursive: true);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Не вдалося видалити {ConfigStore.DataDir}:\n{ex.Message}",
                "DesktopFolders", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        MessageBox.Show("Готово. Усі налаштування DesktopFolders прибрано.",
            "DesktopFolders", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    public void UninstallAndExit()
    {
        _panel?.CloseImmediately();
        RunUninstall(alreadyRunningCheck: false);
        if (!_exiting)
            return; // User cancelled.

        foreach (var widget in _widgets.Values.ToList())
        {
            widget.ClosingIntentionally = true;
            widget.Close();
        }
        Shutdown();
    }
}
