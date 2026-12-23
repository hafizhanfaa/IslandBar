using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using IslandBar.Services;

namespace IslandBar;

/// <summary>
/// Halaman cuaca bisa digulir ke bawah: kartu kualitas udara, UV, matahari, angin, hujan, kelembapan, jarak pandang, tekanan, bulan, saran hari ini, dan satu kalimat acak yang selaras.
/// Kartu dirender sekali ke satu gambar per wilayah, lalu hanya digeser. Baris nama wilayah tetap di atas.
/// </summary>
public sealed partial class LyricsPopup
{
    const float VHead = 44f, DetTop = WxOnlyH;                    // dip: baris tetap, awal kartu
    float _vScr, _vScrT;                              // posisi gulir ke bawah dan targetnya
    bool Scrolled => _vScr > 0.5f;
    float VMaxNow() => WxD() is { } d ? Math.Max(0f, Detail(d).Height / _s) : 0f;      // batas gulir mengikuti tinggi isi (jumlah saran dan panjang kalimat berbeda-beda)

    // Satu gerakan jari = satu arah. Tanpa ini, gulir ke bawah yang sedikit miring ikut menggeser wilayah / grafik ke samping.
    int _axis; float _axH, _axV; long _axAt;
    bool WheelAxis(int axis, int delta)               // 1 = mendatar, 2 = tegak
    {
        long now = Motion.Now;
        if (now - _axAt > 130) { _axis = 0; _axH = _axV = 0f; }
        _axAt = now;
        if (axis == 1) _axH += Math.Abs(delta); else _axV += Math.Abs(delta);
        if (_axis == 0 && _axH + _axV >= 12f) _axis = _axH > _axV ? 1 : 2;
        return _axis == 0 || _axis == axis;
    }

    void ScrollPage(int delta)
    {
        if (_slOld != null || _wxOld != null || WxD() == null || !WheelAxis(2, delta)) return;
        _vScrT = Math.Clamp(_vScrT - delta / 120f * 90f, 0f, VMaxNow());
        StartAnim();
    }

    /// <summary>Tinggi kursor dalam koordinat halaman (sudah dihitung gulirnya); -1 bila di baris tetap saat halaman digulir.</summary>
    float PageY(Point p)
    {
        float y = (p.Y - _mx) / _s;
        if (!Scrolled) return y;
        return y < VHead ? -1f : y + _vScr;
    }

    //  Gambar kartu, disimpan per wilayah
    sealed class DetShot { public Bitmap Bmp = null!; public WxData D = null!; public float S; public int Key; }
    readonly List<DetShot> _det = new();

