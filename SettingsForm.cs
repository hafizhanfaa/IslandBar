using System.Drawing.Drawing2D;
using IslandBar.Services;

namespace IslandBar;

/// <summary>
/// Jendela Pengaturan bergaya IslandBar: sidebar navigasi (Umum / Pil / Tentang) dengan logo spektrum yang
/// bergoyang, kartu pengaturan bersudut bulat, switch pil berkenop gelap, stepper pil, dan kolom input bernuansa lavender.
/// Seluruh isi digambar sendiri pada satu kanvas (tanpa kontrol bawaan kecuali kolom teks). Setiap perubahan langsung disimpan.
/// </summary>
sealed class SettingsForm : Form
{
    static SettingsForm? _inst;

    public static void ShowSingle()
    {
        if (_inst == null || _inst.IsDisposed) _inst = new SettingsForm();
        if (_inst.WindowState == FormWindowState.Minimized) _inst.WindowState = FormWindowState.Normal;
        _inst.Show();
        _inst.Activate();
    }

    const float W = 760, H = 600;
    static float _stepDt = 1f;                       // selang frame (satuan 16,7 ms) untuk Row.Step

    SettingsForm()
    {
        Text = Tr.T("IslandBar — Pengaturan", "IslandBar — Settings");
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Ui.Bg;
        KeyPreview = true;
        try { Icon = new Icon(typeof(SettingsForm).Assembly.GetManifestResourceStream("icon.ico")!, SystemInformation.SmallIconSize); } catch { }

        float s = Math.Max(1f, DeviceDpi / 96f);
        ClientSize = new Size((int)Math.Round(W * s), (int)Math.Round(H * s));
        Controls.Add(new Canvas { Dock = DockStyle.Fill });
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Ui.Dwm(Handle, 20, 1);                          // bilah judul gelap
        Ui.Dwm(Handle, 35, Ui.Cref(Ui.Side));           // warna bilah judul menyatu dengan sidebar
        Ui.Dwm(Handle, 36, Ui.Cref(Ui.Text));
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        float s = Math.Max(1f, DeviceDpi / 96f);
        ClientSize = new Size((int)Math.Round(W * s), (int)Math.Round(H * s));
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape)
        {
            if (Controls.Count > 0 && Controls[0] is Canvas cv && cv.CloseDropdown()) return true;
            Close(); return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    static string VersionText()
    {
        var v = typeof(SettingsForm).Assembly.GetName().Version;
        return v == null ? "" : $"{v.Major}.{v.Minor}.{v.Build}";
    }

    //  Baris pengaturan
    abstract class Row
    {
        public string Title = "", Desc = "";
        public virtual float Height => 66;
        public virtual bool Highlight => true;                       // sorot baris saat kursor di atasnya
        public virtual bool Hand(int zone) => zone >= 0;             // kursor tangan
        public abstract void Paint(Graphics g, RectangleF r, int zone, float s, Canvas cv);
        public virtual int Zone(PointF p, RectangleF r, float s) => 0;
        public virtual void Click(int zone) { }
        public virtual void Wheel(int delta) { }
        public virtual bool Step() => false;                         // animasi; true = masih bergerak

        // Judul + deskripsi di sisi kiri; rightReserve = ruang (DIP) untuk kontrol di kanan
        protected void DrawText(Graphics g, RectangleF r, float s, float rightReserve)
        {
            float x = r.X + 22 * s, w = r.Width - 22 * s - rightReserve * s;
            using var tb = new SolidBrush(Ui.Text);
            using var db = new SolidBrush(Ui.Dim);
            if (string.IsNullOrEmpty(Desc))
            {
                g.DrawString(Title, Ui.F(14.5f * s), tb, new RectangleF(x, r.Y, w, r.Height), Ui.LeftMid);
                return;
            }
            g.DrawString(Title, Ui.F(14.5f * s), tb, new RectangleF(x, r.Y + 13 * s, w, 22 * s), Ui.LeftMid);
            g.DrawString(Desc, Ui.F(12f * s), db, new RectangleF(x, r.Y + 35 * s, w, 18 * s), Ui.LeftMid);
        }
    }

    sealed class SwitchRow : Row
    {
        readonly Func<bool> _get;
        readonly Action<bool> _set;
        float _pos;
        bool _init;

        public SwitchRow(string title, string desc, Func<bool> get, Action<bool> set)
        { Title = title; Desc = desc; _get = get; _set = set; }

        public override void Paint(Graphics g, RectangleF r, int zone, float s, Canvas cv)
        {
            float target = _get() ? 1f : 0f;
            if (!_init) { _pos = target; _init = true; }
            DrawText(g, r, s, 80);
            Ui.Switch(g, r.Right - 22 * s - 42 * s, r.Y + (r.Height - 24 * s) / 2, s, _pos, zone >= 0);
        }

        public override void Click(int zone) => _set(!_get());

        public override bool Step()
        {
            float target = _get() ? 1f : 0f;
            if (Math.Abs(target - _pos) < 0.01f)
            {
                bool moved = _pos != target;
                _pos = target;
                return moved;
            }
            _pos += (target - _pos) * Motion.K(0.28f, _stepDt);
            return true;
        }
    }

    // Kartu pil: judul + keterangan, pratinjau tampilan pil, dan tombol Tambah / Hapus
    sealed class PillRow : Row
    {
        readonly int _kind;                                           // 0 pil lagu, 1 pil cuaca
        readonly Func<bool> _get;
        readonly Action<bool> _set;

        public PillRow(int kind, string title, string desc, Func<bool> get, Action<bool> set)
        { _kind = kind; Title = title; Desc = desc; _get = get; _set = set; }

        public override float Height => 118;
        public override bool Highlight => false;
        public override bool Hand(int zone) => zone > 0;

        static RectangleF Btn(RectangleF r, float s) => new(r.Right - 22 * s - 104 * s, r.Y + 14 * s, 104 * s, 34 * s);
        public override int Zone(PointF p, RectangleF r, float s) => Btn(r, s).Contains(p) ? 1 : 0;
        public override void Click(int zone) { if (zone == 1) _set(!_get()); }

        public override void Paint(Graphics g, RectangleF r, int zone, float s, Canvas cv)
        {
            bool on = _get(), hot = zone == 1;
            DrawText(g, r, s, 140);

            var b = Btn(r, s);
            Color fill = on ? Ui.Mix(Ui.Card, Color.White, hot ? 0.16f : 0.08f) : Ui.Mix(Ui.Accent, Color.White, hot ? 0.15f : 0f);
            using (var bp = Ui.Round(b, b.Height / 2)) using (var bb = new SolidBrush(fill)) g.FillPath(bb, bp);
            using (var tb = new SolidBrush(on ? Ui.Text : Color.White))
                g.DrawString(on ? Tr.T("Hapus", "Remove") : Tr.T("Tambah", "Add"), Ui.F(13 * s, true), tb, b, Ui.CenterMid);

            var pr = new RectangleF(r.X + 22 * s, r.Y + 66 * s, (_kind == 0 ? 196 : 160) * s, 38 * s);
            if (_kind == 0) PreviewMusic(g, pr, s); else PreviewWeather(g, pr, s);
            if (!on)
                using (var ov = new SolidBrush(Ui.Alpha(Ui.Card, 170))) using (var op = Ui.Round(pr, 10 * s)) g.FillPath(ov, op);
        }

        static void PreviewMusic(Graphics g, RectangleF pr, float s)
        {
            using (var bp = Ui.Round(pr, 10 * s))
            {
                using (var lg = new System.Drawing.Drawing2D.LinearGradientBrush(new RectangleF(pr.X, pr.Y - 1, pr.Width, pr.Height + 2), Color.FromArgb(0x3C, 0x30, 0x70), Color.FromArgb(0x24, 0x1C, 0x44), 90f)) g.FillPath(lg, bp);
                using var pen = new Pen(Color.FromArgb(40, 255, 255, 255), Math.Max(1f, s)); g.DrawPath(pen, bp);
            }
            var cv = new RectangleF(pr.X + 6 * s, pr.Y + 4 * s, 30 * s, 30 * s);
            using (var cp = Ui.Round(cv, 5 * s))
            using (var cg = new System.Drawing.Drawing2D.LinearGradientBrush(cv, Color.FromArgb(0xFF, 0x8A, 0x5B), Color.FromArgb(0xB0, 0x4B, 0xFF), 45f)) g.FillPath(cg, cp);
            using (var wb = new SolidBrush(Color.White)) g.DrawString(Tr.T("Judul lagu", "Song title"), Ui.F(11.5f * s, true), wb, new RectangleF(pr.X + 43 * s, pr.Y + 3 * s, 86 * s, 17 * s), Ui.LeftMid);
            using (var db = new SolidBrush(Color.FromArgb(170, 255, 255, 255))) g.DrawString(Tr.T("Artis", "Artist"), Ui.F(10f * s), db, new RectangleF(pr.X + 43 * s, pr.Y + 19 * s, 86 * s, 15 * s), Ui.LeftMid);
            float[] hs = { 0.35f, 0.7f, 0.5f, 0.9f, 0.6f, 0.8f, 0.4f };
            using var bar = new SolidBrush(Color.FromArgb(0xC0, 0x8B, 0xFF));
            for (int i = 0; i < hs.Length; i++)
            {
                float h = 18 * s * hs[i], x = pr.Right - 10 * s - (hs.Length - i) * 4.6f * s;
                g.FillRectangle(bar, x, pr.Y + pr.Height / 2 - h / 2, 2.8f * s, h);
            }
        }

        static void PreviewWeather(Graphics g, RectangleF pr, float s)
        {
            var d = WeatherService.Data;
            int kind = d != null ? WeatherService.Kind(d.Code) : 2;
            bool day = d == null || d.IsDay;
            var (top, bot) = WeatherArt.Sky(kind, day);
            using var bp = Ui.Round(pr, 10 * s);
            using (var lg = new System.Drawing.Drawing2D.LinearGradientBrush(new RectangleF(pr.X, pr.Y - 1, pr.Width, pr.Height + 2), Color.FromArgb(240, BarForm.WxDark(top)), Color.FromArgb(240, BarForm.WxDark(bot)), 90f)) g.FillPath(lg, bp);
            var st = g.Save();
            g.SetClip(bp, System.Drawing.Drawing2D.CombineMode.Intersect);
            float px = pr.X + 22 * s * 0.9f, cy = pr.Y + pr.Height / 2f;
            BarForm.ArtRain = d?.Rain ?? 0f;
            try { BarForm.DrawWxArt(g, kind, day, px, cy, s * 0.9f); } finally { BarForm.ArtRain = 0f; }
            g.Restore(st);
            using (var pen = new Pen(Color.FromArgb(44, 255, 255, 255), Math.Max(1f, s))) g.DrawPath(pen, bp);
            string t = d != null ? WeatherService.Deg(d.Temp) : "30°C";
            int k = t.IndexOf('°'); string num = k > 0 ? t.Substring(0, k) : t, unit = k > 0 ? t.Substring(k) : "";
            using var tf = new StringFormat(StringFormat.GenericTypographic) { FormatFlags = StringFormatFlags.NoWrap };
            using var nf = new Font("Segoe UI", 20f * s * 0.9f, FontStyle.Regular, GraphicsUnit.Pixel);
            using var uf = new Font("Segoe UI Light", 10.5f * s * 0.9f, FontStyle.Regular, GraphicsUnit.Pixel);
            float nw = g.MeasureString(num, nf, 10000, tf).Width, ty = cy - nf.Height / 2f;
            using (var wb = new SolidBrush(Color.White))
            {
                g.DrawString(num, nf, wb, px, ty, tf);
                if (unit.Length > 0) g.DrawString(unit, uf, wb, px + nw + 0.5f * s, ty + nf.Height * 0.12f, tf);
            }
        }
    }

    // Pilihan berbentuk dropdown: kotak menampilkan nilai terpilih; daftar pilihan digambar kanvas sebagai lapisan di atas kartu
    sealed class DropdownRow : Row
    {
        readonly string[] _opts;
        readonly Func<int> _get;
        readonly Action<int> _set;

        public DropdownRow(string title, string desc, string[] opts, Func<int> get, Action<int> set)
        { Title = title; Desc = desc; _opts = opts; _get = get; _set = set; }

        public int Count => _opts.Length;
        public string Opt(int i) => _opts[i];
        public int Value => Math.Clamp(_get(), 0, _opts.Length - 1);
        public void Choose(int i) { if (i >= 0 && i < _opts.Length && i != _get()) _set(i); }

        public static RectangleF Box(RectangleF r, float s) =>
            new(r.Right - 22 * s - 176 * s, r.Y + (r.Height - 34 * s) / 2, 176 * s, 34 * s);

        public override bool Hand(int zone) => zone > 0;
        public override int Zone(PointF p, RectangleF r, float s) => Box(r, s).Contains(p) ? 1 : 0;

        public override void Paint(Graphics g, RectangleF r, int zone, float s, Canvas cv)
        {
            DrawText(g, r, s, 210);
            var b = Box(r, s);
            bool open = cv.DropdownOpenFor(this), hot = zone == 1;
            using var p = Ui.Round(b, 12 * s);
            using (var fb = new SolidBrush(Ui.Mix(Ui.Card, Color.White, hot || open ? 0.12f : 0.08f))) g.FillPath(fb, p);
            using (var pen = new Pen(open ? Ui.Alpha(Ui.Accent, 210) : (hot ? Ui.Alpha(Ui.Accent, 90) : Ui.Line), Math.Max(1f, s))) g.DrawPath(pen, p);

            using var tb = new SolidBrush(Ui.Text);
            g.DrawString(_opts[Value], Ui.F(14 * s, true), tb, new RectangleF(b.X + 14 * s, b.Y, b.Width - 40 * s, b.Height), Ui.LeftMid);

            float cx = b.Right - 18 * s, cy = b.Y + b.Height / 2, d = open ? -1f : 1f;
            using var cp = new Pen(Ui.Accent, 1.8f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            g.DrawLines(cp, new[] { new PointF(cx - 4.5f * s, cy - 2f * s * d), new PointF(cx, cy + 2.5f * s * d), new PointF(cx + 4.5f * s, cy - 2f * s * d) });
        }
    }

    sealed class ActionRow : Row
    {
        readonly string _label, _done;
        readonly Action _action;
        readonly bool _accent;
        long _flashUntil;

        public ActionRow(string title, string desc, string label, string done, Action action, bool accent = false)
        { Title = title; Desc = desc; _label = label; _done = done; _action = action; _accent = accent; }

        static RectangleF Pill(RectangleF r, float s) =>
            new(r.Right - 22 * s - 132 * s, r.Y + (r.Height - 34 * s) / 2, 132 * s, 34 * s);

        public override int Zone(PointF p, RectangleF r, float s) => Pill(r, s).Contains(p) ? 1 : 0;
        public override bool Hand(int zone) => zone > 0;

        public override void Paint(Graphics g, RectangleF r, int zone, float s, Canvas cv)
        {
            DrawText(g, r, s, 170);
            bool flash = Motion.Now < _flashUntil;
            var col = flash || _accent ? Ui.Accent : Ui.Danger;
            var pl = Pill(r, s);
            using var p = Ui.Round(pl, pl.Height / 2);
            using (var fb = new SolidBrush(Ui.Alpha(col, zone > 0 ? 54 : 30))) g.FillPath(fb, p);
            using (var pen = new Pen(Ui.Alpha(col, 100), Math.Max(1f, s))) g.DrawPath(pen, p);
            using var tb = new SolidBrush(col);
            g.DrawString(flash ? _done : _label, Ui.F(13 * s, true), tb, pl, Ui.CenterMid);
        }

        public override void Click(int zone)
        {
            if (zone <= 0) return;
            _action();
            _flashUntil = Motion.Now + 1600;
        }

        public override bool Step()
        {
            if (_flashUntil == 0) return false;
            if (Motion.Now >= _flashUntil) _flashUntil = 0;
            return true;
        }
    }

    sealed class HeroRow : Row
    {
        readonly string _ver;
        public HeroRow(string ver) { _ver = ver; }

        public override float Height => 148;
        public override bool Highlight => false;
        public override bool Hand(int zone) => false;

        public override void Paint(Graphics g, RectangleF r, int zone, float s, Canvas cv)
        {
            float lh = 56 * s, lx = r.X + 32 * s, ly = r.Y + (r.Height - lh) / 2;
            Ui.Logo(g, lx, ly, lh, cv.Phase, true);

            float tx = lx + Ui.LogoWidth(lh) + 28 * s, tw = r.Right - tx - 22 * s;
            using var tb = new SolidBrush(Ui.Text);
            using var db = new SolidBrush(Ui.Dim);
            g.DrawString("IslandBar", Ui.F(26 * s, true), tb, new RectangleF(tx, r.Y + 36 * s, tw, 34 * s), Ui.LeftMid);
            g.DrawString(_ver.Length > 0 ? $"{Tr.T("Versi", "Version")} {_ver}" : "IslandBar", Ui.F(13 * s), db, new RectangleF(tx, r.Y + 72 * s, tw, 20 * s), Ui.LeftMid);
            g.DrawString(Tr.T("Cover, lirik, dan spektrum audio di taskbar.", "Cover, lyrics and audio spectrum on your taskbar."), Ui.F(12.5f * s), db, new RectangleF(tx, r.Y + 94 * s, tw, 20 * s), Ui.LeftMid);
            var (credit, ok) = Credit.Get();
            using var ab = new SolidBrush(ok ? Ui.Accent : Ui.Danger);
            g.DrawString(ok ? credit : credit + Tr.T(" · kredit telah diubah dari aslinya", " · credit differs from the original"), Ui.F(12.5f * s, true), ab,
                         new RectangleF(tx, r.Y + 116 * s, tw, 20 * s), Ui.LeftMid);
        }
    }

    //  Kanvas
    sealed class Canvas : Control
    {
        const float SideW = 196, Pad = 30, CardY = 108;

        string[] _navNames => new[] { Tr.T("Umum", "General"), Tr.T("Pil", "Pills"), Tr.T("Tentang", "About") };
        readonly Glyph[] _navIcons = { Glyph.Display, Glyph.Sliders, Glyph.Info };
        string[] _titles => _navNames;
        string[] _subs => new[]
        {
            Tr.T("Pengaturan umum bar dan bahasa.", "General bar and language settings."),
            Tr.T("Tambah atau hapus pil di taskbar.", "Add or remove pills on the taskbar."),
            Tr.T("Musik yang tinggal di taskbar.", "Music that lives in your taskbar.")
        };

        List<Row>[] _pages; int _pagesLang;
        readonly TextBox _box2 = new();
        readonly System.Windows.Forms.Timer _cityT = new() { Interval = 900 };      // jeda sebelum wilayah baru dimuat
        readonly FrameTimer _anim = new() { Interval = 1 };
        readonly FrameTimer _wave = new() { Interval = 1, Ambient = true };
        long _animAt, _waveAt;
        int _page, _hotNav = -1, _hotRow = -1, _hotZone = -1;
        int _ddRow = -1, _ddHot = -1;                    // dropdown terbuka (atau sedang menutup): indeks baris + butir yang disorot
        bool _ddOpen; float _ddP; long _ddT;             // _ddP = kemajuan animasi buka / tutup (0..1)
        int _kbRow = -1; bool _kbShow;                   // fokus keyboard: baris aktif + cincin fokus (hanya tampil setelah keyboard dipakai)
        float _pgP = 1f; long _pgT0; Bitmap? _pgBmp;     // transisi pindah halaman
        RectangleF _ddRect;
        float _scroll;                                   // geser isi (px) bila baris lebih panjang dari jendela
        double _phase;
        bool _loading;

        public double Phase => _phase;
        public bool BoxFocusedFor(int w) => _box2.Focused;

        public Canvas()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            TabStop = true;
            BackColor = Ui.Bg;

            _pages = BuildPages(); _pagesLang = Settings.Lang;


            _box2.BorderStyle = BorderStyle.None;
            _box2.BackColor = Ui.Input;
            _box2.ForeColor = Ui.Text;
            _box2.PlaceholderText = Tr.T("Otomatis", "Automatic");
            _box2.Visible = false;
            _loading = true;
            _box2.Text = Settings.WeatherCity;
            _loading = false;
            _box2.TextChanged += (_, _) => { if (!_loading) { _cityT.Stop(); _cityT.Start(); } };
            _cityT.Tick += (_, _) =>
            {
                _cityT.Stop();
                Settings.WeatherCity = _box2.Text.Trim();
                Settings.Save();
                WeatherService.Refresh();
            };
            _box2.GotFocus += (_, _) => Invalidate();
            _box2.LostFocus += (_, _) => Invalidate();
            Controls.Add(_box2);

            _anim.Tick += (_, _) =>
            {
                bool any = false;
                _stepDt = Motion.Dt(ref _animAt);
                foreach (var r in Rows) any |= r.Step();
                any |= StepDd();
                any |= StepPg();
                Invalidate();
                if (!any) _anim.Stop();
            };
            _wave.Tick += (_, _) =>
            {
                _phase += 0.0375 * Motion.Dt(ref _waveAt);      // kecepatan sama pada refresh rate berapa pun
                if (_page == 2) Invalidate();
                else Invalidate(new Rectangle(0, 0, (int)(SideW * S), (int)(100 * S)));
            };
        }


        List<Row>[] BuildPages() => new[]
            {
                new List<Row>
                {
                    new DropdownRow("Bahasa / Language", "Bahasa tampilan · Display language", new[] { "Indonesia", "English" },
                        () => Settings.Lang, v => { Settings.Lang = v; Settings.Save(); WeatherService.ClearCache(); WeatherService.Notify(); WeatherService.Refresh(); }),
                    new DropdownRow(Tr.T("Cara membuka popup", "How to open the popup"), Tr.T("Hover: popup muncul saat kursor di atas pil · Klik: popup muncul saat pil diklik", "Hover: the popup opens when the cursor is over a pill · Click: it opens when you click a pill"), new[] { "Hover", Tr.T("Klik", "Click") },
                        () => Settings.PopupMode, v => { Settings.PopupMode = v; Settings.Save(); }),
                    new DropdownRow(Tr.T("Monitor", "Monitor"), Tr.T("Tempat bar tampil. Tanpa taskbar di monitor kedua, bar menempel di tepi bawahnya", "Where the bar appears. Without a taskbar on the second monitor, the bar sits on its bottom edge"),
                        new[] { Tr.T("Monitor utama", "Main monitor"), Tr.T("Monitor kedua", "Second monitor"), Tr.T("Kedua monitor", "Both monitors") },
                        () => Settings.Monitor, v => { Settings.Monitor = v; Settings.Save(); }),
                    new SwitchRow(Tr.T("Sembunyi saat layar penuh", "Hide in fullscreen"), Tr.T("Game atau video layar penuh, termasuk borderless", "Fullscreen games or videos, including borderless"),
                        () => Settings.HideOnFullscreen, v => { Settings.HideOnFullscreen = v; Settings.Save(); }),
                    new SwitchRow(Tr.T("Hemat baterai", "Battery saver"), Tr.T("Saat memakai baterai, spektrum dan latar cuaca berjalan 30 fps", "On battery, the spectrum and weather background run at 30 fps"),
                        () => Settings.BatterySaver, v => { Settings.BatterySaver = v; Settings.Save(); })
                },
                new List<Row>
                {
                    new PillRow(0, Tr.T("Pil lagu", "Song pill"), Tr.T("Cover, judul, artis, dan spektrum audio", "Cover, title, artist and audio spectrum"),
                        () => Settings.MusicBar, v => { Settings.MusicBar = v; Settings.Save(); }),
                    new PillRow(1, Tr.T("Pil cuaca", "Weather pill"), Tr.T("Ikon, kondisi, dan suhu wilayahmu", "Icon, condition and temperature for your region"),
                        () => Settings.WeatherBar, v => { Settings.WeatherBar = v; Settings.Save(); }),
                    new SwitchRow(Tr.T("Urutan bar manual", "Manual bar order"), Tr.T("Seret pil lagu atau cuaca untuk menukar urutannya seperti ikon taskbar; klik dua kali untuk urutan bawaan", "Drag the song or weather pill to swap their order like taskbar icons; double-click to restore the default order"),
                        () => Settings.BarDrag, v => { Settings.BarDrag = v; Settings.Save(); })
                },
                new List<Row>
                {
                    new HeroRow(VersionText()),
                    new ActionRow(Tr.T("Privasi dan lisensi", "Privacy and licenses"), Tr.T("Data yang dibaca dan dikirim, sumber data, dan lisensi pihak ketiga", "Data that is read and sent, data sources, and third-party licenses"), Tr.T("Buka", "Open"), Tr.T("Dibuka", "Opened"),
                        LegalForm.ShowSingle, true),
                    new ActionRow(Tr.T("Atur ulang pengaturan", "Reset settings"), Tr.T("Kembalikan semua opsi ke nilai bawaan", "Restore every option to its default"), Tr.T("Atur ulang", "Reset"), Tr.T("Selesai", "Done"),
                        () => { Settings.ResetDefaults(); _loading = true; _box2.Text = ""; _loading = false; WeatherService.Refresh(); })
                }
            };

        // Bahasa berubah: bangun ulang semua baris (judul / deskripsi) dan teks pendamping
        void Relang()
        {
            CloseDd(true);
            _pages = BuildPages(); _pagesLang = Settings.Lang;
            _box2.PlaceholderText = Tr.T("Otomatis", "Automatic");
            if (FindForm() is { } f) f.Text = Tr.T("IslandBar — Pengaturan", "IslandBar — Settings");
            _scroll = Math.Clamp(_scroll, 0f, MaxScroll(S));
            LayoutBox(); Invalidate();
        }

        float S => Math.Max(1f, DeviceDpi / 96f);
        List<Row> Rows => _pages[_page];

        float ContentX(float s) => (SideW + Pad) * s;
        float ContentW(float s) => Width - ContentX(s) - Pad * s;
        static RectangleF NavRect(int i, float s) => new(14 * s, (104 + i * 46) * s, (SideW - 28) * s, 40 * s);

        RectangleF CardRect(float s)
        {
            float h = 0;
            foreach (var r in Rows) h += r.Height * s;
            return new RectangleF(ContentX(s), CardY * s - _scroll, ContentW(s), h);
        }

        float MaxScroll(float s)
        {
            float h = 0;
            foreach (var r in Rows) h += r.Height * s;
            return Math.Max(0f, CardY * s + h + 24 * s - Height);
        }

        bool _sbHot, _sbDrag; float _sbGrab;

        RectangleF SbThumb(float s)
        {
            float ms = MaxScroll(s);
            if (ms <= 0.5f) return RectangleF.Empty;
            float tr0 = (CardY - 4) * s, trH = Height - tr0 - 8 * s, th = Math.Max(28 * s, trH * Height / (Height + ms));
            return new RectangleF(Width - 16 * s, tr0 + (trH - th) * (_scroll / ms), 16 * s, th);     // area klik 16 px dari tepi kanan
        }

        void SbDragTo(float y)
        {
            float s = S, ms = MaxScroll(s), tr0 = (CardY - 4) * s, trH = Height - tr0 - 8 * s, th = Math.Max(28 * s, trH * Height / (Height + ms));
            float frac = (y - _sbGrab - tr0) / Math.Max(1f, trH - th);
            float n = Math.Clamp(frac, 0f, 1f) * ms;
            if (Math.Abs(n - _scroll) < 0.5f) return;
            _scroll = n; _hotRow = -1; _hotZone = -1;
            LayoutBox(); Invalidate();
        }

        void ScrollBy(float d)
        {
            CloseDd(true);
            float s = S, n = Math.Clamp(_scroll + d, 0f, MaxScroll(s));
            if (Math.Abs(n - _scroll) < 0.5f) return;
            _scroll = n; _hotRow = -1; _hotZone = -1;
            LayoutBox(); Invalidate();
        }

        // siklus hidup
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            _wave.Start();
            LayoutBox();
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (!Visible) _wave.Stop();
            else if (IsHandleCreated) _wave.Start();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            _scroll = Math.Clamp(_scroll, 0f, MaxScroll(S));
            LayoutBox();
        }

        protected override void OnDpiChangedAfterParent(EventArgs e)
        {
            base.OnDpiChangedAfterParent(e);
            LayoutBox();
            Invalidate();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { _anim.Dispose(); _wave.Dispose(); _cityT.Dispose(); _pgBmp?.Dispose(); }
            base.Dispose(disposing);
        }

        void SetPage(int i)
        {
            CloseDd(true);
            _kbRow = -1;
            _pgP = Motion.Reduced ? 1f : 0f; _pgT0 = Motion.Now;
            _page = i; _scroll = 0f;
            _hotRow = -1; _hotZone = -1;
            LayoutBox();
            Kick();
        }

        void Kick()
        {
            Invalidate();
            if (!_anim.Enabled) _anim.Start();
        }

        void LayoutBox()
        {
            _box2.Visible = false;
            if (Width <= 0) return;
            float s = S, y = CardRect(s).Y;
            var card = CardRect(s);
            foreach (var r in Rows)
            {
                y += r.Height * s;
            }
        }

        public bool DropdownOpenFor(Row r) => _ddOpen && _ddRow >= 0 && _ddRow < Rows.Count && ReferenceEquals(Rows[_ddRow], r);

        public bool CloseDropdown()
        {
            if (!_ddOpen) return false;
            CloseDd();
            return true;
        }

        // Tutup dengan memudar + naik sedikit; instant = langsung (pindah halaman, gulir, ganti bahasa)
        void CloseDd(bool instant = false)
        {
            if (_ddRow < 0) return;
            _ddOpen = false; _ddHot = -1;
            if (instant || Motion.Reduced) { _ddRow = -1; _ddP = 0f; Invalidate(); }
            else { _ddT = Motion.Now; Kick(); }
        }

        bool StepDd()
        {
            if (_ddRow < 0) return false;
            long n = Motion.Now;
            float d = Math.Clamp((n - _ddT) / 1000f / 0.14f, 0f, 1f);
            _ddT = n;
            if (Motion.Reduced) _ddP = _ddOpen ? 1f : 0f;
            else _ddP = Math.Clamp(_ddP + (_ddOpen ? d : -d), 0f, 1f);
            if (!_ddOpen && _ddP <= 0f) { _ddRow = -1; return false; }
            return _ddOpen ? _ddP < 1f : true;
        }

        bool StepPg()
        {
            if (_pgP >= 1f) return false;
            _pgP = Motion.Reduced ? 1f : Math.Clamp((Motion.Now - _pgT0) / 200f, 0f, 1f);
            return _pgP < 1f;
        }

        RectangleF RowRect(int idx, float s)
        {
            var card = CardRect(s);
            float y = card.Y;
            for (int i = 0; i < idx; i++) y += Rows[i].Height * s;
            return new RectangleF(card.X, y, card.Width, Rows[idx].Height * s);
        }

        void OpenDropdown(int row)
        {
            float s = S;
            var dd = (DropdownRow)Rows[row];
            var b = DropdownRow.Box(RowRect(row, s), s);
            float h = dd.Count * 34 * s + 8 * s;
            float y = b.Bottom + 4 * s;
            if (y + h > Height - 8 * s) y = b.Y - 4 * s - h;
            _ddRect = new RectangleF(b.X, y, b.Width, h);
            _ddRow = row; _ddHot = dd.Value;
            _ddOpen = true; _ddP = Motion.Reduced ? 1f : 0f; _ddT = Motion.Now;
            Kick();
        }

        int DropdownItemAt(Point p)
        {
            float s = S;
            if (!_ddRect.Contains(p)) return -1;
            int i = (int)((p.Y - _ddRect.Y - 4 * s) / (34 * s));
            return i >= 0 && Rows[_ddRow] is DropdownRow dd && i < dd.Count ? i : -1;
        }

        void PaintDropdown(Graphics g, float s)
        {
            if (_ddRow < 0 || _ddRow >= Rows.Count || Rows[_ddRow] is not DropdownRow dd) return;
            float e = Motion.EaseOut(_ddP);
            if (e <= 0.001f) return;
            var st = g.Save();
            g.TranslateTransform(0, -(1f - e) * 6 * s);                       // turun sedikit saat membuka, naik saat menutup
            var sh = _ddRect; sh.Offset(0, 3 * s);
            using (var sp = Ui.Round(sh, 14 * s)) using (var sb = new SolidBrush(Color.FromArgb((int)(90 * e), 0, 0, 0))) g.FillPath(sb, sp);
            using var p = Ui.Round(_ddRect, 14 * s);
            using (var fb = new SolidBrush(Ui.Alpha(Ui.Mix(Ui.Card, Color.White, 0.10f), (int)(255 * e)))) g.FillPath(fb, p);
            using (var pen = new Pen(Ui.Alpha(Ui.Line, (int)(Ui.Line.A * e)), Math.Max(1f, s))) g.DrawPath(pen, p);
            for (int i = 0; i < dd.Count; i++)
            {
                var ir = new RectangleF(_ddRect.X + 4 * s, _ddRect.Y + 4 * s + i * 34 * s, _ddRect.Width - 8 * s, 34 * s);
                bool sel = i == dd.Value;
                if (i == _ddHot)
                {
                    using var ip = Ui.Round(ir, 10 * s);
                    using var hb = new SolidBrush(Ui.Alpha(Ui.Accent, (int)(40 * e)));
                    g.FillPath(hb, ip);
                }
                using var tb = new SolidBrush(Ui.Alpha(sel ? Ui.Accent : Ui.Text, (int)(255 * e)));
                g.DrawString(dd.Opt(i), Ui.F(14 * s, sel), tb, new RectangleF(ir.X + 12 * s, ir.Y, ir.Width - 36 * s, ir.Height), Ui.LeftMid);
                if (sel)
                {
                    float cx = ir.Right - 16 * s, cy = ir.Y + ir.Height / 2;
                    using var cp = new Pen(Ui.Alpha(Ui.Accent, (int)(255 * e)), 1.8f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
                    g.DrawLines(cp, new[] { new PointF(cx - 4f * s, cy), new PointF(cx - 1f * s, cy + 3f * s), new PointF(cx + 4.5f * s, cy - 3.5f * s) });
                }
            }
            g.Restore(st);
        }

        // hit test
        void HitTest(Point p, out int nav, out int row, out int zone)
        {
            nav = -1; row = -1; zone = -1;
            float s = S;
            if (p.X < SideW * s)
            {
                for (int i = 0; i < _navNames.Length; i++) if (NavRect(i, s).Contains(p)) nav = i;
                return;
            }
            var card = CardRect(s);
            if (!card.Contains(p) || p.Y < (CardY - 6) * s) return;
            float y = card.Y;
            for (int i = 0; i < Rows.Count; i++)
            {
                float h = Rows[i].Height * s;
                var rr = new RectangleF(card.X, y, card.Width, h);
                if (rr.Contains(p)) { row = i; zone = Rows[i].Zone(p, rr, s); return; }
                y += h;
            }
        }

        // Keyboard: panah atas / bawah = pindah baris, kiri / kanan = pindah halaman, Enter / Spasi = ubah, Esc = tutup daftar
        protected override bool IsInputKey(Keys k) =>
            k is Keys.Up or Keys.Down or Keys.Left or Keys.Right or Keys.Home or Keys.End or Keys.Enter or Keys.Space || base.IsInputKey(k);

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); CloseDd(true); Invalidate(); }

