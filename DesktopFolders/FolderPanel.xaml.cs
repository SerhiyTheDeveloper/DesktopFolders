using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace DesktopFolders;

/// <summary>
/// The opened folder: a bigger card that grows out of the widget, in the same place on the screen.
/// One click on an app launches it and closes the card.
/// </summary>
public partial class FolderPanel : Window
{
    private const double ShadowMargin = 28;
    private const double IconSize = 56;
    private static readonly Duration OpenDuration = TimeSpan.FromMilliseconds(220);
    private static readonly Duration CloseDuration = TimeSpan.FromMilliseconds(140);

    private const double DragThreshold = 6;

    /// <summary>Marks drags that start in an opened folder (carries the app's index).</summary>
    public const string InternalDragFormat = "DesktopFolders.AppIndex";

    private readonly Rect _from;
    private readonly Rect _workArea;
    private readonly bool _renameOnOpen;
    private bool _closing;
    private bool _closed;
    private int _modalDepth;
    private Point? _pressPoint;
    private TextBox? _renameBox;
    private bool _droppedInside;
    private int _dragFromIndex = -1;
    private Border? _dropTarget;

    public FolderModel Folder { get; }

    public FolderPanel(FolderModel folder, Rect from, Rect workArea, bool renameOnOpen)
    {
        InitializeComponent();
        Folder = folder;
        _from = from;
        _workArea = workArea;
        _renameOnOpen = renameOnOpen;

        TitleBox.Text = folder.Name;
        TitleBox.PreviewKeyDown += OnTitleKeyDown;
        TitleBox.LostKeyboardFocus += (_, _) => CommitTitle();

        BuildGrid();
        PlaceOverWidget();
        Loaded += OnLoaded;
    }

    public void Refresh()
    {
        if (!TitleBox.IsKeyboardFocused)
            TitleBox.Text = Folder.Name;
        TitleBox.ToolTip = Loc.RenameTitleTip;
        BuildGrid();
    }

    // ---- Content -------------------------------------------------------------------------------

    private static readonly Brush DropTargetBrush = Frozen(Color.FromArgb(0x40, 0x60, 0xA5, 0xFA));

    // From the folder's colour (Customize…): white text and tints on dark folders, dark on light ones.
    private Brush HoverBrush => FolderStyle.Tint(Folder, 0x1C / 255.0);
    private Brush PressedBrush => FolderStyle.Tint(Folder, 0x33 / 255.0);
    private Brush TextBrush => FolderStyle.Text(Folder);

    /// <summary>Colour, transparency and text colour of the card.</summary>
    private void ApplyStyle()
    {
        Card.Background = FolderStyle.Card(Folder);
        Shadow.Background = FolderStyle.Card(Folder);
        TitleBox.Foreground = TextBrush;
        TitleBox.CaretBrush = TextBrush;
        TitleBox.Effect = FolderStyle.TextShadow(Folder);
    }

