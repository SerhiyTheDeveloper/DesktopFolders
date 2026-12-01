using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace DesktopFolders;

/// <summary>
/// The folder on the desktop: a 2×2-cell tile with mini icons. It lives at desktop level
/// (owned by Explorer's desktop window and kept at the bottom of the Z-order), so normal
/// windows cover it and "Show desktop" (Win+D) does not hide it.
/// </summary>
public partial class FolderWidget : Window
{
    private const double DragThreshold = 5;

    private static readonly int TaskbarCreatedMessage = Native.RegisterWindowMessage("TaskbarCreated");

    private static readonly Brush BorderNormalBrush = Freeze(new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)));
    private static readonly Brush BorderDropBrush = Freeze(new SolidColorBrush(Color.FromArgb(0xFF, 0x60, 0xA5, 0xFA)));

    private IntPtr _hwnd;
    private Point? _pressPoint;
    private double _tileSize;
    private bool _iconsReady;
    private bool _dragging;
    private double _dragStartLeft;
    private double _dragStartTop;

    public FolderModel Folder { get; }

    /// <summary>Set when the app itself closes the widget (delete / exit) — otherwise it gets recreated.</summary>
    public bool ClosingIntentionally { get; set; }

    public FolderWidget(FolderModel folder)
    {
        InitializeComponent();
        Folder = folder;

        // Own the window by the desktop (Progman) before it is created.
        var progman = DesktopHost.FindProgman();
        if (progman != IntPtr.Zero)
            new WindowInteropHelper(this).Owner = progman;

        Tile.MouseEnter += (_, _) => Tile.Background = FolderStyle.TileHover(Folder);
        Tile.MouseLeave += (_, _) => Tile.Background = FolderStyle.Tile(Folder);

        UpdateSize();

        // Show the tiles right away and fill in the icons right after the first frame:
        // loading shell icons is the slowest part of startup.
        ContentRendered += (_, _) =>
        {
            if (_iconsReady)
                return;
            _iconsReady = true;
            StartupLog.Mark($"widget '{Folder.Name}' first frame on screen");
            Dispatcher.BeginInvoke(() =>
            {
                Refresh();
                StartupLog.Mark($"widget '{Folder.Name}' icons loaded");
                IconsLoaded?.Invoke(this, EventArgs.Empty);
            }, System.Windows.Threading.DispatcherPriority.Background);
        };
    }

    /// <summary>Raised once, when the widget is on screen with all its app icons.</summary>
    public event EventHandler? IconsLoaded;

    /// <summary>
    /// The widget as the launcher shows it at the next logon while the app is still loading:
    /// position and size in physical screen pixels plus premultiplied BGRA pixels.
    /// Drawn as an empty tile with the folder name (no app icons, no hover / drop highlight),
    /// so it is clear the folder is still loading.
    /// </summary>
    public (int Left, int Top, int Width, int Height, byte[] Pixels)? RenderSnapshot()
    {
        if (_hwnd == IntPtr.Zero || !IsVisible || !Native.GetWindowRect(_hwnd, out var rect))
            return null;

        int width = rect.Right - rect.Left, height = rect.Bottom - rect.Top;
        if (width <= 0 || height <= 0)
            return null;

        var background = Tile.Background;
        var border = Tile.BorderBrush;
        Tile.Background = FolderStyle.Tile(Folder);
        Tile.BorderBrush = BorderNormalBrush;
        MiniGrid.Visibility = Visibility.Hidden;
        try
        {
            var dpi = VisualTreeHelper.GetDpi(this);
            var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(
                width, height, dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
            Root.UpdateLayout();
            bitmap.Render(Root);

            var pixels = new byte[width * height * 4];
            bitmap.CopyPixels(pixels, width * 4, 0);
            return (rect.Left, rect.Top, width, height, pixels);
        }
        finally
        {
            Tile.Background = background;
            Tile.BorderBrush = border;
            MiniGrid.Visibility = Visibility.Visible;
        }
    }

    /// <summary>Widget area in screen DIPs — the panel opens from here.</summary>
    public Rect TileScreenRect
    {
        get
        {
            var offset = Tile.TranslatePoint(new Point(0, 0), this);
            return new Rect(Left + offset.X, Top + offset.Y, Tile.ActualWidth, Tile.ActualHeight);
        }
    }

    /// <summary>Work area (screen minus taskbar) of the monitor the widget is on, in DIPs.</summary>
    public Rect WorkAreaRect
    {
        get
        {
            if (_hwnd == IntPtr.Zero)
                return SystemParameters.WorkArea;
            var area = System.Windows.Forms.Screen.FromHandle(_hwnd).WorkingArea;
            var dpi = VisualTreeHelper.GetDpi(this);
            return new Rect(area.Left / dpi.DpiScaleX, area.Top / dpi.DpiScaleY,
                area.Width / dpi.DpiScaleX, area.Height / dpi.DpiScaleY);
        }
    }

    // ---- Layout ----------------------------------------------------------------------------

    public void UpdateSize()
    {
        var cell = DesktopHost.GetIconCellSize();
        double iconSize = DesktopHost.GetIconSize();
        Width = Math.Round(cell.Width * 2);
        Height = Math.Round(cell.Height * 2);

        // From the top of the upper row's icons to the bottom of the lower row's icons,
        // so the tile lines up with the shortcuts next to it.
        _tileSize = Math.Round(Math.Min(Width - 6, cell.Height + iconSize));
        double tileTop = DesktopHost.IconTopMargin;

        var radius = new CornerRadius(_tileSize * 0.22);
        Tile.Width = TileShadow.Width = _tileSize;
        Tile.Height = TileShadow.Height = _tileSize;
        Tile.Margin = TileShadow.Margin = new Thickness(0, tileTop, 0, 0);
        Tile.CornerRadius = TileShadow.CornerRadius = radius;
        Tile.Padding = new Thickness(_tileSize * 0.11);

        // Label on the same line as the labels of the lower row of shortcuts.
        LabelHost.Margin = new Thickness(0, tileTop + _tileSize + DesktopHost.LabelGap, 0, 0);
        Label.MaxWidth = Width - 8;

        Refresh();
    }

    public void Refresh()
    {
        Label.Text = Folder.Name;
        ToolTip = Folder.Apps.Count == 0 ? Loc.EmptyFolderTip(Folder.Name) : null;

        // Colour and transparency (Customize…). The shadow layer under the tile has the same fill,
        // so with the standard settings the tile looks exactly as before.
        Tile.Background = Tile.IsMouseOver ? FolderStyle.TileHover(Folder) : FolderStyle.Tile(Folder);
        TileShadow.Background = FolderStyle.Tile(Folder);
        var emptySlot = FolderStyle.EmptySlot(Folder);

        MiniGrid.Children.Clear();
        if (_tileSize <= 0)
            return;

        double slot = (_tileSize - Tile.Padding.Left - Tile.Padding.Right - 2) / 3;
        double iconSize = Math.Floor(slot * 0.8);

        for (int i = 0; i < FolderModel.MaxApps; i++)
        {
            if (i < Folder.Apps.Count && _iconsReady)
            {
                var icon = AppVisuals.CreateIcon(Folder.Apps[i], iconSize);
                icon.HorizontalAlignment = HorizontalAlignment.Center;
                icon.VerticalAlignment = VerticalAlignment.Center;
                MiniGrid.Children.Add(icon);
            }
            else
            {
                // Faint placeholders keep the 3×3 rhythm visible even in an empty folder.
                MiniGrid.Children.Add(new Border
                {
                    Width = iconSize,
                    Height = iconSize,
                    CornerRadius = new CornerRadius(iconSize * 0.24),
                    Background = emptySlot,
                });
            }
        }
    }

    // ---- Desktop level -----------------------------------------------------------------------

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _hwnd = new WindowInteropHelper(this).Handle;

        // Tool window: never shows up in Alt+Tab or on the taskbar.
        long style = Native.GetWindowLongPtr(_hwnd, Native.GWL_EXSTYLE).ToInt64();
        style = (style | Native.WS_EX_TOOLWINDOW) & ~Native.WS_EX_APPWINDOW;
        Native.SetWindowLongPtr(_hwnd, Native.GWL_EXSTYLE, new IntPtr(style));

        HwndSource.FromHwnd(_hwnd)?.AddHook(WndProc);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == Native.WM_WINDOWPOSCHANGING)
        {
            // Always stay at the bottom of the Z-order, i.e. right on top of the desktop.
            var pos = Marshal.PtrToStructure<Native.WINDOWPOS>(lParam);
            if ((pos.flags & Native.SWP_NOZORDER) == 0)
            {
                pos.hwndInsertAfter = Native.HWND_BOTTOM;
                Marshal.StructureToPtr(pos, lParam, false);
            }
        }
        else if (msg == TaskbarCreatedMessage && TaskbarCreatedMessage != 0)
        {
            StartupLog.Mark($"widget '{Folder.Name}': Explorer (re)created the taskbar, re-attaching to desktop");
            // Explorer restarted: re-attach to the new desktop window.
            var progman = DesktopHost.FindProgman();
            if (progman != IntPtr.Zero)
                Native.SetWindowLongPtr(_hwnd, Native.GWLP_HWNDPARENT, progman);
        }
        return IntPtr.Zero;
    }

    // ---- Mouse: click opens, drag moves --------------------------------------------------------

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        _pressPoint = PointToScreen(e.GetPosition(this));
        DebugLog.Write($"widget down at {_pressPoint}");
        CaptureMouse();
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_pressPoint is not Point start || e.LeftButton != MouseButtonState.Pressed)
            return;

        var now = PointToScreen(e.GetPosition(this));

        if (!_dragging)
        {
            if (Math.Abs(now.X - start.X) < DragThreshold && Math.Abs(now.Y - start.Y) < DragThreshold)
                return;

            if (Folder.IsLocked)
            {
                // Locked in place: a drag is neither a move nor a click.
                _pressPoint = null;
                ReleaseMouseCapture();
                return;
            }

            DebugLog.Write($"widget drag start {start} -> {now}");
            _dragging = true;
            _dragStartLeft = Left;
            _dragStartTop = Top;
        }

        // Our own drag instead of Window.DragMove, so a locked axis can stay put.
        // Screen points are physical pixels; Left/Top are DIPs.
        var dpi = VisualTreeHelper.GetDpi(this);
        if (!Folder.LockHorizontal)
            Left = _dragStartLeft + (now.X - start.X) / dpi.DpiScaleX;
        if (!Folder.LockVertical)
            Top = _dragStartTop + (now.Y - start.Y) / dpi.DpiScaleY;
    }

    private void EndDrag()
    {
        _dragging = false;
        _pressPoint = null;

        if (App.Current.SnapToGrid)
            SnapToGrid(); // Land on the nearest grid cell, like desktop icons do.
        else
            App.Current.SaveWidgetPosition(Folder, Left, Top);
    }

    /// <summary>
    /// Moves the widget to the nearest cell of the desktop icon grid and saves the position.
    /// A locked axis keeps its exact position.
    /// </summary>
    public void SnapToGrid()
    {
        var spot = DesktopHost.SnapToGrid(new Point(Left, Top), WorkAreaRect, DesktopHost.GetIconCellSize());
        if (!Folder.LockHorizontal)
            Left = spot.X;
        if (!Folder.LockVertical)
            Top = spot.Y;
        App.Current.SaveWidgetPosition(Folder, Left, Top);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);

        if (_dragging)
        {
            EndDrag();
            ReleaseMouseCapture();
            return;
        }

        bool wasClick = _pressPoint is not null;
        DebugLog.Write($"widget up, click={wasClick}");
        _pressPoint = null;
        ReleaseMouseCapture();

        if (wasClick)
            App.Current.OpenPanel(Folder);
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        if (_dragging)
            EndDrag(); // E.g. Alt+Tab in the middle of a drag: keep where it got to.
        _pressPoint = null;
    }

    // ---- Drag & drop files ---------------------------------------------------------------------

    protected override void OnDragEnter(DragEventArgs e)
    {
        base.OnDragEnter(e);
        UpdateDropState(e);
        ShellDragDrop.ImageEnter(this, e); // Keep showing the dragged icon over the widget.
    }

    protected override void OnDragOver(DragEventArgs e)
    {
        base.OnDragOver(e);
        UpdateDropState(e);
        ShellDragDrop.ImageOver(this, e);
    }

    protected override void OnDragLeave(DragEventArgs e)
    {
        base.OnDragLeave(e);
        Tile.BorderBrush = BorderNormalBrush;
        ShellDragDrop.ImageLeave();
    }

    protected override void OnDrop(DragEventArgs e)
    {
        base.OnDrop(e);
        Tile.BorderBrush = BorderNormalBrush;
        ShellDragDrop.ImageDrop(this, e);
        // An app dragged out of an opened folder is not "new files" for this one.
        if (!e.Data.GetDataPresent(FolderPanel.InternalDragFormat)
            && e.Data.GetData(DataFormats.FileDrop) is string[] files)
        {
            App.Current.AddApps(Folder, files, moveFromDesktop: true);
        }
        e.Handled = true;
    }

    private void UpdateDropState(DragEventArgs e)
    {
        bool ok = e.Data.GetDataPresent(DataFormats.FileDrop)
                  && !e.Data.GetDataPresent(FolderPanel.InternalDragFormat)
                  && !Folder.IsFull;
        e.Effects = ok ? DragDropEffects.Link : DragDropEffects.None;
        Tile.BorderBrush = ok ? BorderDropBrush : BorderNormalBrush;
        e.Handled = true;
    }

    // ---- Context menu --------------------------------------------------------------------------

    protected override void OnMouseRightButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseRightButtonUp(e);
        var menu = BuildMenu();
        menu.PlacementTarget = this;
        menu.IsOpen = true;
        e.Handled = true;
    }

    private ContextMenu BuildMenu()
    {
        var menu = new ContextMenu();

        menu.Items.Add(Item(Loc.Open, () => App.Current.OpenPanel(Folder)));
        menu.Items.Add(Item(Loc.AddApp, () => App.Current.AddApps(Folder, App.PickApps()), enabled: !Folder.IsFull));
        menu.Items.Add(Item(Loc.RenameFolderMenu, () => App.Current.OpenPanel(Folder, rename: true)));
        menu.Items.Add(Item(Loc.Customize, () => App.Current.OpenCustomize(Folder)));

        menu.Items.Add(BuildLockMenu());

        var snap = Item(Loc.AlignToGrid, () => App.Current.SetSnapToGrid(!App.Current.SnapToGrid));
        snap.IsChecked = App.Current.SnapToGrid;
        menu.Items.Add(snap);

        menu.Items.Add(Item(Loc.DeleteFolder, () => App.Current.DeleteFolder(Folder)));
        menu.Items.Add(new Separator());
        menu.Items.Add(Item(Loc.NewFolder, () => App.Current.CreateFolder()));

        var autoStart = Item(Loc.StartWithWindows, TrayIcon.ToggleAutoStart);
        autoStart.IsCheckable = false;
        autoStart.IsChecked = AutoStart.IsEnabled;
        menu.Items.Add(autoStart);

        var language = new MenuItem { Header = Loc.LanguageMenu };
        foreach (var (code, name) in TrayIcon.Languages)
        {
            var item = Item(name, () => App.Current.SetLanguage(code));
            item.IsChecked = App.Current.Language == code;
            language.Items.Add(item);
        }
        menu.Items.Add(language);

        menu.Items.Add(new Separator());
        menu.Items.Add(Item(Loc.Exit, () => App.Current.ExitApp()));
        return menu;
    }

    /// <summary>
    /// "Lock" submenu. The three modes work like radio buttons: picking the active one again unlocks.
    /// The hint on the right shows which way the widget can still be dragged.
    /// </summary>
    private MenuItem BuildLockMenu()
    {
        bool h = Folder.LockHorizontal, v = Folder.LockVertical;
        var lockMenu = new MenuItem { Header = Loc.Lock, IsChecked = h || v };

        void AddMode(string header, string hint, bool lockH, bool lockV)
        {
            bool active = h == lockH && v == lockV;
            var item = Item(header, () =>
            {
                if (active)
                    App.Current.SetLock(Folder, false, false);
                else
                    App.Current.SetLock(Folder, lockH, lockV);
            });
            item.IsChecked = active;
            item.InputGestureText = hint;
            lockMenu.Items.Add(item);
        }

        AddMode(Loc.LockInPlace, Loc.LockInPlaceHint, lockH: true, lockV: true);
        AddMode(Loc.LockHorizontal, Loc.LockHorizontalHint, lockH: true, lockV: false);
        AddMode(Loc.LockVertical, Loc.LockVerticalHint, lockH: false, lockV: true);
        return lockMenu;
    }

    private static MenuItem Item(string header, Action action, bool enabled = true)
    {
        var item = new MenuItem { Header = header, IsEnabled = enabled };
        item.Click += (_, _) => action();
        return item;
    }

    private static Brush Freeze(Brush brush)
    {
        brush.Freeze();
        return brush;
    }
}
