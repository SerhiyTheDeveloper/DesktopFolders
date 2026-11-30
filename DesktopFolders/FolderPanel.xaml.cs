using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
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

    private readonly Rect _from;
    private readonly Rect _workArea;
    private readonly bool _renameOnOpen;
    private bool _closing;
    private bool _closed;
    private int _modalDepth;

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
        BuildGrid();
    }

    // ---- Content -------------------------------------------------------------------------------

    private void BuildGrid()
    {
        AppsGrid.Children.Clear();
        var buttonStyle = (Style)FindResource("AppButton");

        foreach (var app in Folder.Apps)
        {
            var button = new Button
            {
                Style = buttonStyle,
                Content = ItemContent(AppVisuals.CreateIcon(app, IconSize), app.Name),
                ToolTip = app.Name,
                ContextMenu = AppMenu(app),
            };
            button.Click += (_, _) =>
            {
                if (App.Launch(app))
                    AnimateClose();
            };
            AppsGrid.Children.Add(button);
        }

        if (!Folder.IsFull)
        {
            var plus = new Grid { Width = IconSize, Height = IconSize };
            plus.Children.Add(new Rectangle
            {
                RadiusX = 14,
                RadiusY = 14,
                Stroke = new SolidColorBrush(Color.FromArgb(0x70, 0xFF, 0xFF, 0xFF)),
                StrokeThickness = 1.5,
                StrokeDashArray = new DoubleCollection { 4, 3 },
            });
            plus.Children.Add(new TextBlock
            {
                Text = "+",
                FontSize = 30,
                FontWeight = FontWeights.Light,
                Foreground = new SolidColorBrush(Color.FromArgb(0xC0, 0xFF, 0xFF, 0xFF)),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, -4, 0, 0),
            });

            var add = new Button
            {
                Style = buttonStyle,
                Content = ItemContent(plus, "Додати"),
                ToolTip = "Додати програму (або перетягніть її сюди)",
            };
            add.Click += (_, _) => Modal(() => App.Current.AddApps(Folder, App.PickApps()));
            AppsGrid.Children.Add(add);
        }
    }

    private static FrameworkElement ItemContent(FrameworkElement icon, string label)
    {
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        var panel = new StackPanel();
        panel.Children.Add(icon);
        panel.Children.Add(new TextBlock
        {
            Text = label,
            FontSize = 12,
            Foreground = Brushes.White,
            TextAlignment = TextAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Width = 84,
            Margin = new Thickness(0, 7, 0, 0),
        });
        return panel;
    }

    private ContextMenu AppMenu(AppEntry app)
    {
        var menu = new ContextMenu();

        var open = new MenuItem { Header = "Відкрити" };
        open.Click += (_, _) => { if (App.Launch(app)) AnimateClose(); };
        menu.Items.Add(open);

        var reveal = new MenuItem { Header = "Показати у Провіднику", IsEnabled = File.Exists(app.Path) || Directory.Exists(app.Path) };
        reveal.Click += (_, _) =>
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{app.Path}\"") { UseShellExecute = true });
            AnimateClose();
        };
        menu.Items.Add(reveal);

        menu.Items.Add(new Separator());

        var remove = new MenuItem { Header = "Прибрати з папки" };
        remove.Click += (_, _) => App.Current.RemoveApp(Folder, app);
        menu.Items.Add(remove);

        return menu;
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
        if (e.Key == Key.Escape && !TitleBox.IsKeyboardFocused)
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

    // ---- Drag & drop ---------------------------------------------------------------------------------

    protected override void OnDragOver(DragEventArgs e)
    {
        base.OnDragOver(e);
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) && !Folder.IsFull
            ? DragDropEffects.Link
            : DragDropEffects.None;
        e.Handled = true;
    }

    protected override void OnDrop(DragEventArgs e)
    {
        base.OnDrop(e);
        if (e.Data.GetData(DataFormats.FileDrop) is string[] files)
            Modal(() => App.Current.AddApps(Folder, files));
        e.Handled = true;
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