        static bool Actionable(Row r) => r is SwitchRow or PillRow or DropdownRow or ActionRow;

        void MoveKb(int dir)
        {
            int n = Rows.Count;
            if (n == 0) return;
            int i = _kbRow;
            for (int k = 0; k < n; k++)
            {
                i = i < 0 ? (dir > 0 ? 0 : n - 1) : i + dir;
                if (i < 0 || i >= n) { i = Math.Clamp(i, 0, n - 1); break; }
                if (Actionable(Rows[i])) { _kbRow = i; EnsureVisible(i); Invalidate(); return; }
            }
        }

        void EnsureVisible(int i)
        {
            float s = S;
            var rr = RowRect(i, s);
            if (rr.Y < CardY * s) ScrollBy(rr.Y - CardY * s - 8 * s);
            else if (rr.Bottom > Height - 70 * s) ScrollBy(rr.Bottom - (Height - 70 * s));
        }

        void ActivateKb()
        {
            if (_kbRow < 0 || _kbRow >= Rows.Count) return;
            var r = Rows[_kbRow];
            if (r is DropdownRow) { OpenDropdown(_kbRow); return; }
            r.Click(1);
            if (_pagesLang != Settings.Lang) Relang();
            Kick();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            _kbShow = true;
            if (_ddOpen && Rows[_ddRow] is DropdownRow dd)
            {
                switch (e.KeyCode)
                {
                    case Keys.Down: _ddHot = _ddHot < 0 || _ddHot >= dd.Count - 1 ? 0 : _ddHot + 1; break;
                    case Keys.Up: _ddHot = _ddHot <= 0 ? dd.Count - 1 : _ddHot - 1; break;
                    case Keys.Home: _ddHot = 0; break;
                    case Keys.End: _ddHot = dd.Count - 1; break;
                    case Keys.Enter:
                    case Keys.Space:
                        { int pick = _ddHot; CloseDd(); if (pick >= 0) { dd.Choose(pick); if (_pagesLang != Settings.Lang) Relang(); Kick(); } break; }
                    case Keys.Left: case Keys.Right: CloseDd(); break;
                    default: return;
                }
                e.Handled = true; Invalidate();
                return;
            }
            switch (e.KeyCode)
            {
                case Keys.Down: MoveKb(1); break;
                case Keys.Up: MoveKb(-1); break;
                case Keys.Left: if (_page > 0) SetPage(_page - 1); break;
                case Keys.Right: if (_page < _navNames.Length - 1) SetPage(_page + 1); break;
                case Keys.Home: _kbRow = -1; MoveKb(1); break;
                case Keys.End: _kbRow = -1; MoveKb(-1); break;
                case Keys.Enter:
                case Keys.Space: ActivateKb(); break;
                default: return;
            }
            e.Handled = true;
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_sbDrag) { _sbDrag = false; Capture = false; Invalidate(); }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_sbDrag) { SbDragTo(e.Y); return; }
            if (_kbShow) { _kbShow = false; Invalidate(); }
            if (_ddOpen)
            {
                int it = DropdownItemAt(e.Location);
                Cursor = it >= 0 ? Cursors.Hand : Cursors.Default;
                if (it != _ddHot) { _ddHot = it; Invalidate(); }
                return;
            }
            var tb1 = SbThumb(S);
            bool hotSb = !tb1.IsEmpty && tb1.Contains(e.Location);
            if (hotSb != _sbHot) { _sbHot = hotSb; Invalidate(); }
            HitTest(e.Location, out int nav, out int row, out int zone);
            Cursor = (nav >= 0 || (row >= 0 && Rows[row].Hand(zone))) ? Cursors.Hand : Cursors.Default;
            if (nav != _hotNav || row != _hotRow || zone != _hotZone)
            {
                _hotNav = nav; _hotRow = row; _hotZone = zone;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hotNav = _hotRow = _hotZone = -1;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            var tb0 = SbThumb(S);
            if (e.Button == MouseButtons.Left && !tb0.IsEmpty && tb0.Contains(e.Location)) { _sbDrag = true; _sbGrab = e.Y - tb0.Y; Capture = true; Invalidate(); return; }
            if (_box2.Focused) Focus();
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button != MouseButtons.Left) return;
            _kbShow = false;
            if (_ddOpen)
            {
                int it = DropdownItemAt(e.Location);
                var dd = Rows[_ddRow] as DropdownRow;
                CloseDd();
                if (it >= 0 && dd != null) { dd.Choose(it); if (_pagesLang != Settings.Lang) Relang(); Kick(); }
                return;
            }
            HitTest(e.Location, out int nav, out int row, out int zone);
            if (nav >= 0) { if (nav != _page) SetPage(nav); return; }
            if (row >= 0 && Rows[row] is DropdownRow) { if (zone == 1) OpenDropdown(row); return; }
            if (row >= 0) { Rows[row].Click(zone); if (_pagesLang != Settings.Lang) Relang(); Kick(); }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            ScrollBy(-e.Delta / 120f * 56f * S);
        }

        // gambar
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Ui.Quality(g);
            float s = S, sw = SideW * s;
            g.Clear(Ui.Bg);

            // cahaya lavender lembut di sudut kanan atas area isi
            g.SetClip(new RectangleF(sw, 0, Width - sw, Height));
            using (var gp = new GraphicsPath())
            {
                gp.AddEllipse(Width - 420 * s, -270 * s, 620 * s, 450 * s);
                using var pg = new PathGradientBrush(gp)
                {
                    CenterColor = Ui.Alpha(Ui.Accent, 32),
                    SurroundColors = new[] { Color.FromArgb(0, Ui.Accent) }
                };
                g.FillPath(pg, gp);
            }
            g.ResetClip();

            using (var sb = new SolidBrush(Ui.Side)) g.FillRectangle(sb, 0, 0, sw, Height);
            using (var lp = new Pen(Ui.Line, 1f)) g.DrawLine(lp, sw - 0.5f, 0, sw - 0.5f, Height);

            PaintSidebar(g, s, sw);
            PaintContent(g, s);
            PaintDropdown(g, s);
        }

        void PaintSidebar(Graphics g, float s, float sw)
        {
            float lh = 28 * s, lx = 26 * s, ly = 28 * s;
            Ui.Logo(g, lx, ly, lh, _phase, true);
            float tx = lx + Ui.LogoWidth(lh) + 12 * s;
            using (var tb = new SolidBrush(Ui.Text))
                g.DrawString("IslandBar", Ui.F(17 * s, true), tb, new RectangleF(tx, 24 * s, sw - tx, 22 * s), Ui.LeftMid);
            using (var db = new SolidBrush(Ui.Dim))
                g.DrawString("Pengaturan", Ui.F(11.5f * s), db, new RectangleF(tx, 45 * s, sw - tx, 16 * s), Ui.LeftMid);

            for (int i = 0; i < _navNames.Length; i++)
            {
                var r = NavRect(i, s);
                bool sel = i == _page, hot = i == _hotNav;
                if (sel)
                {
                    using var p = Ui.Round(r, 12 * s);
                    using var fb = new SolidBrush(Ui.Alpha(Ui.Accent, 34));
                    g.FillPath(fb, p);
                    using var ib = new SolidBrush(Ui.Accent);
                    using var ip = Ui.Round(new RectangleF(r.X + 1 * s, r.Y + r.Height / 2 - 8 * s, 3 * s, 16 * s), 1.5f * s);
                    g.FillPath(ib, ip);
                }
                else if (hot)
                {
                    using var p = Ui.Round(r, 12 * s);
                    using var fb = new SolidBrush(Ui.Alpha(Color.White, 13));
                    g.FillPath(fb, p);
                }

                Ui.Icon(g, _navIcons[i], r.X + 26 * s, r.Y + r.Height / 2, s, sel ? Ui.Accent : (hot ? Ui.Text : Ui.Dim));
                using var nb = new SolidBrush(sel ? Ui.Text : (hot ? Ui.Text : Ui.Dim));
                g.DrawString(_navNames[i], Ui.F(14 * s, sel), nb, new RectangleF(r.X + 50 * s, r.Y, r.Width - 56 * s, r.Height), Ui.LeftMid);
            }
        }

        void PaintContent(Graphics g, float s)
        {
            if (_pgP >= 1f) { PaintContentBody(g, s); return; }
            int bw = Width, bh = Height;
            if (_pgBmp == null || _pgBmp.Width != bw || _pgBmp.Height != bh) { _pgBmp?.Dispose(); _pgBmp = new Bitmap(bw, bh, System.Drawing.Imaging.PixelFormat.Format32bppPArgb); }
            using (var bg = Graphics.FromImage(_pgBmp))
            {
                bg.Clear(Color.Transparent);
                Ui.Quality(bg);
                PaintContentBody(bg, s);
            }
            float e = Motion.EaseOut(_pgP);
            using var ia = Motion.AlphaAttr(e);
            g.DrawImage(_pgBmp, new Rectangle(0, (int)Math.Round((1f - e) * 10 * s), bw, bh), 0, 0, bw, bh, GraphicsUnit.Pixel, ia);      // halaman baru memudar masuk sambil naik sedikit
        }

        void PaintContentBody(Graphics g, float s)
        {
            float cx = ContentX(s), cw = ContentW(s);
            using (var tb = new SolidBrush(Ui.Text))
                g.DrawString(_titles[_page], Ui.F(26 * s, true), tb, new RectangleF(cx, 28 * s, cw, 34 * s), Ui.LeftMid);
            using (var db = new SolidBrush(Ui.Dim))
                g.DrawString(_subs[_page], Ui.F(13 * s), db, new RectangleF(cx, 62 * s, cw, 20 * s), Ui.LeftMid);

            var card = CardRect(s);
            g.SetClip(new RectangleF(ContentX(s) - 8 * s, (CardY - 8) * s, ContentW(s) + 16 * s, Height - (CardY - 8) * s));
            using (var path = Ui.Round(card, 16 * s))
            {
                using (var fb = new SolidBrush(Ui.Card)) g.FillPath(fb, path);
                g.SetClip(path, CombineMode.Intersect);
                float y = card.Y;
                using var dl = new Pen(Ui.Line, 1f);
                for (int i = 0; i < Rows.Count; i++)
                {
                    var row = Rows[i];
                    var rr = new RectangleF(card.X, y, card.Width, row.Height * s);
                    bool hot = i == _hotRow;
                    if (hot && row.Highlight)
                        using (var hb = new SolidBrush(Ui.Alpha(Color.White, 9))) g.FillRectangle(hb, rr);
                    row.Paint(g, rr, hot ? _hotZone : -1, s, this);
                    if (_kbShow && Focused && i == _kbRow)
                    {
                        var fr = RectangleF.Inflate(rr, -4 * s, -3 * s);
                        using var fp = Ui.Round(fr, 12 * s);
                        using var fpen = new Pen(Ui.Alpha(Ui.Accent, 210), Math.Max(1.5f, 2 * s));
                        g.DrawPath(fpen, fp);
                    }
                    y += rr.Height;
                    if (i < Rows.Count - 1) g.DrawLine(dl, card.X + 22 * s, y - 0.5f, card.Right - 22 * s, y - 0.5f);
                }
                g.SetClip(new RectangleF(ContentX(s) - 8 * s, (CardY - 8) * s, ContentW(s) + 16 * s, Height - (CardY - 8) * s));
                using var bp = new Pen(Ui.Line, Math.Max(1f, s));
                g.DrawPath(bp, path);
            }

            g.ResetClip();
            var th = SbThumb(s);
            if (!th.IsEmpty)                                                     // penunjuk geser: menebal saat disorot, bisa diseret
            {
                bool on = _sbHot || _sbDrag;
                float tw = (on ? 6f : 3f) * s;
                using var sp = Ui.Round(new RectangleF(Width - 9 * s - tw / 2f, th.Y, tw, th.Height), tw / 2f);
                using var sbr = new SolidBrush(Ui.Alpha(Color.White, on ? 96 : 46));
                g.FillPath(sbr, sp);
            }
        }
    }
}
