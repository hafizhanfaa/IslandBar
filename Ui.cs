using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace IslandBar;

internal enum Glyph { Display, Sliders, Bolt, Info, Power }

/// <summary>Warna, font, dan gambar dasar untuk jendela pengaturan dan menu tray.</summary>
internal static class Ui
{
    public static readonly Color Bg = Color.FromArgb(24, 25, 30);
    public static readonly Color Side = Color.FromArgb(20, 21, 25);
    public static readonly Color Card = Color.FromArgb(35, 37, 44);
    public static readonly Color Input = Color.FromArgb(28, 30, 36);
    public static readonly Color Line = Color.FromArgb(54, 57, 66);
    public static readonly Color Text = Color.FromArgb(240, 242, 246);
    public static readonly Color Dim = Color.FromArgb(152, 158, 170);
    public static readonly Color Accent = Color.FromArgb(104, 164, 255);
    public static readonly Color Danger = Color.FromArgb(240, 92, 88);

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
        var track = Mix(Color.FromArgb(78, 82, 94), Accent, pos);
        using (var p = Round(new RectangleF(x, y, w, h), h / 2))
        using (var b = new SolidBrush(track)) g.FillPath(b, p);
        float r = (hot ? 8.5f : 8f) * s;
        float cx = x + 12 * s + (w - 24 * s) * pos, cy = y + h / 2;
        using var kb = new SolidBrush(Color.White);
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

    /// <summary>Logo spektrum: empat batang yang bergerak menurut fase saat memutar. Lebar = <see cref="LogoWidth"/>.</summary>
    public static void Logo(Graphics g, float x, float y, float h, double phase, bool playing)
    {
        var sm = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float bw = h * 0.17f, gap = h * 0.10f, total = bw * 4 + gap * 3, x0 = x + (LogoWidth(h) - total) / 2f, mid = y + h / 2f;
        for (int i = 0; i < 4; i++)
        {
            float k = playing ? 0.5f + 0.5f * (float)Math.Sin(phase * 3.0 + i * 1.3) : (i == 1 || i == 2 ? 0.75f : 0.45f);
            float bh = h * (0.28f + 0.62f * k);
            var r = new RectangleF(x0 + i * (bw + gap), mid - bh / 2f, bw, bh);
            using var p = Round(r, bw / 2f);
            using var b = new SolidBrush(Mix(Accent, Color.White, 0.18f * (i % 2)));
            g.FillPath(b, p);
        }
        g.SmoothingMode = sm;
    }

    public static float LogoWidth(float h) => h;
}
