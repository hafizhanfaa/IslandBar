using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace IslandBar;

/// <summary>
/// Seni cuaca (vektor GDI+, tanpa gambar): ikon, palet langit menurut kondisi + siang / malam, dan efek latar bergerak
/// (cahaya matahari, bintang, awan hanyut, hujan, salju, kilat, kabut). Semua posisi dihitung dari waktu: tanpa state.
/// Kategori (<see cref="IslandBar.Services.WeatherService.Kind"/>): 0 cerah, 1 cerah berawan, 2 berawan, 3 mendung,
/// 4 kabut, 5 gerimis, 6 hujan, 7 salju, 8 badai petir.
/// </summary>
internal static class WeatherArt
{
    // Matahari semi-realistis: inti putih-panas, bergradasi kuning ke jingga ke tepi, tepi memudar lembut (tanpa garis tegas ala kartun) + korona tipis
    internal static void SunDisc(Graphics g, float cx, float cy, float r, float a)
    {
        if (r < 0.5f || a <= 0.01f) return;
        float R = r * 2.4f;
        using var gp = new GraphicsPath(); gp.AddEllipse(cx - R, cy - R, 2 * R, 2 * R);
        using var pg = new PathGradientBrush(gp) { CenterPoint = new PointF(cx, cy) };
        int Z(int al) => Math.Clamp((int)(al * Math.Min(1f, a)), 0, 255);
        pg.InterpolationColors = new ColorBlend(7)
        {
            Positions = new[] { 0f, 0.22f, 0.42f, 0.54f, 0.64f, 0.82f, 1f },
            Colors = new[]
            {
                Color.FromArgb(0, 255, 165, 60), Color.FromArgb(Z(46), 255, 165, 60), Color.FromArgb(Z(150), 255, 182, 70),
                Color.FromArgb(Z(235), 255, 204, 96), Color.FromArgb(Z(255), 255, 222, 130), Color.FromArgb(Z(255), 255, 242, 190), Color.FromArgb(Z(255), 255, 252, 238)
            }
        };
        var sm = g.SmoothingMode; g.SmoothingMode = SmoothingMode.AntiAlias;
        g.FillEllipse(pg, cx - R, cy - R, 2 * R, 2 * R);
        g.SmoothingMode = sm;
    }