    Bitmap Detail(WxData d)
    {
        int key = Settings.TempUnit | Settings.Lang << 2 | (int)(DateTime.Now.TimeOfDay.TotalMinutes / 10) << 4 | DateTime.Today.DayOfYear << 12;
        var hit = _det.Find(x => ReferenceEquals(x.D, d) && x.S == _s && x.Key == key && x.Bmp.Width == _bw);
        if (hit != null) return hit.Bmp;
        _det.RemoveAll(x => { if (!ReferenceEquals(x.D, d)) return false; x.Bmp.Dispose(); return true; });
        while (_det.Count >= 3) { _det[0].Bmp.Dispose(); _det.RemoveAt(0); }
        var plan = PlanDetail(d);
        var b = new Bitmap(_bw, (int)Math.Ceiling(plan.Height * _s), PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(b))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.HighQuality; g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            DrawDetail(new Pad2(g, _s), d, plan);
        }
        _det.Add(new DetShot { Bmp = b, D = d, S = _s, Key = key });
        return b;
    }

    void ClearDetail()
    {
        foreach (var x in _det) x.Bmp.Dispose();
        _det.Clear();
        _scrG?.Dispose(); _scrG = null;
        _scrBmp?.Dispose(); _scrBmp = null;
    }

    //  Halaman yang sedang digulir: baris nama tetap, isi + kartu bergeser di bawahnya dan memudar di tepi atas
    Bitmap? _scrBmp; Graphics? _scrG; byte[]? _scrRow;
    void DrawScrolled(Graphics g, Bitmap page, WxData d, float s)
    {
        int hd = (int)Math.Round(VHead * s), ch = _bh - hd, o = (int)Math.Round(_vScr * s), top = (int)Math.Round(DetTop * s);
        if (_scrBmp == null || _scrBmp.Width != _bw || _scrBmp.Height != ch)
        {
            _scrG?.Dispose(); _scrBmp?.Dispose();
            _scrBmp = new Bitmap(_bw, ch, PixelFormat.Format32bppPArgb);
            _scrG = Graphics.FromImage(_scrBmp);
        }
        var c = _scrG!;
        c.ResetTransform();
        c.CompositingMode = CompositingMode.SourceCopy; c.Clear(Color.Transparent); c.CompositingMode = CompositingMode.SourceOver;
        c.InterpolationMode = InterpolationMode.NearestNeighbor; c.PixelOffsetMode = PixelOffsetMode.None;
        int left = _bh - hd - o;                                                 // bagian halaman utama yang masih terlihat
        if (left > 0)
        {
            c.DrawImage(page, new Rectangle(0, 0, _bw, left), _mx, _mx + hd + o, _bw, left, GraphicsUnit.Pixel);
            if (_wxHourly) { c.TranslateTransform(0, -hd - o); DrawHourlyView(c, s, d); c.ResetTransform(); }
        }
        var det = Detail(d);
        int dy = top - hd - o, sy = Math.Max(0, -dy), y0 = Math.Max(0, dy), dh = Math.Min(det.Height - sy, ch - y0);
        if (dh > 0) c.DrawImage(det, new Rectangle(0, y0, _bw, dh), 0, sy, _bw, dh, GraphicsUnit.Pixel);
        c.Flush(FlushIntention.Sync);
        FadeTop(_scrBmp, Math.Min(o, (int)(16 * s)), ref _scrRow);

        var gs = g.Save();
        using (var card = RoundRect(new RectangleF(_mx, _mx, _bw, _bh), Radius * s)) g.SetClip(card, CombineMode.Intersect);
        g.InterpolationMode = InterpolationMode.NearestNeighbor; g.PixelOffsetMode = PixelOffsetMode.None;
        g.DrawImage(page, new Rectangle(_mx, _mx, _bw, hd), _mx, _mx, _bw, hd, GraphicsUnit.Pixel);
        g.DrawImage(_scrBmp, new Rectangle(_mx, _mx + hd, _bw, ch), 0, 0, _bw, ch, GraphicsUnit.Pixel);
        g.Restore(gs);
        DrawScrollChrome(g, d, s);
    }

    //  Suhu ringkas dan penanda gulir: muncul / hilang berbasis waktu, jadi tetap halus secepat apa pun halaman digulir
    float _mini, _sbAmt; bool _miniOn; double _chromeT;
    bool TickChrome()                                 // true = masih bergerak
    {
        double now = Motion.NowF; float dt = (float)Math.Clamp(now - _chromeT, 0.0, 34.0);
        _chromeT = now;
        if (_slOld != null) return false;             // selama ganti wilayah nilainya ditahan, sama dengan yang tergambar di halaman yang meluncur
        _miniOn = _miniOn ? _vScr > 70f : _vScr > 88f;      // jarak antara muncul dan hilang supaya tidak berkedip di batasnya
        float mt = _miniOn ? 1f : 0f, bt = _vScrT > 0.5f ? 1f : 0f;                   // penanda gulir mulai memudar begitu halaman menuju paling atas
        float m0 = _mini, b0 = _sbAmt;
        _mini = _mini < mt ? Math.Min(mt, _mini + dt / 260f) : Math.Max(mt, _mini - dt / 220f);
        _sbAmt = _sbAmt < bt ? Math.Min(bt, _sbAmt + dt / 200f) : Math.Max(bt, _sbAmt - dt / 450f);
        return _mini != m0 || _sbAmt != b0;           // termasuk langkah terakhir, supaya bingkai penutupnya ikut digambar
    }
    void ResetScroll() { _vScr = _vScrT = _mini = _sbAmt = 0f; _miniOn = false; }

    void DrawScrollChrome(Graphics g, WxData d, float s)
    {
        if (_mini <= 0f && _sbAmt <= 0f) return;
        var gs = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        float a = Motion.Smooth(_mini);
        if (a > 0.01f && g.MeasureString(d.Place, Ui.F(15f * s, true), 1000, StringFormat.GenericTypographic).Width < (W - 150) * s)
        {
            g.TextRenderingHint = TextRenderingHint.AntiAlias;                   // tanpa pembulatan ke piksel, supaya geraknya tidak tersendat
            using var tb = new SolidBrush(Color.FromArgb((int)(255 * a), 255, 255, 255));
            g.DrawString(DegS(d.Temp), Ui.F(15f * s, true), tb, new RectangleF(_mx + (W - 120) * s, _mx + (14f + 7f * (1f - a)) * s, 76 * s, 22 * s), _fmtR);
        }
        float ba = Motion.Smooth(_sbAmt);
        if (ba > 0.01f)
        {
            float vm = Math.Max(1f, Detail(d).Height / s), bh = WxOnlyH * WxOnlyH / (WxOnlyH + vm) * 0.8f, by = VHead + 6f + (WxOnlyH - VHead - 18f - bh) * Math.Min(1f, _vScr / vm);
            using var sb = new SolidBrush(Color.FromArgb((int)(90 * ba), 255, 255, 255));
            using var sp = RoundRect(new RectangleF(_mx + (W - 6) * s, _mx + by * s, 3 * s, bh * s), 1.5f * s);
            g.FillPath(sb, sp);
        }
        g.Restore(gs);
    }

    static void FadeTop(Bitmap bmp, int fade, ref byte[]? row)
    {
        if (fade <= 0) return;
        int w = bmp.Width;
        if (row == null || row.Length != w * 4) row = new byte[w * 4];
        var bd = bmp.LockBits(new Rectangle(0, 0, w, Math.Min(fade, bmp.Height)), ImageLockMode.ReadWrite, PixelFormat.Format32bppPArgb);
        try
        {
            for (int i = 0; i < bd.Height; i++) { float t = (i + 0.5f) / fade; ScaleRow(bd, i, (int)(t * t * (3f - 2f * t) * 256f), row); }
        }
        finally { bmp.UnlockBits(bd); }
    }

    //  Segarkan: ketuk wilayah yang sedang aktif di layar Kelola wilayah
    // Kurva (0.36, 0.14, 0.2, 1): berangkat lembut, lalu mendarat panjang
    const float PickMs = 620f;
    float _pkFrom, _pkTo, _pkEl, _uiA = 1f;           // _uiA: titik wilayah dan ajakan gulir, memudar selama layar kelola terbuka
    static float SheetEase(float x)
    {
        if (x <= 0f) return 0f;
        if (x >= 1f) return 1f;
        float lo = 0f, hi = 1f, t = x;
        for (int i = 0; i < 20; i++)
        {
            float u = 1f - t, v = 3f * u * u * t * 0.36f + 3f * u * t * t * 0.2f + t * t * t;
            if (v < x) lo = t; else hi = t;
            t = (lo + hi) * 0.5f;
        }
        float w = 1f - t;
        return 3f * w * w * t * 0.14f + 3f * w * t * t + t * t * t;
    }

    bool _mgRefresh; int _rfState, _rfSeq; double _rfAt, _rfT; float _rfA = 1f; string _rfShown = "", _rfKey = "";      // _rfState: 0 tidak ada, 1 memuat, 2 berhasil, 3 gagal
    void StartRefresh()
    {
        if (!_mgRefresh) return;
        _mgRefresh = false;
        if (!Settings.WeatherBar) return;
        _rfState = 1; _rfSeq = WeatherService.Loads; _rfAt = Motion.NowF; _rfKey = Settings.WeatherCity;
        WeatherService.RefreshNow();
        StartAnim();
    }
    void RefreshDone()
    {
        if (_rfState != 1 || WeatherService.Loads == _rfSeq) return;
        _rfState = WeatherService.LastOk ? 2 : 3; _rfAt = Motion.NowF;
        StartAnim();
    }
    bool TickRefresh()                                // tulisan status berganti dengan memudar keluar lalu masuk
    {
        double now = Motion.NowF; float dt = (float)Math.Clamp(now - _rfT, 0.0, 34.0);
        _rfT = now;
        if (_rfState == 1 && (_rfKey != Settings.WeatherCity || now - _rfAt > 60000.0) || _rfState >= 2 && now - _rfAt > 2200.0) _rfState = 0;
        string want = _rfState switch { 3 => Tr.T("Gagal memperbarui. Cek internet.", "Couldn't update. Check your internet."), _ => "" };
        float ut = _pick || _pickAmt > 0.01f ? 0f : 1f, u0 = _uiA;
        _uiA = _uiA > ut ? Math.Max(ut, _uiA - dt / 120f) : Math.Min(ut, _uiA + dt / 280f);
        bool sky = _skyOld != null || _uiA != u0;
        if (want != _rfShown)
        {
            _rfA -= dt / 160f;
            if (_rfA <= 0f) { _rfA = 0f; _rfShown = want; }
            return true;
        }
        if (_rfA < 1f) { _rfA = Math.Min(1f, _rfA + dt / 220f); return true; }
        return sky || _rfState >= 2 || _pgPrev != null;
    }

    //  Data baru untuk wilayah yang sama: langit dan awan lama memudar ke yang baru
    const double SkyFadeMs = 800.0;
    Bitmap? _skyOld; double _skyT0;
    void KeepOldSky(WeatherArt.SkyLayer lay, WxData? d, int w, int h)
    {
        if (_skyOld != null && (Motion.NowF - _skyT0 >= SkyFadeMs || _slOld != null || _pick)) { _skyOld.Dispose(); _skyOld = null; }
        if (lay.Bmp == null || lay.Tag is not WxData o || d == null || ReferenceEquals(o, d) || lay.Bmp.Width != w || lay.Bmp.Height != h) return;
        if (_slOld != null || _layQ != 1f || _pick || _openState != 0 || !string.Equals(o.Place, d.Place, StringComparison.OrdinalIgnoreCase)) return;
        _skyOld?.Dispose();
        _skyOld = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
        using (var c = Graphics.FromImage(_skyOld)) { c.CompositingMode = CompositingMode.SourceCopy; c.InterpolationMode = InterpolationMode.NearestNeighbor; c.PixelOffsetMode = PixelOffsetMode.Half; c.DrawImage(lay.Bmp, new Rectangle(0, 0, w, h), 0, 0, w, h, GraphicsUnit.Pixel); }
        _skyT0 = Motion.NowF;
    }

    //  Data baru untuk wilayah yang sama: halaman lama melebur ke yang baru, angkanya tidak langsung berganti
    Bitmap? _pgPrev, _pgMix; double _pgT0; int[]? _pgA, _pgB;
    void KeepOldPage(WxData d, float s, int day)
    {
        bool ok = _wxPg != null && _wxPgD != null && !ReferenceEquals(_wxPgD, d) && _wxPgW == _w && _wxPgH == _h && _wxPgS == s && _wxPgU == WxKey() && _wxPgDay == day
            && string.Equals(_wxPgD.Place, d.Place, StringComparison.OrdinalIgnoreCase) && _openState == 0 && !_pick && _pickAmt <= 0.01f && !Scrolled && _slOld == null && _wxOld == null;
        FreePageFade();
        if (!ok) return;
        _pgPrev = _wxPg; _wxPg = null; _pgT0 = 0.0;
        StartAnim();
    }
    void FreePageFade()
    {
        _pgPrev?.Dispose(); _pgPrev = null;
        _pgMix?.Dispose(); _pgMix = null;
    }
    void FreeRefreshFx() { FreePageFade(); _skyOld?.Dispose(); _skyOld = null; _uiA = 1f; }
    Bitmap? MixedPage()                               // campuran per piksel: bagian yang sama tidak meredup di tengah peralihan
    {
        if (_pgPrev == null || _wxPg == null) return null;
        if (_pgT0 == 0.0) _pgT0 = Motion.NowF;
        float t = (float)((Motion.NowF - _pgT0) / 450.0);
        if (t >= 1f || _pgPrev.Width != _wxPg.Width || _pgPrev.Height != _wxPg.Height) { FreePageFade(); return null; }
        int w = _wxPg.Width, h = _wxPg.Height; uint f = (uint)(Motion.Smooth(t) * 256f), r = 256u - f;
        _pgMix ??= new Bitmap(w, h, PixelFormat.Format32bppPArgb);
        if (_pgA == null || _pgA.Length != w) { _pgA = new int[w]; _pgB = new int[w]; }
        var rc = new Rectangle(0, 0, w, h);
        var a = _pgPrev.LockBits(rc, ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
        var b = _wxPg.LockBits(rc, ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
        var m = _pgMix.LockBits(rc, ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
        try
        {
            int[] pa = _pgA, pb = _pgB!;
            for (int y = 0; y < h; y++)
            {
                System.Runtime.InteropServices.Marshal.Copy(a.Scan0 + y * a.Stride, pa, 0, w);
                System.Runtime.InteropServices.Marshal.Copy(b.Scan0 + y * b.Stride, pb, 0, w);
                for (int x = 0; x < w; x++)
                {
                    uint p = unchecked((uint)pa[x]), q = unchecked((uint)pb[x]);
                    if (p == q) continue;
                    pa[x] = unchecked((int)((((p & 0xFF00FFu) * r + (q & 0xFF00FFu) * f) >> 8 & 0xFF00FFu) | (((p >> 8 & 0xFF00FFu) * r + (q >> 8 & 0xFF00FFu) * f) & 0xFF00FF00u)));
                }
                System.Runtime.InteropServices.Marshal.Copy(pa, 0, m.Scan0 + y * m.Stride, w);
            }
        }
        finally { _pgPrev.UnlockBits(a); _wxPg.UnlockBits(b); _pgMix.UnlockBits(m); }
        return _pgMix;
    }

    // Ajakan menggulir di tepi bawah, memudar begitu halaman digeser
    void DrawScrollHint(Graphics g, float s)
    {
        if (_vScr > 36f || _edit || WxD() == null) return;
        int a = (int)(150 * (1f - _vScr / 36f) * Motion.Smooth(_rfA) * Motion.Smooth(_uiA));
        if (a <= 0) return;
        using var b = new SolidBrush(Color.FromArgb(a, 255, 255, 255));
        bool hint = _rfShown.Length == 0;                                        // sedang menyegarkan: tempat ini dipakai untuk statusnya
        string t = hint ? Tr.T("Gulir ke bawah untuk detail", "Scroll down for details") : _rfShown;
        var f = Ui.F(10.5f * s);
        float w = g.MeasureString(t, f, 1000, StringFormat.GenericTypographic).Width, x = _mx + (W * s - w - (hint ? 14 * s : 0f)) / 2f, y = _mx + (WxOnlyH - 21f) * s, cx = x + w + 11 * s, cy = y + 8 * s;
        g.DrawString(t, f, b, new RectangleF(x - 2 * s, y, w + 8 * s, 16 * s), _fmtL);
        if (!hint) return;
        var sm = g.SmoothingMode; g.SmoothingMode = SmoothingMode.AntiAlias;
        using var p = new Pen(Color.FromArgb(a, 255, 255, 255), Math.Max(1.2f, 1.4f * s)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        g.DrawLines(p, new[] { new PointF(cx - 3.5f * s, cy - 1.5f * s), new PointF(cx, cy + 2f * s), new PointF(cx + 3.5f * s, cy - 1.5f * s) });
        g.SmoothingMode = sm;
    }

    //  Alat gambar kecil dalam satuan dip
    sealed class Pad2
    {
        public readonly Graphics G; public readonly float S;
        public Pad2(Graphics g, float s) { G = g; S = s; }

        public void Text(string t, float x, float y, float w, float px, bool bold, int alpha, StringAlignment al = StringAlignment.Near)
        {
            using var b = new SolidBrush(Color.FromArgb(alpha, 255, 255, 255));
            using var f = new StringFormat(StringFormat.GenericTypographic) { Alignment = al, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
            G.DrawString(t, Ui.F(px * S, bold), b, new RectangleF(x * S, y * S, w * S, (px + 7f) * S), f);
        }
        public void Wrap(string t, float x, float y, float w, float h, float px, int alpha)
        {
            using var b = new SolidBrush(Color.FromArgb(alpha, 255, 255, 255));
            using var f = new StringFormat(StringFormat.GenericTypographic) { LineAlignment = StringAlignment.Far, Trimming = StringTrimming.EllipsisWord };
            G.DrawString(t, Ui.F(px * S), b, new RectangleF(x * S, y * S, w * S, h * S), f);
        }
        // Teks yang membungkus; High = tingginya
        static StringFormat FlowFmt() => new(StringFormat.GenericTypographic) { Trimming = StringTrimming.None };
        public float High(string t, float w, float px, bool bold)
        {
            using var f = FlowFmt();
            return (float)Math.Ceiling(G.MeasureString(t, Ui.F(px * S, bold), new SizeF(w * S, 4000f), f).Height) / S;
        }
        public void Flow(string t, float x, float y, float w, float h, float px, bool bold, int alpha, StringAlignment al = StringAlignment.Near)
        {
            using var b = new SolidBrush(Color.FromArgb(alpha, 255, 255, 255));
            using var f = FlowFmt();
            f.Alignment = al;
            G.DrawString(t, Ui.F(px * S, bold), b, new RectangleF(x * S, y * S, w * S, (h + 2f) * S), f);
        }
        // Ikon garis / isi sederhana, putih; z = ukuran
        public void Glyph(int id, float cx, float cy, float z, int alpha)
        {
            var c = Color.FromArgb(alpha, 255, 255, 255);
            float k = z * S / 20f, ox = cx * S, oy = cy * S;
            using var b = new SolidBrush(c);
            using var p = new Pen(c, 2f * k) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            PointF P(float x, float y) => new(ox + x * k, oy + y * k);
            using var gp = new GraphicsPath();
            switch (id)
            {
                case 0:                                                           // payung
                    gp.AddArc(ox - 10 * k, oy - 9 * k, 20 * k, 20 * k, 180, 180); gp.CloseFigure(); G.FillPath(b, gp);
                    G.DrawLines(p, new[] { P(0, 1), P(0, 6.5f) }); G.DrawArc(p, ox, oy + 4 * k, 5 * k, 5 * k, 0, 180);
                    break;
                case 1:                                                           // matahari
                    G.FillEllipse(b, ox - 4.4f * k, oy - 4.4f * k, 8.8f * k, 8.8f * k);
                    for (int i = 0; i < 8; i++) { float a = i * MathF.PI / 4f, u = MathF.Cos(a), v = MathF.Sin(a); G.DrawLine(p, P(u * 7.3f, v * 7.3f), P(u * 9.4f, v * 9.4f)); }
                    break;
                case 2:                                                           // tetes air
                    gp.AddBezier(P(0, -9), P(3, -4), P(6.6f, -0.5f), P(6.6f, 3)); gp.AddBezier(P(6.6f, 3), P(6.6f, 11), P(-6.6f, 11), P(-6.6f, 3)); gp.AddBezier(P(-6.6f, 3), P(-6.6f, -0.5f), P(-3, -4), P(0, -9));
                    G.FillPath(b, gp);
                    break;
                case 3:                                                           // masker
                    gp.AddBezier(P(-7.5f, -4), P(-3, -6), P(3, -6), P(7.5f, -4)); gp.AddBezier(P(7.5f, -4), P(7.5f, 7.5f), P(-7.5f, 7.5f), P(-7.5f, -4)); gp.CloseFigure(); G.FillPath(b, gp);
                    p.Width = 1.4f * k; G.DrawBezier(p, P(-7.2f, -3), P(-11.5f, -3), P(-10.5f, 3), P(-5.8f, 2.6f)); G.DrawBezier(p, P(7.2f, -3), P(11.5f, -3), P(10.5f, 3), P(5.8f, 2.6f));
                    break;
                case 4:                                                           // petir
                    G.FillPolygon(b, new[] { P(2, -10), P(-6, 1.5f), P(-0.8f, 1.5f), P(-2.5f, 10), P(6, -2.5f), P(0.8f, -2.5f) });
                    break;
                case 5: case 11: case 12:                                         // baju / jaket
                    gp.AddLines(new[] { P(-3.4f, -8), P(-9.5f, -4.5f), P(-7.2f, 0), P(-5, -1), P(-5, 8), P(5, 8), P(5, -1), P(7.2f, 0), P(9.5f, -4.5f), P(3.4f, -8) });
                    gp.AddBezier(P(3.4f, -8), P(2, -5), P(-2, -5), P(-3.4f, -8)); gp.CloseFigure(); G.FillPath(b, gp);
                    if (id == 12) { using var z1 = new Pen(Color.FromArgb(alpha, 60, 74, 100), 1.4f * k); G.DrawLine(z1, P(0, -5), P(0, 8)); }
                    break;
                case 6:                                                           // angin
                    G.DrawLine(p, P(-9, -2.5f), P(3, -2.5f)); G.DrawArc(p, ox, oy - 8.5f * k, 6 * k, 6 * k, 90, -230);
                    G.DrawLine(p, P(-9, 1.8f), P(6, 1.8f)); G.DrawArc(p, ox + 3.2f * k, oy + 1.8f * k, 5.6f * k, 5.6f * k, -90, 230);
                    G.DrawLine(p, P(-6, 6), P(0, 6));
                    break;
                case 7:                                                           // lampu depan
                    gp.AddArc(ox - 9 * k, oy - 7 * k, 14 * k, 14 * k, 90, 180); gp.CloseFigure(); G.FillPath(b, gp);
                    for (int i = -1; i <= 1; i++) G.DrawLine(p, P(1.5f, i * 4.6f), P(9, i * 4.6f + 1.6f));
                    break;
                case 8:                                                           // jendela
                    using (var wp = RoundRect(new RectangleF(ox - 7.5f * k, oy - 8.5f * k, 15 * k, 17 * k), 2.4f * k)) G.DrawPath(p, wp);
                    G.DrawLine(p, P(0, -8), P(0, 8)); G.DrawLine(p, P(-7, 0), P(7, 0));
                    break;
                case 9:                                                           // bintang
                    {
                        var st = new PointF[10];
                        for (int i = 0; i < 10; i++) { float a = -MathF.PI / 2f + i * MathF.PI / 5f, q = i % 2 == 0 ? 9.5f : 4.2f; st[i] = P(MathF.Cos(a) * q, MathF.Sin(a) * q); }
                        G.FillPolygon(b, st);
                    }
                    break;
                default:                                                          // hati: kegiatan santai
                    gp.AddBezier(P(0, 8.5f), P(-14, -1), P(-7, -11.5f), P(0, -4.5f)); gp.AddBezier(P(0, -4.5f), P(7, -11.5f), P(14, -1), P(0, 8.5f)); G.FillPath(b, gp);
                    break;
            }
        }
        public void Big(string t, float x, float y, float w)
        {
            using var b = new SolidBrush(Color.White);
            using var f = new StringFormat(StringFormat.GenericTypographic) { LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap };
            G.DrawString(t, TempFont.Get(26f * S), b, new RectangleF(x * S, y * S, w * S, 32 * S), f);
        }
        public float Width(string t, float px, bool bold) => G.MeasureString(t, Ui.F(px * S, bold), 2000, StringFormat.GenericTypographic).Width / S;
        public void Round(float x, float y, float w, float h, float r, Color c)
        {
            using var b = new SolidBrush(c);
            using var p = RoundRect(new RectangleF(x * S, y * S, w * S, h * S), r * S);
            G.FillPath(b, p);
        }
        public void Dot(float x, float y, float r, Color c) { using var b = new SolidBrush(c); G.FillEllipse(b, (x - r) * S, (y - r) * S, 2 * r * S, 2 * r * S); }
        public void Line(float x0, float y0, float x1, float y1, float w, Color c)
        {
            using var p = new Pen(c, w * S) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            G.DrawLine(p, x0 * S, y0 * S, x1 * S, y1 * S);
        }
        public void Card(float x, float y, float w, float h, string title, RectangleF[]? holes = null, float hr = 0f)
        {
            using (var b = new SolidBrush(Color.FromArgb(92, 12, 22, 44)))
            using (var p = RoundRect(new RectangleF(x * S, y * S, w * S, h * S), 12 * S))
            {
                p.FillMode = FillMode.Alternate;                                  // holes = bagian yang tidak ikut digelapkan
                if (holes != null)
                    foreach (var o in holes) using (var hp = RoundRect(new RectangleF(o.X * S, o.Y * S, o.Width * S, o.Height * S), hr * S)) p.AddPath(hp, false);
                G.FillPath(b, p);
            }
            using (var p = RoundRect(new RectangleF(x * S + 0.5f, y * S + 0.5f, w * S - 1f, h * S - 1f), 12 * S))
            using (var e = new Pen(Color.FromArgb(30, 255, 255, 255), Math.Max(1f, S))) G.DrawPath(e, p);
            Text(title, x + 14, y + 9, w - 28, 11.5f, true, 190);
        }
        // Pita warna bertahap + penanda; stops = posisi 0..1 menaik
        public void Scale(float x, float y, float w, float v, float[] stops, Color[] cols)
        {
            using (var b = new LinearGradientBrush(new RectangleF((x - 1) * S, y * S, (w + 2) * S, 6 * S), Color.White, Color.White, 0f) { InterpolationColors = new ColorBlend { Positions = stops, Colors = cols } })
            using (var p = RoundRect(new RectangleF(x * S, y * S, w * S, 5 * S), 2.5f * S)) G.FillPath(b, p);
            float mx = x + 3f + (w - 6f) * Math.Clamp(v, 0f, 1f);
            Dot(mx, y + 2.5f, 5.2f, Color.FromArgb(150, 10, 18, 36));
            Dot(mx, y + 2.5f, 3.9f, Color.White);
        }
    }

    // Tips: dipilih acak tiap popup dibuka, tidak sama dengan yang terakhir tampil
    int _tipSeed; string _tipNow = "", _tipPrev = "";
    void NewTip() { _tipSeed = Random.Shared.Next(1 << 20); _tipPrev = _tipNow; }

    // Kalimat dipilih dari topik yang sama dengan kartu saran, jadi keduanya selalu selaras
    string PickTip(WxData w, List<WxHour> nx, List<Tip> adv)
    {
        List<string> l = new(), any = new();
        void A(bool on, int topic, string id, string en)
        {
            if (!on) return;
            any.Add(Tr.T(id, en));
            if (adv.Exists(x => x.Id == topic)) l.Add(Tr.T(id, en));
        }
        int kind = WeatherService.Kind(w.Code);
        int soon = nx.FindIndex(h => h.Pop >= 60 || h.Rain >= 0.3f), pop6 = nx.Take(6).Select(h => h.Pop).DefaultIfEmpty(0).Max();
        float uv = nx.Count > 0 ? nx[0].Uv : -1f;
        bool wet = kind is 5 or 6 or 8 || w.Rain > 0f, storm = kind == 8, day = w.IsDay, dry = !wet && pop6 < 30;

        string at = soon > 0 ? Hm(nx[soon].Time) : "", t0 = DegS(w.Temp), tf = DegS(w.Feels), lo = DegS(w.Lo);
        A(storm, 4, "Kalau gunturnya terdengar, petirnya cukup dekat. Masuk dulu, ya.", "If you can hear the thunder, the lightning is close enough. Head inside.");
        A(storm, 4, "Jangan berteduh di bawah pohon. Petir suka yang tinggi-tinggi.", "Skip the tree. Lightning goes for tall things.");
        A(storm, 4, "Tunggu 30 menit sejak guntur terakhir, baru keluar lagi.", "Give it 30 minutes after the last thunder before going back out.");
        A(wet, 0, "Menit-menit pertama hujan itu yang paling licin. Pelan-pelan di jalan.", "The first few minutes of rain are the slickest. Easy on the road.");
        A(wet, 0, "Genangan suka menyembunyikan lubang. Kalau dasarnya tak kelihatan, lewat pinggir saja.", "Puddles like to hide potholes. If you can't see the bottom, go around.");
        A(wet, 0, "Sepatu putihnya besok saja.", "Save the white shoes for tomorrow.");
        A(kind == 6, 0, "Hujannya niat. Kalau tidak buru-buru, tunggu sebentar.", "This rain means it. If you're not in a hurry, wait it out.");
        A(kind == 5, 0, "Gerimis tipis tetap bisa bikin basah kuyup. Bawa jaket.", "A light drizzle can still soak you. Take a jacket.");
        A(!wet && soon > 0, 0, $"Hujan mungkin mampir sekitar {at}. Payungnya jangan ditinggal di rumah.", $"Rain may drop by around {at}. Don't leave the umbrella at home.");
        A(!wet && soon is > 0 and <= 4, 5, $"Ada jemuran di luar? Angkat sebelum {at}.", $"Laundry outside? Bring it in before {at}.");
        A(dry && day && w.Humidity < 80, 5, "Hari yang bagus untuk mencuci. Jemurannya bakal cepat kering.", "Good day for laundry. It'll dry fast out there.");
        A(uv >= 6f, 1, "Tabir surya cuma kuat sekitar dua jam. Oles lagi kalau masih di luar.", "Sunscreen lasts about two hours. Top it up if you're still out.");
        A(uv >= 6f, 1, $"UV sekarang {(int)Math.Round(uv)}. Jalan di sisi yang teduh, kulitmu bakal berterima kasih.", $"UV is {(int)Math.Round(uv)} right now. Walk on the shady side, your skin will thank you.");
        A(uv >= 3f && kind is (2 or 3), 1, "Mendung begini kulit masih bisa terbakar. UV tetap tembus awan.", "You can still burn on a grey day. UV gets through the clouds.");
        A(w.Feels >= 34f, 2, $"Terasa {tf} di luar. Minum dulu sebelum haus.", $"It feels like {tf} out there. Drink before you're thirsty.");
        A(w.Feels >= 34f, 2, "Mobil yang diparkir cepat jadi oven. Jangan tinggalkan siapa pun di dalam.", "A parked car turns into an oven fast. Don't leave anyone inside.");
        A(w.Feels >= 34f && day, 2, "Baju hitamnya istirahat dulu hari ini.", "Give the black shirt a day off.");
        A(w.Temp <= 15f, 12, $"{t0} di luar. Pakai baju berlapis, gampang dilepas kalau gerah.", $"{t0} outside. Wear layers, they're easy to shed.");
        A(kind == 7, 13, "Jalan ala penguin: langkah kecil, telapak rata. Kelihatan lucu, tapi tidak jatuh.", "Walk like a penguin: small steps, flat feet. Silly, but upright.");
        A(kind == 4, 7, "Pakai lampu dekat saat berkabut. Lampu jauh malah menyilaukan kamu sendiri.", "Use low beams in fog. High beams just dazzle you.");
        A(kind == 4, 7, "Kabut bikin mobil depan terasa lebih jauh dari aslinya. Jaga jarak.", "Fog makes the car ahead look farther than it is. Keep your distance.");
        A(w.Wind >= 30f || w.Gust >= 45f, 6, "Anginnya kencang. Pot di balkon sebaiknya diturunkan dulu.", "It's windy. Take the pots off the balcony ledge.");
        A(w.Aqi > 100, 3, $"AQI {w.Aqi}. Kalau harus keluar, pakai N95 atau KN95. Masker kain kurang mempan.", $"AQI {w.Aqi}. If you have to go out, wear an N95 or KN95. Cloth masks don't do much.");
        A(w.Aqi > 100, 3, "Larinya di dalam ruangan dulu hari ini. Udaranya sedang tidak ramah.", "Take the run indoors today. The air isn't friendly.");
        A(w.Aqi is >= 0 and <= 50, 8, "Udaranya bersih. Buka jendela sebentar.", "The air is clean. Open a window for a while.");
        A(kind == 0 && !day, 9, "Langitnya cerah malam ini. Coba lihat ke atas sebentar.", "The sky is clear tonight. Look up for a minute.");
        A(!day && w.Lo <= 20f, 12, $"Malam ini bisa turun sampai {lo}. Siapkan selimut.", $"It could drop to {lo} tonight. Keep a blanket handy.");
        A(kind <= 1 && day && dry && w.Feels < 34f, 10, "Cuacanya enak buat jalan kaki. Sepuluh menit juga sudah lumayan.", "Nice weather for a walk. Even ten minutes counts.");
        A(kind is (2 or 3) && day, -1, "Cahaya mendung itu lembut. Fotomu bakal bagus hari ini.", "Cloudy light is soft light. Your photos will look good today.");
        A(w.Humidity >= 85 && !wet, 11, $"Kelembapannya {w.Humidity}%. Wajar kalau gampang gerah.", $"Humidity is {w.Humidity}%. No wonder it feels sticky.");
        // Tambahan untuk saran yang topiknya punya sedikit kalimat
        A(!wet && (soon > 0 || nx.Take(12).Any(h => h.Pop >= 40)), 0, "Langitnya boleh saja kelihatan aman. Payungnya tetap dibawa.", "The sky may look fine. Take the umbrella anyway.");
        A(w.Feels >= 32f, 2, "Isi botol minum sebelum berangkat. Nanti kamu bakal butuh.", "Fill your bottle before you go. You'll want it later.");
        A(uv < 6f, 1, "Oleskan tabir surya 15 menit sebelum keluar, jangan pas sudah di jalan.", "Put sunscreen on 15 minutes before you head out, not on the way.");
        A(true, 8, "Ruangan yang pengap cukup dibuka sepuluh menit.", "Ten minutes with the window open fixes a stuffy room.");
        A(true, 11, "Pilih bahan katun. Keringat lebih cepat kering.", "Go for cotton. It breathes better in this air.");
        A(true, 12, "Jaket tipis di tas lebih baik daripada menyesal di jalan.", "A light jacket in the bag beats regretting it later.");
        A(true, 14, $"Sekarang {t0} di {w.Place}. Tidak ada yang aneh-aneh di luar.", $"{t0} in {w.Place} right now. Nothing wild out there.");
        A(true, 14, "Cek lagi sebelum berangkat. Cuaca suka berubah pikiran.", "Check again before you leave. Weather likes to change its mind.");
        if (l.Count == 0) l = any;
        int seed = _tipSeed; foreach (char ch in w.Place) seed = (seed * 31 + ch) & 0xFFFFFF;
        int i = seed % l.Count;
        if (l[i] == _tipPrev && l.Count > 1) i = (i + 1) % l.Count;
        _tipNow = l[i];
        return "\u201C" + _tipNow + "\u201D";
    }

    static Color C3(int rgb) => Color.FromArgb(255, rgb >> 16 & 255, rgb >> 8 & 255, rgb & 255);
    static string Num(float v, string f = "0") { var t = v.ToString(f, CultureInfo.InvariantCulture); return Tr.En ? t : t.Replace('.', ','); }
    static string Hm(DateTime t) => t.ToString("HH:mm", CultureInfo.InvariantCulture);
    static DateTime LocalNow(WxData d) => d.Now + (DateTime.Now - d.Updated);

    // Tata letak bagian bawah: kartu saran, lalu satu kalimat. Jarak atas dan bawah kalimat selalu sama, berapa pun barisnya.
    const float AdvY = 664f, AdvHead = 35f, TileH = 66f, TileGap = 8f, TipPad = 18f, TipX = 34f, TipPx = 13.5f, FootH = 24f;
    sealed record Tip(int Id, string Title, string Sub);
    sealed record DetPlan(List<Tip> Advice, string Line, float AdvH, float LineW, float LineH, float Height, DateTime Now, List<WxHour> Next);

    DetPlan PlanDetail(WxData d)
    {
        var now = LocalNow(d);
        var next = d.Hours.Where(h => h.Time > now.AddHours(-1)).Take(24).ToList();
        var adv = Advice(d, next, now);
        string line = PickTip(d, next, adv);
        int rows = (adv.Count + 1) / 2;
        float advH = AdvHead + rows * TileH + (rows - 1) * TileGap + 14f, lineH, lineW = W - 2 * TipX;
        using (var bmp = new Bitmap(1, 1))
        using (var g = Graphics.FromImage(bmp))
        {
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            var m = new Pad2(g, _s);
            lineH = m.High(line, lineW, TipPx, false);
            while (lineW > 120f && m.High(line, lineW - 6f, TipPx, false) <= lineH) lineW -= 6f;      // panjang baris dibuat seimbang, tidak menyisakan satu kata sendirian
        }
        return new DetPlan(adv, line, advH, lineW, lineH, AdvY + advH + TipPad + lineH + TipPad + FootH, now, next);
    }

    // Saran yang paling penting untuk cuaca saat ini, paling banyak empat, yang mendesak lebih dulu
    static List<Tip> Advice(WxData w, List<WxHour> nx, DateTime now)
    {
        var l = new List<Tip>();
        void A(bool on, int id, string t, string te, string u, string ue) { if (on && l.Count < 4) l.Add(new Tip(id, Tr.T(t, te), Tr.T(u, ue))); }
        int kind = WeatherService.Kind(w.Code), pop12 = nx.Take(12).Select(h => h.Pop).DefaultIfEmpty(0).Max(), pop6 = nx.Take(6).Select(h => h.Pop).DefaultIfEmpty(0).Max();
        int soon = nx.FindIndex(h => h.Pop >= 60 || h.Rain >= 0.3f);
        bool wet = kind is (5 or 6 or 8) || w.Rain > 0f, day = w.IsDay;
        int uv = (int)Math.Round(nx.Where(h => h.Time.Date == now.Date).Select(h => h.Uv).DefaultIfEmpty(-1f).Max());
        string tf = DegS(w.Feels), lo = DegS(Math.Min(w.Lo, w.Temp)), at = soon > 0 ? Hm(nx[soon].Time) : "", km = w.Vis >= 0f ? Num(w.Vis / 1000f, "0.#") : "";

        A(kind == 8, 4, "Tetap di dalam", "Stay indoors", "badai petir", "thunderstorm");
        A(wet || pop12 >= 40, 0, "Bawa payung", "Bring an umbrella", wet ? "sedang hujan" : $"peluang hujan {pop12}%", wet ? "it's raining" : $"{pop12}% chance of rain");
        A(kind == 7, 13, "Jalan pelan-pelan", "Walk carefully", "jalan licin", "slippery ground");
        A(kind == 4 || w.Vis is >= 0f and < 2000f, 7, "Nyalakan lampu", "Lights on", km != "" ? $"jarak pandang {km} km" : "berkabut", km != "" ? $"visibility {km} km" : "foggy");
        A(uv >= 3, 1, "Pakai tabir surya", "Wear sunscreen", $"UV {uv}", $"UV {uv}");
        A(w.Feels >= 32f, 2, "Banyak minum air", "Drink more water", $"terasa {tf}", $"feels like {tf}");
        A(w.Aqi > 100, 3, "Pakai masker", "Wear a mask", $"AQI {w.Aqi}", $"AQI {w.Aqi}");
        A(w.Wind >= 30f || w.Gust >= 45f, 6, "Amankan barang", "Secure loose items", $"angin {Num(Math.Max(w.Wind, w.Gust))} km/j", $"wind {Num(Math.Max(w.Wind, w.Gust))} km/h");
        A(w.Temp <= 20f || w.Lo <= 17f, 12, "Bawa jaket", "Take a jacket", $"bisa {lo}", $"down to {lo}");
        A(!wet && soon is > 0 and <= 4, 5, "Angkat jemuran", "Bring laundry in", $"hujan sekitar {at}", $"rain around {at}");
        A(!wet && day && pop6 < 30 && !(soon is > 0 and <= 4), 5, "Jemur pakaian", "Dry laundry outside", $"peluang hujan {pop6}%", $"{pop6}% chance of rain");
        A(!wet && day && pop6 < 40 && w.Feels < 34f && w.Aqi <= 100, 10, "Jalan santai", "Take a walk", $"terasa {tf}", $"feels like {tf}");
        A(w.Aqi is >= 0 and <= 50 && !wet, 8, "Buka jendela", "Open a window", $"AQI {w.Aqi}", $"AQI {w.Aqi}");
        A(kind == 0 && !day, 9, "Lihat bintang", "Look at the stars", "langit cerah", "clear sky");
        A(w.Humidity >= 80 && w.Temp >= 24f, 11, "Pakai baju tipis", "Wear light clothes", $"lembap {w.Humidity}%", $"{w.Humidity}% humidity");
        A(l.Count == 0, 14, "Nikmati harinya", "Enjoy the day", "cuaca tenang", "calm weather");
        return l;
    }

    void DrawDetail(Pad2 p, WxData d, DetPlan plan)
    {
        const float L = 20f, CW = 156f, R = L + CW + 8f, CH = 128f;
        var now = plan.Now;
        var next = plan.Next;
        CardAir(p, d, L, 0f);
        CardUv(p, d, next, now, L, 120f); CardSun(p, d, now, R, 120f);
        CardWind(p, d, L, 256f); CardRain(p, d, next, now, R, 256f);
        CardHumid(p, d, L, 392f); CardVis(p, d, R, 392f);
        CardPress(p, d, now, L, 528f); CardMoon(p, R, 528f);
        CardAdvice(p, plan.Advice, L, AdvY, plan.AdvH);
        float ty = AdvY + plan.AdvH + TipPad;
        p.Flow(plan.Line, (W - plan.LineW) / 2f, ty, plan.LineW, plan.LineH, TipPx, false, 235, StringAlignment.Center);
        p.Text(Tr.T("Data disediakan sebagian oleh Open-Meteo.com dan BigDataCloud", "Data provided in part by Open-Meteo.com and BigDataCloud"), 0f, ty + plan.LineH + TipPad - 4f, W, 10f, false, 140, StringAlignment.Center);

        // Kartu
        void CardAir(Pad2 q, WxData w, float x, float y)
        {
            q.Card(x, y, W - 40, 112, Tr.T("Kualitas udara", "Air quality"));
            q.Text("µg/m³", x + 200, y + 9, 106, 10.5f, false, 130, StringAlignment.Far);
            q.Big(w.Aqi >= 0 ? w.Aqi.ToString(CultureInfo.InvariantCulture) : "–", x + 14, y + 26, 70);
            if (w.Aqi >= 0) q.Text(AqiWord(w.Aqi), x + 72, y + 34, 220, 13f, true, 240);
            q.Scale(x + 14, y + 62, W - 68, Math.Max(0, w.Aqi) / 300f, new[] { 0f, 0.17f, 0.34f, 0.5f, 0.67f, 1f }, new[] { C3(0x4CD964), C3(0xFFD60A), C3(0xFF9F0A), C3(0xFF453A), C3(0xBF5AF2), C3(0x8E2A5B) });
            string[] n = { "PM2.5", "PM10", "O₃", "NO₂" }; float[] v = { w.Pm25, w.Pm10, w.O3, w.No2 };
            for (int i = 0; i < 4; i++)
            {
                float cx = x + 14 + i * 74f;
                q.Text(n[i], cx, y + 74, 70, 10f, false, 150);
                q.Text(v[i] >= 0f ? Num(v[i]) : "–", cx, y + 87, 70, 12.5f, true, 240);
            }
        }

        void CardUv(Pad2 q, WxData w, List<WxHour> nx, DateTime t, float x, float y)
        {
            q.Card(x, y, CW, CH, Tr.T("Indeks UV", "UV index"));
            float uv = nx.Count > 0 && nx[0].Uv >= 0f ? nx[0].Uv : -1f;
            int u = (int)Math.Round(uv);
            q.Big(uv < 0f ? "–" : u.ToString(CultureInfo.InvariantCulture), x + 14, y + 26, 46);
            if (uv >= 0f) q.Text(u <= 2 ? Tr.T("Rendah", "Low") : u <= 5 ? Tr.T("Sedang", "Moderate") : u <= 7 ? Tr.T("Tinggi", "High") : u <= 10 ? Tr.T("Sangat tinggi", "Very high") : Tr.T("Ekstrem", "Extreme"), x + 50, y + 34, 98, 12.5f, true, 240);
            q.Scale(x + 14, y + 64, CW - 28, Math.Max(0f, uv) / 11f, new[] { 0f, 0.27f, 0.54f, 0.75f, 1f }, new[] { C3(0x4CD964), C3(0xFFD60A), C3(0xFF9F0A), C3(0xFF453A), C3(0xBF5AF2) });
            var risk = nx.Where(h => h.Time.Date == t.Date && h.Uv >= 3f).ToList();
            string s = uv < 0f ? "" : risk.Count == 0 ? Tr.T("Rendah untuk sisa hari ini", "Low for the rest of the day")
                : uv >= 3f ? Tr.T($"Pakai tabir surya sampai {Hm(risk[^1].Time.AddHours(1))}", $"Use sunscreen until {Hm(risk[^1].Time.AddHours(1))}")
                : Tr.T($"Lindungi kulit {Hm(risk[0].Time)}–{Hm(risk[^1].Time.AddHours(1))}", $"Protect your skin {Hm(risk[0].Time)}–{Hm(risk[^1].Time.AddHours(1))}");
            q.Wrap(s, x + 14, y + 78, CW - 26, 40, 11.5f, 215);
        }

        void CardSun(Pad2 q, WxData w, DateTime t, float x, float y)
        {
            bool ok = w.Sunset > w.Sunrise, up = ok && t >= w.Sunrise && t < w.Sunset;
            q.Card(x, y, CW, CH, ok ? (up ? Tr.T("Matahari terbenam", "Sunset") : Tr.T("Matahari terbit", "Sunrise")) : Tr.T("Matahari", "Sun"));
            if (!ok) { q.Big("–", x + 14, y + 26, 60); return; }
            var ev = up ? w.Sunset : t < w.Sunrise ? w.Sunrise : w.Sunrise2 > t ? w.Sunrise2 : w.Sunrise;
            q.Big(Hm(ev), x + 14, y + 26, 110);
            // lintasan: kurva sinus dengan cakrawala; bagian di bawah cakrawala = malam
            float x0 = x + 14, ww = CW - 28, hz = y + 84, amp = 19f;
            double f = (t - w.Sunrise).TotalMinutes / (w.Sunset - w.Sunrise).TotalMinutes;
            float X(double k) => x0 + ww * (float)(0.2 + 0.6 * k);
            float Y(double k) => hz - amp * MathF.Sin(MathF.PI * (float)k) * (k < 0 || k > 1 ? 0.55f : 1f);
            var pts = new PointF[49];
            for (int i = 0; i < 49; i++) { double k = -0.333 + 1.666 * i / 48.0; pts[i] = new PointF(X(k) * q.S, Y(k) * q.S); }
            using (var c = new Pen(Color.FromArgb(110, 255, 255, 255), 2f * q.S) { LineJoin = LineJoin.Round }) q.G.DrawLines(c, pts);
            q.Line(x0, hz, x0 + ww, hz, 1f, Color.FromArgb(70, 255, 255, 255));
            double kf = Math.Clamp(f, -0.32, 1.32);
            q.Dot(X(kf), Y(kf), 8f, Color.FromArgb(up ? 70 : 34, 255, 214, 120));
            q.Dot(X(kf), Y(kf), 4.4f, up ? C3(0xFFD56A) : Color.FromArgb(255, 196, 206, 230));
            q.Text("↑ " + Hm(w.Sunrise), x + 14, y + 104, 64, 11f, false, 205);
            q.Text("↓ " + Hm(w.Sunset), x + CW - 78, y + 104, 64, 11f, false, 205, StringAlignment.Far);
        }

        void CardWind(Pad2 q, WxData w, float x, float y)
        {
            q.Card(x, y, CW, CH, Tr.T("Angin", "Wind"));
            string unit = Tr.T("km/j", "km/h");
            q.Big(Num(w.Wind), x + 14, y + 26, 50);
            q.Text(unit, x + 14, y + 56, 50, 11f, false, 190);
            if (w.Gust > 0f) { q.Text(Tr.T("Embusan", "Gusts"), x + 14, y + 86, 60, 10.5f, false, 150); q.Text($"{Num(w.Gust)} {unit}", x + 14, y + 101, 62, 11.5f, true, 235); }
            float cx = x + 108, cy = y + 74, r = 33f;
            for (int i = 0; i < 48; i++)
            {
                float an = i * MathF.PI / 24f, c = MathF.Cos(an), s = MathF.Sin(an), r0 = i % 12 == 0 ? r - 6f : r - 3.5f;
                q.Line(cx + c * r0, cy + s * r0, cx + c * r, cy + s * r, 1f, Color.FromArgb(i % 12 == 0 ? 190 : 80, 255, 255, 255));
            }
            string[] pt = { Tr.T("U", "N"), Tr.T("T", "E"), "S", Tr.T("B", "W") };
            for (int i = 0; i < 4; i++)
            {
                float an = i * MathF.PI / 2f - MathF.PI / 2f;
                q.Text(pt[i], cx + MathF.Cos(an) * (r - 12f) - 8f, cy + MathF.Sin(an) * (r - 12f) - 8f, 16, 9f, true, 165, StringAlignment.Center);
            }
            if (w.WindDir < 0f) return;
            float a = (w.WindDir + 180f - 90f) * MathF.PI / 180f, dx = MathF.Cos(a), dy = MathF.Sin(a);       // panah menunjuk ke arah angin bertiup
            q.Line(cx - dx * (r - 3f), cy - dy * (r - 3f), cx + dx * (r - 9f), cy + dy * (r - 9f), 2.2f, Color.White);
            using (var hb = new SolidBrush(Color.White))
                q.G.FillPolygon(hb, new[] { new PointF((cx + dx * (r - 1f)) * q.S, (cy + dy * (r - 1f)) * q.S), new PointF((cx + dx * (r - 11f) - dy * 5f) * q.S, (cy + dy * (r - 11f) + dx * 5f) * q.S), new PointF((cx + dx * (r - 11f) + dy * 5f) * q.S, (cy + dy * (r - 11f) - dx * 5f) * q.S) });
            q.Dot(cx - dx * (r - 3f), cy - dy * (r - 3f), 2.6f, Color.White);
            string[] dir = Tr.En ? new[] { "North", "Northeast", "East", "Southeast", "South", "Southwest", "West", "Northwest" } : new[] { "Utara", "Timur laut", "Timur", "Tenggara", "Selatan", "Barat daya", "Barat", "Barat laut" };
            q.Text(dir[(int)Math.Round(w.WindDir / 45f) % 8], x + 78, y + 109, 62, 10f, false, 185, StringAlignment.Center);
        }

        void CardRain(Pad2 q, WxData w, List<WxHour> nx, DateTime t, float x, float y)
        {
            q.Card(x, y, CW, CH, Tr.T("Hujan hari ini", "Rain today"));
            string v = w.RainSum < 0f ? "–" : Num(w.RainSum, w.RainSum < 10f ? "0.#" : "0");
            q.Big(v, x + 14, y + 26, 80);
            q.Text("mm", x + 14 + BigW(q, v) + 6, y + 36, 40, 12f, false, 190);
            int k = nx.FindIndex(h => h.Pop >= 50 || h.Rain >= 0.2f);
            string s = k < 0 ? Tr.T("Tidak ada hujan 24 jam ke depan", "No rain in the next 24 hours") : k == 0 ? Tr.T($"Peluang hujan saat ini {nx[0].Pop}%", $"{nx[0].Pop}% chance of rain now")
                : Tr.T($"Mungkin hujan sekitar {Hm(nx[k].Time)}", $"Rain possible around {Hm(nx[k].Time)}");
            q.Wrap(s, x + 14, y + 56, CW - 26, 30, 11f, 215);
            float bw = (CW - 28f) / 12f;                                          // peluang hujan 12 jam ke depan
            for (int i = 0; i < 12 && i < nx.Count; i++)
            {
                float h = 2f + 20f * nx[i].Pop / 100f;
                q.Round(x + 14 + i * bw + 1f, y + CH - 12 - h, bw - 2.5f, h, 1.5f, Color.FromArgb(nx[i].Pop >= 50 ? 255 : 150, 120, 190, 255));
            }
        }

        void CardHumid(Pad2 q, WxData w, float x, float y)
        {
            q.Card(x, y, CW, CH, Tr.T("Kelembapan", "Humidity"));
            q.Big($"{w.Humidity}%", x + 14, y + 26, 90);
            q.Round(x + 14, y + 64, CW - 28, 5, 2.5f, Color.FromArgb(60, 255, 255, 255));
            q.Round(x + 14, y + 64, Math.Max(5f, (CW - 28) * w.Humidity / 100f), 5, 2.5f, C3(0x7FC4FF));
            if (w.Dew <= -900f) return;
            string s = w.Dew < 10f ? Tr.T("Udara terasa kering", "The air feels dry") : w.Dew < 16f ? Tr.T("Udara terasa nyaman", "The air feels comfortable") : w.Dew < 20f ? Tr.T("Agak lembap", "Slightly humid") : w.Dew < 24f ? Tr.T("Terasa gerah", "Feels muggy") : Tr.T("Sangat gerah", "Very muggy");
            q.Text(s, x + 14, y + 80, CW - 26, 11.5f, true, 235);
            q.Text(Tr.T("Titik embun ", "Dew point ") + DegS(w.Dew), x + 14, y + 99, CW - 26, 11f, false, 190);
        }

        void CardVis(Pad2 q, WxData w, float x, float y)
        {
            q.Card(x, y, CW, CH, Tr.T("Jarak pandang", "Visibility"));
            if (w.Vis < 0f) { q.Big("–", x + 14, y + 26, 60); return; }
            float km = w.Vis / 1000f;
            string v = Num(km, km < 10f ? "0.#" : "0");
            q.Big(v, x + 14, y + 26, 80);
            q.Text("km", x + 14 + BigW(q, v) + 6, y + 36, 40, 12f, false, 190);
            for (int i = 0; i < 5; i++)                                           // lapisan bukit: makin jauh makin pudar; yang di luar jarak pandang hampir hilang
            {
                float need = i switch { 0 => 0.5f, 1 => 2f, 2 => 5f, 3 => 10f, _ => 18f };
                q.Round(x + 14 + i * 26f, y + 78f - i * 4f, 23f, 12f + i * 4f, 3f, Color.FromArgb(km >= need ? 225 - i * 34 : 34, 255, 255, 255));
            }
            q.Text(km >= 10f ? Tr.T("Jernih", "Clear") : km >= 4f ? Tr.T("Cukup jelas", "Fairly clear") : km >= 1f ? Tr.T("Terbatas, hati-hati", "Limited, take care") : Tr.T("Sangat terbatas", "Very poor"), x + 14, y + 99, CW - 26, 11.5f, true, 235);
        }

        void CardPress(Pad2 q, WxData w, DateTime t, float x, float y)
        {
            q.Card(x, y, CW, CH, Tr.T("Tekanan udara", "Air pressure"));
            float cx = x + CW / 2f, cy = y + 78, r = 38f;
            for (int i = 0; i <= 36; i++)
            {
                float an = (150f + i * 240f / 36f) * MathF.PI / 180f, c = MathF.Cos(an), s = MathF.Sin(an);
                q.Line(cx + c * (r - 5f), cy + s * (r - 5f), cx + c * r, cy + s * r, 1.2f, Color.FromArgb(90, 255, 255, 255));
            }
            if (w.Press <= 0f) { q.Text("–", cx - 30, cy - 12, 60, 17f, true, 255, StringAlignment.Center); return; }
            float pa = (150f + 240f * Math.Clamp((w.Press - 980f) / 60f, 0f, 1f)) * MathF.PI / 180f;
            q.Line(cx + MathF.Cos(pa) * (r - 9f), cy + MathF.Sin(pa) * (r - 9f), cx + MathF.Cos(pa) * (r + 2f), cy + MathF.Sin(pa) * (r + 2f), 3f, Color.White);
            q.Text(Num(w.Press), cx - 30, cy - 15, 60, 15.5f, true, 255, StringAlignment.Center);
            q.Text("hPa", cx - 30, cy + 5, 60, 10f, false, 180, StringAlignment.Center);
            var old = w.Hours.LastOrDefault(h => h.Time <= t.AddHours(-3) && h.Press > 0f);
            if (old == null) return;
            float df = w.Press - old.Press;
            q.Text(df > 0.8f ? Tr.T("Naik", "Rising") : df < -0.8f ? Tr.T("Turun", "Falling") : Tr.T("Stabil", "Steady"), cx - 40, y + 107, 80, 11f, true, 225, StringAlignment.Center);
        }

        void CardMoon(Pad2 q, float x, float y)
        {
            float ph = SkyFx.MoonPhase((DateTime.UtcNow - new DateTime(2000, 1, 6, 18, 14, 0)).TotalDays);
            int lit = (int)Math.Round((1.0 - Math.Cos(ph * 2.0 * Math.PI)) * 50.0), full = (int)Math.Round((ph <= 0.5f ? 0.5f - ph : 1.5f - ph) * 29.53f);
            q.Card(x, y, CW, CH, Tr.T("Fase bulan", "Moon phase"));
            q.Wrap(ph < 0.03f || ph > 0.97f ? Tr.T("Bulan baru", "New moon") : ph < 0.22f ? Tr.T("Sabit awal", "Waxing crescent") : ph < 0.28f ? Tr.T("Paruh awal", "First quarter") : ph < 0.47f ? Tr.T("Cembung awal", "Waxing gibbous")
                : ph < 0.53f ? Tr.T("Purnama", "Full moon") : ph < 0.72f ? Tr.T("Cembung akhir", "Waning gibbous") : ph < 0.78f ? Tr.T("Paruh akhir", "Last quarter") : Tr.T("Sabit akhir", "Waning crescent"), x + 14, y + 30, 66, 34, 12.5f, 245);
            q.Text(Tr.T($"Terang {lit}%", $"{lit}% lit"), x + 14, y + 68, 66, 11f, false, 200);
            q.Text(full <= 0 ? Tr.T("Purnama hari ini", "Full moon today") : Tr.T($"Purnama {full} hari lagi", $"Full moon in {full} days"), x + 14, y + 101, CW - 26, 11f, false, 200);
            float r = 27f * q.S; int n = (int)MathF.Ceiling(r) * 2 + 6;
            var px = new int[n * n];
            Array.Fill(px, unchecked((int)0xFF0B1122));
            SkyFx.Moon(px, n, n, n / 2f, n / 2f, r, ph, 1f);
            for (int j = 0; j < n; j++)                                           // potong bulat, tepi halus
                for (int i = 0; i < n; i++)
                {
                    float dx = i + 0.5f - n / 2f, dy = j + 0.5f - n / 2f, a = Math.Clamp(r + 0.5f - MathF.Sqrt(dx * dx + dy * dy), 0f, 1f);
                    int c = px[j * n + i];
                    px[j * n + i] = (int)(a * 255f) << 24 | (int)((c >> 16 & 255) * a) << 16 | (int)((c >> 8 & 255) * a) << 8 | (int)((c & 255) * a);
                }
            using var mb = new Bitmap(n, n, PixelFormat.Format32bppPArgb);
            var bd = mb.LockBits(new Rectangle(0, 0, n, n), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
            System.Runtime.InteropServices.Marshal.Copy(px, 0, bd.Scan0, px.Length);
            mb.UnlockBits(bd);
            q.G.DrawImage(mb, new Rectangle((int)((x + 112f) * q.S - n / 2f), (int)((y + 62f) * q.S - n / 2f), n, n), 0, 0, n, n, GraphicsUnit.Pixel);
        }

        void CardAdvice(Pad2 q, List<Tip> adv, float x, float y, float h)
        {
            float tw = (W - 40f - 28f - TileGap) / 2f;
            var tiles = new RectangleF[adv.Count];
            for (int i = 0; i < adv.Count; i++)
            {
                bool wide = i == adv.Count - 1 && i % 2 == 0;                      // jumlah ganjil: yang terakhir selebar kartu
                tiles[i] = new RectangleF(x + 14 + i % 2 * (tw + TileGap), y + AdvHead + i / 2 * (TileH + TileGap), wide ? W - 68f : tw, TileH);
            }
            q.Card(x, y, W - 40, h, Tr.T("Saran hari ini", "Today's advice"), tiles, 13);
            for (int i = 0; i < adv.Count; i++)
            {
                float cx = tiles[i].X, cy = tiles[i].Y, w = tiles[i].Width;
                q.Round(cx, cy, w, TileH, 13, Color.FromArgb(40, 255, 255, 255));       // langsung di atas langit, jadi warnanya sama dengan kotak Terasa / Lembap / Angin
                q.Glyph(adv[i].Id, cx + 21, cy + TileH / 2f, 19f, 255);
                float iw = w - 48f, h1 = q.High(adv[i].Title, iw, 12.5f, true), h2 = q.High(adv[i].Sub, iw, 11f, false), y0 = cy + (TileH - h1 - h2 - 1f) / 2f;
                q.Flow(adv[i].Title, cx + 41, y0, iw, h1, 12.5f, true, 255);
                q.Flow(adv[i].Sub, cx + 41, y0 + h1 + 1f, iw, h2, 11f, false, 225);
            }
        }

        static float BigW(Pad2 q, string t) => q.G.MeasureString(t, TempFont.Get(26f * q.S), 2000, StringFormat.GenericTypographic).Width / q.S;
    }
}
