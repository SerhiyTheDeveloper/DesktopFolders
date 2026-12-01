using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace DesktopFolders;

/// <summary>Icon next to the clock: the only place the background app shows itself besides the widgets.</summary>
public sealed class TrayIcon : IDisposable
{
    private readonly NotifyIcon _icon;
    private readonly Icon _image;

    public TrayIcon()
    {
        _image = DrawIcon();

        // Filled every time it opens, so it is always in the current language.
        var menu = new ContextMenuStrip();
        menu.Opening += (_, _) => BuildMenu(menu);
        BuildMenu(menu);

        _icon = new NotifyIcon
        {
            Icon = _image,
            Text = Loc.TrayTip,
            ContextMenuStrip = menu,
            Visible = true,
        };
    }

    /// <summary>Called after the language changes (the tooltip is not rebuilt on its own).</summary>
    public void UpdateTexts() => _icon.Text = Loc.TrayTip;

    private static void BuildMenu(ContextMenuStrip menu)
    {
        menu.Items.Clear();
        menu.Items.Add(Loc.NewFolder, null, (_, _) => App.Current.CreateFolder());

        var autoStart = new ToolStripMenuItem(Loc.StartWithWindows) { Checked = AutoStart.IsEnabled };
        autoStart.Click += (_, _) => ToggleAutoStart();
        menu.Items.Add(autoStart);

        var language = new ToolStripMenuItem(Loc.LanguageMenu);
        foreach (var (code, name) in Languages)
        {
            var item = new ToolStripMenuItem(name) { Checked = App.Current.Language == code };
            item.Click += (_, _) => App.Current.SetLanguage(code);
            language.DropDownItems.Add(item);
        }
        menu.Items.Add(language);

        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(Loc.RemoveEverything, null, (_, _) => App.Current.UninstallAndExit());
        menu.Items.Add(Loc.ExitShort, null, (_, _) => App.Current.ExitApp());
    }

    /// <summary>Each language is named in itself, so it can be found whatever is selected now.</summary>
    public static readonly (string Code, string Name)[] Languages =
    [
        (Loc.English, "English"),
        (Loc.Ukrainian, "Українська"),
    ];

    public static void ToggleAutoStart()
    {
        try
        {
            AutoStart.Set(!AutoStart.IsEnabled);
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(Loc.CannotChangeAutostart(ex.Message), "DesktopFolders");
        }
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.ContextMenuStrip?.Dispose();
        _icon.Dispose();
        _image.Dispose();
    }

    /// <summary>A small rounded tile with a 2×2 grid of coloured squares — same idea as the widget.</summary>
    private static Icon DrawIcon()
    {
        const int size = 32;
        using var bitmap = new Bitmap(size, size);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);

            using (var tile = RoundedRect(new RectangleF(1, 1, size - 2, size - 2), 8))
            using (var fill = new SolidBrush(Color.FromArgb(235, 38, 40, 46)))
            using (var border = new Pen(Color.FromArgb(120, 255, 255, 255), 1f))
            {
                g.FillPath(fill, tile);
                g.DrawPath(border, tile);
            }

            Color[] colors =
            [
                Color.FromArgb(255, 72, 149, 239),
                Color.FromArgb(255, 76, 201, 120),
                Color.FromArgb(255, 245, 166, 35),
                Color.FromArgb(255, 236, 88, 110),
            ];
            const float cell = 9f, gap = 3f, start = (size - 2 * cell - gap) / 2f;
            for (int i = 0; i < 4; i++)
            {
                float x = start + (i % 2) * (cell + gap);
                float y = start + (i / 2) * (cell + gap);
                using var path = RoundedRect(new RectangleF(x, y, cell, cell), 3);
                using var brush = new SolidBrush(colors[i]);
                g.FillPath(brush, path);
            }
        }

        IntPtr handle = bitmap.GetHicon();
        try
        {
            return (Icon)Icon.FromHandle(handle).Clone();
        }
        finally
        {
            Native.DestroyIcon(handle);
        }
    }

    private static GraphicsPath RoundedRect(RectangleF r, float radius)
    {
        float d = radius * 2;
        var path = new GraphicsPath();
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}