    static Color A(Color c, float a) => Color.FromArgb(Math.Clamp((int)(c.A * a), 0, 255), c.R, c.G, c.B);
    static Color Rgb(int rgb) => Color.FromArgb(255, (rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF);

    static float Hash(int i, int k)
    {
        float v = MathF.Sin(i * 12.9898f + k * 78.233f) * 43758.5453f;
        return v - MathF.Floor(v);
    }

    static float Norm(float x) { x %= 360f; if (x < 0) x += 360f; return x; }
    static float Delta(float x, float y) => Norm(x - y + 180f) - 180f;

    //  Palet langit
    /// <summary>Palet langit, sedikit digelapkan agar teks putih dan efek lebih jelas.</summary>
    public static (Color Top, Color Bot) Sky(int kind, bool day)
    {
        var (t, b) = SkyRaw(kind, day);
        float k = day ? 0.86f : 0.92f;
        static Color Dk(Color c, float f) => Color.FromArgb(255, (int)(c.R * f), (int)(c.G * f), (int)(c.B * f));
        static Color Mx(Color c, Color d, float f) => Color.FromArgb(255, (int)(c.R + (d.R - c.R) * f), (int)(c.G + (d.G - c.G) * f), (int)(c.B + (d.B - c.B) * f));
        t = Dk(t, k); b = Dk(b, k);
        // senja / fajar mengikuti jam setempat: atas condong ungu, dasar condong jingga-merah muda (lebih tipis bila hujan / kabut)
        float hr = (float)DateTime.Now.TimeOfDay.TotalHours;
        float dusk = Ss(15.5f, 18.0f, hr) * (1f - Ss(19.0f, 20.5f, hr)), dawn = Ss(4.0f, 5.5f, hr) * (1f - Ss(5.5f, 7.5f, hr)) * 0.7f;
        float tw = Math.Max(dusk, dawn) * (kind <= 3 ? 1f : 0.45f);
        if (tw > 0.003f)
        {
            t = Mx(t, Rgb(0x6A4FB0), 0.46f * tw);
            b = Mx(b, Rgb(0xD9786E), 0.34f * tw);
        }
        return (t, b);
    }

    static (Color Top, Color Bot) SkyRaw(int kind, bool day)
    {
        if (day)
            return kind switch
            {
                0 => (Rgb(0x3563BA), Rgb(0x5C8EDC)),
                1 => (Rgb(0x3F6DB6), Rgb(0x6A93CF)),
                2 => (Rgb(0x4D6C97), Rgb(0x7B96B8)),
                3 => (Rgb(0x586374), Rgb(0x7E8999)),
                4 => (Rgb(0x66727F), Rgb(0x8792A0)),
                5 => (Rgb(0x4F647C), Rgb(0x7A8EA5)),
                6 => (Rgb(0x3C4B60), Rgb(0x64748A)),
                7 => (Rgb(0x586E8A), Rgb(0x8097B2)),
                _ => (Rgb(0x2B3244), Rgb(0x4B5369))
            };
        return kind switch
        {
            0 => (Rgb(0x0A1430), Rgb(0x1F3566)),
            1 => (Rgb(0x111B38), Rgb(0x2B3C65)),
            2 => (Rgb(0x1B2538), Rgb(0x3A465C)),
            3 => (Rgb(0x1E2532), Rgb(0x3A4352)),
            4 => (Rgb(0x262D37), Rgb(0x4A535F)),
            5 => (Rgb(0x161E2C), Rgb(0x2E3A4C)),
            6 => (Rgb(0x121925), Rgb(0x2A3446)),
            7 => (Rgb(0x2A3750), Rgb(0x56667F)),
            _ => (Rgb(0x10131C), Rgb(0x2A2E3D))
        };
    }

    //  Ikon
    /// <summary>Gambar ikon cuaca pada kotak sz x sz yang berpusat di (cx, cy). a = opasitas 0..1.</summary>
    public static void Icon(Graphics g, int kind, bool day, float cx, float cy, float sz, float a = 1f, float rainMm = 0f)
    {
        // Ikon statis digambar sekali ke bitmap kecil (per jenis, siang / malam, ukuran) lalu tinggal ditempel; gambar vektornya sama persis
        int px = Math.Max(8, (int)Math.Round(sz));
        float k = px / 34f;                                                          // gambar sama dengan latar pil cuaca (matahari / bulan / awan lembut), diskalakan ke kotak ikon
        int box = (int)Math.Ceiling(80f * k);                                        // cukup lebar untuk cahaya matahari (radius 38k)
        int drops = BarForm.DropCount(kind, rainMm);                                // jumlah tetes ikut menentukan gambar yang di-cache
        long key = ((long)drops << 48) | ((long)kind << 40) | ((day ? 1L : 0L) << 32) | (uint)px;
        if (!IconCache.TryGetValue(key, out var spr))
        {
            if (IconCache.Count > 80) { foreach (var o in IconCache.Values) o.Dispose(); IconCache.Clear(); }
            spr = new Bitmap(box, box, PixelFormat.Format32bppPArgb);
            using (var gg = Graphics.FromImage(spr))
            {
                var oldT = BarForm.ArtTime; BarForm.ArtTime = -1;
                var oldR = BarForm.ArtRain; BarForm.ArtRain = rainMm;
                var oldA = BarForm.ArtA; BarForm.ArtA = 0f;                           // 0 = opasitas penuh; transparansi diterapkan saat menempel
                try { BarForm.DrawWxArt(gg, kind, day, box / 2f + 8f * k, box / 2f, k); }
                finally { BarForm.ArtTime = oldT; BarForm.ArtA = oldA; BarForm.ArtRain = oldR; }
            }
            IconCache[key] = spr;
        }
        IconCm.Matrix33 = Math.Clamp(a, 0f, 1f);
        IconAttr.SetColorMatrix(IconCm);
        var dst = new Rectangle((int)Math.Round(cx - box / 2f), (int)Math.Round(cy - box / 2f), box, box);
        g.DrawImage(spr, dst, 0, 0, box, box, GraphicsUnit.Pixel, IconAttr);
    }

    static readonly Dictionary<long, Bitmap> IconCache = new();
    static readonly ImageAttributes IconAttr = new();
    static readonly ColorMatrix IconCm = new(new[]
    {
        new[] { 1f, 0f, 0f, 0f, 0f }, new[] { 0f, 1f, 0f, 0f, 0f }, new[] { 0f, 0f, 1f, 0f, 0f }, new[] { 0f, 0f, 0f, 1f, 0f }, new[] { 0f, 0f, 0f, 0f, 1f }
    });

    /// <summary>Ikon kualitas udara, putih polos (tanpa warna kategori): daun (baik), angin (sedang), masker (sensitif / tidak sehat), segitiga seru (sangat tidak sehat), lingkaran seru (berbahaya).</summary>
    public static void AqiIcon(Graphics g, int aqi, float cx, float cy, float sz)
    {
        var sm = g.SmoothingMode; g.SmoothingMode = SmoothingMode.AntiAlias;
        var st = g.Save();
        g.TranslateTransform(cx, cy); g.ScaleTransform(sz, sz);
        var ink = Color.FromArgb(240, 255, 255, 255);
        using var fill = new SolidBrush(ink);
        float lw = Math.Max(0.07f, 1.4f / sz);
        using var pen = new Pen(ink, lw) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        if (aqi <= 50)                                                               // daun
        {
            using var leaf = new GraphicsPath();
            leaf.AddBezier(-0.40f, 0.40f, -0.52f, -0.08f, -0.04f, -0.50f, 0.44f, -0.44f);
            leaf.AddBezier(0.44f, -0.44f, 0.50f, 0.02f, 0.06f, 0.50f, -0.40f, 0.40f);
            leaf.CloseFigure();
            g.FillPath(fill, leaf);
            using var vein = new Pen(Color.FromArgb(110, 0, 0, 0), lw * 0.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawLine(vein, -0.40f, 0.40f, 0.18f, -0.18f);
        }
        else if (aqi <= 100)                                                         // angin
        {
            g.DrawBezier(pen, -0.46f, -0.14f, -0.10f, -0.14f, 0.12f, -0.14f, 0.20f, -0.14f);
            g.DrawArc(pen, 0.08f, -0.40f, 0.30f, 0.30f, 90, -250);
            g.DrawBezier(pen, -0.46f, 0.06f, -0.10f, 0.06f, 0.20f, 0.06f, 0.30f, 0.06f);
            g.DrawArc(pen, 0.16f, 0.06f, 0.26f, 0.26f, -90, 240);
            g.DrawBezier(pen, -0.30f, 0.26f, -0.10f, 0.26f, 0.00f, 0.26f, 0.06f, 0.26f);
        }
        else if (aqi <= 200)                                                         // masker
        {
            g.DrawBezier(pen, -0.28f, -0.10f, -0.56f, -0.12f, -0.56f, 0.18f, -0.28f, 0.16f);
            g.DrawBezier(pen, 0.28f, -0.10f, 0.56f, -0.12f, 0.56f, 0.18f, 0.28f, 0.16f);
            using var body = RoundedPath(-0.34f, -0.22f, 0.68f, 0.50f, 0.12f);
            g.FillPath(fill, body);
            using var pl = new Pen(Color.FromArgb(120, 0, 0, 0), lw * 0.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawLine(pl, -0.20f, -0.04f, 0.20f, -0.04f);
            g.DrawLine(pl, -0.20f, 0.09f, 0.20f, 0.09f);
            g.DrawLine(pl, -0.20f, 0.22f, 0.20f, 0.22f);
        }
        else if (aqi <= 300)                                                         // segitiga seru
        {
            using var tri = new GraphicsPath();
            tri.AddLines(new[] { new PointF(0f, -0.44f), new PointF(0.46f, 0.38f), new PointF(-0.46f, 0.38f) });
            tri.CloseFigure();
            g.DrawPath(pen, tri);
            g.DrawLine(pen, 0f, -0.10f, 0f, 0.12f);
            g.FillEllipse(fill, -0.04f, 0.20f, 0.08f, 0.08f);
        }
        else                                                                         // lingkaran seru (berbahaya)
        {
            g.DrawEllipse(pen, -0.44f, -0.44f, 0.88f, 0.88f);
            g.DrawLine(pen, 0f, -0.24f, 0f, 0.06f);
            g.FillEllipse(fill, -0.045f, 0.18f, 0.09f, 0.09f);
        }
        g.Restore(st);
        g.SmoothingMode = sm;
    }

    static void Sun(Graphics g, float cx, float cy, float r, float a)
    {
        float core = r * 0.52f;
        using (var p = new Pen(A(Rgb(0xFFC24D), a), Math.Max(1.2f, r * 0.12f)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            for (int i = 0; i < 8; i++)
            {
                float ang = i * MathF.PI / 4f;
                g.DrawLine(p, cx + MathF.Cos(ang) * r * 0.76f, cy + MathF.Sin(ang) * r * 0.76f, cx + MathF.Cos(ang) * r, cy + MathF.Sin(ang) * r);
            }
        var rc = new RectangleF(cx - core, cy - core, core * 2, core * 2);
        using var lb = new LinearGradientBrush(rc, A(Rgb(0xFFE47A), a), A(Rgb(0xFFA72B), a), 60f);
        g.FillEllipse(lb, rc);
    }

    // Bulan sabit = lingkaran A dikurangi lingkaran B (digeser ke kanan-atas), digambar sebagai satu jalur beranti-alias
    static void Moon(Graphics g, float cx, float cy, float r, float a)
    {
        float rb = r * 0.82f, bx = r * 0.42f, by = -r * 0.30f;
        float d = MathF.Sqrt(bx * bx + by * by);
        float aa = (r * r - rb * rb + d * d) / (2f * d);
        float h = MathF.Sqrt(Math.Max(0f, r * r - aa * aa));
        float ux = bx / d, uy = by / d;
        float px = ux * aa, py = uy * aa;
        var p1 = new PointF(px - uy * h, py + ux * h);
        var p2 = new PointF(px + uy * h, py - ux * h);
        static float Ang(float x, float y) => MathF.Atan2(y, x) * 180f / MathF.PI;
        float thB = Ang(bx, by);
        float a1 = Ang(p1.X, p1.Y), a2 = Ang(p2.X, p2.Y);
        float sw = Norm(a2 - a1);
        if (Math.Abs(Delta(a1 + sw / 2f, thB)) < 90f) sw -= 360f;                   // busur luar: sisi yang menjauhi B
        float b2 = Ang(p2.X - bx, p2.Y - by), b1 = Ang(p1.X - bx, p1.Y - by);
        float sb = Norm(b1 - b2);
        if (Math.Abs(Delta(b2 + sb / 2f, thB + 180f)) > 90f) sb -= 360f;            // busur dalam: sisi B yang menghadap pusat A
        using var path = new GraphicsPath();
        path.AddArc(-r, -r, 2 * r, 2 * r, a1, sw);
        path.AddArc(bx - rb, by - rb, 2 * rb, 2 * rb, b2, sb);
        path.CloseFigure();
        var st = g.Save();
        g.TranslateTransform(cx, cy);
        using (var lb = new LinearGradientBrush(new RectangleF(-r, -r, 2 * r, 2 * r), A(Rgb(0xFFF8E1), a), A(Rgb(0xEBCF86), a), 60f))
            g.FillPath(lb, path);
        g.Restore(st);
    }

    static GraphicsPath RoundedPath(float x, float y, float w, float h, float rad)
    {
        float d = Math.Max(0.01f, Math.Min(rad * 2, Math.Min(w, h)));
        var p = new GraphicsPath();
        p.AddArc(x, y, d, d, 180, 90);
        p.AddArc(x + w - d, y, d, d, 270, 90);
        p.AddArc(x + w - d, y + h - d, d, d, 0, 90);
        p.AddArc(x, y + h - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    // tone: 0 putih (siang), 1 abu terang (malam / mendung), 2 abu gelap (hujan / badai)
    static void Cloud(Graphics g, float cx, float cy, float w, float a, int tone)
    {
        cy += 0.06f * w;                                                             // pusatkan kotak awan secara vertikal
        using var p = new GraphicsPath(FillMode.Winding);
        p.AddEllipse(cx - 0.43f * w, cy - 0.14f * w, 0.38f * w, 0.38f * w);
        p.AddEllipse(cx - 0.25f * w, cy - 0.37f * w, 0.54f * w, 0.54f * w);
        p.AddEllipse(cx + 0.07f * w, cy - 0.15f * w, 0.40f * w, 0.40f * w);
        using (var bp = RoundedPath(cx - 0.43f * w, cy - 0.02f * w, 0.90f * w, 0.26f * w, 0.13f * w)) p.AddPath(bp, false);
        Color top, bot;
        switch (tone)
        {
            case 0: top = Rgb(0xFAFCFF); bot = Rgb(0xC9D6EA); break;
            case 1: top = Rgb(0xD8DFEC); bot = Rgb(0x98A4BA); break;
            default: top = Rgb(0xAAB4C5); bot = Rgb(0x6E7A90); break;
        }
        using var lb = new LinearGradientBrush(new RectangleF(cx - 0.45f * w, cy - 0.38f * w, 0.92f * w, 0.64f * w), A(top, a), A(bot, a), 90f);
        g.FillPath(lb, p);
    }

    static void Drops(Graphics g, float cx, float cy, float sz, float a, int n)
    {
        using var p = new Pen(A(Rgb(0x7FC4FF), a), Math.Max(1.3f, sz * 0.07f)) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        for (int i = 0; i < n; i++)
        {
            float x = cx + (i - (n - 1) / 2f) * sz * 0.22f;
            g.DrawLine(p, x + sz * 0.04f, cy + sz * 0.22f, x - sz * 0.03f, cy + sz * 0.40f);
        }
    }

    static void Flakes(Graphics g, float cx, float cy, float sz, float a)
    {
        using var b = new SolidBrush(A(Color.White, a));
        for (int i = -1; i <= 1; i++)
        {
            float x = cx + i * sz * 0.22f, y = cy + sz * 0.32f + (i == 0 ? sz * 0.05f : 0f), r = sz * 0.045f;
            g.FillEllipse(b, x - r, y - r, 2 * r, 2 * r);
        }
    }

    static void Bolt(Graphics g, float cx, float cy, float sz, float a)
    {
        var pts = new[]
        {
            new PointF(cx + 0.02f * sz, cy + 0.14f * sz), new PointF(cx - 0.10f * sz, cy + 0.34f * sz), new PointF(cx - 0.01f * sz, cy + 0.34f * sz),
            new PointF(cx - 0.06f * sz, cy + 0.52f * sz), new PointF(cx + 0.14f * sz, cy + 0.27f * sz), new PointF(cx + 0.04f * sz, cy + 0.27f * sz),
            new PointF(cx + 0.12f * sz, cy + 0.14f * sz)
        };
        using var b = new SolidBrush(A(Rgb(0xFFD84D), a));
        g.FillPolygon(b, pts);
    }

    static void Fog(Graphics g, float cx, float cy, float sz, float a)
    {
        using var p = new Pen(A(Color.White, a * 0.85f), Math.Max(1.4f, sz * 0.07f)) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        float[] w = { 0.70f, 0.52f, 0.66f };
        for (int i = 0; i < 3; i++)
        {
            float y = cy + sz * (0.16f + i * 0.14f), hw = w[i] * sz / 2f;
            g.DrawLine(p, cx - hw, y, cx + hw, y);
        }
    }

    //  Efek latar (di dalam klip kartu; b = badan kartu dalam piksel)
    // Sprite cahaya radial per warna (dibuat sekali, lalu hanya digambar ulang dengan skala + opasitas): jauh lebih ringan
    // daripada membuat GraphicsPath + PathGradientBrush di setiap frame.
    static readonly Dictionary<int, Bitmap> GlowCache = new();
    static readonly ImageAttributes GlowAttr = new();
    static readonly ColorMatrix GlowCm = new();
    const int GlowPx = 96;

    static Bitmap GlowSprite(Color c)
    {
        int key = c.ToArgb() & 0xFFFFFF;
        if (GlowCache.TryGetValue(key, out var bmp)) return bmp;
        bmp = new Bitmap(GlowPx, GlowPx, PixelFormat.Format32bppPArgb);
        using (var gg = Graphics.FromImage(bmp))
        {
            gg.SmoothingMode = SmoothingMode.AntiAlias;
            using var gp = new GraphicsPath();
            gp.AddEllipse(0, 0, GlowPx, GlowPx);
            using var pg = new PathGradientBrush(gp) { CenterColor = Color.FromArgb(255, c), SurroundColors = new[] { Color.FromArgb(0, c) } };
            pg.Blend = new Blend { Positions = new[] { 0f, 0.2f, 0.4f, 0.6f, 0.8f, 1f }, Factors = new[] { 0f, 0.104f, 0.352f, 0.648f, 0.896f, 1f } };      // jatuh halus (smoothstep): tanpa tepi atau puncak yang terlihat
            gg.FillEllipse(pg, 0, 0, GlowPx, GlowPx);
        }
        GlowAttr.SetWrapMode(WrapMode.Clamp);
        return GlowCache[key] = bmp;
    }

    static void Glow(Graphics g, float cx, float cy, float r, Color c, float k, float a)
    {
        if (r < 1f) return;
        float al = Math.Clamp(k * a, 0f, 1f);
        if (al < 0.004f) return;
        GlowCm.Matrix33 = al;
        GlowAttr.SetColorMatrix(GlowCm);
        var im = g.InterpolationMode; g.InterpolationMode = InterpolationMode.Bilinear;
        g.DrawImage(GlowSprite(c), new[] { new PointF(cx - r, cy - r), new PointF(cx + r, cy - r), new PointF(cx - r, cy + r) },
                    new RectangleF(0, 0, GlowPx, GlowPx), GraphicsUnit.Pixel, GlowAttr);
        g.InterpolationMode = im;
    }

    //  Awan realistis: sprite dihitung SEKALI dari bentuk 3D (lihat VolumeGrid), lalu tiap frame hanya digeser / diskalakan:
    //  tampilan volumetrik tapi tetap ringan.
    sealed class CloudShape { public byte[] Alpha = null!, AlphaLight = null!; public short[] Left = null!, Right = null!; public long At; }
    static readonly System.Collections.Concurrent.ConcurrentDictionary<int, CloudShape> ShapeCache = new();
    static readonly System.Collections.Concurrent.ConcurrentDictionary<int, byte> ShapeBusy = new();
    /// <summary>Pengali opasitas awan (0..1) yang diatur tampilan: halaman muncul lebih dulu, awan menyusul.</summary>
    public static float CloudRamp = 1f;
    /// <summary>Geser mendatar awan (piksel) saat wilayah diseret / meluncur; awan dekat bergeser lebih jauh daripada awan jauh.</summary>
    public static float CloudShift = 0f;
    /// <summary>Awan terangkat (piksel) saat halaman digulir ke bawah; awan dekat terangkat lebih jauh.</summary>
    public static float CloudLift = 0f;
    /// <summary>0 = awan baru memudar masuk; 1 = susunan dianggap sudah lama tampil; 2 = sama, tanpa mencatat (latar kedua / foto lapisan).</summary>
    public static int CloudSettled = 0;
    /// <summary>Benih susunan awan per wilayah (diatur tampilan dari nama tempat), supaya tiap wilayah berbeda.</summary>
    public static int CloudSeed = 0;
    const int CloudW = 512, CloudH = 232;           // resolusi sprite (dibesarkan halus saat digambar)

    // nada awan: 0 siang putih, 1 siang abu (mendung), 2 siang gelap (hujan), 3 badai, 4 malam terang bulan, 5 malam gelap, 6 salju
    static (Color Lit, Color Shade) CloudTone(int tone) => tone switch
    {
        0 => (Color.FromArgb(255, 255, 255), Color.FromArgb(0x93, 0xA6, 0xCB)),
        1 => (Color.FromArgb(0xD2, 0xDA, 0xE8), Color.FromArgb(0x55, 0x62, 0x7C)),
        2 => (Color.FromArgb(0x9C, 0xA8, 0xBE), Color.FromArgb(0x2F, 0x39, 0x4F)),
        3 => (Color.FromArgb(0x74, 0x80, 0x98), Color.FromArgb(0x16, 0x1C, 0x2C)),
        4 => (Color.FromArgb(0x8E, 0x9E, 0xC8), Color.FromArgb(0x25, 0x2F, 0x52)),
        5 => (Color.FromArgb(0x55, 0x61, 0x7E), Color.FromArgb(0x12, 0x18, 0x2A)),
        _ => (Color.FromArgb(0xF6, 0xF9, 0xFF), Color.FromArgb(0xAE, 0xBB, 0xD4)),
    };

    static Color Mix(Color a, Color b, float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return Color.FromArgb(255, (int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
    }

    // derau prosedural (value noise + fBm) untuk bentuk awan
    static float H2(int i, int j, int seed)
    {
        unchecked
        {
            uint n = (uint)(i * 374761393 + j * 668265263 + seed * 1013904223);
            n = (n ^ (n >> 13)) * 1274126177u;
            return ((n ^ (n >> 16)) & 0xFFFFFF) / 16777215f;
        }
    }

    static float VNoise(float x, float y, int seed)
    {
        int xi = (int)MathF.Floor(x), yi = (int)MathF.Floor(y);
        float fx = x - xi, fy = y - yi, u = fx * fx * (3f - 2f * fx), v = fy * fy * (3f - 2f * fy);
        float a = H2(xi, yi, seed), b = H2(xi + 1, yi, seed), c = H2(xi, yi + 1, seed), d = H2(xi + 1, yi + 1, seed);
        return a + (b - a) * u + (c - a) * v + (a - b - c + d) * u * v;
    }

    static float Fbm(float x, float y, int seed, int octs, bool billow)
    {
        float sum = 0f, amp = 0.5f, tot = 0f, f = 1f;
        for (int o = 0; o < octs; o++)
        {
            float n = VNoise(x * f, y * f, seed + o * 17);
            if (billow) n = 1f - MathF.Abs(2f * n - 1f);                           // puncak membulat seperti kembang kol
            sum += amp * n; tot += amp; amp *= 0.52f; f *= 2.03f;
        }
        return sum / tot;
    }

    static float Ss(float a, float b, float x) { float t = Math.Clamp((x - a) / (b - a), 0f, 1f); return t * t * (3f - 2f * t); }

    // Awan cirrus: serat halus yang miring dan melengkung (domain warp), menyebar tidak merata dan memudar ke segala arah; bukan garis sejajar
    static float CirrusDensity(float u, float v, int seed)
    {
        float wu = u + (v - 0.5f) * 0.45f + 0.18f * (VNoise(u * 1.7f, v * 2.2f, seed + 90) - 0.5f);
        float wv = v + 0.26f * (VNoise(u * 2.1f + 5f, v * 2.6f, seed + 91) - 0.5f);
        float ex = (u - 0.5f) / 0.5f, ey = (v - 0.5f) / 0.5f;
        float env = Math.Clamp(1f - MathF.Pow(MathF.Sqrt(ex * ex + ey * ey), 1.5f), 0f, 1f);
        float fib = Fbm(wu * 2.4f, wv * 7.5f, seed, 5, false);                      // serat tipis
        float blob = Fbm(wu * 1.3f, wv * 2.0f, seed + 9, 3, false);                  // gumpalan besar: mengatur di mana serat menebal
        float d = (fib * 0.80f + blob * 0.55f - 0.64f) * 2.3f * Ss(0f, 0.55f, env);
        return Math.Clamp(d, 0f, 1f) * 0.85f;
    }

    static int ShapeKey(int tone, int variant) => variant >= 8 ? Shapes * 2 + variant - 8 : variant + (tone is 1 or 2 or 3 or 5 or 6 ? Shapes : 0);

    // Bentuk awan dihitung di thread latar (tidak menahan halaman); sampai siap, awan itu belum digambar
    static CloudShape? GetShape(int key)
    {
        if (ShapeCache.TryGetValue(key, out var ready)) return ready;
        if (ShapeBusy.TryAdd(key, 0))
            Task.Run(() =>
            {
                try { BuildShape(key, Motion.Now); } catch { }
                finally { ShapeBusy.TryRemove(key, out _); }
            });
        return null;
    }

    /// <summary>Hitung semua bentuk awan di latar sejak awal, supaya awan langsung siap saat cuaca dibuka.</summary>
    public static void Warm()
    {
        Task.Run(() =>
        {
            for (int k = 0; k < Shapes * 2 + 4; k++)
                try { BuildShape(k < Shapes * 2 ? k / 2 + (k % 2) * Shapes : k, 0); } catch { }
        });
    }

    static readonly object BuildGate = new();                                       // satu bentuk pada satu waktu, prioritas rendah, agar CPU tidak habis dan UI tidak tersendat

    static void BuildShape(int key, long at)
    {
        var th = System.Threading.Thread.CurrentThread; var pr = th.Priority;
        try { th.Priority = System.Threading.ThreadPriority.BelowNormal; } catch { }
        try
        {
            lock (BuildGate)
            {
                if (ShapeCache.ContainsKey(key)) return;
                var alpha = new byte[CloudW * CloudH]; var light = new byte[CloudW * CloudH];
                if (key >= Shapes * 2)
                    for (int y = 0; y < CloudH; y++) CirrusRow(y, (key - Shapes * 2 + 8) * 31 + 3, alpha, light);
                else
                {
                    int variant = key % Shapes;
                    var den = VolumeGrid(variant, key >= Shapes);
                    var lit = VolumeLight(den);
                    for (int y = 0; y < CloudH; y++) VolumeRow(y, den, lit, variant * 53, alpha, light);
                }
                var sp = new CloudShape { Alpha = alpha, AlphaLight = light, Left = new short[CloudH], Right = new short[CloudH], At = at };
                for (int y = 0; y < CloudH; y++)
                {
                    int l = CloudW, r = -1;
                    for (int x = 0, p = y * CloudW; x < CloudW; x++, p++)
                    {
                        light[p] = (byte)((alpha[p] * light[p] + 127) / 255);              // terang dikali alfa: tepi tidak menghitam saat diinterpolasi
                        if (alpha[p] == 0) continue;
                        if (x < l) l = x;
                        r = x;
                    }
                    sp.Left[y] = (short)l; sp.Right[y] = (short)r;
                }
                ShapeCache[key] = sp;
            }
        }
        finally { try { th.Priority = pr; } catch { } }
    }

    static void CirrusRow(int y, int seed, byte[] alpha, byte[] light)
    {
        float v = y / (float)CloudH;
        for (int x = 0; x < CloudW; x++)
        {
            float u = x / (float)CloudW, d = CirrusDensity(u, v, seed), al = Ss(0.04f, 0.42f, d) * 0.62f;
            if (al <= 0.003f) continue;
            float br = Math.Clamp(0.80f + 0.30f * (0.5f - v) + 0.5f * (d - CirrusDensity(u + 0.0158f, v - 0.0693f, seed)), 0f, 1f);      // titik ke arah cahaya (kanan-atas)
            alpha[y * CloudW + x] = (byte)(al * 255f);
            light[y * CloudW + x] = (byte)((br * br * (3f - 2f * br) * 0.85f + br * 0.15f) * 255f);
        }
    }

    // Awan volumetrik: bentuk 3D (gumpalan elipsoid + derau) dihitung sekali ke kisi kecil, disinari dari kanan-atas-depan dengan bayangan
    // ke dirinya sendiri, lalu ditembus sinar pandang menjadi peta alfa + terang. Nada warna diterapkan belakangan, jadi satu bentuk dipakai semua nada.
    const int GX = 120, GY = 56, GZ = 36;
    const float VolW = CloudW / (float)CloudH, VolD = 0.72f;      // ukuran kisi dalam satuan tinggi sprite

    static float H3(int i, int j, int k, int seed)
    {
        unchecked
        {
            uint n = (uint)(i * 374761393 + j * 668265263 + k * 1440662683 + seed * 1013904223);
            n = (n ^ (n >> 13)) * 1274126177u;
            return ((n ^ (n >> 16)) & 0xFFFFFF) / 16777215f;
        }
    }

    static float VNoise3(float x, float y, float z, int seed)
    {
        int xi = (int)MathF.Floor(x), yi = (int)MathF.Floor(y), zi = (int)MathF.Floor(z);
        float fx = x - xi, fy = y - yi, fz = z - zi;
        float u = fx * fx * (3f - 2f * fx), v = fy * fy * (3f - 2f * fy), w = fz * fz * (3f - 2f * fz);
        float a = H3(xi, yi, zi, seed), b = H3(xi + 1, yi, zi, seed), c = H3(xi, yi + 1, zi, seed), d = H3(xi + 1, yi + 1, zi, seed);
        float n0 = a + (b - a) * u + (c - a) * v + (a - b - c + d) * u * v;
        a = H3(xi, yi, zi + 1, seed); b = H3(xi + 1, yi, zi + 1, seed); c = H3(xi, yi + 1, zi + 1, seed); d = H3(xi + 1, yi + 1, zi + 1, seed);
        float n1 = a + (b - a) * u + (c - a) * v + (a - b - c + d) * u * v;
        return n0 + (n1 - n0) * w;
    }

    static float Fbm3(float x, float y, float z, int seed, int octs)
    {
        float sum = 0f, amp = 0.5f, tot = 0f;
        for (int o = 0; o < octs; o++)
        {
            float n = 1f - MathF.Abs(2f * VNoise3(x, y, z, seed + o * 17) - 1f);       // membulat seperti kembang kol
            sum += amp * n; tot += amp; amp *= 0.55f;
            float rx = 1.62f * x + 1.22f * y + 0.35f * z, ry = -1.26f * x + 1.52f * y + 0.62f * z, rz = 0.10f * x - 0.70f * y + 1.95f * z;      // putar tiap oktaf: tanpa pola kotak
            x = rx; y = ry; z = rz;
        }
        return sum / tot;
    }

    static float[] VolumeGrid(int variant, bool strat)
    {
        int seed = variant * 53 + (strat ? 700 : 11), n = strat ? 34 : 44;
        var p = new float[n * 6];                                  // pusat x, y, z dan jari-jari x, y, z
        for (int i = 0; i < n; i++)
        {
            float h1 = H2(i, 1, seed), h2 = H2(i, 2, seed), h3 = H2(i, 3, seed), h4 = H2(i, 4, seed);
            float cx, cy, r, sx = 1.15f, sy = 1f;
            if (strat)                                             // lapisan lebar bergelombang: gumpalan pipih yang saling tumpang
            {
                cx = 0.10f + 0.80f * (i + h1) / n;
                float mid = 1f - MathF.Pow(MathF.Abs(cx - 0.5f) / 0.5f, 2f);       // menipis ke kedua ujung
                cy = 0.50f + 0.24f * (h2 - 0.5f) * (0.5f + mid); r = (0.055f + 0.10f * h4) * (0.45f + 0.65f * mid); sx = 2.6f;
            }
            else if (i < 11) { cx = 0.20f + 0.60f * (i + h1 * 0.8f) / 11f; cy = 0.69f + 0.03f * h2; r = (0.075f + 0.05f * h4) * (1f - 0.9f * MathF.Abs(cx - 0.5f)); sx = 1.6f; }      // alas
            else                                                   // menara: makin ke puncaknya makin tinggi
            {
                float peak = 0.40f + 0.20f * H2(variant, 9, 5), tall = 0.30f + 0.12f * H2(variant, 10, 5);
                if (i < 15) { cx = peak + (i - 12.5f) * 0.075f; cy = 0.60f - tall * 0.22f * h2; r = 0.13f + 0.04f * h4; sx = 1.3f; }      // inti padat: tanpa lubang
                else                                               // kembang kol di permukaan kubah
                {
                    float an = MathF.PI * (i - 15 + h1) / (n - 15), ra = 0.62f + 0.38f * h2;
                    cx = peak + MathF.Cos(an) * 0.25f * ra; cy = 0.65f - MathF.Sin(an) * tall * ra;
                    r = 0.070f + 0.050f * h4;
                }
            }
            p[i * 6] = cx * VolW; p[i * 6 + 1] = cy; p[i * 6 + 2] = VolD * (0.5f + (h3 - 0.5f) * 0.46f);
            p[i * 6 + 3] = r * sx; p[i * 6 + 4] = r * sy; p[i * 6 + 5] = r * 1.1f;
        }

        var den = new float[GX * GY * GZ];
        for (int k = 0; k < GZ; k++)
            for (int j = 0; j < GY; j++)
                for (int i = 0; i < GX; i++)
                {
                    float x = (i + 0.5f) / GX * VolW, y = (j + 0.5f) / GY, z = (k + 0.5f) / GZ * VolD, acc = 0f;
                    for (int q = 0; q < n; q++)
                    {
                        float dx = (x - p[q * 6]) / p[q * 6 + 3], dy = (y - p[q * 6 + 1]) / p[q * 6 + 4], dz = (z - p[q * 6 + 2]) / p[q * 6 + 5];
                        float e = 1f - MathF.Sqrt(dx * dx + dy * dy + dz * dz);
                        if (e > -0.9f) acc += MathF.Exp(e * 7f);                    // gabungan halus: gumpalan menyatu tanpa celah
                    }
                    if (acc < 0.02f) continue;
                    float best = MathF.Log(acc) / 7f;
                    float f = best + (strat ? 1.35f : 1.45f) * (Fbm3(x * (strat ? 3.2f : 5.4f), y * (strat ? 6f : 5.4f), z * 5.4f, seed, 5) - (strat ? 0.66f : 0.60f));
                    float bs = strat ? 1f - Ss(0.66f, 0.86f, y) : 1f - Ss(0.735f, 0.80f, y + 0.05f * (VNoise(x * 6f, z * 6f, seed + 3) - 0.5f));      // dasar cumulus datar
                    float ed = Ss(0f, strat ? 0.22f : 0.07f, x / VolW) * (1f - Ss(strat ? 0.78f : 0.93f, 1f, x / VolW)) * Ss(0f, 0.08f, y);
                    den[(k * GY + j) * GX + i] = Math.Clamp(f * (strat ? 2.2f : 3.0f), 0f, 1f) * bs * ed;
                }
        return den;
    }

    static float Tri(float[] g, float x, float y, float z)         // x, y, z dalam sel
    {
        x -= 0.5f; y -= 0.5f; z -= 0.5f;
        int i = (int)MathF.Floor(x), j = (int)MathF.Floor(y), k = (int)MathF.Floor(z);
        if (i < 0 || j < 0 || k < 0 || i >= GX - 1 || j >= GY - 1 || k >= GZ - 1) return 0f;
        float fx = x - i, fy = y - j, fz = z - k;
        int o = (k * GY + j) * GX + i, o2 = o + GX * GY;
        float a = g[o] + (g[o + 1] - g[o]) * fx, b = g[o + GX] + (g[o + GX + 1] - g[o + GX]) * fx;
        float c = g[o2] + (g[o2 + 1] - g[o2]) * fx, d = g[o2 + GX] + (g[o2 + GX + 1] - g[o2 + GX]) * fx;
        a += (b - a) * fy; c += (d - c) * fy;
        return a + (c - a) * fz;
    }

    // Cahaya yang sampai ke tiap sel: makin banyak awan di arah matahari, makin gelap
    static float[] VolumeLight(float[] den)
    {
        var lit = new float[GX * GY * GZ];
        const float step = 0.034f, lx = 0.50f, ly = -0.74f, lz = -0.45f;
        for (int k = 0; k < GZ; k++)
            for (int j = 0; j < GY; j++)
                for (int i = 0; i < GX; i++)
                {
                    float sum = 0f;
                    for (int q = 1; q <= 9; q++)
                    {
                        float t = q * step * (1f + q * 0.10f);
                        sum += Tri(den, i + 0.5f + lx * t / VolW * GX, j + 0.5f + ly * t * GY, k + 0.5f + lz * t / VolD * GZ) * (1f + q * 0.2f);
                    }
                    lit[(k * GY + j) * GX + i] = 0.74f * MathF.Exp(-sum * 0.80f) + 0.26f * MathF.Exp(-sum * 0.15f);      // suku kedua: cahaya yang terhambur di dalam awan
                }
        return lit;
    }

    // Satu baris sprite: sinar pandang dari depan ke belakang
    static void VolumeRow(int y, float[] den, float[] lit, int seed, byte[] alpha, byte[] light)
    {
        for (int x = 0; x < CloudW; x++)
        {
            float gx = (x + 0.5f) / CloudW * GX, gy = (y + 0.5f) / CloudH * GY, tr = 1f, sumL = 0f, sumA = 0f;
            float wx = (x + 0.5f) / CloudH, wy = (y + 0.5f) / CloudH;
            for (int k = 0; k < GZ && tr > 0.02f; k++)
            {
                float d = Tri(den, gx, gy, k + 0.5f);
                if (d <= 0.004f) continue;
                if (d < 0.75f)                                                          // tepi dikikis derau halus: serabut kecil, bukan garis bulat
                {
                    float wz = (k + 0.5f) / GZ * VolD;
                    float er = 0.6f * VNoise3(wx * 21f + wy * 9f, wy * 21f - wx * 9f, wz * 22f, seed + 60) + 0.4f * VNoise3(wx * 38f - wy * 27f, wy * 38f + wx * 27f, wz * 46f, seed + 61);
                    d = Math.Clamp((d - er * 0.62f * (1f - d)) * 1.20f, 0f, 1f);
                    if (d <= 0.004f) continue;
                }
                float a = 1f - MathF.Exp(-d * 0.46f), l = Tri(lit, gx, gy, k + 0.5f);
                sumL += tr * a * l; sumA += tr * a; tr *= 1f - a;
            }
            if (sumA <= 0.004f) continue;
            float amb = 0.16f * (1f - wy);                                              // langit menerangi bagian atas sedikit
            alpha[y * CloudW + x] = (byte)(Math.Clamp(sumA * 1.02f, 0f, 1f) * 255f);
            light[y * CloudW + x] = (byte)(Math.Clamp((sumL / sumA - 0.10f) * 1.22f + amb, 0f, 1f) * 255f);
        }
    }

    const int Shapes = 6;                                          // jumlah bentuk per jenis (cumulus / lapisan)
    // Tempel satu awan ke piksel tujuan (ARGB penuh): interpolasi halus + nada + warna udara dalam satu lintasan. Jauh lebih ringan daripada
    // DrawImage dengan ColorMatrix, dan tidak perlu menyimpan gambar per warna.
    static void Composite(int[] dst, int dw, int dh, CloudShape sp, float x0, float y0, float wd, bool flip, float alpha, Color lit, Color shade, Color tint, float tamt)
    {
        if (wd < 2f || alpha <= 0.004f) return;
        byte[] A = sp.Alpha, B = sp.AlphaLight;
        float k = 1f - Math.Clamp(tamt, 0f, 1f), sc = CloudW / wd;
        int aq = (int)(Math.Clamp(alpha, 0f, 1f) * 256f);
        int sr = (int)(shade.R * k + tint.R * (1f - k)), sg = (int)(shade.G * k + tint.G * (1f - k)), sb = (int)(shade.B * k + tint.B * (1f - k));
        int er = (int)((lit.R - shade.R) * k), eg = (int)((lit.G - shade.G) * k), eb = (int)((lit.B - shade.B) * k);
        int yA = Math.Max(0, (int)MathF.Ceiling(y0)), yB = Math.Min(dh, (int)(y0 + wd * CloudH / CloudW));
        int du = (int)(sc * 65536f); if (flip) du = -du;
        for (int y = yA; y < yB; y++)
        {
            float v = (y + 0.5f - y0) * sc - 0.5f;
            int iv = Math.Clamp((int)v, 0, CloudH - 2), fv = Math.Clamp((int)((v - iv) * 256f), 0, 256);
            int l = Math.Min(sp.Left[iv], sp.Left[iv + 1]), r = Math.Max(sp.Right[iv], sp.Right[iv + 1]);      // bagian baris yang berisi awan
            if (l > r) continue;
            float xl = flip ? wd - (r + 1.5f) / sc : (l - 1f) / sc, xr = flip ? wd - (l - 1f) / sc : (r + 1.5f) / sc;
            int xA = Math.Max(0, (int)MathF.Floor(x0 + xl)), xB = Math.Min(dw, (int)MathF.Ceiling(x0 + xr));
            float uf = (xA + 0.5f - x0) * sc; if (flip) uf = CloudW - uf;
            int u = (int)((uf - 0.5f) * 65536f), row = iv * CloudW, o = y * dw + xA, gv = 256 - fv;
            for (int x = xA; x < xB; x++, u += du, o++)
            {
                int iu = u >> 16;
                if (iu < 0 || iu >= CloudW - 1) continue;
                int p = row + iu, fu = (u >> 8) & 255, gu = 256 - fu;
                int a = ((A[p] * gu + A[p + 1] * fu) * gv + (A[p + CloudW] * gu + A[p + CloudW + 1] * fu) * fv) >> 8;
                if (a < 128) continue;
                int b = ((B[p] * gu + B[p + 1] * fu) * gv + (B[p + CloudW] * gu + B[p + CloudW + 1] * fu) * fv) >> 8;
                a = (a * aq) >> 8; a += a >> 8; b = (b * aq) >> 8; b += b >> 8;
                int c = dst[o], q = 65536 - a;
                int cr = (((c >> 16) & 255) * q + sr * a + er * b) >> 16, cg = (((c >> 8) & 255) * q + sg * a + eg * b) >> 16, cb = ((c & 255) * q + sb * a + eb * b) >> 16;
                dst[o] = -16777216 | cr << 16 | cg << 8 | cb;
            }
        }
    }

    // Bayangan lembut ke bawah (teks & kartu lebih jelas) dan, bila left, peredupan sisi kiri di belakang angka suhu
    static void Veil(int[] px, int w, int h, bool left)
    {
        var lk = new int[w];
        for (int x = 0; x < w; x++) lk[x] = left ? (int)(256f * 112f / 255f * Math.Max(0f, 1f - x / (w * 0.78f))) : 0;
        for (int y = 0; y < h; y++)
        {
            int va = (int)(256f * (34f + 62f * y / h) / 255f), vk = 256 - va, o = y * w;
            int vr = 4 * va, vg = 10 * va, vb = 28 * va;
            for (int x = 0; x < w; x++, o++)
            {
                int c = px[o], a = lk[x], q = 256 - a;
                int r = (((c >> 16) & 255) * q + 12 * a) >> 8, g = (((c >> 8) & 255) * q + 26 * a) >> 8, b = ((c & 255) * q + 56 * a) >> 8;
                px[o] = -16777216 | ((r * vk + vr) >> 8) << 16 | ((g * vk + vg) >> 8) << 8 | (b * vk + vb) >> 8;
            }
        }
    }

    /// <summary>
    /// Langit satu wilayah dalam memori: warna langit, matahari / bulan, bintang, awan, dan kabut. Digambar ulang hanya saat perlu (awan bergerak lambat),
    /// lalu cukup disalin ke layar tiap frame. Hujan, salju, dan kilat digambar langsung ke layar (lihat <see cref="Effects"/> bagian 4).
    /// </summary>
    internal sealed class SkyLayer : IDisposable
    {
        internal int[] Px = Array.Empty<int>(), Sky = Array.Empty<int>();
        internal int W, H;
        internal float Q = 1f;                    // skala lapisan terhadap kartu
        internal long SkyKey;
        internal double SkyAt = double.MinValue;
        public double At = double.MinValue;
        public object? Tag;                       // data cuaca yang terakhir digambar
        public Bitmap? Bmp { get; private set; }
        internal Graphics? G;
        System.Runtime.InteropServices.GCHandle _pin;

        internal void Size(int w, int h)
        {
            if (Bmp != null && W == w && H == h) return;
            Dispose();
            W = w; H = h;
            Px = new int[w * h]; Sky = new int[w * h];
            _pin = System.Runtime.InteropServices.GCHandle.Alloc(Px, System.Runtime.InteropServices.GCHandleType.Pinned);
            Bmp = new Bitmap(w, h, w * 4, PixelFormat.Format32bppPArgb, _pin.AddrOfPinnedObject());
            G = Graphics.FromImage(Bmp);
        }

        public void Dispose()
        {
            G?.Dispose(); G = null;
            Bmp?.Dispose(); Bmp = null;
            if (_pin.IsAllocated) _pin.Free();
            Px = Sky = Array.Empty<int>();
            W = H = 0; SkyAt = At = double.MinValue; Tag = null;
        }
    }

    static SkyLayer? _target;                     // lapisan yang sedang digambar

    public static void Render(SkyLayer L, int w, int h, float bw, float bh, float s, int kind, bool day, int cover, float rainMm, float hour, object? tag)
    {
        L.Size(w, h);
        var g = L.G!;
        double now = Motion.NowF;
        long t = (long)now;
        // Semua posisi dihitung dalam ukuran kartu sebenarnya, lalu diskalakan saat digambar. Menghitungnya dalam ukuran lapisan yang dibulatkan
        // membuat awan melompat ke tempat lain begitu luncur dimulai / selesai.
        L.Q = w / bw;
        g.ResetTransform();
        g.ScaleTransform(w / bw, h / bh);
        var body = new RectangleF(0, 0, bw, bh);
        var (top, bot) = Sky(kind, day);
        long key = ((long)top.ToArgb() << 32 ^ (uint)bot.ToArgb()) * 31 + kind * 2 + (day ? 1 : 0) + (long)(s * 1000f) * 64;
        _target = L;
        try
        {
            if (L.SkyKey != key || !ReferenceEquals(L.Tag, tag) || now - L.SkyAt > 600.0)      // langit + matahari: nyaris diam, cukup beberapa kali per detik
            {
                using (var lb = new LinearGradientBrush(body, top, bot, 90f) { WrapMode = WrapMode.TileFlipXY }) g.FillRectangle(lb, body);
                Effects(g, body, kind, day, t, s, 1f, cover, rainMm, hour, 1);
                g.Flush(FlushIntention.Sync);
                Array.Copy(L.Px, L.Sky, L.Px.Length);
                L.SkyKey = key; L.SkyAt = now;
            }
            else Array.Copy(L.Sky, L.Px, L.Px.Length);
            Effects(g, body, kind, day, t, s, 1f, cover, rainMm, hour, 2);
            g.Flush(FlushIntention.Sync);
        }
        finally { _target = null; }
        Veil(L.Px, w, h, _shadeLeft);
        L.At = now; L.Tag = tag;
    }
    static bool _shadeLeft;                       // awan putih siang hari: sisi kiri diredupkan supaya teks putih terbaca

    static readonly int[] SlotSig = new int[16];
    static readonly long[] SlotAt = new long[16];
    static int SlotN;

    struct CloudInst { public float X, Y, Wd, A, Depth; public int Variant, Tone; }
    static readonly CloudInst[] CI = new CloudInst[16];

    // Satu awan ke lapisan langit: nada diredam ke warna udara bila jauh dan diwarnai senja; flip = cermin mendatar
    static void DrawCloud(int tone, int variant, float x, float y, float wd, float a, Color tint, float tamt, bool flip)
    {
        if (_target == null || GetShape(ShapeKey(tone, variant)) is not { } sp) return;
        float fin = Math.Clamp((Motion.Now - sp.At) / 300f, 0f, 1f);                  // muncul perlahan begitu siap
        a *= fin * fin * (3f - 2f * fin) * Math.Clamp(CloudRamp, 0f, 1f) * 0.98f;
        var (lit, shade) = CloudTone(tone);
        Composite(_target.Px, _target.W, _target.H, sp, x * _target.Q, y * _target.Q, wd * _target.Q, flip, a, lit, shade, tint, tamt);
    }

    // Jadwal kilat bersama (menu cuaca dan pil memakai jam yang sama, jadi berkedip serentak): sekali tiap FlashPeriod, kilasan utama lalu susulan redup
    internal const long FlashPeriod = 7000;
    internal static float Flash(long t) => Motion.Reduced ? 0f : SkyFx.Pulse(t % FlashPeriod);

    // Petir keluar dari dasar awan lapisan tengah. Dua dari tiga sambaran terlihat; sisanya hanya kilat di dalam awan.
    static void Lightning(SkyLayer T, float w, float h, float s, long t, int nCloud)
    {
        if (Motion.Reduced) return;
        long m = t % FlashPeriod, n = t / FlashPeriod + (m > FlashPeriod - 1500 ? 1 : 0), id = n * 1009 + CloudSeed % 1009;
        bool ahead = m > FlashPeriod - 1500;
        if (!ahead && m > 800) return;

        float want = w * (0.34f + 0.46f * Hash((int)(n % 9973), 51)), x = want, y = h * 0.2f, best = float.MaxValue;
        for (int i = 1; i < nCloud; i += 3)
        {
            float cx = CI[i].X - CloudShift * CI[i].Depth + CI[i].Wd * 0.5f, d = Math.Abs(cx - want);
            if (cx < w * 0.12f || cx > w * 0.88f || d >= best) continue;
            best = d; x = cx; y = CI[i].Y + CI[i].Wd * CloudH / CloudW * 0.58f;
        }
        bool visible = n % 3 != 2;
        var bolt = visible ? SkyFx.GetBolt((int)w, (int)h, s, id, x, y, ahead) : null;
        if (ahead) return;
        float v = SkyFx.Pulse(m) * Math.Clamp(CloudRamp, 0f, 1f);
        if (v <= 0.01f) return;
        SkyFx.FlashLight(T.Px, T.W, T.H, (bolt?.X * w ?? x) * T.Q, (bolt?.Y * h ?? y) * T.Q, v * 0.8f);
        if (bolt != null) SkyFx.DrawBolt(T.Px, T.W, T.H, bolt, v, Math.Min(1f, m / 45f));
    }

    static void Effects(Graphics g, RectangleF b, int kind, bool day, long t, float s, float a, int cover = -1, float rainMm = 0f, float hour = -1f, int part = 2)
    {
        // part: 1 = langit diam (cahaya, matahari / bulan), 2 = yang bergerak (bintang, awan, kabut, hujan, salju, petir). Hanya dipanggil Render.
        if (a <= 0.01f || _target is not { } T) return;
        bool back = (part & 1) != 0, mid = (part & 2) != 0;
        float q = T.Q;
        var sm = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float w = b.Width, h = b.Height, ts = t / 1000f;
        double tsd = t / 1000.0;                                                    // fase gerak dihitung presisi ganda: float kehilangan ketelitian pada TickCount besar (menyebabkan hujan patah-patah)

        // matahari / bulan: cahaya, berkas sinar berputar & kilau lensa
        // posisi mengikuti jam: matahari terbit 06:00 di kiri, puncak tengah hari, terbenam 18:00 di kanan; bulan menempuh busur yang sama 18:00-06:00.
        // Bila jam tidak cocok dengan siang / malam dari data (mis. wilayah lain zona waktu), posisi dijepit ke tepi busur.
        float pp = 0.5f, twi = 0f;
        {
            float hh = hour < 0f ? 12f : hour;
            float u = day ? (hh - 6f) / 12f : ((hh - 18f + 24f) % 24f) / 12f;
            pp = Math.Clamp(u, 0.03f, 0.97f);
            if (hour < 0f) pp = day ? 0.5f : 0.35f;
            float edge = Math.Min(pp, 1f - pp);
            twi = hour < 0f ? 0f : 1f - Ss(0f, 0.16f, edge);                         // senja / fajar: dekat tepi busur
        }
        float arcX = b.X + w * (0.12f + 0.76f * pp), arcY = b.Y + h * (0.27f - 0.235f * MathF.Sin(MathF.PI * pp));

        // semburat fajar / senja: lapisan hangat tipis dari cakrawala
        if (back && twi > 0.01f && kind <= 3)
        {
            var rc = new RectangleF(b.X, b.Y, w, h);
            int al = (int)(Math.Clamp(a * twi * (day ? 74f : 52f) * (kind <= 1 ? 1f : 0.6f), 0f, 255f));
            using var tb = new LinearGradientBrush(rc, Color.FromArgb(0, 0xFF, 0xA0, 0x60), Color.FromArgb(al, day ? Color.FromArgb(0xFF, 0x9A, 0x5C) : Color.FromArgb(0x7A, 0x5C, 0xC8)), 90f);
            g.FillRectangle(tb, rc);
        }

        // cahaya samar di balik awan (mendung): arah matahari / bulan tetap terasa
        if (back && (kind == 2 || kind == 3))
        {
            if (day) Glow(g, arcX, arcY, w * 0.42f, Color.White, kind == 2 ? 0.30f : 0.16f, a);
            else Glow(g, arcX, arcY, w * 0.30f, Rgb(0xC9D6FF), kind == 2 ? 0.16f : 0.09f, a);
        }

        // parameter awan dihitung lebih dulu: dipakai untuk meredupkan matahari saat tertutup, lalu untuk menggambar awan
        int maxN = kind switch { 0 => 4, 1 => 5, 2 => 7, 3 => 8, 4 => 5, 5 => 8, 6 => 9, 7 => 7, _ => 9 };
        int nCloud = cover >= 0 ? (int)Math.Round(Math.Clamp(cover, 0, 100) / 100f * maxN) : kind switch { 0 => 0, 1 => 2, 2 => 4, 3 => 6, 4 => 2, 5 => 6, 6 => 7, 7 => 5, _ => 8 };
        if (kind == 0 && cover < 0) nCloud = 0;
        if (kind == 1) nCloud = Math.Max(nCloud, 3);
        if (kind >= 3 && kind != 4) nCloud = Math.Max(nCloud, kind == 3 ? 5 : 6);          // kondisi mendung / hujan: langit tetap tertutup
        int tone = !day ? (kind >= 5 || kind == 3 ? 5 : 4)
                 : kind == 8 ? 3 : kind == 6 ? 2 : kind == 7 ? 6 : (kind == 3 || kind == 5 || (kind == 2 && cover > 70)) ? 1 : 0;
        float hrNow = hour < 0f ? (float)DateTime.Now.TimeOfDay.TotalHours : hour;
        float dusk = Ss(15.5f, 18.0f, hrNow) * (1f - Ss(19.0f, 20.5f, hrNow)), dawn = Ss(4.0f, 5.5f, hrNow) * (1f - Ss(5.5f, 7.5f, hrNow)) * 0.7f;
        Color hzC = day ? Rgb(0x8FB2E6) : Rgb(0x2C3A66), duC = day ? Rgb(0xF08A90) : Rgb(0x8A5CB8);
        float sunVis = 1f;
        if (!back && !mid) nCloud = 0;
        else if (nCloud == 0) { if (CloudSettled != 2) SlotN = 0; }
        else
        {
            bool strat = kind >= 3 && kind != 4;
            float baseA = day ? 0.95f : 0.85f;
            long nowC = Motion.Now;
            for (int i = 0; i < nCloud; i++)
            {
                bool cir = !strat && (kind == 0 || (kind == 1 && i % 3 == 0));                                                                      // langit cerah: awan tinggi berserat (cirrus)
                int tn = cir ? (day ? 0 : 4) : tone;
                float depth = cir ? 0.50f : (i % 3) switch { 0 => 0.62f, 1 => 0.85f, _ => 1.12f };                                                  // jauh: kecil + lambat + pudar
                float wd = cir ? w * (0.85f + 0.40f * Hash(i + CloudSeed * 7, 5)) : w * (0.72f + 0.55f * Hash(i + CloudSeed * 7, 5)) * depth * (strat ? 1.35f : 1f);
                float span = w + wd * 1.1f;
                float speed = (2.2f + 4.8f * Hash(i + CloudSeed * 7, 6)) * depth * s * (cir ? 0.55f : 1f);
                float x = b.X - wd * 0.55f + (float)((Hash(i + CloudSeed * 7, 7) * (double)span + tsd * speed) % span);
                float y = cir ? b.Y + h * (0.00f + 0.20f * Hash(i + CloudSeed * 7, 8)) : b.Y + h * (-0.02f + 0.40f * Hash(i + CloudSeed * 7, 8)) * (strat ? 0.85f : 1f) + MathF.Sin(ts * 0.18f + i * 2.1f) * 1.5f * s;
                int variant = cir ? 8 + (i * 3 + CloudSeed) % 4 : (i * 5 + 1 + CloudSeed) % Shapes;
                int sig = tn * 16 + variant;
                if (CloudSettled == 1) { SlotSig[i] = sig; SlotAt[i] = nowC - 5000; }
                else if (CloudSettled == 0 && (i >= SlotN || SlotSig[i] != sig)) { SlotSig[i] = sig; SlotAt[i] = nowC + i * 90; }                                                // awan baru (jumlah bertambah / jenis berganti): muncul bergiliran
                float born = CloudSettled != 0 ? 1f : Ss(0f, 1f, (nowC - SlotAt[i]) / 1100f);                                                                                // fade-in awan baru
                float edge = Ss(b.X - wd * 0.55f, b.X + wd * 0.05f, x) * (1f - Ss(b.X + w - wd * 0.50f, b.X + w + wd * 0.10f, x));                 // masuk / keluar tepi kartu memudar
                float al = Math.Min(1f, baseA * (0.76f + 0.24f * depth)) * a * born * edge * (cir ? 0.80f : 1f);
                float br = wd * 0.012f * MathF.Sin(ts * 0.23f + i * 1.7f);                                                                           // mengembang / mengempis sangat pelan
                CI[i] = new CloudInst { X = x - br * 0.5f + CloudShift * depth, Y = y - CloudLift * depth, Wd = wd + br, A = al, Depth = depth, Variant = variant, Tone = tn };
                if (kind <= 1 && a > 0.01f)                                                                                                         // peredupan matahari / bulan saat awan lewat di depannya
                {
                    float ht = wd * CloudH / CloudW, u = (arcX - x) / wd, v = (arcY - y) / ht;
                    float r = MathF.Sqrt(((u - 0.5f) / 0.5f) * ((u - 0.5f) / 0.5f) + ((v - 0.58f) / 0.42f) * ((v - 0.58f) / 0.42f));
                    sunVis *= 1f - 0.62f * (1f - Ss(0.35f, 1.0f, r)) * Math.Clamp(al / a, 0f, 1f) * (cir ? 0.45f : 1f);
                }
            }
            if (CloudSettled != 2) SlotN = nCloud;
        }
        float sa = a * (0.38f + 0.62f * Math.Clamp(sunVis, 0f, 1f));

        if (back && kind <= 1)
        {
            float gx = arcX, gy = arcY;
            const float pulse = 1f;
            if (day)                                                                 // matahari lembut: cahaya keemasan + cakram bergradasi (sama dengan gambar di pil), tanpa berkas sinar
            {
                var gold = Rgb(0xFFCD60);
                bool hot = kind == 0;
                if (hot)                                                             // cerah penuh terasa panas: semburat hangat dari atas, cahaya oranye lebar, cahaya halus
                {
                    var wr = new RectangleF(b.X, b.Y, w, h * 0.9f);
                    using (var wb = new LinearGradientBrush(wr, A(Rgb(0xFFA040), a * 0.26f), A(Rgb(0xFFA040), 0f), 90f))
                    {
                        wb.Blend = new Blend { Positions = new[] { 0f, 0.2f, 0.4f, 0.6f, 0.8f, 1f }, Factors = new[] { 0f, 0.104f, 0.352f, 0.648f, 0.896f, 1f } };
                        g.FillRectangle(wb, wr);
                    }
                    Glow(g, gx, gy, w * 0.80f * pulse, Rgb(0xFF8A30), 0.32f, sa);
                }
                Glow(g, gx, gy, w * 0.50f * pulse, hot ? Rgb(0xFFB040) : gold, kind == 0 ? 0.50f : 0.26f, sa);
                Glow(g, gx, gy, w * 0.20f * pulse, Rgb(0xFFE9A8), kind == 0 ? 0.65f : 0.36f, sa);
                g.Flush(FlushIntention.Sync);
                SkyFx.Sun(T.Px, T.W, T.H, gx * q, gy * q, w * 0.046f * q, sa);
            }
            else                                                                     // bulan: bola bertekstur dengan fase hari ini
            {
                float ph = SkyFx.MoonPhase((DateTime.UtcNow - new DateTime(2000, 1, 6, 18, 14, 0)).TotalDays), full = 1f - Math.Abs(ph - 0.5f) * 2f;
                Glow(g, gx, gy + h * 0.05f, w * 0.40f, Rgb(0x96ACFF), 0.14f + 0.22f * full, sa);
                g.Flush(FlushIntention.Sync);
                if (kind == 0) SkyFx.MilkyWay(T.Px, T.W, T.H, q, s);
                SkyFx.Moon(T.Px, T.W, T.H, gx * q, (gy + h * 0.05f) * q, w * 0.066f * q, ph, Math.Min(1f, sa * 1.1f));
            }
        }

        if (mid && !day && kind <= 1) SkyFx.Stars(T.Px, T.W, T.H, w, h, q, s, tsd, kind == 0 ? 150 : 70, arcX, arcY + h * 0.05f, w * 0.072f);

        // awan: digambar di atas matahari / bintang; parameternya sudah dihitung di atas (nCloud, CI[])
        if (mid && nCloud > 0)
        {
            float twC = Math.Max(dusk, dawn);
            bool flip = arcX < b.X + w * 0.5f;                                      // sprite disinari dari kanan: dibalik bila matahari / bulan di sisi kiri
            for (int pass = 0; pass < 3; pass++)                                    // dari lapisan jauh ke dekat, supaya awan dekat menutupi yang jauh
            {
                if (pass == 2 && kind == 8) Lightning(T, w, h, s, t, nCloud);       // di antara awan: yang di belakang menyala, yang di depan jadi siluet
                for (int i = pass; i < nCloud; i += 3)
                {
                    var ci = CI[i];
                    if (ci.A <= 0.004f) continue;
                    float hz = (1f - Math.Clamp(ci.Depth / 1.12f, 0f, 1f)) * 0.40f * (ci.Variant >= 8 ? 0.6f : 1f);                                       // jauh: condong ke warna udara (perspektif udara)
                    float du = twC * 0.32f;                                                                                                              // senja / fajar: condong jingga-ungu
                    float tm = hz + du - hz * du;
                    Color tc = tm < 0.002f ? Color.White : Color.FromArgb(255, (int)((hzC.R * hz + duC.R * du) / (hz + du)), (int)((hzC.G * hz + duC.G * du) / (hz + du)), (int)((hzC.B * hz + duC.B * du) / (hz + du)));
                    DrawCloud(ci.Tone, ci.Variant, ci.X, ci.Y, ci.Wd, ci.A, tc, tm, flip);
                }
            }
        }

        if (mid) _shadeLeft = nCloud > 0 && day && (tone == 0 || tone == 6);

        if (mid)
        {
            float dens = rainMm <= 0f ? 1f : Math.Clamp(0.55f + rainMm / 5f, 0.55f, 1.5f);               // makin deras makin rapat
            if (kind == 4) SkyFx.Fog(T.Px, T.W, T.H, w, h, q, s, tsd, 0.85f, -0.25f, day ? 206 : 120, day ? 214 : 130, day ? 224 : 150);
            if (kind == 6 || kind == 8) SkyFx.Fog(T.Px, T.W, T.H, w, h, q, s, tsd, 0.42f * Math.Min(1.2f, dens), 0.55f, day ? 165 : 82, day ? 182 : 94, day ? 205 : 118);      // uap air dekat tanah
            if (kind == 5 || kind == 6 || kind == 8) SkyFx.Rain(T.Px, T.W, T.H, w, h, q, s, tsd, kind, dens);
            if (kind == 7) SkyFx.Snow(T.Px, T.W, T.H, w, h, q, s, tsd);
        }
        g.SmoothingMode = sm;
    }

    /// <summary>Warna indikator indeks kualitas udara (US AQI).</summary>
    public static Color AqiColor(int aqi) =>
        aqi <= 50 ? Rgb(0x4CD964) : aqi <= 100 ? Rgb(0xFFD60A) : aqi <= 150 ? Rgb(0xFF9F0A) : aqi <= 200 ? Rgb(0xFF453A) : aqi <= 300 ? Rgb(0xBF5AF2) : Rgb(0x9E2B3A);
}
