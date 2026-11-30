using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace DesktopFolders;

/// <summary>Shared look of an app icon for the widget and the panel.</summary>
public static class AppVisuals
{
    private static readonly Color[] FallbackColors =
    [
        Color.FromRgb(72, 149, 239),
        Color.FromRgb(76, 201, 120),
        Color.FromRgb(245, 166, 35),
        Color.FromRgb(236, 88, 110),
        Color.FromRgb(155, 108, 240),
        Color.FromRgb(38, 190, 200),
    ];

    public static FrameworkElement CreateIcon(AppEntry app, double size)
    {
        var source = IconLoader.Get(app.Path);
        if (source is not null)
        {
            var image = new Image
            {
                Source = source,
                Width = size,
                Height = size,
                Stretch = Stretch.Uniform,
                SnapsToDevicePixels = true,
            };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
            return image;
        }

        // File is missing or has no icon: coloured tile with the first letter.
        var letter = string.IsNullOrWhiteSpace(app.Name) ? "?" : app.Name.Trim()[..1].ToUpperInvariant();
        var color = FallbackColors[Math.Abs(StringComparer.OrdinalIgnoreCase.GetHashCode(app.Name)) % FallbackColors.Length];
        return new Border
        {
            Width = size,
            Height = size,
            CornerRadius = new CornerRadius(size * 0.24),
            Background = new SolidColorBrush(color),
            Child = new TextBlock
            {
                Text = letter,
                Foreground = Brushes.White,
                FontWeight = FontWeights.SemiBold,
                FontSize = Math.Max(6, size * 0.5),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            },
        };
    }
}
