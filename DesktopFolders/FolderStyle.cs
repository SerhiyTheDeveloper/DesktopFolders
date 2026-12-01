using System.Globalization;
using System.Windows.Media;

namespace DesktopFolders;

/// <summary>
/// The look of a folder: tile colour and transparency (Customize… in the widget menu).
/// Everything here is derived from those two values, so the widget, the opened folder and the
/// launcher's tiles always match. With nothing set, the result is exactly the standard look.
/// </summary>
public static class FolderStyle
{
    public static readonly Color DefaultColor = Color.FromRgb(0x20, 0x22, 0x28);
    private static readonly Color DefaultCardColor = Color.FromRgb(0x1C, 0x1D, 0x22);

    /// <summary>Alpha 0xB0 of the standard tile, as transparency.</summary>
    public const double DefaultTransparency = 1 - 0xB0 / 255.0;
    public const double MaxTransparency = 1.0;

    /// <summary>The colours offered in the Customize window (the first one is the standard).</summary>
    public static readonly Color[] Palette =
    [
        DefaultColor,
        Color.FromRgb(0x00, 0x00, 0x00),
        Color.FromRgb(0x33, 0x41, 0x55),
        Color.FromRgb(0x1E, 0x3A, 0x8A),
        Color.FromRgb(0x25, 0x63, 0xEB),
        Color.FromRgb(0x08, 0x91, 0xB2),
        Color.FromRgb(0x0F, 0x76, 0x6E),
        Color.FromRgb(0x15, 0x80, 0x3D),
        Color.FromRgb(0x6D, 0x28, 0xD9),
        Color.FromRgb(0x86, 0x19, 0x8F),
        Color.FromRgb(0xBE, 0x18, 0x5D),
        Color.FromRgb(0xB9, 0x1C, 0x1C),
        Color.FromRgb(0xC2, 0x41, 0x0C),
        Color.FromRgb(0x78, 0x35, 0x0F),
        Color.FromRgb(0x9C, 0xA3, 0xAF),
        Color.FromRgb(0xFF, 0xFF, 0xFF),
    ];

    public static bool IsDefault(FolderModel folder) => folder.TileColor is null && folder.TileTransparency is null;

    public static Color ColorOf(FolderModel folder) =>
        TryParse(folder.TileColor, out var color) ? color : DefaultColor;

    public static double TransparencyOf(FolderModel folder) =>
        Math.Clamp(folder.TileTransparency ?? DefaultTransparency, 0, MaxTransparency);

    /// <summary>Light colours get dark text in the opened folder, so it stays readable.</summary>
    public static bool IsLight(FolderModel folder)
    {
        var c = ColorOf(folder);
        double luminance = (0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B) / 255;
        return luminance > 0.6;
    }

    // ---- Widget ---------------------------------------------------------------------------------

    public static Brush Tile(FolderModel folder) => Frozen(ColorOf(folder), 1 - TransparencyOf(folder));

    public static Brush TileHover(FolderModel folder)
    {
        var c = ColorOf(folder);
        var hover = IsLight(folder) ? Mix(c, Colors.Black, 0.1) : Mix(c, Colors.White, 0.1);
        return Frozen(hover, Math.Min(1, 1 - TransparencyOf(folder) + 0.1));
    }

    /// <summary>The empty slots of a folder with fewer than 9 apps.</summary>
    public static Brush EmptySlot(FolderModel folder) =>
        IsLight(folder) ? Frozen(Colors.Black, 0.09) : Frozen(Colors.White, 0.09);

    // ---- Opened folder --------------------------------------------------------------------------

    /// <summary>
    /// The opened folder. With the standard transparency it keeps its usual, almost solid look;
    /// once the transparency is customised it is exactly as see-through as the tile.
    /// </summary>
    public static Brush Card(FolderModel folder)
    {
        if (folder.TileTransparency is not null)
            return Tile(folder);
        var color = folder.TileColor is null ? DefaultCardColor : ColorOf(folder);
        return Frozen(color, 0xF0 / 255.0);
    }

    /// <summary>
    /// On a see-through opened folder the text sits on the wallpaper, so it gets a soft outline
    /// in the opposite colour to stay readable. Null when the card is solid enough.
    /// </summary>
    public static System.Windows.Media.Effects.Effect? TextShadow(FolderModel folder)
    {
        if (folder.TileTransparency is not double t || t < 0.4)
            return null;
        return new System.Windows.Media.Effects.DropShadowEffect
        {
            BlurRadius = 4,
            ShadowDepth = 0,
            Opacity = 0.9,
            Color = IsLight(folder) ? Colors.White : Colors.Black,
        };
    }

    public static Brush Text(FolderModel folder) =>
        IsLight(folder) ? Frozen(Color.FromRgb(0x1A, 0x1A, 0x1A), 1) : Brushes.White;

    /// <summary>Text, hover and press tints: white on dark folders, black on light ones.</summary>
    public static Brush Tint(FolderModel folder, double alpha) =>
        IsLight(folder) ? Frozen(Colors.Black, alpha) : Frozen(Colors.White, alpha);

    // ---- Helpers --------------------------------------------------------------------------------

    public static string ToHex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

    public static bool TryParse(string? hex, out Color color)
    {
        color = DefaultColor;
        if (hex is not { Length: 7 } || hex[0] != '#'
            || !int.TryParse(hex.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int rgb))
            return false;
        color = Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
        return true;
    }

    private static Color Mix(Color a, Color b, double amount) => Color.FromRgb(
        (byte)(a.R + (b.R - a.R) * amount),
        (byte)(a.G + (b.G - a.G) * amount),
        (byte)(a.B + (b.B - a.B) * amount));

    private static Brush Frozen(Color color, double alpha)
    {
        var brush = new SolidColorBrush(Color.FromArgb((byte)Math.Round(Math.Clamp(alpha, 0, 1) * 255), color.R, color.G, color.B));
        brush.Freeze();
        return brush;
    }
}
