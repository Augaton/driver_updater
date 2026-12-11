using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace DriverUpdater.Setup;

/// <summary>
/// The wizard's look: the app's dark palette with its icon's blue as the accent, one scale for the screen's DPI, the fonts,
/// and the few shapes every control draws. Always dark, like the images of the previous installer.
/// </summary>
static class Look
{
    public static readonly Color Void = Color.FromArgb(0x20, 0x20, 0x20), Chrome = Color.FromArgb(0x1B, 0x1B, 0x1B),
        Panel = Color.FromArgb(0x2B, 0x2B, 0x2B), Edge = Color.FromArgb(0x38, 0x38, 0x38), EdgeStrong = Color.FromArgb(0x4A, 0x4A, 0x4A),
        Ink = Color.FromArgb(0xF3, 0xF3, 0xF3), InkDone = Color.FromArgb(0xCF, 0xCF, 0xCF), Muted = Color.FromArgb(0xAD, 0xAD, 0xAD),
        Accent = Color.FromArgb(0x00, 0x67, 0xC0), AccentSoft = Color.FromArgb(0x12, 0x30, 0x4F), AccentText = Color.FromArgb(0x60, 0xCD, 0xFF),
        Success = Color.FromArgb(0x6C, 0xCB, 0x5F), SuccessSoft = Color.FromArgb(0x1F, 0x3A, 0x1C),
        Critical = Color.FromArgb(0xFF, 0x99, 0xA4), CriticalSoft = Color.FromArgb(0x42, 0x17, 0x1C),
        Hover = Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF), Pressed = Color.FromArgb(0x22, 0, 0, 0), CloseHover = Color.FromArgb(0xC4, 0x2B, 0x1C);

    /// <summary>Screen pixels per design pixel (the layout is written for 96 DPI).</summary>
    public static readonly float Scale = ScreenScale();

    static float ScreenScale()
    {
        using var screen = Graphics.FromHwnd(IntPtr.Zero);
        return screen.DpiX / 96f;
    }

    public static int S(int designPixels) => (int)Math.Round(designPixels * Scale);

    static readonly Dictionary<(float, bool, bool), Font> Fonts = [];
    static readonly string BodyFamily = Has("Segoe UI Variable Text") ? "Segoe UI Variable Text" : "Segoe UI";

    static bool Has(string family) => new InstalledFontCollection().Families.Any(f => f.Name == family);

    /// <summary>A font of this size in design pixels. Display is the headings' semibold.</summary>
    public static Font Font(float size, bool bold = false, bool display = false)
    {
        var key = (size, bold, display);
        if (!Fonts.TryGetValue(key, out var font))
            Fonts[key] = font = new Font(display ? "Segoe UI Semibold" : BodyFamily, size * Scale, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
        return font;
    }

    public static GraphicsPath Round(RectangleF r, float radius)
    {
        var d = radius * 2;
        var path = new GraphicsPath();
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    public static void Smooth(Graphics g) => g.SmoothingMode = SmoothingMode.AntiAlias;

    public static Color Mix(Color top, Color under, double share) => Color.FromArgb(
        (int)(top.R * share + under.R * (1 - share)), (int)(top.G * share + under.G * (1 - share)), (int)(top.B * share + under.B * (1 - share)));

    public static readonly TextFormatFlags Line = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis;
    public static readonly TextFormatFlags Centered = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;

    /// <summary>The app's icon: the blue tile and its white bolt, as installer/art/make-art.py draws it.</summary>
    public static void Logo(Graphics g, Rectangle box)
    {
        Smooth(g);
        using (var tile = Round(box, box.Width * 0.22f))
        using (var blue = new SolidBrush(Accent))
            g.FillPath(blue, tile);
        var bolt = new (float X, float Y)[] { (0.57f, 0.12f), (0.27f, 0.55f), (0.47f, 0.55f), (0.40f, 0.88f), (0.74f, 0.42f), (0.54f, 0.42f), (0.63f, 0.12f) }
            .Select(p => new PointF(box.X + (0.12f + p.X * 0.78f) * box.Width, box.Y + (0.10f + p.Y * 0.78f) * box.Height)).ToArray();
        g.FillPolygon(Brushes.White, bolt);
    }

    /// <summary>A line icon drawn on a 24-unit grid into <paramref name="box"/>: the figures are the paths of the mock-up.</summary>
    public static void Icon(Graphics g, Rectangle box, Color color, params (PointF From, PointF To)[] lines)
    {
        Smooth(g);
        var k = box.Width / 24f;
        using var pen = new Pen(color, Math.Max(1.5f, 2f * k)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        foreach (var (a, b) in lines)
            g.DrawLine(pen, box.X + a.X * k, box.Y + a.Y * k, box.X + b.X * k, box.Y + b.Y * k);
    }

    public static void Shield(Graphics g, Rectangle box, Color color)
    {
        Smooth(g);
        var k = box.Width / 24f;
        PointF P(float x, float y) => new(box.X + x * k, box.Y + y * k);
        using var pen = new Pen(color, Math.Max(1.5f, 2f * k)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        using var path = new GraphicsPath();
        path.AddLine(P(12, 3), P(20, 6));
        path.AddLine(P(20, 6), P(20, 12));
        path.AddBezier(P(20, 12), P(20, 17), P(16.5f, 20), P(12, 21));
        path.AddBezier(P(12, 21), P(7.5f, 20), P(4, 17), P(4, 12));
        path.AddLine(P(4, 12), P(4, 6));
        path.CloseFigure();
        g.DrawPath(pen, path);
        g.DrawLines(pen, [P(9, 12), P(11, 14), P(15, 10)]);
    }

    public static void Download(Graphics g, Rectangle box, Color color) =>
        Icon(g, box, color, (new(12, 4), new(12, 15)), (new(7, 11), new(12, 16)), (new(12, 16), new(17, 11)), (new(5, 20), new(19, 20)));
}
