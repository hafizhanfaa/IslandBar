using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace IslandBar;

internal enum Glyph { Display, Sliders, Bolt, Info, Power }

/// <summary>Warna, font, dan gambar dasar untuk jendela pengaturan dan menu tray.</summary>
internal static class Ui
{
    // Warna mengikuti tema (Settings.Theme): netral, penekanan memakai terang-gelap, bukan warna
    public static bool Light { get; private set; }
    public static Color Bg { get; private set; }
    public static Color Side { get; private set; }
    public static Color Card { get; private set; }
    public static Color Input { get; private set; }
    public static Color Line { get; private set; }
    public static Color Text { get; private set; }
    public static Color Dim { get; private set; }
    public static Color Accent { get; private set; }
    public static Color Danger { get; private set; }

    /// <summary>Dipanggil (di thread UI) setelah tema berganti antara gelap dan terang.</summary>
    public static event Action? ThemeChanged;

    static Ui()
    {
        Paint(WantLight());
        Settings.Changed += ApplyTheme;
    }

    static bool WantLight() => Settings.Theme == 2 || (Settings.Theme == 0 && WindowsLight());

    // Mode aplikasi Windows (Pengaturan > Personalisasi > Warna)
    static bool WindowsLight()
    {
        try
        {
            using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return k?.GetValue("AppsUseLightTheme") is int v && v != 0;
        }
        catch { return false; }
    }

    /// <summary>Cocokkan warna dengan pilihan tema dan mode Windows saat ini.</summary>
    public static void ApplyTheme()
    {
        bool want = WantLight();
        if (want == Light) return;
        Paint(want);
        ThemeChanged?.Invoke();
    }

    static void Paint(bool light)
    {
        static Color N(int v) => Color.FromArgb(v, v, v);
        Light = light;
        Bg = N(light ? 249 : 24);
        Side = N(light ? 240 : 19);
        Card = N(light ? 255 : 33);
        Input = N(light ? 255 : 28);
        Line = N(light ? 222 : 50);
        Text = N(light ? 27 : 242);
        Dim = N(light ? 96 : 160);
        Accent = N(light ? 34 : 236);
        Danger = light ? Color.FromArgb(188, 40, 36) : Color.FromArgb(240, 92, 88);
    }

    /// <summary>Lapisan sorot: putih tipis di tema gelap, hitam tipis di tema terang.</summary>
    public static Color Veil(int a) => Alpha(Light ? Color.Black : Color.White, a);

    /// <summary>Warna kartu yang sedikit ditonjolkan untuk kotak dan tombol di atasnya.</summary>
    public static Color Raise(float t) => Mix(Card, Light ? Color.Black : Color.White, Light ? t * 0.6f : t);

    public static readonly bool IsWin11 = Environment.OSVersion.Version.Build >= 22000;

    public static readonly StringFormat LeftMid = Fmt(StringAlignment.Near);
    public static readonly StringFormat CenterMid = Fmt(StringAlignment.Center);

    static StringFormat Fmt(StringAlignment h) => new(StringFormat.GenericTypographic)
    {
        Alignment = h,
        LineAlignment = StringAlignment.Center,
        Trimming = StringTrimming.EllipsisCharacter,
        FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.NoClip
    };

    static readonly Dictionary<int, Font> _fonts = new();

