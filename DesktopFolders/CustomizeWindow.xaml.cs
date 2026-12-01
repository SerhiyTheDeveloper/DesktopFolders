using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace DesktopFolders;

/// <summary>
/// Customize… for one folder: tile colour and transparency. Every change shows on the widget
/// right away; Save keeps it, Cancel (or Esc, or closing) puts back what was there before,
/// and "Reset to default" returns to the standard look.
/// </summary>
public partial class CustomizeWindow : Window
{
    private readonly FolderModel _folder;
    private readonly string? _originalColor;
    private readonly double? _originalTransparency;
    private bool _saved;
    private bool _updating;

    public CustomizeWindow(FolderModel folder, Rect widget, Rect workArea)
    {
        InitializeComponent();
        _folder = folder;
        _originalColor = folder.TileColor;
        _originalTransparency = folder.TileTransparency;

        TitleText.Text = Loc.CustomizeTitle(folder.Name);
        ColorLabel.Text = Loc.Color;
        OtherColorButton.Content = Loc.OtherColor;
        TransparencyLabel.Text = Loc.Transparency;
        ResetButton.Content = Loc.ResetToDefault;
        CancelButton.Content = Loc.Cancel;
        SaveButton.Content = Loc.Save;

        // The window can be moved by dragging its background, but never off the screen.
        Card.MouseLeftButtonDown += (_, e) =>
        {
            if (e.OriginalSource != Card && e.OriginalSource is not TextBlock)
                return;
            DragMove();
            KeepInside(_workArea);
        };

        _workArea = workArea;
        ShowValues();
        PlaceBeside(widget, workArea);
    }

    private readonly Rect _workArea;

    // ---- Controls ---------------------------------------------------------------------------------

    private void ShowValues()
    {
        _updating = true;
        BuildSwatches();
        TransparencySlider.Value = Math.Round(FolderStyle.TransparencyOf(_folder) * 100);
        TransparencyValue.Text = $"{TransparencySlider.Value:0} %";
        _updating = false;
    }

    private void BuildSwatches()
    {
        Swatches.Children.Clear();
        var current = FolderStyle.ColorOf(_folder);

        for (int i = 0; i < FolderStyle.Palette.Length; i++)
        {
            var color = FolderStyle.Palette[i];
            bool isDefault = i == 0;
            bool selected = isDefault ? _folder.TileColor is null : _folder.TileColor is not null && color == current;

            var dot = new Ellipse
            {
                Width = 26,
                Height = 26,
                Fill = new SolidColorBrush(color),
                Stroke = new SolidColorBrush(Color.FromArgb(0x50, 0xFF, 0xFF, 0xFF)),
                StrokeThickness = 1,
            };
            var ring = new Border
            {
                Width = 34,
                Height = 34,
                CornerRadius = new CornerRadius(17),
                BorderThickness = new Thickness(2),
                BorderBrush = selected ? Brushes.White : Brushes.Transparent,
                Background = Brushes.Transparent,
                Margin = new Thickness(0, 0, 4, 4),
                Cursor = Cursors.Hand,
                ToolTip = isDefault ? Loc.DefaultColorTip : FolderStyle.ToHex(color),
                Child = dot,
            };
            ring.MouseLeftButtonUp += (_, _) => SetColor(isDefault ? null : color);
            Swatches.Children.Add(ring);
        }
    }

    private void SetColor(Color? color)
    {
        _folder.TileColor = color is Color c ? FolderStyle.ToHex(c) : null;
        Preview();
        BuildSwatches();
    }

    private void OnOtherColor(object sender, RoutedEventArgs e)
    {
        var current = FolderStyle.ColorOf(_folder);
        using var dialog = new System.Windows.Forms.ColorDialog
        {
            FullOpen = true,
            AnyColor = true,
            Color = System.Drawing.Color.FromArgb(current.R, current.G, current.B),
        };
        if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
            SetColor(Color.FromRgb(dialog.Color.R, dialog.Color.G, dialog.Color.B));
        Activate();
    }

    private void OnTransparencyChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_updating || TransparencyValue is null)
            return;
        TransparencyValue.Text = $"{e.NewValue:0} %";
        _folder.TileTransparency = e.NewValue / 100;
        Preview();
    }

    private void OnReset(object sender, RoutedEventArgs e)
    {
        _folder.TileColor = null;
        _folder.TileTransparency = null;
        Preview();
        ShowValues();
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        _saved = true;
        App.Current.SaveFolderStyle(_folder);
        Close();
    }

    private void OnCancel(object sender, RoutedEventArgs e) => Close();

    protected override void OnClosed(EventArgs e)
    {
        if (!_saved)
        {
            _folder.TileColor = _originalColor;
            _folder.TileTransparency = _originalTransparency;
            Preview();
        }
        base.OnClosed(e);
    }

    private void Preview() => App.Current.PreviewFolderStyle(_folder);

    // ---- Placement ---------------------------------------------------------------------------------

    private const double ShadowMargin = 24;
    private const double Edge = 8;

    /// <summary>Size of the visible card, measured from the content (the window itself isn't laid out yet).</summary>
    private Size CardSize()
    {
        Root.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var size = Root.DesiredSize; // Includes the shadow margin.
        return new Size(size.Width - 2 * ShadowMargin, size.Height - 2 * ShadowMargin);
    }

    /// <summary>Next to the widget (right side if there is room, else left), inside the work area.</summary>
    private void PlaceBeside(Rect widget, Rect workArea)
    {
        var card = CardSize();
        double left = widget.Right + Edge;
        if (left + card.Width > workArea.Right - Edge)
            left = widget.Left - Edge - card.Width;
        Left = left - ShadowMargin;
        Top = widget.Top - ShadowMargin;
        KeepInside(workArea);
    }

    /// <summary>Moves the window back so the whole card is on the screen, above the taskbar.</summary>
    private void KeepInside(Rect workArea)
    {
        var card = CardSize();
        double cardLeft = Math.Clamp(Left + ShadowMargin, workArea.Left + Edge, Math.Max(workArea.Left + Edge, workArea.Right - Edge - card.Width));
        double cardTop = Math.Clamp(Top + ShadowMargin, workArea.Top + Edge, Math.Max(workArea.Top + Edge, workArea.Bottom - Edge - card.Height));
        Left = cardLeft - ShadowMargin;
        Top = cardTop - ShadowMargin;
    }
}