    private void BuildGrid()
    {
        ApplyStyle();
        TitleBox.ToolTip = Loc.RenameTitleTip;
        AppsGrid.Children.Clear();

        for (int i = 0; i < Folder.Apps.Count; i++)
        {
            var app = Folder.Apps[i];
            int index = i;
            var item = MakeItem(AppVisuals.CreateIcon(app, IconSize), app.Name, out var label);
            item.Tag = index;
            item.ToolTip = $"{app.Name}\n{Loc.DragOutTip}";
            item.ContextMenu = AppMenu(app, item, label);

            item.MouseLeftButtonDown += (_, e) =>
            {
                if (_renameBox is not null)
                    return;
                _pressPoint = e.GetPosition(this);
                item.Background = PressedBrush;
                item.CaptureMouse();
                e.Handled = true;
            };
            item.MouseMove += (_, e) =>
            {
                if (_pressPoint is not Point start || !item.IsMouseCaptured || e.LeftButton != MouseButtonState.Pressed)
                    return;
                var now = e.GetPosition(this);
                if (Math.Abs(now.X - start.X) < DragThreshold && Math.Abs(now.Y - start.Y) < DragThreshold)
                    return;
                _pressPoint = null;
                item.ReleaseMouseCapture();
                StartDrag(app, index, item);
            };
            item.MouseLeftButtonUp += (_, e) =>
            {
                bool click = _pressPoint is not null && item.IsMouseCaptured;
                _pressPoint = null;
                item.ReleaseMouseCapture();
                item.Background = item.IsMouseOver ? HoverBrush : Brushes.Transparent;
                if (click && item.IsMouseOver && App.Launch(app))
                    AnimateClose();
            };
            AppsGrid.Children.Add(item);
        }

        if (!Folder.IsFull)
        {
            var plus = new Grid { Width = IconSize, Height = IconSize };
            plus.Children.Add(new Rectangle
            {
                RadiusX = 14,
                RadiusY = 14,
                Stroke = FolderStyle.Tint(Folder, 0x70 / 255.0),
                StrokeThickness = 1.5,
                StrokeDashArray = new DoubleCollection { 4, 3 },
            });
            plus.Children.Add(new TextBlock
            {
                Text = "+",
                FontSize = 30,
                FontWeight = FontWeights.Light,
                Foreground = FolderStyle.Tint(Folder, 0xC0 / 255.0),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, -4, 0, 0),
            });

            var add = MakeItem(plus, Loc.Add, out _);
            add.ToolTip = Loc.AddTip;
            add.MouseLeftButtonUp += (_, _) => Modal(() => App.Current.AddApps(Folder, App.PickApps()));
            AppsGrid.Children.Add(add);
        }
    }

    /// <summary>One cell of the 3×3 grid: icon + label, with hover highlight.</summary>
    private Border MakeItem(FrameworkElement icon, string text, out TextBlock label)
    {
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        label = new TextBlock
        {
            Text = text,
            FontSize = 12,
            Foreground = TextBrush,
            Effect = FolderStyle.TextShadow(Folder),
            TextAlignment = TextAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Width = 84,
            Margin = new Thickness(0, 7, 0, 0),
        };
        var content = new StackPanel();
        content.Children.Add(icon);
        content.Children.Add(label);

        var item = new Border
        {
            Width = 96,
            Height = 100,
            Margin = new Thickness(2),
            Padding = new Thickness(4, 8, 4, 4),
            CornerRadius = new CornerRadius(16),
            Background = Brushes.Transparent, // Transparent (not null) so the whole cell takes clicks.
            Cursor = Cursors.Hand,
            Child = content,
        };
        item.MouseEnter += (_, _) => { if (!item.IsMouseCaptured) item.Background = HoverBrush; };
        item.MouseLeave += (_, _) => { if (!item.IsMouseCaptured) item.Background = Brushes.Transparent; };
        return item;
    }

    private ContextMenu AppMenu(AppEntry app, Border item, TextBlock label)
    {
        var menu = new ContextMenu();

        var open = new MenuItem { Header = Loc.Open };
        open.Click += (_, _) => { if (App.Launch(app)) AnimateClose(); };
        menu.Items.Add(open);

        var rename = new MenuItem { Header = Loc.RenameApp };
        rename.Click += (_, _) => StartRename(app, item, label);
        menu.Items.Add(rename);

        var reveal = new MenuItem { Header = Loc.ShowInExplorer, IsEnabled = File.Exists(app.Path) || Directory.Exists(app.Path) };
        reveal.Click += (_, _) =>
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{app.Path}\"") { UseShellExecute = true });
            AnimateClose();
        };
        menu.Items.Add(reveal);

        menu.Items.Add(new Separator());

        var remove = new MenuItem { Header = Loc.RemoveFromFolder };
        remove.Click += (_, _) => App.Current.RemoveApp(Folder, app);
        menu.Items.Add(remove);

        return menu;
    }

    // ---- Rename an app -----------------------------------------------------------------------------

    /// <summary>The label turns into a text box: Enter or clicking elsewhere saves, Esc cancels.</summary>
    private void StartRename(AppEntry app, Border item, TextBlock label)
    {
        if (_renameBox is not null || item.Child is not StackPanel content)
            return;

        var box = new TextBox
        {
            Style = (Style)FindResource("AppNameBox"),
            Foreground = TextBrush,
            CaretBrush = TextBrush,
            Text = app.Name,
            Width = 88,
            Margin = new Thickness(0, 5, 0, 0),
        };
        int at = content.Children.IndexOf(label);
        content.Children.RemoveAt(at);
        content.Children.Insert(at, box);
        _renameBox = box;

        bool done = false;
        void Finish(bool save)
        {
            if (done)
                return;
            done = true;
            _renameBox = null;
            if (save && !string.IsNullOrWhiteSpace(box.Text) && box.Text.Trim() != app.Name)
                App.Current.RenameApp(Folder, app, box.Text); // Rebuilds the grid.
            else
                BuildGrid();
        }

        box.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) { Finish(save: true); e.Handled = true; }
            else if (e.Key == Key.Escape) { Finish(save: false); e.Handled = true; }
        };
        box.LostKeyboardFocus += (_, _) => Finish(save: true);

        box.Focus();
        box.SelectAll();
    }

    // ---- Placement & animation -------------------------------------------------------------------

    /// <summary>Centre the card over the widget, then nudge it so it stays inside the work area.</summary>
    private void PlaceOverWidget()
    {
        Root.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var size = Root.DesiredSize; // Includes the shadow margin.
        double cardWidth = size.Width - 2 * ShadowMargin;
        double cardHeight = size.Height - 2 * ShadowMargin;

        double cardLeft = _from.X + _from.Width / 2 - cardWidth / 2;
        double cardTop = _from.Y + _from.Height / 2 - cardHeight / 2;

        const double edge = 8;
        cardLeft = Math.Max(_workArea.Left + edge, Math.Min(cardLeft, _workArea.Right - edge - cardWidth));
        cardTop = Math.Max(_workArea.Top + edge, Math.Min(cardTop, _workArea.Bottom - edge - cardHeight));

        Left = cardLeft - ShadowMargin;
        Top = cardTop - ShadowMargin;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        double cardWidth = Math.Max(1, Root.ActualWidth);
        double startScale = Math.Clamp(_from.Width / cardWidth, 0.2, 1);

        // Grow out of the widget's centre.
        Scale.CenterX = _from.X + _from.Width / 2 - (Left + ShadowMargin);
        Scale.CenterY = _from.Y + _from.Height / 2 - (Top + ShadowMargin);

        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        Scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(startScale, 1, OpenDuration) { EasingFunction = ease });
        Scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(startScale, 1, OpenDuration) { EasingFunction = ease });
        Root.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(150)));

        if (_renameOnOpen)
        {
            TitleBox.Focus();
            TitleBox.SelectAll();
        }
        else
        {
            Keyboard.Focus(this);
        }
    }

    private void AnimateClose()
    {
        if (_closing)
            return;
        _closing = true;
        CommitTitle();

        double cardWidth = Math.Max(1, Root.ActualWidth);
        double endScale = Math.Clamp(_from.Width / cardWidth, 0.2, 1);
        var ease = new CubicEase { EasingMode = EasingMode.EaseIn };

        var fade = new DoubleAnimation(0, CloseDuration);
        fade.Completed += (_, _) => { if (!_closed) Close(); };
        Scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(endScale, CloseDuration) { EasingFunction = ease });
        Scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(endScale, CloseDuration) { EasingFunction = ease });
        Root.BeginAnimation(OpacityProperty, fade);
    }

    public void CloseImmediately()
    {
        if (_closed)
            return;
        if (!_closing)
        {
            _closing = true;
            CommitTitle();
        }
        Close();
    }

    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);
        DebugLog.Write("panel activated");
    }

    protected override void OnClosed(EventArgs e)
    {
        DebugLog.Write("panel closed");
        _closed = true;
        base.OnClosed(e);
    }

    // ---- Closing rules -------------------------------------------------------------------------------

    protected override void OnDeactivated(EventArgs e)
    {
        base.OnDeactivated(e);
        DebugLog.Write($"panel deactivated (modal={_modalDepth})");
        if (_modalDepth == 0)
            AnimateClose(); // Clicked somewhere else.
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        // Esc in the title or in an app name cancels the edit there instead of closing the folder.
        if (e.Key == Key.Escape && Keyboard.FocusedElement is not TextBox)
        {
            AnimateClose();
            e.Handled = true;
        }
    }

    // ---- Title ---------------------------------------------------------------------------------------

    private void OnTitleKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            CommitTitle();
            Keyboard.Focus(this);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            TitleBox.Text = Folder.Name;
            Keyboard.Focus(this);
            e.Handled = true;
        }
    }

    private void CommitTitle()
    {
        var text = TitleBox.Text.Trim();
        if (text.Length == 0)
            TitleBox.Text = Folder.Name;
        else if (text != Folder.Name)
            App.Current.RenameFolder(Folder, text);
    }

    // ---- Dragging an app: reorder inside, or move it out of the folder ----------------------------------

    /// <summary>
    /// One drag does both. Dropped on another app in this folder: the order changes.
    /// Dropped outside (the desktop, an Explorer window): a shortcut with the app's name lands there
    /// and the app leaves the folder, like moving it out of a folder on a phone.
    /// </summary>
    private void StartDrag(AppEntry app, int index, Border item)
    {
        var shortcut = DesktopShortcuts.PrepareDragOut(app);

        item.Opacity = 0.4;
        item.Background = Brushes.Transparent;
        _droppedInside = false;
        _dragFromIndex = index;

        var result = DragDropEffects.None;
        _modalDepth++; // The folder must not close mid-drag when the focus wanders off.
        try
        {
            // Move only: a target that would just copy the file (a browser, a chat) is refused,
            // so the app never leaves the folder by accident.
            result = DragShortcut(shortcut, item);
        }
        finally
        {
            _modalDepth--;
            _dragFromIndex = -1;
            item.Opacity = 1;
            SetDropTarget(null);
        }

        // Moved out: the shortcut really left our temp folder (the target took it). Explorer moves
        // files itself and may then report "none", so the file is the proof, not the result code.
        bool movedOut = !_droppedInside && shortcut is not null && !File.Exists(shortcut);
        DebugLog.Write($"drag of '{app.Name}' ended: result={result}, inside={_droppedInside}, movedOut={movedOut}");
        DesktopShortcuts.CleanupDragOut(shortcut);

        if (movedOut)
            App.Current.RemoveApp(Folder, app);
        if (!_closing)
            Activate();
    }

    /// <summary>
    /// The drag itself. Through the Windows shell when possible, so the mouse carries the
    /// shortcut's real icon and name like in File Explorer; plain WPF drag otherwise
    /// (or for an app whose file is gone, which can then only be reordered).
    /// </summary>
    private DragDropEffects DragShortcut(string? shortcut, Border item)
    {
        if (shortcut is not null)
        {
            try
            {
                var (image, offset) = RenderDragImage(item);
                return (DragDropEffects)ShellDragDrop.DragFile(this, shortcut, InternalDragFormat,
                    ShellDragDrop.DropEffectMove, image, offset);
            }
            catch (Exception ex)
            {
                App.Current.LogError($"shell drag failed, using plain drag: {ex}");
            }
        }

        var data = new DataObject();
        data.SetData(InternalDragFormat, "DesktopFolders");
        if (shortcut is not null)
            data.SetData(DataFormats.FileDrop, new[] { shortcut });
        return DragDrop.DoDragDrop(item, data, DragDropEffects.Move);
    }

    /// <summary>
    /// The picture under the mouse while an app is dragged: its icon and name, drawn like a
    /// desktop shortcut and at the size of the desktop's own icons (white label with a shadow,
    /// up to two lines), in real screen pixels. The cursor holds the icon at its middle.
    /// </summary>
    private (BitmapSource Image, Point Offset) RenderDragImage(Border item)
    {
        double width = DesktopHost.GetIconCellSize().Width;   // ~76 for medium icons
        double iconSize = DesktopHost.GetIconSize();          // 48 for medium icons
        const double top = 4;
        var app = Folder.Apps[(int)item.Tag];

        var icon = AppVisuals.CreateIcon(app, iconSize);
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        var label = new TextBlock
        {
            Text = app.Name,
            FontSize = 12,
            FontFamily = FontFamily,
            Foreground = Brushes.White,
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,              // Two lines like desktop labels,
            TextTrimming = TextTrimming.CharacterEllipsis, // then "…".
            MaxHeight = 34,
            Margin = new Thickness(2, 4, 2, 2),
            Effect = new System.Windows.Media.Effects.DropShadowEffect
            {
                BlurRadius = 4, ShadowDepth = 1, Direction = 315, Opacity = 0.95, Color = Colors.Black,
            },
        };
        var content = new StackPanel { Width = width, Margin = new Thickness(0, top, 0, 0) };
        content.Children.Add(icon);
        content.Children.Add(label);

        content.Measure(new Size(width, double.PositiveInfinity));
        content.Arrange(new Rect(new Point(0, 0), content.DesiredSize));
        content.UpdateLayout();

        var dpi = VisualTreeHelper.GetDpi(this);
        var size = content.DesiredSize;
        var bitmap = new RenderTargetBitmap(
            (int)Math.Ceiling(size.Width * dpi.DpiScaleX), (int)Math.Ceiling(size.Height * dpi.DpiScaleY),
            dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        bitmap.Render(content);
        bitmap.Freeze();

        var offset = new Point(width / 2 * dpi.DpiScaleX, (top + iconSize / 2) * dpi.DpiScaleY);
        return (bitmap, offset);
    }

    protected override void OnDragEnter(DragEventArgs e)
    {
        base.OnDragEnter(e);
        UpdateDragEffects(e);
        ShellDragDrop.ImageEnter(this, e);
    }

    protected override void OnDragOver(DragEventArgs e)
    {
        base.OnDragOver(e);
        UpdateDragEffects(e);
        ShellDragDrop.ImageOver(this, e);
    }

    private void UpdateDragEffects(DragEventArgs e)
    {
        if (IsOurDrag(e))
        {
            SetDropTarget(AppItemAt(e));
            e.Effects = DragDropEffects.Move;
        }
        else
        {
            e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) && !Folder.IsFull
                ? DragDropEffects.Link
                : DragDropEffects.None;
        }
        e.Handled = true;
    }

    /// <summary>An app being dragged from this folder (not files coming from outside).</summary>
    private bool IsOurDrag(DragEventArgs e) => _dragFromIndex >= 0 && e.Data.GetDataPresent(InternalDragFormat);

    protected override void OnDragLeave(DragEventArgs e)
    {
        base.OnDragLeave(e);
        SetDropTarget(null);
        ShellDragDrop.ImageLeave();
    }

    protected override void OnDrop(DragEventArgs e)
    {
        base.OnDrop(e);
        SetDropTarget(null);
        ShellDragDrop.ImageDrop(this, e);

        if (IsOurDrag(e))
        {
            // Reorder: onto another app, or anywhere else in the folder → to the end.
            int from = _dragFromIndex;
            _droppedInside = true;
            int to = AppItemAt(e)?.Tag is int index ? index : Folder.Apps.Count - 1;
            e.Effects = DragDropEffects.Move;
            e.Handled = true;
            Dispatcher.BeginInvoke(() => App.Current.MoveApp(Folder, from, to));
            return;
        }

        if (e.Data.GetData(DataFormats.FileDrop) is string[] files)
            Modal(() => App.Current.AddApps(Folder, files, moveFromDesktop: true));
        e.Handled = true;
    }

    /// <summary>The app cell under the mouse during a drag (the "+" cell doesn't count).</summary>
    private Border? AppItemAt(DragEventArgs e)
    {
        foreach (var child in AppsGrid.Children.OfType<Border>())
        {
            if (child.Tag is not int)
                continue;
            var p = e.GetPosition(child);
            if (p.X >= 0 && p.Y >= 0 && p.X <= child.ActualWidth && p.Y <= child.ActualHeight)
                return child;
        }
        return null;
    }

    private void SetDropTarget(Border? target)
    {
        if (ReferenceEquals(_dropTarget, target))
            return;
        if (_dropTarget is not null)
            _dropTarget.Background = Brushes.Transparent;
        _dropTarget = target;
        if (_dropTarget is not null)
            _dropTarget.Background = DropTargetBrush;
    }

    private static Brush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    /// <summary>Runs something that may show a dialog without the card closing on deactivation.</summary>
    private void Modal(Action action)
    {
        _modalDepth++;
        try
        {
            action();
        }
        finally
        {
            _modalDepth--;
        }
        if (!_closing)
            Activate();
    }
}