    /// <summary>Font antarmuka (Segoe UI) dengan ukuran dalam piksel; di-cache, jangan di-Dispose.</summary>
    public static Font F(float px, bool bold = false)
    {
        int k = (int)Math.Round(px * 4) * 2 + (bold ? 1 : 0);
        lock (_fonts)
        {
            if (!_fonts.TryGetValue(k, out var f))
            {
                if (_fonts.Count > 160) _fonts.Clear();
                f = new Font("Segoe UI", Math.Max(1f, px), bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
                _fonts[k] = f;
            }
            return f;
        }
    }

    public static Color Mix(Color a, Color b, float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        static int L(int x, int y, float t) => (int)Math.Round(x + (y - x) * t);
        return Color.FromArgb(L(a.A, b.A, t), L(a.R, b.R, t), L(a.G, b.G, t), L(a.B, b.B, t));
    }

    public static Color Alpha(Color c, int a) => Color.FromArgb(Math.Clamp(a, 0, 255), c.R, c.G, c.B);

    public static int Cref(Color c) => c.R | (c.G << 8) | (c.B << 16);

    public static GraphicsPath Round(RectangleF r, float rad)
    {
        var p = new GraphicsPath();
        float d = Math.Min(rad, Math.Min(r.Width, r.Height) / 2f) * 2f;
        if (d <= 0.5f) { p.AddRectangle(r); return p; }
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    public static void Quality(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
    }

    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int val, int size);

    public static void Dwm(IntPtr hwnd, int attr, int val)
    {
        try { DwmSetWindowAttribute(hwnd, attr, ref val, sizeof(int)); } catch { }
    }

    /// <summary>Saklar 42x24 (dikali s); pos 0..1 = posisi geser.</summary>
    public static void Switch(Graphics g, float x, float y, float s, float pos, bool hot)
    {
        pos = Math.Clamp(pos, 0f, 1f);
        float w = 42 * s, h = 24 * s;
        var track = Mix(Light ? Color.FromArgb(140, 140, 140) : Color.FromArgb(74, 74, 74), Accent, pos);
        using (var p = Round(new RectangleF(x, y, w, h), h / 2))
        using (var b = new SolidBrush(track)) g.FillPath(b, p);
        float r = (hot ? 8.5f : 8f) * s;
        float cx = x + 12 * s + (w - 24 * s) * pos, cy = y + h / 2;
        using var kb = new SolidBrush(Mix(Color.White, Bg, pos));             // saat menyala: kenop berlawanan terang dengan jalurnya
        g.FillEllipse(kb, cx - r, cy - r, r * 2, r * 2);
    }

    /// <summary>Ikon garis 18x18 (dikali s) berpusat di (cx, cy).</summary>
    public static void Icon(Graphics g, Glyph glyph, float cx, float cy, float s, Color c)
    {
        var sm = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float u = s;
        using var pen = new Pen(c, 1.7f * u) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        using var br = new SolidBrush(c);
        switch (glyph)
        {
            case Glyph.Display:
                using (var p = Round(new RectangleF(cx - 8 * u, cy - 7 * u, 16 * u, 11 * u), 2.5f * u)) g.DrawPath(pen, p);
                g.DrawLine(pen, cx - 4 * u, cy + 8 * u, cx + 4 * u, cy + 8 * u);
                g.DrawLine(pen, cx, cy + 4 * u, cx, cy + 8 * u);
                break;
            case Glyph.Sliders:
                for (int i = 0; i < 3; i++)
                {
                    float y = cy + (i - 1) * 6 * u, kx = cx + (i == 1 ? 3 : i == 0 ? -3 : 1) * u;
                    g.DrawLine(pen, cx - 8 * u, y, cx + 8 * u, y);
                    using var kb = new SolidBrush(Ui.Bg);
                    g.FillEllipse(kb, kx - 2.6f * u, y - 2.6f * u, 5.2f * u, 5.2f * u);
                    g.DrawEllipse(pen, kx - 2.6f * u, y - 2.6f * u, 5.2f * u, 5.2f * u);
                }
                break;
            case Glyph.Bolt:
                g.FillPolygon(br, new[]
                {
                    new PointF(cx + 1.5f * u, cy - 9 * u), new PointF(cx - 5.5f * u, cy + 1.5f * u), new PointF(cx - 0.5f * u, cy + 1.5f * u),
                    new PointF(cx - 1.5f * u, cy + 9 * u), new PointF(cx + 5.5f * u, cy - 2 * u), new PointF(cx + 0.5f * u, cy - 2 * u)
                });
                break;
            case Glyph.Info:
                g.DrawEllipse(pen, cx - 8 * u, cy - 8 * u, 16 * u, 16 * u);
                g.DrawLine(pen, cx, cy - 0.5f * u, cx, cy + 4 * u);
                g.FillEllipse(br, cx - 1.1f * u, cy - 4.8f * u, 2.2f * u, 2.2f * u);
                break;
            case Glyph.Power:
                g.DrawArc(pen, cx - 7 * u, cy - 6.5f * u, 14 * u, 14 * u, -60, 300);
                g.DrawLine(pen, cx, cy - 9 * u, cx, cy - 1 * u);
                break;
        }
        g.SmoothingMode = sm;
    }

    /// <summary>Logo IslandBar: layar biru, taskbar terang, dan pil hitam berisi cover + batang suara (bergerak saat memutar). Bujur sangkar bersisi h.</summary>
    public static void Logo(Graphics g, float x, float y, float h, double phase, bool playing)
    {
        var sm = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float u = h / 256f, d = 116 * u, split = 112 * u;
        using (var tile = Round(new RectangleF(x, y, h, h), 58 * u))
        using (var tb = new LinearGradientBrush(new RectangleF(x, y - 1, h, h + 2), Color.White, Color.FromArgb(0xC3, 0xD2, 0xEE), 90f)) g.FillPath(tb, tile);
        if (Light)                                                            // tepi tipis supaya bagian bawah yang putih tidak hilang di latar terang
            using (var edge = Round(new RectangleF(x + 0.5f, y + 0.5f, h - 1, h - 1), 58 * u))
            using (var ep = new Pen(Color.FromArgb(34, 0, 0, 0), 1f)) g.DrawPath(ep, edge);
        using (var sky = new GraphicsPath())
        {
            sky.AddArc(x, y, d, d, 180, 90);
            sky.AddArc(x + h - d, y, d, d, 270, 90);
            sky.AddLine(x + h, y + split, x, y + split);
            sky.CloseFigure();
            using var sb = new LinearGradientBrush(new RectangleF(x, y - 1, h, split + 2), Color.FromArgb(0x34, 0x68, 0xD6), Color.FromArgb(0x1F, 0x46, 0x9F), 90f);
            g.FillPath(sb, sky);
        }
        using (var pill = Round(new RectangleF(x + 26 * u, y + 142 * u, 204 * u, 84 * u), 21 * u))
        using (var pb = new SolidBrush(Color.FromArgb(0x0D, 0x11, 0x1D))) g.FillPath(pb, pill);
        using (var cover = Round(new RectangleF(x + 40 * u, y + 156 * u, 56 * u, 56 * u), 10 * u))
        using (var cb = new SolidBrush(Color.FromArgb(0xFF, 0x96, 0x70))) g.FillPath(cb, cover);
        float[] rest = { 26f, 48f, 34f };
        using var wb = new SolidBrush(Color.White);
        for (int i = 0; i < 3; i++)
        {
            float bh = (playing ? 22f + 30f * (0.5f + 0.5f * (float)Math.Sin(phase * 3.0 + i * 1.7)) : rest[i]) * u;
            using var bar = Round(new RectangleF(x + (150 + i * 23) * u, y + 184 * u - bh / 2f, 11 * u, bh), 5.5f * u);
            g.FillPath(wb, bar);
        }
        g.SmoothingMode = sm;
    }

    public static float LogoWidth(float h) => h;
}
