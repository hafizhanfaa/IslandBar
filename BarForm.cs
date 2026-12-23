using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using IslandBar.Services;
using static IslandBar.Native;

namespace IslandBar;

/// <summary>
/// Bar musik datar di taskbar (kiri area tray): cover, judul + artis, audio wave.
/// Tombol playback (prev / play-pause / next) ada di popup hover.
///
/// Halus tapi ringan:
///  - Lapisan statis (cover + teks) digambar sekali ke bitmap cache; tiap frame hanya blit + tombol + wave.
///  - Animasi fade-in memakai satu timer 16 ms yang HANYA hidup selama ada yang bergerak.
///  - Saat musik jalan hanya area wave yang digambar (±30 fps), dilewati jika perubahannya tak terlihat.
///  - Tanpa musik: bar menampilkan cuaca (disembunyikan bila cuaca dimatikan / belum ada data); capture audio berhenti.
///  - Saat pause: capture audio ditutup, timer berhenti setelah wave diam.
///  - Saat aplikasi fullscreen (game / video): bar disembunyikan dan semua kerja dijeda.
/// </summary>
public sealed class BarForm : Form
{
    // Ukuran (DIP; dikali skala DPI saat digambar)
    const float PadL = 6, CoverSize = 30, CoverRadius = 4;
    const float WxIdleX = 12f, WxArtR = 16f;                     // pil cuaca mandiri: angka rata kiri; gambar cuaca muncul dari tepi KANAN (WxArtR = ruang tambahan di kanan)
    const float TextX = 43, TitlePx = 13.5f, ArtistPx = 11.5f;   // judul lebih besar dari artis; blok teks (18 + 16) = tinggi cover (34)
    const float MinTextW = 30, MaxTextW = 140;     // batas lebar teks; judul / artis lebih panjang dari ini berjalan (marquee)
    const float WaveW = 70, WaveH = 18, CompactWaveWd = 50, CompactWaveH = 15;      // Compact*: spektrum bar lagu mode compact (lebih kecil)
    float _wvW = WaveW, _wvH = WaveH;                      // ukuran spektrum yang sedang ditampilkan (dianimasikan menuju WaveWNow / WaveHNow)
    static float WaveWNow => Settings.CompactBar ? CompactWaveWd : WaveW;
    static float WaveHNow => Settings.CompactBar ? CompactWaveH : WaveH;
    const float GapToTray = 4;
    const int Bars = AudioVisualizer.BandCount;           // bass di kiri -> treble di kanan, batang di tengah vertikal

    // Tata letak dinamis (DIP): bergeser mengikuti lebar teks lagu yang sedang diputar
    // transisi lagu (crossfade lapisan statis) & hotkey seek global
    Bitmap? _prevBmp;
    bool _trans;
    int _tdir = 1;
    bool _wxView, _viewSw;                    // tampilan bar saat popup di halaman cuaca; _viewSw = transisi sedang berpindah tampilan
    // Cuaca di bar (tanpa musik, atau saat popup di halaman cuaca)
    const float WxRightW = 50;               // lebar area suhu (kanan) saat bar hanya menampilkan cuaca
    float _idleK = 1f;                       // 1 = diputar, 0.5 = idle (redup); bergerak halus di antaranya
    long _idleT;
    long _transT0;
    const int TransMs = 260;
    bool _regSw;                                   // transisi pergantian wilayah (pil cuaca)
    int TransDur => Motion.Reduced ? 1 : _viewSw ? 400 : _regSw ? 340 : TransMs;       // pergantian tampilan musik <-> cuaca dibuat lebih lambat & halus
    const int HkSeekBack = 0x4B01, HkSeekFwd = 0x4B02;

    // judul berjalan (marquee) bila lebih panjang dari area teks
    readonly FrameTimer _marqT = new() { Interval = 1, Ambient = true };
    sealed class Marq                 // satu baris teks berjalan: strip berisi salinan berulang dengan jarak MarqGap
    {
        public string? Text; public Font? Font; public Brush? Br; public int H; public float W;       // teks digambar ulang tiap frame pada posisi pecahan (halus + tajam)
        public float Loop = 1f;       // panjang satu putaran (px): lebar teks + jarak
        public Bitmap? Strip; public string? Key;     // teks dirender sekali (2 salinan berjarak Loop) lalu hanya digeser: tanpa DrawString tiap frame
        public float LastOff = -1f;                    // offset yang terakhir digambar (lewati render saat jeda di awal putaran)
        public void Clear() { Text = null; Font = null; Br = null; }
        public void DropStrip() { Strip?.Dispose(); Strip = null; Key = null; LastOff = -1f; }
    }
    readonly Marq[] _mq = { new(), new() };           // 0 = judul, 1 = artis
    bool _marquee => _mq[0].Text != null || _mq[1].Text != null;
    long _marqT0;
    const float MarqGap = 36, MarqSpeed = 21;     // jarak antar salinan (dip) & kecepatan (dip / detik)
    const int MarqPauseMs = 2000;                 // jeda di awal tiap putaran
    float _textW = 150, _waveX = 212, _totalW = 306;       // _waveX / _totalW = nilai yang sedang ditampilkan (dianimasikan menuju _waveT / _totalT)
    float _waveT = 212, _totalT = 306;
    readonly FrameTimer _wAnim = new() { Interval = 1 };
    long _waT;
    bool _mqShared; float _mqLoop;                   // marquee satu wadah (judul + artis)
    Bitmap? _mBmp;
    Graphics? _mg;
    Font? _mFont, _mFontT;

    // State
    readonly MediaService _media;                  // pil cuaca dan bar monitor kedua memakai milik bar utama
    readonly AudioVisualizer _audio;
    readonly bool _ownsAv;                         // hanya bar utama yang mengelola media + tangkapan audio
    readonly float[] _bands = new float[AudioVisualizer.BandCount];
    readonly float[] _drawn = new float[AudioVisualizer.BandCount];

    readonly FrameTimer _frame = new() { Interval = 1, Ambient = true };     // wave: tiap refresh layar (render dilewati bila perubahan tak terlihat)
    long _hvT;
    readonly FrameTimer _anim = new() { Interval = 1 };     // fade-in (hidup hanya saat bergerak)
    readonly System.Windows.Forms.Timer _slow = new() { Interval = 3000 };
    readonly System.Windows.Forms.Timer _topTimer = new() { Interval = 60 };
    readonly System.Windows.Forms.Timer _hoverT = new() { Interval = 300 };  // jeda sebelum popup lirik muncul
    readonly System.Windows.Forms.Timer _leaveT = new() { Interval = 350 };  // jeda sebelum popup menutup
    LyricsPopup? _popup;

    /// <summary>Lagu yang sedang tampil (untuk header menu tray); null bila tidak ada musik.</summary>
    internal (string Title, string Artist, bool Playing)? NowPlaying => _info == null ? null : (_info.Title, _info.Artist, _info.IsPlaying);

    MediaInfo? _info;
    Bitmap? _cover, _coverView;
    Color _accent = Color.FromArgb(0xC9, 0xC9, 0xFF);
    bool _shown, _suspended;
    bool _fullDirty = true, _staticDirty = true;
    byte _alpha = 255;
    int _yOff;                                         // geser vertikal animasi buka / tutup (piksel)
    bool _closing;
    long _closeT0;
    Action? _afterClose;
    readonly FrameTimer _closeTm = new() { Interval = 1 };
    bool _fadeIn;
    bool _hoverIn;                                   // kursor di atas bar
    float _hv;                                       // 0..1 sorotan hover (pil halus di belakang bar)
    long _fadeT0;
    float _fadeDur = 260f, _rise = 10f;                // lama dan jarak naik animasi muncul (start pertama lebih panjang)
    static bool _introDone;

    // Permukaan gambar (DIB section dibungkus Bitmap GDI+)
    IntPtr _memDc, _dib, _oldBmp, _bits;
    Bitmap? _canvas, _staticBmp;
    Graphics? _g, _staticG;
    int _surfW, _surfH, _capW, _capH, _w, _h, _x, _y;      // _cap*: ukuran DIB sebenarnya (hanya membesar)
    float _vx;                                      // posisi X yang tampil: meluncur halus menuju _x (target) saat bar digeser / berpindah
    long _slT;
    readonly FrameTimer _slide = new() { Interval = 1 };
    float _s = 1f;

    // Alat gambar (dibuat sekali)
    readonly string _fontName = PickFont();
    readonly (string Name, FontStyle Style) _semi = PickSemi();
    Font? _font, _fontTitle, _fontWx, _fontWxU;
    const float WxNumPx = 24f, WxUnitPx = 12f;                   // pil cuaca: angka besar berbobot ringan + satuan kecil di atas (gaya tampilan, bukan teks tebal biasa)
    static readonly string WxFace = PickDisplayFace();
    static readonly string? WxNum = TempFont.Pick("Segoe UI"), WxUnit = TempFont.Pick("Segoe UI Light");
    static string PickDisplayFace()
    {
        try { using var fc = new System.Drawing.Text.InstalledFontCollection(); foreach (var n in new[] { "Segoe UI Variable Display", "Segoe UI Variable Small", "Segoe UI" }) if (fc.Families.Any(f => f.Name == n)) return n; } catch { }
        return "Segoe UI";
    }
    static void SplitTemp(string t, out string num, out string unit) { int i = t.IndexOf('°'); if (i < 0) { num = t; unit = ""; } else { num = t[..i]; unit = t[i..]; } }
    float WxTempWidth(Graphics g, string t)
    {
        SplitTemp(t, out var n, out var u);
        float s = Math.Max(0.01f, _s);
        if (_fontWx == null || _fontWxU == null) return 0;
        float a = g.MeasureString(n, _fontWx, 10000, StringFormat.GenericTypographic).Width, b = u.Length == 0 ? 0 : g.MeasureString(u, _fontWxU, 10000, StringFormat.GenericTypographic).Width;
        return (a + b) / s + 1;
    }
    Pen? _wavePen;
    SolidBrush? _waveBrush;
    readonly GraphicsPath _wavePath = new();
    readonly SolidBrush _white = new(Color.FromArgb(0xF5, 255, 255, 255));
    readonly SolidBrush _dim = new(Color.FromArgb(0xB3, 255, 255, 255));
    readonly SolidBrush _dimWx = new(Color.FromArgb(0xD8, 255, 255, 255));              // baris kedua pil cuaca: latarnya langit yang lebih terang, jadi teksnya lebih pekat
    readonly SolidBrush _placeholder = new(Color.FromArgb(0xFF, 0x33, 0x33, 0x33));
    // alpha 1 (hampir transparan) supaya seluruh bar bisa menerima klik; alpha 0 akan tembus klik
    readonly SolidBrush _clear = new(Color.FromArgb(1, 0, 0, 0));
    readonly StringFormat _fmt = new(StringFormat.GenericDefault)
    {
        Alignment = StringAlignment.Near,
        LineAlignment = StringAlignment.Center,
        Trimming = StringTrimming.EllipsisCharacter,
        FormatFlags = StringFormatFlags.NoWrap
    };

    // Pil cuaca pendamping: saat ada musik, bar kedua di samping bar lagu menampilkan cuaca
    readonly BarForm? _anchor;                // bukan null = ini pil cuaca (milik bar musik _anchor)
    BarForm? _pill;                           // pada bar musik: pil cuaca pendampingnya
    bool IsPill => _anchor != null;

    // Bar monitor kedua (mode "Kedua monitor"): bar lagu tambahan yang membaca media + spektrum dari bar utama (_src), tanpa MediaService / capture sendiri
    readonly BarForm? _src;
    bool IsMirror => _src != null;
    bool OnMirrorBar => IsMirror || (_anchor?.IsMirror ?? false);        // bar monitor kedua beserta pil cuacanya: bukan milik pil baterai
    internal BarForm? Peer;                    // pada bar utama: bar monitor kedua (menerima event hook yang sama)
    int MonIdx => _anchor != null ? _anchor.MonIdx : IsMirror ? 1 : (Settings.Monitor == 1 ? 1 : 0);      // 0 = monitor utama, 1 = monitor kedua

    public BarForm(BarForm? anchor = null, BarForm? mirrorOf = null)
    {
        _anchor = anchor;
        _src = mirrorOf;
        _ownsAv = anchor == null && mirrorOf == null;
        _media = anchor?._media ?? mirrorOf?._media ?? new();
        _audio = anchor?._audio ?? mirrorOf?._audio ?? new();
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        TopMost = true;
        Text = "IslandBar";
        Size = new Size(10, 10);

        _frame.Tick += OnFrame;
        _anim.Tick += OnAnim;
        _closeTm.Tick += (_, _) => CloseTick();
        _slide.Tick += (_, _) =>
        {
            if (!_shown || _suspended || _memDc == IntPtr.Zero) { _vx = _x; _slide.Stop(); return; }
            float dt = Motion.Dt(ref _slT);
            _vx += (_x - _vx) * Motion.K(0.24f, dt);                                      // meluncur ke slot: melambat mulus
            _blur += (_blurT - _blur) * Motion.K(0.3f, dt);                              // buram masuk / keluar halus
            bool posDone = Math.Abs(_x - _vx) < 0.4f, blurDone = Math.Abs(_blurT - _blur) < 0.01f;
            if (posDone) _vx = _x;
            if (blurDone) _blur = _blurT;
            if (posDone && blurDone) _slide.Stop();
            Push();
        };
        _wAnim.Tick += (_, _) =>
        {
            if (!_shown || _suspended || _memDc == IntPtr.Zero) { _totalW = _totalT; _waveX = _waveT; _wvW = WaveWNow; _wvH = WaveHNow; _wAnim.Stop(); return; }
            float k = Motion.K(0.2f, Motion.Dt(ref _waT));
            _totalW += (_totalT - _totalW) * k;
            _waveX += (_waveT - _waveX) * k;
            _wvW += (WaveWNow - _wvW) * k; _wvH += (WaveHNow - _wvH) * k;                  // spektrum mengecil / membesar halus bersama lebar bar
            if (Math.Abs(_totalT - _totalW) < 0.25f && Math.Abs(_waveT - _waveX) < 0.25f && Math.Abs(WaveWNow - _wvW) < 0.2f && Math.Abs(WaveHNow - _wvH) < 0.2f) { _totalW = _totalT; _waveX = _waveT; _wvW = WaveWNow; _wvH = WaveHNow; _wAnim.Stop(); }
            _staticDirty = true; _fullDirty = true;
            if (LayoutWindow(true)) Render(); else if (_w > 0) Render();
        };
        _slow.Tick += (_, _) => Relayout();
        WeatherService.Changed += OnWeatherData;
        _topTimer.Tick += (_, _) =>
        {
            _topTimer.Stop();
            CheckFullscreen();
            if (!_suspended) KeepOnTop();
            if (_topBurst > 0 && !_suspended) { _topBurst--; _topTimer.Interval = 120; _topTimer.Start(); }   // taskbar bisa naik ke atas bar sesaat setelah fullscreen
            else _topTimer.Interval = 60;
        };
        _marqT.Tick += (_, _) =>
        {
            if (!_shown || !Live || _suspended || !_marquee) { _marqT.Stop(); return; }
            if (_frame.Enabled && !_trans) return;           // timer wave sudah menggambar teks berjalan di frame yang sama: jangan dobel
            if (!_fullDirty && !_trans && _hv < 0.01f && !MarqueeMoved()) return;     // jeda di awal putaran: isi tidak berubah
            Render();
        };
        _hoverT.Tick += (_, _) => { _hoverT.Stop(); OpenPopup(); };
        _leaveT.Tick += (_, _) => { _leaveT.Stop(); if (_popup?.Editing == true) return; ClosePopup(); };   // sedang mengetik wilayah: jangan tutup
    }

    //  Jendela: layered, tidak mencuri fokus, tidak muncul di Alt+Tab
    const int WS_EX_LAYERED = 0x80000, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000, WS_EX_TOPMOST = 0x8;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TOPMOST;
            return cp;
        }
    }

    [System.Runtime.InteropServices.DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int val, int size);

    // Keluarkan jendela dari Aero Peek: saat kursor berhenti di pratinjau jendela di taskbar, Windows menyembunyikan jendela lain agar yang dipratinjau terlihat.
    // Tanpa ini bar (jendela teratas) ikut lenyap selama pratinjau.
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        try { int on = 1; DwmSetWindowAttribute(Handle, 12 /* DWMWA_EXCLUDED_FROM_PEEK */, ref on, 4); } catch { }
    }

    protected override bool ShowWithoutActivation => true;
    protected override void OnPaint(PaintEventArgs e) { }
    protected override void OnPaintBackground(PaintEventArgs e) { }

    static readonly uint TaskbarCreatedMsg = RegisterWindowMessage("TaskbarCreated");

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x0021) { m.Result = (IntPtr)3; return; } // WM_MOUSEACTIVATE -> MA_NOACTIVATE
        if (m.Msg == 0x02E0) { m.Result = IntPtr.Zero; BeginInvoke(new Action(Relayout)); return; }       // WM_DPICHANGED: skala dihitung sendiri dari monitor tujuan; WinForms tidak boleh mengubah ukuran jendela
        if (m.Msg == 0x0218 && (int)m.WParam == 0x8013 && m.LParam != IntPtr.Zero)      // WM_POWERBROADCAST / PBT_POWERSETTINGCHANGE (status layar)
        {
            try { Power.SetDisplayOff(System.Runtime.InteropServices.Marshal.ReadByte(m.LParam, 20) == 0); } catch { }
        }
        if (m.Msg == WM_HOTKEY)
        {
            int id = (int)m.WParam;
            if (id == HkSeekBack || id == HkSeekFwd) SeekHotkey(id == HkSeekFwd ? 1 : -1);
            return;
        }

        if ((uint)m.Msg == TaskbarCreatedMsg)
        {
            _ownerTried = IntPtr.Zero; // Explorer restart: pasang ulang owner
            BeginInvoke(new Action(Relayout));
        }
        else if (m.Msg == 0x007E || m.Msg == 0x001A) // WM_DISPLAYCHANGE / WM_SETTINGCHANGE
        {
            BeginInvoke(new Action(Relayout));
        }
        base.WndProc(ref m);
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        if (IsPill) { Settings.Changed += OnSettings; return; }   // pil cuaca: tanpa hook, hotkey, media; posisi mengikuti bar musik
        if (!IsMirror) InstallHook();                              // bar monitor kedua dipicu oleh hook bar utama (Peer)
        _fsT.Tick += (_, _) => { if (Power.Idle) return; if (Live) CheckFullscreen(); var pe = Peer; if (pe != null && pe.Live) pe.CheckFullscreen(); };
        _tbT.Tick += (_, _) => { try { TaskbarTick(); Peer?.TaskbarTick(); } catch { } };
        if (!IsMirror) { _fsT.Start(); _tbT.Start(); }                // bar monitor kedua dijalankan oleh timer bar utama (satu timer bersama)
        Settings.Changed += OnSettings;
        RegisterHotkeys();
        _media.Changed += info =>
        {
            if (IsDisposed || !IsHandleCreated) return;
            try { BeginInvoke(new Action(() => OnMedia(IsMirror ? CopyCover(info) : info))); } catch { }
        };
        if (IsMirror) { BeginInvoke(new Action(SyncFromSource)); return; }
        WatchDisplay();
        _ = InitMedia();
        WeatherService.Start();                                   // cuaca: bar saat tanpa musik + halaman kedua popup

        // Setelah start, kembalikan memori awal ke OS
        _ = Task.Delay(4000).ContinueWith(_ => TrimMemory());
    }

    // Layar mati / terkunci: capture audio dihentikan (frame clock berhenti sendiri lewat Power.Idle); menyala lagi = lanjut
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr RegisterPowerSettingNotification(IntPtr hRecipient, ref Guid setting, int flags);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool UnregisterPowerSettingNotification(IntPtr handle);
    static Guid _displayState = new("6fe69556-704a-47a0-8f24-c28d936fda47");     // GUID_CONSOLE_DISPLAY_STATE
    IntPtr _pwrNotify;
    bool _idleHooked;

    void WatchDisplay()
    {
        try { _pwrNotify = RegisterPowerSettingNotification(Handle, ref _displayState, 0); } catch { }
        if (!_idleHooked) { _idleHooked = true; Power.IdleChanged += OnIdleChanged; }
    }

    void OnIdleChanged()
    {
        if (IsDisposed || !IsHandleCreated) return;
        try
        {
            BeginInvoke(new Action(() =>
            {
                if (IsDisposed) return;
                if (Power.Idle) { AudioApply(null, false); return; }
                if (_info != null && !_suspended)
                {
                    AudioApply(_info.SourceApp, _info.IsPlaying);
                    if (_shown && !_frame.Enabled) _frame.Start();
                }
                _fullDirty = true;
                if (_shown && !_suspended) Render();
            }));
        }
        catch { }
    }

    // Ctrl+Alt+Kiri / Kanan: mundur / maju sekian detik (di mana saja)
    void RegisterHotkeys()
    {
        if (!IsHandleCreated || IsPill || IsMirror) return;
        UnregisterHotKey(Handle, HkSeekBack);
        UnregisterHotKey(Handle, HkSeekFwd);
        if (!Settings.KeyboardSeek) return;
        RegisterHotKey(Handle, HkSeekBack, 0x0003 /* MOD_ALT | MOD_CONTROL */, 0x25);
        RegisterHotKey(Handle, HkSeekFwd, 0x0003, 0x27);
    }

    async void SeekHotkey(int dir)
    {
        try { await _media.SeekByAsync(dir * Settings.SeekStepSec); } catch { }
    }

    void OnSettings()
    {
        if (!IsPill && Settings.MusicBar != _musicOn) { _musicOn = Settings.MusicBar; OnMedia(CopyCover(_rawMedia)); }          // salinan cover: aslinya sudah dimiliki / dibuang bar (mencegah bitmap yang sudah di-dispose)
        if (_info == null) ApplyWeatherIdle(false);               // saklar cuaca berubah
        RegisterHotkeys();
        CheckFullscreen();
        if (_wavePen != null) RebuildWavePen();                    // lebar batang spektrum mengikuti mode compact
        UpdateTextWidth();
        if (_shown && !_suspended) LayoutWindow(true);
        _staticDirty = true;
        _fullDirty = true;
        if (_shown && !_suspended) Render();
        SyncPill();
    }

    // Bitmap cover berpindah kepemilikan ke penerima pertama (bar utama); bar kedua memakai salinan sendiri
    static MediaInfo? CopyCover(MediaInfo? m)
    {
        if (m == null || m.NewCover == null) return m;
        try { return m with { NewCover = new Bitmap(m.NewCover) }; }
        catch { return m with { NewCover = null, CoverChanged = false }; }
    }

    // Bar kedua baru dibuat: ambil keadaan terkini dari bar utama
    void SyncFromSource()
    {
        if (IsDisposed || _src == null) return;
        var raw = _src._rawMedia;
        if (raw == null) { OnMedia(null); return; }
        Bitmap? c = null;
        try { if (_src._cover != null) c = new Bitmap(_src._cover); } catch { }
        OnMedia(raw with { NewCover = c, CoverChanged = c != null });
    }

    // Capture audio hanya dikelola bar utama
    void AudioApply(string? app, bool on) { if (_ownsAv) _audio.Apply(app, on); }

    async Task InitMedia()
    {
        try { await _media.InitAsync(); } catch { }
    }

    //  Media -> UI
    MediaInfo? _rawMedia; bool _musicOn = true;
    void OnMedia(MediaInfo? raw)
    {
        if (IsDisposed) return;
        _rawMedia = raw;
        var m = Settings.MusicBar ? raw : null;                    // pil lagu dihapus di pengaturan: dianggap tanpa musik
        var prev = _info;
        _info = m;

        if (m == null)
        {
            _cover?.Dispose(); _cover = null;
            _coverView?.Dispose(); _coverView = null;
            AudioApply(null, false);
            Array.Clear(_drawn);
            _frame.Stop();
            if (prev != null) ClosePopup();                              // (null berulang tanpa musik tidak boleh menutup popup cuaca)
            if (_shown) HideIsland();                                   // pil musik memudar di tempat; pil cuaca tidak disentuh
            SyncPill();
            _ = Task.Run(TrimMemory);   // tidak ada musik: kembalikan memori ke OS
            return;
        }

        if (m.CoverChanged)
        {
            _cover?.Dispose();
            _cover = m.NewCover;
            PrepareCoverView();
        }
        if (m.Accent != _accent)
        {
            _accent = m.Accent;
            RebuildWavePen();
            _staticDirty = true; _fullDirty = true;
        }
        if (m.CoverChanged || prev == null || prev.Title != m.Title || prev.Artist != m.Artist)
        {
            if (Settings.TrackTransition && !Motion.Reduced && _shown && !_suspended && prev != null && !_wxView && (m.CoverChanged || prev.Title != m.Title))
                BeginTransition();
            _staticDirty = true;
        }          // play/pause saja tidak perlu menggambar ulang teks & cover
        UpdateTextWidth();

        if (_suspended) return;          // aplikasi fullscreen: simpan saja, gambar nanti

        bool fromWx = prev == null && _shown;                     // dari bar cuaca ke musik: ukuran bar berubah, mulai dengan fade
        ShowIsland();
        if (fromWx) FadeRestart();
        if (_popup?.IsOpen == true) _popup.UpdateInfo(m, _cover);

        AudioApply(m.SourceApp, m.IsPlaying);   // capture hanya hidup saat musik diputar
        if (!_frame.Enabled) _frame.Start();

        _fullDirty = true;
        Render();
        SyncPill();
    }

    // Simpan tampilan lama; lagu baru memudar masuk sambil yang lama memudar keluar
    void BeginTransition()
    {
        if (_staticBmp == null) return;
        int w = _staticBmp.Width, h = _staticBmp.Height;
        if (_prevBmp == null || _prevBmp.Width != w || _prevBmp.Height != h)
        {
            _prevBmp?.Dispose();
            _prevBmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
        }
        using (var pg = Graphics.FromImage(_prevBmp))
        {
            pg.CompositingMode = CompositingMode.SourceCopy;
            pg.DrawImage(_staticBmp, new Rectangle(0, 0, w, h), 0, 0, w, h, GraphicsUnit.Pixel);
        }
        _tdir = Motion.PeekDir();
        _viewSw = false; _regSw = false;
        _trans = true;
        _transT0 = Motion.Now;
        StartAnim();
    }

    // Lebar area teks mengikuti judul / artis (diukur pada skala 1x agar tidak bergantung DPI), 96 - 260 DIP.
    // Lebih panjang dari batas: judul / artis berjalan (marquee). Compact = tanpa teks (cover + spektrum).
    const float CompactWaveX = 44, CompactPadR = 6;   // compact: hanya cover + spektrum, jarak dirapatkan

    void UpdateTextWidth()
    {
        if (_info == null && !WxIdle) return;
        float tw, wx, total;
        float rw = RightW();                                       // area kanan: suhu (hanya cuaca) / spektrum (musik)
        if (CompactNow)
        {
            tw = 0f;
            if (_info == null) { total = 2 * PadL + CoverSize; wx = total; }      // pil cuaca compact: hanya ikon, ruang kiri = kanan
            else { wx = CompactWaveX; total = wx + rw + CompactPadR; }
        }
        else
        {
            EnsureMeasure();
            string t1 = _info?.Title ?? WxTitle(), t2 = _info?.Artist ?? "";            // pil cuaca: hanya ikon + suhu
            float wT = _info == null ? WxTempWidth(_mg!, t1) : _mg!.MeasureString(t1, _mFontT!, 10000, StringFormat.GenericTypographic).Width;
            float wA = _mg!.MeasureString(t2, _mFont!, 10000, StringFormat.GenericTypographic).Width;
            tw = _info == null ? Math.Max(wT, 20f) + 3 : Math.Clamp(Math.Max(wT, wA) + 11, MinTextW, MaxTextW);      // cuaca: lebar mengikuti isi; musik: lebih panjang dari batas = berjalan
            if (WxDetail && WeatherService.Data is { } wdm) tw += WxMetaGap + WxMetaW(wdm) + WxMetaPad;             // pil cuaca detail: dua baris keterangan di kanan suhu
            wx = (_info == null ? WxIdleX : TextX) + tw + (_info == null ? 0 : 6); total = wx + rw + (_info == null ? 4 + WxArtR : 8);               // pil cuaca: ruang kanan = ruang kiri
        }
        if (Math.Abs(tw - _textW) < 0.5f && Math.Abs(_totalT - total) < 0.5f && Math.Abs(wx - _waveT) < 0.5f) return;

        _textW = tw; _waveT = wx; _totalT = total;
        if (!_shown || _suspended || _dragging || _w <= 0 || _fadeIn) { _waveX = wx; _totalW = total; _wvW = WaveWNow; _wvH = WaveHNow; _wAnim.Stop(); }      // belum tampil: langsung
        else { _waT = 0; _wAnim.Start(); }                                                                       // lebar pil berubah halus (easing berbasis waktu)
        _fullDirty = true;
        _staticDirty = true;
    }

    void EnsureMeasure()
    {
        if (_mg != null) return;
        _mBmp = new Bitmap(1, 1);
        _mg = Graphics.FromImage(_mBmp);
        _mg.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        _mFont = new Font(_fontName, ArtistPx, FontStyle.Regular, GraphicsUnit.Pixel);
        _mFontT = new Font(_semi.Name, TitlePx, _semi.Style, GraphicsUnit.Pixel);
    }

    // Lebar area kanan: spektrum tetap; suhu = lebar angka sebenarnya (tanpa ruang kosong di antara teks dan suhu)
    float RightW()
    {
        return _info != null ? WaveWNow : 0f;               // cuaca: suhu ada di baris pertama teks, tanpa area kanan
    }

    // Tepi atas judul sejajar tepi atas cover
    float TitleTop(float s) => _h / 2f - 15f * s;

    void ShowIsland()
    {
        if (_closing)
        {
            // Muncul lagi saat sedang menutup: lanjutkan dari transparansi saat ini
            _closeTm.Stop(); _closing = false; _afterClose = null;
            _fadeIn = true; _fadeT0 = Motion.Now - (long)(260 * _alpha / 255f);
            StartAnim();
        }
        if (!_shown)
        {
            _shown = true;
            _alpha = 0;                   // muncul dengan fade-in halus
            _fadeIn = true;
            _fadeT0 = Motion.Now;
            if (!_introDone)
            {
                if (!IsPill) _introDone = true;           // kemunculan pertama setelah start: lebih panjang dan naik lebih jauh, pil cuaca menyusul sebentar
                _fadeDur = 520f; _rise = 18f;
                if (IsPill) _fadeT0 += 120;
            }
            StartAnim();
            ShowWindow(Handle, 4 /* SW_SHOWNOACTIVATE */);
            EnsureOwner();
            _slow.Start();
        }
        LayoutWindow();
        KeepOnTop();
    }

    void HideIsland() => HideAnimated(null);

    /// <summary>Tutup dengan memudar + turun sedikit (isi terakhir dibekukan); done dipanggil setelah benar-benar tersembunyi.</summary>
    void HideAnimated(Action? done)
    {
        if (!_shown || _suspended || Power.Idle || !IsHandleCreated || _w <= 0 || _memDc == IntPtr.Zero || (_anchor != null && _anchor._suspended))
        {
            FinishHide(); done?.Invoke(); return;
        }
        ClosePopup();
        if (done != null) _afterClose += done;
        if (_closing) return;
        _closing = true; _fadeIn = false;
        _closeT0 = Motion.Now;
        _frame.Stop(); _anim.Stop(); _slide.Stop(); _marqT.Stop(); _wAnim.Stop();
        _closeTm.Start();
    }

    void CloseTick()
    {
        try
        {
            float t = Math.Clamp((Motion.Now - _closeT0) / 90f, 0f, 1f);
            float e = t * t;
            _alpha = (byte)Math.Clamp((int)(255 * (1f - e)), 0, 255);
            _yOff = (int)Math.Round(e * 8 * _s);
            if (_shown && !_suspended) Push();
            if (t >= 1f)
            {
                _closeTm.Stop();
                var cb = _afterClose; _afterClose = null;
                FinishHide();
                cb?.Invoke();
            }
        }
        catch { _closeTm.Stop(); FinishHide(); }
    }

    /// <summary>Keluar aplikasi: kedua bar memudar dulu, lalu done (maks. 700 ms).</summary>
    public void FadeOutThen(Action done)
    {
        bool fired = false;
        void Once() { if (fired) return; fired = true; done(); }
        var guard = new System.Windows.Forms.Timer { Interval = 700 };
        guard.Tick += (_, _) => { guard.Stop(); guard.Dispose(); Once(); };
        guard.Start();
        void Fin() { try { guard.Stop(); guard.Dispose(); } catch { } Once(); }
        if (!_shown && _pill?._shown == true) _pill.HideAnimated(Fin);       // tanpa musik: tunggu pil cuaca selesai memudar
        else { _pill?.HideAnimated(null); HideAnimated(Fin); }
    }

    void FinishHide()
    {
        _closing = false; _closeTm.Stop(); _yOff = 0; _fsHid = false;
        ClosePopup();
        _shown = false;
        _fadeIn = false;
        _alpha = 255;
        _frame.Stop();
        _anim.Stop();
        _slide.Stop();
        _slow.Stop();
        if (IsHandleCreated) ShowWindow(Handle, 0 /* SW_HIDE */);
        _pill?.Follow();                                // pil musik sudah selesai memudar: pil cuaca meluncur ke pojok kanan
    }

    //  Fullscreen: jeda total (CPU 0%) selama game / video layar penuh
    // Saat overlay tangkap layar aktif (PrtSc / Win+Shift+S), layar sudah dibekukan DAN memuat bar. Bar hidup disembunyikan supaya tidak
    // menumpuk di atas salinan beku dirinya (bar ganda); bar tetap terlihat di layar beku & di hasil tangkapan.
    static readonly string[] Builtin = { "screenclippinghost", "snippingtool", "screensketch", "sniptool" };
    long _resumedAt;
    bool _snip, _snipLight;

    static bool IsLightTaskbar()
    {
        try
        {
            using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return k?.GetValue("SystemUsesLightTheme") is int v && v != 0;
        }
        catch { return false; }
    }

    // Bar jadi buram (latar warna taskbar di bawah piksel transparan) selama overlay tangkap layar: menutup salinan beku bar
    // di layar beku sehingga tidak tampak ganda, tanpa menyembunyikan bar.
    void OpaqueBackdrop()
    {
        if (_canvas == null) return;
        int w = _canvas.Width, h = _canvas.Height;
        var rect = new Rectangle(0, 0, w, h);
        var bd = _canvas.LockBits(rect, System.Drawing.Imaging.ImageLockMode.ReadWrite, PixelFormat.Format32bppPArgb);
        try
        {
            int bytes = Math.Abs(bd.Stride) * h;
            var buf = new byte[bytes];
            System.Runtime.InteropServices.Marshal.Copy(bd.Scan0, buf, 0, bytes);
            int bgR = _snipLight ? 0xF3 : 0x20, bgG = _snipLight ? 0xF3 : 0x20, bgB = _snipLight ? 0xF3 : 0x20;
            for (int i = 0; i < bytes; i += 4)
            {
                int inv = 255 - buf[i + 3];
                buf[i] = (byte)Math.Min(255, buf[i] + bgB * inv / 255);
                buf[i + 1] = (byte)Math.Min(255, buf[i + 1] + bgG * inv / 255);
                buf[i + 2] = (byte)Math.Min(255, buf[i + 2] + bgR * inv / 255);
                buf[i + 3] = 255;
            }
            System.Runtime.InteropServices.Marshal.Copy(buf, 0, bd.Scan0, bytes);
        }
        finally { _canvas.UnlockBits(bd); }
    }
    int _topBurst;
    bool _covSeen;

    long _hiddenAt;

    // Jendela yang lama tersembunyi saat game bisa tidak lagi menerima kursor; jendela baru pasti bersih. SyncPill() membuat pil cuaca lagi.
    void Rebuild()
    {
        try { _popup?.Dispose(); } catch { }
        _popup = null;
        try { _pill?.Dispose(); } catch { }
        _pill = null;
        DbgLog("pil cuaca dan popup dibuat ulang");
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point p);
    bool _lmb;

    // Diagnostik: saat tombol kiri ditekan di atas pil, catat jendela mana yang sebenarnya berada di bawah kursor
    void ProbeClick()
    {
        bool down = (GetAsyncKeyState(1) & 0x8000) != 0;
        if (down == _lmb) return;
        _lmb = down;
        if (!down) return;
        var p = Cursor.Position;
        foreach (var f in new[] { this, _pill })
        {
            if (f == null || f.IsDisposed || !f._shown || !new Rectangle((int)f._vx, f._y, f._w, f._h).Contains(p)) continue;
            var h = WindowFromPoint(p);
            var cls = new System.Text.StringBuilder(64);
            GetClassName(h, cls, cls.Capacity);
            GetFgPid(h, out uint pid);
            string proc = "?";
            try { using var pr = System.Diagnostics.Process.GetProcessById((int)pid); proc = pr.ProcessName; } catch { }
            f.DbgLog($"mouse ditekan di pil: kena={(h == f.Handle ? "pil ini" : proc + "/" + cls)} alpha={f._alpha}");
        }
    }

    // Sehabis disembunyikan, status kursor / seretan / hover bisa menggantung (MouseLeave & MouseUp tidak pernah datang): bersihkan
    void ResetInput()
    {
        _hoverT.Stop(); _leaveT.Stop();
        _hoverIn = false; _coverHot = false;
        try { Cursor = Cursors.Default; } catch { }
        if (_dragging) EndDrag();
        _down = false; _dragging = false; _wasDrag = false;
        if (PillOrder.Active) PillOrder.End();
        _forceX = null; _blurT = 0f;
    }

    // Catatan singkat untuk melacak bug: %LOCALAPPDATA%\IslandBar\fullscreen.log (maksimal ±60 KB, tidak dikirim ke mana pun)
    static long _dbgAt;
    void DbgLog(string what)
    {
        try
        {
            long now = Motion.Now;
            if (what.StartsWith("mouse saat") && now - _dbgAt < 3000) return;
            _dbgAt = now;
            var dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "IslandBar");
            System.IO.Directory.CreateDirectory(dir);
            var f = System.IO.Path.Combine(dir, "fullscreen.log");
            if (System.IO.File.Exists(f) && new System.IO.FileInfo(f).Length > 60000) System.IO.File.Delete(f);
            var pl = _pill;
            System.IO.File.AppendAllText(f, $"{DateTime.Now:HH:mm:ss.fff} {(IsPill ? "pill" : IsMirror ? "mirror" : "bar")} {what} | susp={_suspended} tbGone={_tbGone} shown={_shown} live={Live} idle={Power.Idle} snip={_snip} popup={_popup?.IsOpen} pillShown={pl?._shown} fg={Native.ForegroundName()}\n");
        }
        catch { }
    }

    void CheckFullscreen()
    {
        if (IsPill) return;                              // pil cuaca mengikuti bar musik (lihat WxIdle)
        // Status "ada aplikasi layar penuh" dari Windows terlambat padam setelah keluar fullscreen, jadi hanya dipakai untuk MASUK
        // (dan tidak dalam 3 dtk setelah bar muncul lagi). Untuk KELUAR cukup jendela latar depan: tidak lagi menutupi layar = langsung tampil.
        bool stale = _suspended || Motion.Now - _resumedAt < 3000;
        // Overlay tangkap layar (PrtSc / Win+Shift+S) = jendela layar penuh, tetapi BUKAN alasan menyembunyikan bar:
        // bar tetap tampil, hanya diberi latar buram (lihat OpaqueBackdrop) agar menutup salinan beku dirinya.
        bool snip = Native.IsForegroundProcessIn(Builtin);
        if (snip != _snip)
        {
            _snip = snip;
            _rHold = Motion.Now + (snip ? 120000 : 5000);       // posisi dibekukan selama tangkap layar + 5 dtk sesudahnya
            if (_snip) _snipLight = IsLightTaskbar();
            _fullDirty = true;
            if (!_suspended) Render();
        }
        bool cover = !snip && Settings.HideOnFullscreen && (FsProbe.ForegroundCoversScreen(_barMon) || (!stale && Native.IsFullscreenAppRunning() && FsProbe.ForegroundOnBarMonitor(_barMon)));
        bool fs = cover || _tbGone;               // taskbar tersembunyi / hilang (auto-hide, layar penuh): bar ikut hilang seketika
        if (fs == _suspended) return;
        _suspended = fs;
        _trans = false;                                 // jangan bawa crossfade setengah jalan melewati fullscreen / layar tangkapan
        if (!fs) { _resumedAt = Motion.Now; _rHold = Math.Max(_rHold, _resumedAt + 3000); ResetInput(); _pill?.ResetInput(); }
        if (fs) _hiddenAt = FsProbe.ForegroundCoversScreen(_barMon) ? Motion.Now : 0;
        else if (_hiddenAt != 0 && Motion.Now - _hiddenAt > 10000) Rebuild();   // lama tersembunyi (game): buat ulang jendela pil cuaca & popup
        DbgLog(fs ? "sembunyi (layar penuh / taskbar hilang)" : "tampil lagi");

        if (fs)
        {
            if (IsHandleCreated) ShowWindow(Handle, 0);                    // sembunyikan dulu, baru bersih-bersih: tidak ada yang menunda hilangnya
            var pl = _pill;
            if (pl != null && pl.IsHandleCreated) ShowWindow(pl.Handle, 0);
            ClosePopup();
            _frame.Stop();
            _anim.Stop();
            AudioApply(null, false);
        }
        else if (Live && _shown)
        {
            ShowWindow(Handle, 4);
            SetWindowPos(Handle, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);   // langsung di atas taskbar
            _topBurst = 8; _topTimer.Stop(); _topTimer.Start();                                            // cek ulang beberapa kali (taskbar naik belakangan)
            if (_info != null) { AudioApply(_info.SourceApp, _info.IsPlaying); if (!_frame.Enabled) _frame.Start(); }
            LayoutWindow();
            _staticDirty = true; _fullDirty = true;                                                       // teks berjalan ikut dimulai lagi lewat gambar ulang
            Render();
        }
        else if (Live)
        {
            // media / cuaca tiba saat fullscreen: tampilkan sekarang
            ShowIsland();
            if (_info != null) { AudioApply(_info.SourceApp, _info.IsPlaying); if (!_frame.Enabled) _frame.Start(); }
            _fullDirty = true;
            Render();
        }
        SyncPill();
    }

    //  Frame wave: berhenti sendiri saat pause & wave sudah diam
    void OnFrame(object? sender, EventArgs e)
    {
        if (!_shown || _info == null || _suspended) { _frame.Stop(); return; }

        if (_src != null) Array.Copy(_src._bands, _bands, _bands.Length);      // bar kedua: spektrum dari bar utama
        else _audio.Update(_bands);

        float dMax = 0, vMax = 0;
        for (int i = 0; i < _bands.Length; i++)
        {
            dMax = Math.Max(dMax, Math.Abs(_bands[i] - _drawn[i]));
            vMax = Math.Max(vMax, _bands[i]);
        }

        long nowI = Motion.Now;
        float dtI = Math.Clamp(nowI - _idleT, 0L, 50L); _idleT = nowI;
        float tk = _info.IsPlaying ? 1f : 0.5f;
        bool idleMoving = Math.Abs(_idleK - tk) > 0.004f;
        if (idleMoving) _idleK += (tk - _idleK) * (1f - MathF.Exp(-dtI / 350f)); else _idleK = tk;     // transisi halus ke / dari idle

        if (dMax >= 0.012f || idleMoving || (_marquee && MarqueeMoved()))       // perubahan tak terlihat: lewati render
        {
            Array.Copy(_bands, _drawn, _bands.Length);
            Render();
        }
        else if (vMax == 0f && !_info.IsPlaying && !idleMoving && !_marquee)
        {
            _frame.Stop();                      // 0 wake-up sampai ada event baru
        }
    }

    //  Animasi UI (fade-in). Timer hanya hidup saat ada yang bergerak.
    void StartAnim()
    {
        if (!_anim.Enabled) _anim.Start();
    }

    void OnAnim(object? sender, EventArgs e)
    {
        if (!_shown || !Live || _suspended) { _anim.Stop(); return; }

        bool active = false, changed = false;

        if (_fadeIn)
        {
            float t = Motion.Reduced ? 1f : (Motion.Now - _fadeT0) / _fadeDur;
            if (t < 0f) t = 0f;
            if (t >= 1f) { t = 1f; _fadeIn = false; }
            float eo = Motion.EaseOut(t);
            _alpha = (byte)(255 * eo);
            _yOff = (int)Math.Round((1f - eo) * _rise * _s);
            if (!_fadeIn) { _fadeDur = 260f; _rise = 10f; }
            changed = true;
            if (_fadeIn) active = true;
        }

        if (_trans)
        {
            changed = true;
            if (Motion.Now - _transT0 < TransDur) active = true;   // frame terakhir digambar DrawAll
        }

        if (_wxAnimOn)                                  // transisi wilayah pil cuaca: gambar ulang tiap frame sampai selesai
        {
            changed = true; _staticDirty = true;
            if (Motion.Now - _wxT0 < WxTransMs) active = true;
        }

        float hth = _hoverIn || _popup?.IsOpen == true ? 1f : 0f;
        if (_hv != hth)
        {
            _hv += (hth - _hv) * Motion.K(0.24f, Motion.Dt(ref _hvT));
            if (Math.Abs(hth - _hv) < 0.02f) _hv = hth;
            changed = true;
            if (_hv != hth) active = true;
        }

        float cth = _coverHot ? 1f : 0f;
        if (_cvK != cth)
        {
            _cvK += (cth - _cvK) * Motion.K(0.30f, Motion.Dt(ref _cvT));
            if (Math.Abs(cth - _cvK) < 0.02f) _cvK = cth;
            changed = true;
            if (_cvK != cth) active = true;
        }
        else _cvT = 0;

        if (changed) { _fullDirty = true; Render(); }
        if (!active) _anim.Stop();
    }

    //  Render
    void Render()
    {
        if (_closing || !_shown || !Live || _suspended || _w <= 0 || _h <= 0) return;      // saat menutup, isi terakhir dibekukan (tidak digambar ulang sebagai cuaca)
        EnsureSurface();
        if (_fullDirty || _hv > 0.01f || _cvK > 0.01f || _trans) { DrawAll(); _fullDirty = false; }
        else { if (!_trans) DrawMarquee(); DrawWave();  }
        if (_snip) { OpaqueBackdrop(); _fullDirty = true; }   // lapisan opak merusak area wave/marquee parsial: gambar penuh tiap frame
        Push();
    }

    // Lapisan statis: cover + judul + artis (digambar saat lagu berubah saja)
    void DrawStatic()
    {
        var g = _staticG!;
        g.CompositingMode = CompositingMode.SourceCopy;
        g.Clear(Color.FromArgb(1, 0, 0, 0));
        g.CompositingMode = CompositingMode.SourceOver;

        float s = _s, cy = _h / 2f;

        if (WxMode)                                       // tampilan cuaca: ikon di slot cover + dua baris teks
        {
            _mq[0].Clear(); _mq[1].Clear(); _mq[0].DropStrip(); _mq[1].DropStrip();
            var wd = WeatherService.Data;
            WxData? from = null; float te = 1f;
            if (_info == null && _wxAnimOn && _wxFrom != null)
            {
                float t = (Motion.Now - _wxT0) / (float)WxTransMs;
                if (t >= 1f) { _wxAnimOn = false; _wxFrom = null; }
                else { from = _wxFrom; te = Motion.InOut(t); }
            }
            if (wd != null && _info == null)               // latar pil = warna langit sesuai kondisi & siang / malam (berpindah halus antar wilayah)
            {
                var (skyT, skyB) = WeatherArt.Sky(WeatherService.Kind(wd.Code), wd.IsDay);
                if (from != null)
                {
                    var (fT, fB) = WeatherArt.Sky(WeatherService.Kind(from.Code), from.IsDay);
                    skyT = LerpC(fT, skyT, te); skyB = LerpC(fB, skyB, te);
                }
                float ph = Math.Min(_h - 2, 38 * s);
                var pr = new RectangleF(1.5f, (_h - ph) / 2f, _w - 3, ph);
                using var bp = RoundRect(pr, 8 * s);
                using (var lg = new LinearGradientBrush(new RectangleF(pr.X, pr.Y - 1, pr.Width, pr.Height + 2), Color.FromArgb(240, Darken(skyT, 0.22f)), Color.FromArgb(240, Darken(skyB, 0.22f)), 90f))
                    g.FillPath(lg, bp);
                using var bpen = new Pen(Color.FromArgb(44, 255, 255, 255), Math.Max(1f, s));
                g.DrawPath(bpen, bp);
            }
            if (wd != null && from != null) { DrawWxLayers(g, from, wd, te, s, cy); _marqT.Stop(); return; }
            if (wd != null && (_info != null || CompactNow))
            {
                float wsz = Math.Max(1, (int)Math.Round(CoverSize * s));
                WeatherArt.Icon(g, WeatherService.Kind(wd.Code), wd.IsDay, PadL * s + wsz / 2f, cy, wsz * 1.05f, 1f, wd.Rain);
            }
            if (CompactNow || wd == null) { _marqT.Stop(); return; }
            if (_info == null) { DrawWxBack(g, wd!, WxIdleX * s, cy, s); DrawWxTemp(g, WxTitle(), WxIdleX * s, cy, s); if (WxDetail) DrawWxMeta(g, wd!, s, cy); }
            else DrawLine(g, 0, WxTitle(), _fontTitle!, _white, new RectangleF(TextX * s, TitleTop(s), _textW * s, 16 * s));
            if (_info != null) DrawLine(g, 1, WxSub(), _font!, _dim, new RectangleF(TextX * s, cy + 1 * s, _textW * s, 14 * s));
            if (_marquee) { _marqT0 = Motion.Now; if (!_marqT.Enabled) _marqT.Start(); }
            else _marqT.Stop();
            return;
        }

        {                                                  // latar pil musik = gradasi gelap dari warna aksen cover
            float ph = Math.Min(_h - 2, 38 * s);
            var pr = new RectangleF(1.5f, (_h - ph) / 2f, _w - 3, ph);
            static Color Dk(Color c, float f, int a) => Color.FromArgb(a, (int)(c.R * f), (int)(c.G * f), (int)(c.B * f));
            using var bp = RoundRect(pr, 8 * s);
            using (var lg = new LinearGradientBrush(new RectangleF(pr.X, pr.Y - 1, pr.Width, pr.Height + 2), Dk(_accent, 0.40f, 236), Dk(_accent, 0.24f, 236), 90f))
                g.FillPath(lg, bp);
            using var bpen = new Pen(Color.FromArgb(40, 255, 255, 255), Math.Max(1f, s));
            g.DrawPath(bpen, bp);
        }

        int csz = Math.Max(1, (int)Math.Round(CoverSize * s));
        int cx0 = (int)Math.Round(PadL * s), cy0 = (int)Math.Round(cy - csz / 2f);
        using (var path = RoundRect(new RectangleF(cx0, cy0, csz, csz), CoverRadius * s))
        {
            if (_coverView != null)
            {
                using var tbr = new TextureBrush(_coverView, WrapMode.Clamp);
                tbr.TranslateTransform(cx0, cy0);
                g.FillPath(tbr, path);
            }
            else g.FillPath(_placeholder, path);
        }

        // tepi atas judul & tepi bawah artis sejajar dengan tepi atas / bawah cover (cy ± 17)
        _mq[0].Clear(); _mq[1].Clear();
        if (Settings.CompactBar) { _marqT.Stop(); _mq[0].DropStrip(); _mq[1].DropStrip(); return; }

        {                                                  // judul + artis = satu wadah: bila salah satu kepanjangan, keduanya berjalan serempak dengan putaran sama
            float mw0 = g.MeasureString(_info!.Title, _fontTitle!, 10000, StringFormat.GenericTypographic).Width;
            float mw1 = g.MeasureString(_info.Artist, _font!, 10000, StringFormat.GenericTypographic).Width;
            _mqShared = Math.Max(mw0, mw1) + 10 * s > _textW * s;
            _mqLoop = (float)Math.Ceiling(Math.Max(mw0, mw1) + MarqGap * s);      // bulat: salinan teks jatuh tepat di piksel, jadi akhir putaran identik dengan posisi awal
        }
        DrawLine(g, 0, _info!.Title, _fontTitle!, _white, new RectangleF(TextX * s, TitleTop(s), _textW * s, 16 * s));
        DrawLine(g, 1, _info.Artist, _font!, _dim, new RectangleF(TextX * s, cy + 1 * s, _textW * s, 14 * s));

        // Jam teks berjalan hanya diulang bila teksnya berganti (atau belum berjalan). Menggambar ulang pil (lebar beranimasi, hover) tidak boleh mengembalikan teks ke awal.
        string mkey = _info.Title + "\u0001" + _info.Artist;
        if (_marquee) { if (!_marqT.Enabled || mkey != _mqKey) _marqT0 = Motion.Now; _mqKey = mkey; if (!_marqT.Enabled) _marqT.Start(); }
        else { _marqT.Stop(); _mqKey = ""; _mq[0].DropStrip(); _mq[1].DropStrip(); }
    }
    string _mqKey = "";

    // Satu baris teks: diam bila muat, berjalan (marquee) bila lebih panjang dari area teks
    // Suhu di pil: angka besar tipis + satuan kecil sejajar puncak angka, dengan bayangan halus
    static float AscentPx(Font f) { var ff = f.FontFamily; return ff.GetCellAscent(f.Style) / (float)ff.GetEmHeight(f.Style) * f.Size; }

    StringFormat? _wxTf; SolidBrush? _wxSh, _wxHalo;
    FrameTimer? _rainTm;
    FrameTimer _rainT
    {
        get
        {
            if (_rainTm != null) return _rainTm;
            _rainTm = new FrameTimer { Interval = 1, Ambient = true };
            _rainTm.Tick += (_, _) =>
            {
                var d = WeatherService.Data;
                bool on = d != null && WeatherService.Kind(d.Code) == 8 && WxMode && _info == null && !CompactNow && _shown && Live && !_suspended && !_closing
                          && Settings.WeatherBar && !Motion.Reduced && !Power.Idle;
                if (!on) { _rainTm!.Stop(); _staticDirty = true; _fullDirty = true; Render(); return; }       // gambar akhir tanpa jam (diam)
                _staticDirty = true; _fullDirty = true; Render();
            };
            return _rainTm;
        }
    }

    void DrawWxTemp(Graphics g, string t, float x, float cy, float s)
    {
        SplitTemp(t, out var n, out var u);
        var tf = _wxTf ??= new StringFormat(StringFormat.GenericTypographic) { FormatFlags = StringFormatFlags.NoWrap };      // dipakai ulang: DrawStatic berjalan tiap frame saat transisi wilayah
        var sh = _wxSh ??= new SolidBrush(Color.FromArgb(46, 6, 16, 40));
        float nw = g.MeasureString(n, _fontWx!, 10000, tf).Width;
        float topN = cy - _fontWx!.Height / 2f, baseY = topN + AscentPx(_fontWx);            // angka dipusatkan; satuan ikut garis dasar yang sama
        _wxHalo ??= new SolidBrush(Color.FromArgb(46, 8, 18, 44));
        float hd = Math.Max(0.8f, 0.9f * s);                                                  // lingkar gelap tipis: angka putih tetap terbaca di atas awan putih
        g.DrawString(n, _fontWx, _wxHalo, x - hd, topN, tf); g.DrawString(n, _fontWx, _wxHalo, x + hd, topN, tf);
        g.DrawString(n, _fontWx, _wxHalo, x, topN - hd, tf); g.DrawString(n, _fontWx, _wxHalo, x, topN + hd, tf);
        g.DrawString(n, _fontWx, sh, x, topN + 1f * s, tf);
        g.DrawString(n, _fontWx, _white, x, topN, tf);
        if (u.Length == 0) return;
        float capN = baseY - 0.70f * _fontWx.Size;                                            // puncak huruf besar angka
        float topU = capN + 0.70f * _fontWxU!.Size - AscentPx(_fontWxU), ux = x + nw + 0.5f * s;   // satuan rata ATAS dengan angka
        g.DrawString(u, _fontWxU, sh, ux, topU + 1f * s, tf);
        g.DrawString(u, _fontWxU, _white, ux, topU, tf);
    }

    // Pil cuaca: tanpa ikon di samping suhu. Suasana cuaca digambar halus DI BELAKANG angka di sisi kiri: bentuk sederhana, gradasi lembut
    // (pekat di atas, memudar ke bawah), tanpa garis tebal / warna jenuh. Jenis cuaca dibedakan lewat bentuk dan nada warnanya.
    // Dipotong mengikuti bentuk pil; angka digambar sesudahnya dengan lingkar gelap sangat tipis agar tetap jelas.
    void DrawWxBack(Graphics g, WxData d, float x, float cy, float s)
    {
        float ph = Math.Min(_h - 2, 38 * s);
        using var clip = RoundRect(new RectangleF(1.5f, (_h - ph) / 2f, _w - 3, ph), 8 * s);
        var st = g.Save();
        g.SetClip(clip, CombineMode.Intersect);
        int wk = WeatherService.Kind(d.Code);
        bool storm = wk == 8 && !Motion.Reduced && !Power.Idle;                  // hanya badai yang beranimasi (kilat)
        ArtTime = storm ? Motion.Now : -1;
        if (storm && !_rainT.Enabled) _rainT.Start();                            // timer hanya hidup selama badai tampil
        ArtRain = d.Rain;
        try { DrawWxArt(g, wk, d.IsDay, _w + 4f * s, cy, s); } finally { ArtTime = -1; ArtRain = 0f; }          // pusat gambar di tepi kanan pil (x pemanggil = posisi angka, tidak dipakai)
        g.Restore(st);
    }

    // Gambar cuaca saja (tanpa klip); dipakai juga oleh pratinjau pil di menu pengaturan
    [ThreadStatic] internal static float ArtA;                                   // pengali opasitas gambar (0 = belum diatur → 1)
    static int Q(int a) => ArtA <= 0f ? a : (int)Math.Round(a * Math.Min(1f, ArtA));
    [ThreadStatic] internal static long ArtTime;                                 // jam animasi hujan (ms); < 0 / belum diatur = gambar diam

    [ThreadStatic] internal static float ArtRain;                                // curah hujan saat ini (mm) untuk jumlah tetes; <= 0 = tidak diketahui (jumlah bawaan jenis cuaca)
    // Jumlah tetes mengikuti derasnya hujan: makin deras makin banyak (2..6; badai 3..5). Tanpa data curah: gerimis 3, hujan 5, badai 4.
    internal static int DropCount(int kind, float mm)
    {
        int n = mm <= 0f ? (kind == 5 ? 3 : kind == 6 ? 5 : 4) : mm < 0.3f ? 2 : mm < 1f ? 3 : mm < 2.5f ? 4 : mm < 5f ? 5 : 6;
        return kind == 8 ? Math.Clamp(n, 3, 5) : n;
    }

    // Posisi mendatar tetes ke-i dari n (satuan s, relatif pusat): hujan merata di bawah awan; badai terbagi kiri dan kanan petir
    static float DropX(int kind, int i, int n)
    {
        if (kind != 8) { float step = Math.Min(6f, 22f / Math.Max(1, n - 1)); return -11f + (n <= 1 ? 11f : i * step) + (22f - step * (n - 1)) / 2f; }
        int left = (n + 1) / 2, right = n - left;
        if (i < left) return left == 1 ? -9f : -13f + i * (6.5f / (left - 1));
        int j = i - left; return right == 1 ? 6f : 3.5f + j * (6.5f / (right - 1));
    }

    // Tetesan air berpusat di (0,0): ujung runcing di atas, bawah bulat
    static GraphicsPath Drop(float w, float h)
    {
        float r = w / 2f, top = -h / 2f, cyb = h / 2f - r;
        var p = new GraphicsPath();
        p.AddBezier(0f, top, r * 0.2f, top + h * 0.28f, r, cyb - r * 1.1f, r, cyb);
        p.AddArc(-r, cyb - r, w, w, 0, 180);
        p.AddBezier(-r, cyb, -r, cyb - r * 1.1f, -r * 0.2f, top + h * 0.28f, 0f, top);
        p.CloseFigure();
        return p;
    }

    internal static void DrawWxArt(Graphics g, int kind, bool day, float x, float cy, float s)
    {
        var sm = g.SmoothingMode; g.SmoothingMode = SmoothingMode.AntiAlias;
        var po = g.PixelOffsetMode; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        var cq = g.CompositingQuality; g.CompositingQuality = CompositingQuality.HighQuality;

        float ax = x - 8f * s;                                                   // gambar berpusat di tepi kiri pil: hanya ujungnya yang menyentuh angka
        Color white = day ? Color.FromArgb(255, 255, 255) : Color.FromArgb(196, 208, 236);
        Color gray = day ? Color.FromArgb(214, 222, 236) : Color.FromArgb(132, 144, 176);
        Color slate = day ? Color.FromArgb(150, 166, 194) : Color.FromArgb(96, 108, 140);
        Color deep = day ? Color.FromArgb(108, 122, 152) : Color.FromArgb(72, 82, 112);
        Color gold = Color.FromArgb(255, 205, 96);

        switch (kind)
        {
            case 0:                                                                  // cerah: matahari lembut / bulan sabit tipis
                if (day) { Glow(g, ax, cy - 1 * s, 38 * s, Color.FromArgb(255, 140, 50), 90); Glow(g, ax, cy - 1 * s, 28 * s, gold, 150); WeatherArt.SunDisc(g, ax, cy - 1 * s, 7.5f * s, ArtA <= 0f ? 1f : Math.Min(1f, ArtA)); }
                else
                {
                    Glow(g, ax, cy - 1 * s, 24 * s, Color.FromArgb(150, 172, 255), 70);
                    using var cres = Crescent(ax, cy - 1.5f * s, 9.5f * s, 5f * s, -3.5f * s, 8.5f * s);        // jalur busur (bukan Region): tepi beranti-alias, tajam
                    using var mb = new LinearGradientBrush(cres.GetBounds(), Color.FromArgb(Q(245), 246, 249, 255), Color.FromArgb(Q(235), 214, 224, 250), 60f); g.FillPath(mb, cres);
                    using var star = new SolidBrush(Color.FromArgb(Q(160), 255, 255, 255));
                    g.FillEllipse(star, ax + 3 * s, cy - 14 * s, 1.8f * s, 1.8f * s); g.FillEllipse(star, ax - 12 * s, cy + 7 * s, 1.4f * s, 1.4f * s);
                }
                break;
            case 1:                                                                  // cerah berawan: matahari mengintip dari balik awan putih
                if (day) { Glow(g, ax - 5 * s, cy - 6 * s, 22 * s, gold, 110); WeatherArt.SunDisc(g, ax - 5 * s, cy - 6 * s, 6f * s, ArtA <= 0f ? 1f : Math.Min(1f, ArtA)); }
                else { Glow(g, ax - 5 * s, cy - 6 * s, 20 * s, Color.FromArgb(150, 172, 255), 60); }
                Cloud(g, ax + 5 * s, cy + 3 * s, 28 * s, white, 210);
                break;
            case 3:                                                                  // mendung: tiga lapis awan abu-abu, tebal tapi lembut
                Cloud(g, ax - 3 * s, cy - 4 * s, 30 * s, slate, 120);
                Cloud(g, ax + 9 * s, cy - 1 * s, 30 * s, gray, 150);
                Cloud(g, ax + 2 * s, cy + 5 * s, 36 * s, gray, 215);
                break;
            case 4:                                                                  // kabut: tiga kepulan kabut lembut (tepi memudar ke segala arah), bukan batang
                Mist(g, ax + 2 * s, cy - 8 * s, 34 * s, 9 * s, white, 120);
                Mist(g, ax - 2 * s, cy + 1 * s, 38 * s, 10 * s, white, 150);
                Mist(g, ax + 3 * s, cy + 10 * s, 30 * s, 8 * s, white, 105);
                break;
            case 5: case 6: case 8:                                                  // gerimis / hujan / badai: SATU gambar untuk semua tempat (pil, ikon kecil, per jam, per hari, peringatan, pengaturan)
            {
                bool storm = kind == 8;
                float flash = 1f;                                                    // petir: penuh bila gambar diam; di pil badai berdenyut mengikuti jadwal kilat menu (redup di antara kilatan)
                if (storm && ArtTime >= 0) flash = 0.4f + 0.6f * WeatherArt.Flash(ArtTime);
                Cloud(g, ax + 1 * s, cy - 3 * s, 32 * s, storm ? deep : slate, kind == 5 ? 190 : 225);
                if (storm && flash > 0.7f && ArtTime >= 0) Glow(g, ax + 1 * s, cy - 6 * s, 44 * s, Color.FromArgb(235, 240, 255), (int)(70 * (flash - 0.4f) / 0.6f));
                // Tetes air: bentuk tetesan (ujung runcing di atas, dasar bulat) berselang-seling dua baris, sedikit miring; lembut, tanpa garis gradasi
                int n = DropCount(kind, ArtRain);
                float dw = (kind == 5 ? 2.2f : 2.7f) * s, dh = (kind == 5 ? 4.6f : 5.6f) * s;
                using var dp = Drop(dw, dh);
                using var db = new SolidBrush(Color.FromArgb(Q(kind == 5 ? 175 : 215), 150, 205, 255));
                for (int i = 0; i < n; i++)
                {
                    float rx = ax + DropX(kind, i, n) * s, ry = cy + (7.5f + (i % 2) * 4f) * s;
                    var st = g.Save();
                    g.TranslateTransform(rx, ry); g.RotateTransform(12f);
                    g.FillPath(db, dp);
                    g.Restore(st);
                }
                if (storm)
                {
                    using var bolt = new SolidBrush(Color.FromArgb(Q((int)(235 * flash)), 255, 216, 92));
                    float bx = ax - 2 * s, by = cy + 3 * s;                            // petir sedikit ke kiri: ikon di pil terpotong di tepi kanan, di sini tetap kelihatan
                    g.FillPolygon(bolt, new[] { new PointF(bx + 2.2f * s, by), new PointF(bx - 1.8f * s, by + 5f * s), new PointF(bx + 0.4f * s, by + 5f * s), new PointF(bx - 1.2f * s, by + 9.5f * s), new PointF(bx + 3.4f * s, by + 3.6f * s), new PointF(bx + 1.2f * s, by + 3.6f * s) });
                }
                break;
            }
            case 7:                                                                  // salju: awan terang + butiran kecil berbeda ukuran
                Cloud(g, ax + 1 * s, cy - 3 * s, 32 * s, white, 205);
                using (var sb = new SolidBrush(Color.FromArgb(Q(220), 255, 255, 255)))
                    for (int i = 0; i < 5; i++) { float fx = ax - 9 * s + i * 6f * s, fy = cy + (6f + (i % 2) * 3.5f) * s, r = (1.1f + (i % 3) * 0.35f) * s; g.FillEllipse(sb, fx - r, fy - r, r * 2, r * 2); }
                break;
            default:                                                                 // berawan: dua lapis awan putih
                Cloud(g, ax + 9 * s, cy - 2 * s, 24 * s, white, 130);
                Cloud(g, ax + 1 * s, cy + 3 * s, 32 * s, white, 205);
                break;
        }
        g.SmoothingMode = sm; g.PixelOffsetMode = po; g.CompositingQuality = cq;
    }

    internal static Color WxDark(Color c) => Darken(c, 0.22f);

    // Awan: dua gumpalan di atas alas membulat, satu bentuk utuh (union), gradasi pekat di atas dan memudar ke bawah
    static void Cloud(Graphics g, float cx, float cy, float w, Color c, int a)
    {
        float h = w * 0.30f, bx = cx - w / 2f, by = cy - h / 2f + w * 0.06f;
        // satu jalur (bukan Region: Region tidak beranti-alias di GDI+) dengan isian Winding = gabungan gumpalan, tepi halus
        using var path = new GraphicsPath(FillMode.Winding);
        using (var p1 = new GraphicsPath()) { p1.AddArc(bx, by, h, h, 90, 180); p1.AddLine(bx + h / 2f, by, bx + w - h / 2f, by); p1.AddArc(bx + w - h, by, h, h, 270, 180); p1.CloseFigure(); path.AddPath(p1, false); }
        path.AddEllipse(bx + w * 0.16f, by - h * 0.62f, h * 1.15f, h * 1.15f);
        path.AddEllipse(bx + w * 0.40f, by - h * 0.98f, h * 1.45f, h * 1.45f);
        var bounds = new RectangleF(bx, by - h * 0.98f, w, h * 1.98f);
        // bayangan jatuh tipis di bawah awan (kedalaman)
        var st = g.Save();
        g.TranslateTransform(0f, w * 0.05f);
        using (var sb = new SolidBrush(Color.FromArgb(Q((int)(a * 0.20f)), 18, 30, 64))) g.FillPath(sb, path);
        g.Restore(st);
        // badan awan: terang di atas, makin biru-abu dan gelap ke dasar (tiga titik warna)
        Color shade = Color.FromArgb((int)(c.R * 0.55f + 112 * 0.45f), (int)(c.G * 0.55f + 128 * 0.45f), (int)(c.B * 0.55f + 164 * 0.45f));
        Color deepS = Color.FromArgb((int)(shade.R * 0.80f), (int)(shade.G * 0.82f), (int)(shade.B * 0.90f));
        Color mid = Color.FromArgb((int)((c.R + shade.R) / 2f), (int)((c.G + shade.G) / 2f), (int)((c.B + shade.B) / 2f));
        using (var br = new LinearGradientBrush(bounds, Color.FromArgb(Q(a), c), Color.FromArgb(Q((int)(a * 0.92f)), deepS), 90f))
        {
            br.InterpolationColors = new ColorBlend(3) { Positions = new[] { 0f, 0.5f, 1f }, Colors = new[] { Color.FromArgb(Q(a), c), Color.FromArgb(Q(a), mid), Color.FromArgb(Q((int)(a * 0.92f)), deepS) } };
            g.FillPath(br, path);
        }
        // sorot cahaya di puncak gumpalan (dipotong ke bentuk awan; sorot memudar sebelum mencapai tepi)
        st = g.Save();
        g.SetClip(path, CombineMode.Intersect);
        Glow(g, bx + w * 0.40f + h * 0.60f, by - h * 0.98f + h * 0.55f, h * 0.95f, Color.White, (int)(a * 0.60f));
        Glow(g, bx + w * 0.16f + h * 0.45f, by - h * 0.62f + h * 0.42f, h * 0.70f, Color.White, (int)(a * 0.45f));
        g.Restore(st);
    }

    // Bulan sabit = lingkaran (pusat cx,cy; jari-jari r) dikurangi lingkaran kedua (pusat digeser bx,by; jari-jari rb), sebagai satu jalur busur
    static GraphicsPath Crescent(float cx, float cy, float r, float bx, float by, float rb)
    {
        static float Ang(float x, float y) => MathF.Atan2(y, x) * 180f / MathF.PI;
        static float Nm(float x) { x %= 360f; if (x < 0) x += 360f; return x; }
        static float Dl(float x, float y) => Nm(x - y + 180f) - 180f;
        float d = MathF.Sqrt(bx * bx + by * by), aa = (r * r - rb * rb + d * d) / (2f * d), hh = MathF.Sqrt(Math.Max(0f, r * r - aa * aa));
        float ux = bx / d, uy = by / d, px = ux * aa, py = uy * aa;
        var p1 = new PointF(px - uy * hh, py + ux * hh); var p2 = new PointF(px + uy * hh, py - ux * hh);
        float thB = Ang(bx, by), a1 = Ang(p1.X, p1.Y), a2 = Ang(p2.X, p2.Y);
        float sw = Nm(a2 - a1); if (Math.Abs(Dl(a1 + sw / 2f, thB)) < 90f) sw -= 360f;
        float b2 = Ang(p2.X - bx, p2.Y - by), b1 = Ang(p1.X - bx, p1.Y - by);
        float sb = Nm(b1 - b2); if (Math.Abs(Dl(b2 + sb / 2f, thB + 180f)) > 90f) sb -= 360f;
        var path = new GraphicsPath();
        path.AddArc(cx - r, cy - r, 2 * r, 2 * r, a1, sw);
        path.AddArc(cx + bx - rb, cy + by - rb, 2 * rb, 2 * rb, b2, sb);
        path.CloseFigure();
        return path;
    }

    static void Mist(Graphics g, float cx, float cy, float w, float h, Color c, int a)
    {
        using var gp = new GraphicsPath();
        gp.AddEllipse(cx - w / 2, cy - h / 2, w, h);
        using var pg = new PathGradientBrush(gp) { CenterColor = Color.FromArgb(Q(a), c), SurroundColors = new[] { Color.FromArgb(0, c) }, CenterPoint = new PointF(cx, cy) };
        pg.FocusScales = new PointF(0.3f, 0.3f);
        g.FillEllipse(pg, cx - w / 2, cy - h / 2, w, h);
    }

    static void Disc(Graphics g, float cx, float cy, float r, Color top, Color bot)
    {
        var rc = new RectangleF(cx - r, cy - r, r * 2, r * 2);
        using var br = new LinearGradientBrush(rc, Color.FromArgb(Q(top.A), top), Color.FromArgb(Q(bot.A), bot), 90f);
        g.FillEllipse(br, rc);
    }

    static void Glow(Graphics g, float cx, float cy, float r, Color c, int a)
    {
        using var gp = new GraphicsPath();
        gp.AddEllipse(cx - r, cy - r, r * 2, r * 2);
        using var pg = new PathGradientBrush(gp) { CenterColor = Color.FromArgb(Q(a), c), SurroundColors = new[] { Color.FromArgb(0, c) }, CenterPoint = new PointF(cx, cy) };
        pg.Blend = new Blend { Positions = new[] { 0f, 0.2f, 0.4f, 0.6f, 0.8f, 1f }, Factors = new[] { 0f, 0.104f, 0.352f, 0.648f, 0.896f, 1f } };
        g.FillEllipse(pg, cx - r, cy - r, r * 2, r * 2);
    }

    void DrawLine(Graphics g, int idx, string text, Font font, Brush br, RectangleF r)
    {
        float s = _s;
        float w = g.MeasureString(text, font, 10000, StringFormat.GenericTypographic).Width;
        if (!(_info != null && _mqShared) && w + 10 * s <= r.Width) { g.DrawString(text, font, br, r, _fmt); return; }
        if (_info == null)                                 // cuaca: tanpa teks berjalan; terlalu panjang dipotong dengan "…"
        {
            using var ef = new StringFormat(_fmt) { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = _fmt.FormatFlags | StringFormatFlags.NoWrap };
            g.DrawString(text, font, br, r, ef);
            return;
        }

        // musik: judul dan artis yang terlalu panjang berjalan bersamaan (satu jam _marqT0 untuk kedua baris)
        var m = _mq[idx];
        int th = Math.Max(1, (int)Math.Round(r.Height));
        m.Loop = _mqLoop;                                  // panjang putaran sama untuk judul & artis: satu wadah, bergerak serempak
        m.Text = text; m.Font = font; m.Br = br; m.H = th; m.W = w + 12 * s;
    }

    // Teks berjalan (judul dan / atau artis): pulihkan latar statis di areanya lalu gambar potongan strip sesuai waktu
    // Profil kecepatan trapesium: dipercepat halus, jelajah tetap, diperlambat halus. Hasil 0..1 (jarak).
    static float MarqEase(float u, float a)
    {
        u = Math.Clamp(u, 0f, 1f);
        float v = 1f / (1f - a);
        if (u < a) return v * u * u / (2f * a);
        if (u > 1f - a) { float r = 1f - u; return 1f - v * r * r / (2f * a); }
        return v * (a / 2f + (u - a));
    }

    // Teks panjang: berjalan ke kiri sampai ujung teks terlihat penuh, berhenti sebentar, lalu kembali ke kanan sampai awalnya terlihat, berhenti, ulang (bolak-balik).
    // Judul dan artis memakai satu jam: jarak tempuhnya beda, tetapi lama tiap jalan sama, jadi keduanya berangkat dan berhenti bersamaan.
    float MarqView() => Math.Min(_textW * _s, _w - (int)Math.Round(TextX * _s));

    float MarqTravel(Marq m, float view) => m.Text == null ? 0f : Math.Max(0f, m.W - view);       // m.W sudah memuat 12 dip ruang kanan = lebar pudar tepi: ujung teks berhenti tepat di luar pudar

    float MarqOffset(Marq m, long t, float speed)
    {
        const float Ramp = 0.40f;                       // bagian waktu untuk mulai pelan / berhenti pelan (transisi jalan <-> berhenti); di tengah kecepatan tetap
        float view = MarqView(), d = MarqTravel(m, view);
        if (d <= 0.5f) return 0f;
        float dmax = Math.Max(MarqTravel(_mq[0], view), MarqTravel(_mq[1], view));
        float leg = dmax / speed * 1000f / (1f - Ramp);
        float ph = t % (2f * (MarqPauseMs + leg));
        if (ph < MarqPauseMs) return 0f;                // jeda di awal
        ph -= MarqPauseMs;
        if (ph < leg) return d * MarqEase(ph / leg, Ramp);                      // ke kiri
        ph -= leg;
        if (ph < MarqPauseMs) return d;                 // jeda: seluruh ujung teks terlihat
        ph -= MarqPauseMs;
        return d * (1f - MarqEase(ph / leg, Ramp));                             // kembali ke kanan
    }

    // true bila posisi teks berjalan berubah sejak digambar terakhir (selama jeda di awal putaran isinya identik: tidak perlu gambar ulang)
    bool MarqueeMoved()
    {
        long t = Motion.Now - _marqT0;
        float speed = MarqSpeed * _s;
        bool moved = false;
        for (int i = 0; i < 2; i++)
        {
            var m = _mq[i];
            if (m.Text == null) continue;
            if (Math.Abs(MarqOffset(m, t, speed) - m.LastOff) > 0.01f) moved = true;
        }
        return moved;
    }

    Graphics? _mqTg0, _mqTg1;

    void DrawMarquee()
    {
        if (!_marquee || _staticBmp == null) return;
        var g = _g!;
        float s = _s, cy = _h / 2f;
        int x = (int)Math.Round(TextX * s);
        int w = Math.Min((int)Math.Round(_textW * s), _w - x);
        if (w <= 0) return;
        if (!_marqT.Enabled) _marqT.Start();                // timer bisa berhenti saat bar sempat disembunyikan; selama ada teks berjalan harus hidup lagi
        long t = Motion.Now - _marqT0;
        float speed = MarqSpeed * s;

        for (int i = 0; i < 2; i++)
        {
            var m = _mq[i];
            if (m.Text == null || m.Font == null || m.Br == null) continue;
            int y = i == 0 ? (int)Math.Round(TitleTop(s)) : (int)Math.Round(cy + 1 * s), h = m.H;
            float off = MarqOffset(m, t, speed);
            m.LastOff = off;

            g.CompositingMode = CompositingMode.SourceCopy;
            g.DrawImage(_staticBmp, new Rectangle(x, y, w, h), x, y, w, h, GraphicsUnit.Pixel);
            g.CompositingMode = CompositingMode.SourceOver;

            // Teks digambar langsung pada posisi pecahan (anti-alias menempatkan glyph sub-piksel): tajam saat bergerak, tanpa interpolasi bitmap yang mengaburkan
            var tmp = _mqTmp[i];
            if (tmp == null || tmp.Width != w || tmp.Height != h)
            {
                tmp?.Dispose();
                tmp = _mqTmp[i] = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
                if (i == 0) { _mqTg0?.Dispose(); _mqTg0 = Graphics.FromImage(tmp); } else { _mqTg1?.Dispose(); _mqTg1 = Graphics.FromImage(tmp); }
                var ng = i == 0 ? _mqTg0! : _mqTg1!;
                ng.CompositingMode = CompositingMode.SourceCopy;
                ng.InterpolationMode = InterpolationMode.Bilinear;
                ng.PixelOffsetMode = PixelOffsetMode.Half;
            }
            var tg = i == 0 ? _mqTg0! : _mqTg1!;
            tg.CompositingMode = CompositingMode.SourceCopy; tg.Clear(Color.Transparent);
            tg.CompositingMode = CompositingMode.SourceOver; tg.TextRenderingHint = TextRenderingHint.AntiAlias;
            tg.DrawString(m.Text, m.Font, m.Br, new RectangleF(-off, 0, m.W + 4 * s, h), _mqFmt);
            int e = Math.Min(Math.Max(5, (int)Math.Round(12 * s)), w / 3);                   // lebar pudar tepi (dulu 24 dip: terlalu lebar)
            float kl = Math.Clamp(off / e, 0f, 1f);                                  // kiri memudar begitu teks bergeser, hilang lagi saat awal teks kembali ke kiri
            kl = kl * kl * (3f - 2f * kl);
            FadeEdges(tmp, e, Math.Max(3, e / 3), kl);                                   // kiri hanya sepertiga lebar kanan
            var im0 = g.InterpolationMode; var po0 = g.PixelOffsetMode;
            g.InterpolationMode = InterpolationMode.NearestNeighbor; g.PixelOffsetMode = PixelOffsetMode.None;
            g.DrawImage(tmp, new Rectangle(x, y, w, h), 0, 0, w, h, GraphicsUnit.Pixel);
            g.InterpolationMode = im0; g.PixelOffsetMode = po0;
        }
    }

    readonly StringFormat _mqFmt = new(StringFormat.GenericDefault) { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.None, FormatFlags = StringFormatFlags.NoWrap };
    byte[] _mqBuf = Array.Empty<byte>();
    readonly Bitmap?[] _mqTmp = new Bitmap?[2];

    // Redam alfa tepi bitmap teks: kanan selalu, kiri sebesar kl. Piksel premultiplied, jadi keempat kanal ikut diskalakan.
    void FadeEdges(Bitmap b, int e, int eL, float kl)
    {
        int w = b.Width, h = b.Height;
        var bd = b.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadWrite, PixelFormat.Format32bppPArgb);
        try
        {
            int stride = Math.Abs(bd.Stride), bytes = stride * h;
            if (_mqBuf.Length < bytes) _mqBuf = new byte[bytes];
            Marshal.Copy(bd.Scan0, _mqBuf, 0, bytes);
            for (int px = 0; px < Math.Max(e, eL); px++)
            {
                float f = px < e ? (px + 0.5f) / e : 1f; f = f * f * (3f - 2f * f);                                // kanan: lebar e
                float fx = px < eL ? (px + 0.5f) / eL : 1f; fx = fx * fx * (3f - 2f * fx);                        // kiri: lebih sempit (eL)
                float fl = 1f - kl + kl * fx;
                for (int py = 0; py < h; py++)
                {
                    int il = py * stride + px * 4, ir = py * stride + (w - 1 - px) * 4;
                    for (int c = 0; c < 4; c++) { _mqBuf[il + c] = (byte)(_mqBuf[il + c] * fl); _mqBuf[ir + c] = (byte)(_mqBuf[ir + c] * f); }
                }
            }
            Marshal.Copy(_mqBuf, 0, bd.Scan0, bytes);
        }
        finally { b.UnlockBits(bd); }
    }

    void DrawAll()
    {
        if (_staticDirty) { DrawStatic(); _staticDirty = false; }
        if (_trans && _prevBmp != null && _staticBmp != null && (_prevBmp.Size == _staticBmp.Size || IsPill) && !_suspended)
        {
            float tt = (Motion.Now - _transT0) / (float)TransDur;
            if (tt >= 1f) { _trans = false; Motion.Blit(_g!, _staticBmp, _w, _h); }
            else
            {
                var g = _g!;
                g.CompositingMode = CompositingMode.SourceCopy;
                g.Clear(Color.FromArgb(1, 0, 0, 0));
                g.CompositingMode = CompositingMode.SourceOver;
                float e = _viewSw ? Motion.InOut(tt) : Motion.EaseOut(tt);
                float fo = _viewSw ? 1f - Motion.Smooth(e / 0.6f) : 1f - e;                  // lama memudar lebih dulu, baru muncul sesudahnya (tanpa "redup di tengah")
                float fi = _viewSw ? Motion.Smooth((e - 0.3f) / 0.7f) : e;
                float sl = _viewSw ? 10f : _regSw ? 24f : 16f;
                int dx = (int)Math.Round(sl * _s * e);                 // geser ke samping: lama keluar ke kiri, baru masuk dari kanan
                int dn = (int)Math.Round(sl * _s * (1f - e));
                using (var ia = Motion.AlphaAttr(fo)) g.DrawImage(_prevBmp, new Rectangle(-_tdir * dx, 0, _prevBmp.Width, _prevBmp.Height), 0, 0, _prevBmp.Width, _prevBmp.Height, GraphicsUnit.Pixel, ia);
                using (var ib = Motion.AlphaAttr(fi)) g.DrawImage(_staticBmp, new Rectangle(_tdir * dn, 0, _w, _h), 0, 0, _w, _h, GraphicsUnit.Pixel, ib);
            }
        }
        else { _trans = false; Motion.Blit(_g!, _staticBmp!, _w, _h); }
        if (!_trans) DrawMarquee();
        DrawWave();
        
        DrawHover();
        DrawCoverButton(_g!);
    }

    // Sorotan hover: pil putih tipis + tepi halus di atas seluruh bar (memudar masuk / keluar)
    void DrawHover()
    {
        if (_hv < 0.01f) return;
        var g = _g!;
        float s = _s;
        float ph = Math.Min(_h - 2, 38 * s);                       // pil lebih pendek dari taskbar
        string hk = _w + "x" + _h + "@" + s;
        if (_hvPath == null || _hvKey != hk)                       // bentuk, kuas, dan pena dipakai ulang antar frame (hanya warnanya yang berubah)
        {
            _hvPath?.Dispose(); _hvPen?.Dispose();
            _hvPath = RoundRect(new RectangleF(1.5f, (_h - ph) / 2f, _w - 3, ph), 8 * s);
            _hvBrush ??= new SolidBrush(Color.White);
            _hvPen = new Pen(Color.White, Math.Max(1f, s));
            _hvKey = hk;
        }
        _hvBrush!.Color = Color.FromArgb((int)(20 * _hv), 255, 255, 255);
        g.FillPath(_hvBrush, _hvPath);
        _hvPen!.Color = Color.FromArgb((int)(56 * _hv), 255, 255, 255);
        g.DrawPath(_hvPen, _hvPath);
    }
    GraphicsPath? _hvPath; SolidBrush? _hvBrush; Pen? _hvPen; string? _hvKey;

    // Tombol putar / jeda: muncul di atas cover saat kursor di atasnya (tanpa mengubah lebar pil)
    bool _coverHot; float _cvK; long _cvT;                      // _cvK = kemunculan tombol (0..1, memudar)
    RectangleF CoverRect()
    {
        float s = _s, cy = _h / 2f;
        int csz = Math.Max(1, (int)Math.Round(CoverSize * s));
        return new RectangleF((int)Math.Round(PadL * s), (int)Math.Round(cy - csz / 2f), csz, csz);
    }
    bool OnCover(Point p) => _info != null && !WxMode && !IsPill && _w > 0 && CoverRect() is var r && r.Contains(p);

    void DrawCoverButton(Graphics g)
    {
        if (_cvK < 0.01f || _info == null || WxMode || IsPill) return;
        var r = CoverRect();
        float s = _s;
        using (var path = RoundRect(r, CoverRadius * s))
        using (var db = new SolidBrush(Color.FromArgb((int)(150 * _cvK), 0, 0, 0))) g.FillPath(db, path);
        float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f, u = r.Width * 0.22f * (0.7f + 0.3f * _cvK);       // ikon sedikit membesar saat muncul
        using var wb = new SolidBrush(Color.FromArgb((int)(255 * _cvK), 255, 255, 255));
        if (_info.IsPlaying)                                           // sedang diputar: tombol jeda
        {
            float bw = u * 0.62f, gap = u * 0.55f;
            g.FillRectangle(wb, cx - gap / 2f - bw, cy - u, bw, u * 2f);
            g.FillRectangle(wb, cx + gap / 2f, cy - u, bw, u * 2f);
        }
        else                                                           // dijeda: tombol putar
        {
            var old = g.SmoothingMode; g.SmoothingMode = SmoothingMode.AntiAlias;
            g.FillPolygon(wb, new[] { new PointF(cx - u * 0.7f, cy - u * 1.1f), new PointF(cx - u * 0.7f, cy + u * 1.1f), new PointF(cx + u * 1.1f, cy) });
            g.SmoothingMode = old;
        }
    }

    // Wave: hapus area wave lalu gambar 17 batang membulat
    void DrawWave()
    {
        if (_info == null) return;                         // cuaca: tanpa spektrum
        var g = _g!;
        float s = _s, cy = _h / 2f;

        int x0 = (int)(_waveX * s) - 3, w0 = (int)Math.Ceiling(WaveW * s) + 6;
        g.CompositingMode = CompositingMode.SourceCopy;
        if (_staticBmp != null)                            // pulihkan latar pil dari lapisan statis (bukan transparan)
        {
            int cx = Math.Max(0, x0), cw = Math.Min(_w, x0 + w0) - cx;
            if (cw > 0) g.DrawImage(_staticBmp, new Rectangle(cx, 0, cw, _h), cx, 0, cw, _h, GraphicsUnit.Pixel);
        }
        else g.FillRectangle(_clear, x0, 0, w0, _h);
        g.CompositingMode = CompositingMode.SourceOver;
        if (_info == null) return;

        float pitch = _wvW * s / Bars, bw = _wvW * s / Bars * 0.70f, maxH = _wvH * s;
        var baseCol = _accent;
        float c = (Bars - 1) / 2f;
        ViewAlphas(out float mA, out _);
        if (mA <= 0.01f) return;
        int idleA = (int)(baseCol.A * _idleK * mA);   // dijeda / tanpa audio: batang meredup halus
        for (int i = 0; i < Bars; i++)
        {
            float lv = _drawn[i];
            float x = _waveX * s + pitch * (i + 0.5f);
            float bh = Math.Max(bw, Math.Clamp(lv, 0f, 1f) * maxH);   // skala dB linear: tinggi batang = level sebenarnya
            // batang tengah sedikit lebih terang (campur putih hingga 38%), makin ke tepi makin mendekati warna aksen
            float k = 0.38f * (1f - Math.Abs(i - c) / c);
            _waveBrush!.Color = Color.FromArgb(idleA,
                (int)(baseCol.R + (255 - baseCol.R) * k), (int)(baseCol.G + (255 - baseCol.G) * k), (int)(baseCol.B + (255 - baseCol.B) * k));
            _wavePath.Reset();                                        // ujung sedikit membulat; satu path dipakai ulang supaya tidak ada alokasi tiap frame
            float d = Math.Min(bw, 1.7f * s), bx = x - bw / 2, by = cy - bh / 2f;
            _wavePath.AddArc(bx, by, d, d, 180, 90);
            _wavePath.AddArc(bx + bw - d, by, d, d, 270, 90);
            _wavePath.AddArc(bx + bw - d, by + bh - d, d, d, 0, 90);
            _wavePath.AddArc(bx, by + bh - d, d, d, 90, 90);
            _wavePath.CloseFigure();
            g.FillPath(_waveBrush, _wavePath);
        }
        _waveBrush!.Color = baseCol;
    }

    // Tampilan bar: musik (cover + judul + spektrum) <-> cuaca (ikon + kondisi + suhu). Musik memudar keluar, cuaca memudar masuk (jendela saling tumpang).
    void ViewAlphas(out float musicA, out float wxA)
    {
        if (_info == null) { musicA = 0f; wxA = 1f; return; }
        if (_trans && _viewSw)
        {
            float e = Motion.InOut(Math.Min(1f, (Motion.Now - _transT0) / (float)TransDur));
            float fo = 1f - Motion.Smooth(e / 0.6f), fi = Motion.Smooth((e - 0.3f) / 0.7f);   // sama dengan lapisan statis
            musicA = _wxView ? fo : fi;
            wxA = _wxView ? fi : fo;
        }
        else { musicA = _wxView ? 0f : 1f; wxA = 1f - musicA; }
    }

    bool WxIdle => _info == null && _anchor != null && Settings.WeatherBar && WeatherService.Data != null && !_anchor._suspended;     // pil cuaca berdiri sendiri: tampil selama cuaca aktif, tidak bergantung pada musik
    bool Live => _info != null || WxIdle;                                                   // ada sesuatu untuk ditampilkan
    bool CompactNow => _info != null && Settings.CompactBar;                                          // mode compact hanya untuk bar lagu; pil cuaca selalu tampil penuh
    bool WxMode => _info == null || _wxView;                                                // lapisan statis menampilkan cuaca

    // Baris 1: suhu dengan satuannya ("26°C"); baris 2: kondisi (atau peringatan cuaca buruk)
    static Color LerpC(Color a, Color b, float t) => Color.FromArgb((int)(a.A + (b.A - a.A) * t), (int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));

    void DrawWxContent(Graphics gg, WxData d, float s, float cy)
    {
        if (_info == null && !CompactNow) { DrawWxBack(gg, d, WxIdleX * s, cy, s); DrawWxTemp(gg, WxTitleOf(d), WxIdleX * s, cy, s); if (WxDetail) DrawWxMeta(gg, d, s, cy); return; }
        float wsz = Math.Max(1, (int)Math.Round(CoverSize * s));
        WeatherArt.Icon(gg, WeatherService.Kind(d.Code), d.IsDay, PadL * s + wsz / 2f, cy, wsz * 1.05f, 1f, d.Rain);
        if (!CompactNow) DrawWxTemp(gg, WxTitleOf(d), TextX * s, cy, s);
    }

    // Pil cuaca detail: garis pemisah tipis, lalu kondisi (atas) dan suhu tertinggi / terendah + peluang hujan atau suhu terasa (bawah)
    bool WxDetail => _info == null && Settings.WeatherPill == 1;
    const float WxMetaGap = 19f, WxMetaPad = 9f, WxMetaMax = 150f;       // jarak dari suhu, ruang tambahan sebelum gambar cuaca, lebar teks terbesar (dip)
    StringFormat? _wxMf; Pen? _wxSep;

    internal static (string Top, string Bottom) WxMeta(WxData d)
    {
        var next = d.Ahead(3);                                               // peluang hujan tertinggi dalam 3 jam ke depan
        int pop = next.Count == 0 ? 0 : next.Max(x => x.Pop);
        string tail = pop >= 30
            ? (WeatherService.Kind(d.Code) == 7 ? Tr.T("Salju", "Snow") : Tr.T("Hujan", "Rain")) + $" {pop}%"
            : Tr.T("Terasa", "Feels") + " " + WeatherService.Deg(d.Feels);
        return (WeatherService.Label(d.Code), $"{WeatherService.Deg(d.Hi)} / {WeatherService.Deg(d.Lo)}   {tail}");
    }

    float WxMetaW(WxData d)
    {
        EnsureMeasure();
        var (top, bottom) = WxMeta(d);
        float wa = _mg!.MeasureString(top, _mFontT!, 10000, StringFormat.GenericTypographic).Width;
        float wb = _mg.MeasureString(bottom, _mFont!, 10000, StringFormat.GenericTypographic).Width;
        return Math.Min(WxMetaMax, Math.Max(wa, wb) + 3f);
    }

    void DrawWxMeta(Graphics g, WxData d, float s, float cy)
    {
        if (_fontTitle == null || _font == null) return;
        var mf = _wxMf ??= new StringFormat(StringFormat.GenericTypographic) { LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
        var sep = _wxSep ??= new Pen(Color.FromArgb(56, 255, 255, 255), 1f);
        var shade = _wxSh ??= new SolidBrush(Color.FromArgb(46, 6, 16, 40));
        var (top, bottom) = WxMeta(d);
        float tx = (WxIdleX + Math.Max(WxTempWidth(g, WxTitleOf(d)), 20f) + 3f + WxMetaGap) * s, tw = WxMetaW(d) * s;
        float lx = (float)Math.Round(tx - 10f * s) + 0.5f;
        g.DrawLine(sep, lx, cy - 10f * s, lx, cy + 10f * s);
        var r1 = new RectangleF(tx, TitleTop(s) - 0.5f * s, tw, 16f * s);
        var r2 = new RectangleF(tx, cy + 1f * s, tw, 14f * s);
        var o1 = r1; o1.Offset(0, 1f * s);
        var o2 = r2; o2.Offset(0, 1f * s);
        g.DrawString(top, _fontTitle, shade, o1, mf); g.DrawString(bottom, _font, shade, o2, mf);
        g.DrawString(top, _fontTitle, _white, r1, mf); g.DrawString(bottom, _font, _dimWx, r2, mf);
    }

    // Dua lapisan isi (lama & baru) di atas satu latar yang sama: lama memudar & bergeser keluar, baru memudar & bergeser masuk; tidak ada kedipan latar
    void DrawWxLayers(Graphics g, WxData from, WxData to, float e, float s, float cy)
    {
        if (_wxLayer == null || _wxLayer.Width != _w || _wxLayer.Height != _h) { _wxLayer?.Dispose(); _wxLayer = new Bitmap(_w, _h, PixelFormat.Format32bppPArgb); }
        using var lg = Graphics.FromImage(_wxLayer);
        lg.SmoothingMode = g.SmoothingMode; lg.InterpolationMode = g.InterpolationMode; lg.PixelOffsetMode = g.PixelOffsetMode; lg.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        float sl = 16 * s;
        lg.CompositingMode = CompositingMode.SourceCopy; lg.Clear(Color.Transparent); lg.CompositingMode = CompositingMode.SourceOver;
        DrawWxContent(lg, from, s, cy);
        using (var ia = Motion.AlphaAttr(1f - Motion.Smooth(e / 0.65f)))
            g.DrawImage(_wxLayer, new Rectangle((int)Math.Round(-_tdir * sl * e), 0, _w, _h), 0, 0, _w, _h, GraphicsUnit.Pixel, ia);
        lg.CompositingMode = CompositingMode.SourceCopy; lg.Clear(Color.Transparent); lg.CompositingMode = CompositingMode.SourceOver;
        DrawWxContent(lg, to, s, cy);
        using (var ib = Motion.AlphaAttr(Motion.Smooth((e - 0.2f) / 0.8f)))
            g.DrawImage(_wxLayer, new Rectangle((int)Math.Round(_tdir * sl * (1f - e)), 0, _w, _h), 0, 0, _w, _h, GraphicsUnit.Pixel, ib);
    }

    static Color Darken(Color c, float k) => Color.FromArgb(c.A, (int)(c.R * (1f - k)), (int)(c.G * (1f - k)), (int)(c.B * (1f - k)));      // latar pil cuaca digelapkan sedikit agar angka dan gambar lebih kontras
    static string WxTitle() => WxTitleOf(WeatherService.Data);
    static string WxTitleOf(WxData? d)
    {
        if (d == null) return "";
        string t = WeatherService.Deg(d.Temp);
        if (t.Length > 0 && !char.IsLetter(t[^1])) t += Settings.TempUnit == 1 ? "F" : Settings.TempUnit == 0 ? "C" : "";
        return t;
    }
    static string WxSub()
    {
        var d = WeatherService.Data;
        return d == null ? "" : WeatherService.Label(d.Code);      // jenis cuaca (Cerah, Mendung, ...); peringatan hanya di popup
    }

    // Data cuaca baru (dari thread latar)
    void OnWeatherData()
    {
        if (IsDisposed || !IsHandleCreated) return;
        try { if (InvokeRequired) BeginInvoke(new Action(ApplyWeather)); else ApplyWeather(); } catch { }      // dipicu dari UI (ganti wilayah): langsung, tanpa antre
    }

    string? _wxPlaceShown; int _wxIdxShown;                   // pil cuaca: wilayah yang sedang tampil (untuk transisi saat berganti wilayah)
    WxData? _wxCur, _wxFrom;                                  // data wilayah yang tampil / data wilayah sebelumnya (selama transisi)
    long _wxT0; bool _wxAnimOn; Bitmap? _wxLayer;
    const int WxTransMs = 340;

    void ApplyWeather()
    {
        if (IsDisposed) return;
        if (IsPill && _info == null && _shown && !_suspended && !_closing && WeatherService.Data is { } wd0)
        {
            string key = Settings.WeatherCity ?? "";
            int idx = key.Length == 0 ? 0 : Settings.PlaceList().FindIndex(x => string.Equals(x, key, StringComparison.OrdinalIgnoreCase)) + 1;
            if (_wxPlaceShown != null && !string.Equals(_wxPlaceShown, key, StringComparison.OrdinalIgnoreCase) && _wxCur != null && !ReferenceEquals(_wxCur, wd0))
            {
                _wxFrom = _wxAnimOn && _wxFrom != null ? _wxFrom : _wxCur;       // transisi dimulai di frame ini juga; latar menyatu (warna langit berpindah halus), hanya isi yang bertukar
                _tdir = idx >= _wxIdxShown ? 1 : -1;
                _wxT0 = Motion.Now; _wxAnimOn = true;
                StartAnim();
            }
            _wxPlaceShown = key; _wxIdxShown = idx; _wxCur = wd0;
        }
        else if (IsPill) { _wxPlaceShown = Settings.WeatherCity ?? ""; _wxIdxShown = 0; _wxCur = WeatherService.Data; _wxAnimOn = false; _wxFrom = null; }
        _staticDirty = true; _fullDirty = true;
        if (_info == null) { ApplyWeatherIdle(false); return; }
        if (_wxView && _shown && !_suspended) { UpdateTextWidth(); Render(); }
        SyncPill();
    }

    // Bar musik: buat / tampilkan / sembunyikan pil cuaca sesuai keadaan (ada musik, cuaca aktif & datanya ada, bukan fullscreen)
    // Pil cuaca berdiri sendiri: dibuat selama cuaca aktif dan datanya ada (bukan layar penuh), dengan atau tanpa musik
    void SyncPill()
    {
        if (IsPill || IsDisposed) return;
        bool want = !_suspended && Settings.WeatherBar && WeatherService.Data != null;
        if (want && _pill == null) { _pill = new BarForm(this); _pill.Show(); }
        _pill?.ApplyWeatherIdle(false);
        if (_pill?._shown == true && _wxView) SetWxView(false);            // dua bar: bar lagu tetap menampilkan lagu
    }

    bool _fsHid;                                   // pil cuaca disembunyikan karena layar penuh (masih dianggap tampil, jadi kembalinya tanpa animasi)

    void SuspendHide()
    {
        _fsHid = true;
        ClosePopup();
        _anim.Stop(); _slide.Stop();
        _fadeIn = false; _alpha = 255; _yOff = 0;
        if (IsHandleCreated) ShowWindow(Handle, 0);
    }

    // Pil cuaca: tampil bila cuaca aktif dan datanya ada; bar lagu tidak pernah menampilkan cuaca sendiri
    void ApplyWeatherIdle(bool fade)
    {
        if (_info != null || IsDisposed || _closing) return;
        if (!IsPill) { if (_shown) HideIsland(); SyncPill(); return; }
        if (!WxIdle)
        {
            if (_shown && _anchor != null && _anchor._suspended && Settings.WeatherBar && WeatherService.Data != null) { SuspendHide(); return; }   // layar penuh: sembunyikan saja, keadaan tampil dipertahankan
            if (_shown) HideIsland();
            return;
        }
        UpdateTextWidth();
        _staticDirty = true; _fullDirty = true;
        if (_suspended) return;
        if (_fsHid)                                                // keluar dari layar penuh: langsung tampil lagi, tanpa transisi
        {
            _fsHid = false;
            if (_shown && IsHandleCreated)
            {
                ShowWindow(Handle, 4);
                SetWindowPos(Handle, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
            }
        }
        if (IsPill && _wxPlaceShown == null)                       // wilayah yang tampil sejak awal: pegangan agar pergantian pertama pun bertransisi
        {
            string k0 = Settings.WeatherCity ?? "";
            _wxCur = WeatherService.Data; _wxPlaceShown = k0; _wxIdxShown = k0.Length == 0 ? 0 : Settings.PlaceList().FindIndex(x => string.Equals(x, k0, StringComparison.OrdinalIgnoreCase)) + 1;
        }
        bool was = _shown;
        ShowIsland();
        if (was && fade) FadeRestart();
        Render();
    }

    // Ukuran bar berubah saat berpindah musik <-> cuaca: mulai dari transparan lalu memudar masuk
    void FadeRestart()
    {
        _alpha = 0; _fadeIn = true; _fadeT0 = Motion.Now;
        StartAnim();
    }

    // Popup berpindah halaman: bar berganti antara tampilan musik dan tampilan cuaca (geser + memudar silang, ukuran bar tetap)
    void SetWxView(bool on)
    {
        if (on && _pill?._shown == true) on = false;
        if (_wxView == on) return;
        bool anim = _shown && !_suspended && _info != null && _staticBmp != null;
        if (anim) { BeginTransition(); _viewSw = true; _tdir = on ? 1 : -1; }
        _wxView = on;
        _staticDirty = true;
        _fullDirty = true;
        if (!on) { _marqT0 = Motion.Now; }
        Render();
    }

    static GraphicsPath RoundRect(RectangleF r, float rad)
    {
        float d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
        var p = new GraphicsPath();
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    internal static string PickFont()
    {
        foreach (var n in new[] { "Segoe UI Variable Text", "Segoe UI" })
        {
            try { using var f = new FontFamily(n); return n; } catch { }
        }
        return "Arial";
    }

    /// <summary>Font semibold (judul). Jika tidak ada, pakai font biasa versi tebal.</summary>
    internal static (string Name, FontStyle Style) PickSemi()
    {
        try { using var f = new FontFamily("Segoe UI Semibold"); return ("Segoe UI Semibold", FontStyle.Regular); }
        catch { return (PickFont(), FontStyle.Bold); }
    }

    //  Skala DPI, cover, permukaan
    void ApplyScale(float s)
    {
        _s = s;
        _mq[0].Clear(); _mq[1].Clear();
        _font?.Dispose(); _fontTitle?.Dispose(); _fontWx?.Dispose(); _fontWxU?.Dispose();
        _font = new Font(_fontName, ArtistPx * s, FontStyle.Regular, GraphicsUnit.Pixel);
        _fontTitle = new Font(_semi.Name, TitlePx * s, _semi.Style, GraphicsUnit.Pixel);
        _fontWx = WxNum != null ? new Font(WxNum, WxNumPx * s, FontStyle.Regular, GraphicsUnit.Pixel) : new Font(_semi.Name, (WxNumPx - 2f) * s, _semi.Style, GraphicsUnit.Pixel);      // angka suhu: Segoe UI Regular (satu tingkat lebih tebal dari Semilight)
        _fontWxU = new Font(WxUnit ?? WxFace, WxUnitPx * s, FontStyle.Regular, GraphicsUnit.Pixel);          // satuan: lebih kecil dan lebih tipis, rata atas dengan angka
        RebuildWavePen();
        PrepareCoverView();
        _fullDirty = true;
        _staticDirty = true;
    }

    void RebuildWavePen()
    {
        float bw = WaveWNow * _s / Bars * 0.70f;
        _wavePen?.Dispose();
        _waveBrush?.Dispose();
        _wavePen = new Pen(_accent, bw) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        _waveBrush = new SolidBrush(_accent);
        _fullDirty = true;
    }

    // Cover diperkecil sekali ke ukuran tampil (bukan setiap gambar ulang)
    void PrepareCoverView()
    {
        _coverView?.Dispose();
        _coverView = null;
        if (_cover == null) return;

        int sz = Math.Max(1, (int)Math.Round(CoverSize * _s));
        var bmp = new Bitmap(sz, sz, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(bmp))
        using (var ia = new ImageAttributes())
        {
            ia.SetWrapMode(WrapMode.TileFlipXY);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.DrawImage(_cover, new Rectangle(0, 0, sz, sz), 0, 0, _cover.Width, _cover.Height,
                GraphicsUnit.Pixel, ia);
        }
        _coverView = bmp;
        _fullDirty = true;
        _staticDirty = true;
    }

    void EnsureSurface()
    {
        if (_canvas != null && _surfW == _w && _surfH == _h) return;
        bool fits = _dib != IntPtr.Zero && _w <= _capW && _h <= _capH;
        if (fits)                                                    // lebar berubah saat animasi: pakai ulang DIB, hanya bungkus ulang (tanpa objek GDI baru)
        {
            _g?.Dispose(); _g = null; _staticG?.Dispose(); _staticG = null;
            _canvas?.Dispose(); _canvas = null; _staticBmp?.Dispose(); _staticBmp = null;
        }
        else
        {
            FreeSurface();
            _capW = _w + 48; _capH = Math.Max(_h, 1);               // cadangan lebar agar animasi memanjang tidak membuat DIB tiap frame
            var bi = new BITMAPINFOHEADER
            {
                biSize = (uint)Marshal.SizeOf<BITMAPINFOHEADER>(),
                biWidth = _capW,
                biHeight = -_capH,          // top-down
                biPlanes = 1,
                biBitCount = 32
            };
            _memDc = CreateCompatibleDC(IntPtr.Zero);
            _dib = CreateDIBSection(_memDc, ref bi, 0, out _bits, IntPtr.Zero, 0);
            _oldBmp = SelectObject(_memDc, _dib);
        }

        _canvas = new Bitmap(_w, _h, _capW * 4, PixelFormat.Format32bppPArgb, _bits);
        _g = Graphics.FromImage(_canvas);
        SetQuality(_g);
        if (fits) { _g.CompositingMode = CompositingMode.SourceCopy; _g.Clear(Color.Transparent); _g.CompositingMode = CompositingMode.SourceOver; }

        _staticBmp = new Bitmap(_w, _h, PixelFormat.Format32bppPArgb);
        _staticG = Graphics.FromImage(_staticBmp);
        SetQuality(_staticG);

        _surfW = _w;
        _surfH = _h;
        _fullDirty = true;
        _staticDirty = true;
    }

    static void SetQuality(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;   // huruf lebih tajam
    }

    void FreeSurface()
    {
        _g?.Dispose(); _g = null;
        _staticG?.Dispose(); _staticG = null;
        _canvas?.Dispose(); _canvas = null;
        _staticBmp?.Dispose(); _staticBmp = null;
        if (_memDc != IntPtr.Zero)
        {
            SelectObject(_memDc, _oldBmp);
            if (_dib != IntPtr.Zero) DeleteObject(_dib);
            DeleteDC(_memDc);
        }
        _memDc = _dib = _oldBmp = _bits = IntPtr.Zero;
        FreeBlurDc();
        _surfW = _surfH = _capW = _capH = 0;
    }

    void Push()
    {
        var dst = new POINT { X = (int)Math.Round(_vx), Y = _y + _yOff };
        var size = new SIZE { cx = _w, cy = _h };
        var src = new POINT();
        var bf = new BLENDFUNCTION { BlendOp = 0, BlendFlags = 0, SourceConstantAlpha = _alpha, AlphaFormat = 1 };
        IntPtr dc = _memDc;
        if (_blur > 0.01f && _canvas != null && PrepareBlurDc()) dc = _bDc;       // tertimpa bar lain: tampil buram
        UpdateLayeredWindow(Handle, IntPtr.Zero, ref dst, ref size, dc, ref src, 0, ref bf, 2 /* ULW_ALPHA */);
        _popup?.Retarget(new Rectangle((int)Math.Round(_vx), _y, _w, _h));       // popup selalu di tengah pil, berapa pun lebarnya, dan ikut saat pil meluncur / berubah lebar
    }

    // Buram saat tertimpa bar yang sedang diseret: salinan kanvas diburamkan lalu dicampur dengan yang tajam sesuai _blur (0..1)
    float _blur, _blurT;
    IntPtr _bDc, _bDib, _bOld, _bBits;
    int _bW, _bH;
    Bitmap? _bCanvas;
    Graphics? _bG;

    bool PrepareBlurDc()
    {
        if (_bDc == IntPtr.Zero || _bW != _w || _bH != _h)
        {
            FreeBlurDc();
            var bi = new BITMAPINFOHEADER { biSize = (uint)Marshal.SizeOf<BITMAPINFOHEADER>(), biWidth = _w, biHeight = -_h, biPlanes = 1, biBitCount = 32 };
            _bDc = CreateCompatibleDC(IntPtr.Zero);
            _bDib = CreateDIBSection(_bDc, ref bi, 0, out _bBits, IntPtr.Zero, 0);
            if (_bDib == IntPtr.Zero || _bBits == IntPtr.Zero) { FreeBlurDc(); return false; }
            _bOld = SelectObject(_bDc, _bDib);
            _bCanvas = new Bitmap(_w, _h, _w * 4, PixelFormat.Format32bppPArgb, _bBits);
            _bG = Graphics.FromImage(_bCanvas);
            _bG.InterpolationMode = InterpolationMode.Bilinear;
            _bW = _w; _bH = _h;
        }
        using var soft = SoftBlur(_canvas!);
        var g = _bG!;
        g.CompositingMode = CompositingMode.SourceCopy; g.Clear(Color.Transparent); g.CompositingMode = CompositingMode.SourceOver;
        DrawFaded(g, _canvas!, 1f - _blur);
        DrawFaded(g, soft, _blur * 0.85f);
        return true;
    }

    void DrawFaded(Graphics g, Bitmap b, float a) => DrawFaded(g, b, a, _w, _h);

    internal static void DrawFaded(Graphics g, Bitmap b, float a, int w, int h)
    {
        if (a <= 0.01f) return;
        using var ia = new System.Drawing.Imaging.ImageAttributes();
        ia.SetColorMatrix(new System.Drawing.Imaging.ColorMatrix(new[]
        {
            new[] { a, 0f, 0f, 0f, 0f }, new[] { 0f, a, 0f, 0f, 0f }, new[] { 0f, 0f, a, 0f, 0f }, new[] { 0f, 0f, 0f, a, 0f }, new[] { 0f, 0f, 0f, 0f, 1f }
        }));
        g.DrawImage(b, new Rectangle(0, 0, w, h), 0, 0, b.Width, b.Height, GraphicsUnit.Pixel, ia);
    }

    internal static Bitmap SoftBlur(Bitmap src)
    {
        int w = src.Width, h = src.Height, w1 = Math.Max(4, w / 3), h1 = Math.Max(4, h / 3), w2 = Math.Max(3, w / 7), h2 = Math.Max(3, h / 7);
        using var a = new Bitmap(w1, h1, PixelFormat.Format32bppPArgb);
        using (var ga = Graphics.FromImage(a)) { ga.InterpolationMode = InterpolationMode.HighQualityBilinear; ga.PixelOffsetMode = PixelOffsetMode.Half; ga.DrawImage(src, new Rectangle(0, 0, w1, h1), 0, 0, w, h, GraphicsUnit.Pixel); }
        using var b = new Bitmap(w2, h2, PixelFormat.Format32bppPArgb);
        using (var gb = Graphics.FromImage(b)) { gb.InterpolationMode = InterpolationMode.HighQualityBilinear; gb.PixelOffsetMode = PixelOffsetMode.Half; gb.DrawImage(a, new Rectangle(0, 0, w2, h2), 0, 0, w1, h1, GraphicsUnit.Pixel); }
        var o = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
        using (var go = Graphics.FromImage(o)) { go.InterpolationMode = InterpolationMode.Bilinear; go.PixelOffsetMode = PixelOffsetMode.Half; go.DrawImage(b, new Rectangle(0, 0, w, h), 0, 0, w2, h2, GraphicsUnit.Pixel); }
        return o;
    }

    void FreeBlurDc()
    {
        _bG?.Dispose(); _bG = null;
        _bCanvas?.Dispose(); _bCanvas = null;
        if (_bDc != IntPtr.Zero)
        {
            SelectObject(_bDc, _bOld);
            if (_bDib != IntPtr.Zero) DeleteObject(_bDib);
            DeleteDC(_bDc);
        }
        _bDc = _bDib = _bOld = _bBits = IntPtr.Zero;
        _bW = _bH = 0;
    }

    //  Mouse: hover bar -> popup (tombol playback ada di popup)
    // Posisi manual: seret bar (atau pil) ke kiri / kanan sepanjang taskbar; klik dua kali = kembali ke posisi otomatis
    // Seperti menggeser ikon aplikasi di taskbar: dua bar selalu rapat berurutan. Bar yang dipegang menempel di kursor (hanya di dalam
    // rentang kelompok); bar satunya langsung meluncur ke slot yang ditinggalkan saat titik tengahnya dilewati. Dilepas = masuk slot
    // terdekat, urutan baru disimpan.
    bool _down, _dragging;
    int _dragX0, _minX, _maxX;
    int? _forceX;                                   // posisi X paksa selama seretan

    // Mode klik: klik kiri pada pil membuka popup, klik lagi menutupnya (seretan untuk menukar urutan tidak dihitung)
    bool _wasDrag;

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        if (e.Button == MouseButtons.Left && !_wasDrag && Live && _shown && !_suspended && OnCover(e.Location))
        {
            try { _ = _media.TogglePlayPauseAsync(); } catch { }                 // klik cover = putar / jeda
            return;
        }
        if (e.Button == MouseButtons.Left && (_suspended || !Live || !_shown)) DbgLog("mouse klik diabaikan");
        if (e.Button != MouseButtons.Left || Settings.PopupMode != 1 || _wasDrag || !Live || !_shown || _suspended) return;
        if (_popup?.IsOpen == true) ClosePopup(); else OpenPopup();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        DbgLog("mouse down diterima");
        if (Power.Idle) Power.ForceWake();
        _wasDrag = false;
        if (e.Button != MouseButtons.Left || !Settings.BarDrag) return;
        _down = true; _dragging = false;
        _dragX0 = Cursor.Position.X;
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (!_down) return;
        _down = false;
        if (_dragging) EndDrag();
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        base.OnMouseDoubleClick(e);
        if (!Settings.BarDrag || e.Button != MouseButtons.Left || Settings.BarOrder == PillOrder.Default) return;
        Settings.BarOrder = PillOrder.Default;          // urutan bawaan
        Settings.Save();
    }

    /// <summary>Dipanggil saat posisi / ukuran bar berubah (untuk pil lain yang mengikutinya).</summary>
    public static event Action? LayoutChanged;
    int _grpSig;                                                    // tanda tangan lebar slot ketiga pil + urutan pada tata letak terakhir

    /// <summary>True saat bar disembunyikan (layar penuh).</summary>
    public bool Hidden => _suspended;

    /// <summary>Gabungan bar lagu dan pil cuaca yang sedang tampil, dalam piksel layar; null bila tidak ada.</summary>
    public Rectangle? ClusterRect()
    {
        Rectangle? u = null;
        foreach (var b in new[] { this, _pill })
        {
            if (b == null || !b._shown || b._suspended || b._w <= 0) continue;
            var r = new Rectangle(b._x, b._y, b._w, b._h);
            u = u == null ? r : Rectangle.Union(u.Value, r);
        }
        return u;
    }

    int MyKind => _anchor == null ? 0 : 2;              // 0 pil lagu, 2 pil cuaca (1 = pil baterai)

    void BeginDrag()
    {
        if (OnMirrorBar || !PillOrder.Begin(MyKind, _x)) return;           // sendirian: tak ada yang bisa ditukar
        _dragging = true; _wasDrag = true;
        _hoverT.Stop(); ClosePopup(); _anchor?.ClosePopup(); _pill?.ClosePopup();
        SetWindowPos(Handle, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);     // yang dipegang di atas bar lain
    }

    void DragTo(int dxPx)
    {
        int want = PillOrder.Move(dxPx);                                    // bebas di sepanjang kelompok; dilepas = kembali ke slot
        (_anchor ?? this).ApplyDragOthers(MyKind);
        _forceX = want;
        if (LayoutWindow(true)) Render();
    }

    void EndDrag()
    {
        _dragging = false;
        _forceX = null;
        PillOrder.End();                                                     // urutan baru disimpan
        (_anchor ?? this).ReleaseDragOthers(MyKind);
        Follow();                                                            // yang dipegang meluncur ke slotnya lewat tata letak biasa
    }

    /// <summary>Pil lain langsung meluncur ke slotnya (dan buram saat tertimpa) selama pil <paramref name="selfK"/> diseret.</summary>
    internal void ApplyDragOthers(int selfK)
    {
        var m = _anchor ?? this;
        for (int k = 0; k < 3; k++)
        {
            if (k == selfK || PillOrder.ForceX[k] is not int fx) continue;
            float bl = PillOrder.BlurT[k];
            var o = k == 0 ? m : m._pill;
            if (o == null) continue;
            o._forceX = fx; o._blurT = bl; o._slide.Start();
            if (o.LayoutWindow(true)) o.Render();
        }
    }

    internal void ReleaseDragOthers(int selfK)
    {
        var m = _anchor ?? this;
        for (int k = 0; k < 3; k++)
        {
            if (k == selfK) continue;
            var o = k == 0 ? m : m._pill;
            if (o == null) continue;
            o._forceX = null; o._blurT = 0f; o._slide.Start();
            o.Follow();
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_suspended && (_shown || _pill?._shown == true)) { DbgLog("mouse saat _suspended"); CheckFullscreen(); }     // menerima kursor padahal dianggap tersembunyi: hitung ulang
        if (_down && (MouseButtons & MouseButtons.Left) == 0)       // tombol sudah dilepas tetapi MouseUp hilang (jendela sempat disembunyikan): batalkan seretan yang menggantung
        {
            _down = false;
            if (_dragging) EndDrag();
        }
        if (_down)
        {
            int dx = Cursor.Position.X - _dragX0;
            if (!_dragging && Math.Abs(dx) > 4 * _s) BeginDrag();
            if (_dragging) { DragTo(dx); return; }
        }
        _leaveT.Stop();
        if (Power.Idle) Power.ForceWake();                         // kursor sampai di bar = layar jelas menyala
        bool onCv = OnCover(e.Location);
        if (onCv != _coverHot) { _coverHot = onCv; Cursor = onCv ? Cursors.Hand : Cursors.Default; StartAnim(); }
        if (!_hoverIn) { _hoverIn = true; StartAnim(); }
        if (Settings.PopupMode == 0 && Live && _popup?.IsOpen != true && !_hoverT.Enabled) _hoverT.Start();   // mode hover: popup setelah jeda singkat
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hoverT.Stop();
        if (_coverHot) { _coverHot = false; Cursor = Cursors.Default; }
        _hoverIn = false; StartAnim();
        if (_popup?.IsOpen == true) _leaveT.Start();
    }

    // Popup lirik
    void OpenPopup()
    {
        if (!Live || !_shown || _suspended || IsDisposed) return;
        if (_popup == null)
        {
            _popup = new LyricsPopup(_anchor?._media ?? _media);
            _popup.PointerEntered += () => _leaveT.Stop();
            _popup.PointerLeft += () => _leaveT.Start();
            _popup.PageChanged += pg => SetWxView(pg == 1);
        }
        if (_anchor != null) _anchor.ClosePopup(); else _pill?.ClosePopup();      // satu popup saja yang terbuka
        _popup.ShowFor(_info, _cover, new Rectangle(_x, _y, _w, _h), _s);
    }

    void ClosePopup()
    {
        _hoverT.Stop();
        _leaveT.Stop();
        _popup?.HidePopup();
        StartAnim();
    }

    //  Posisi di taskbar (kiri area tray), tetap di atas taskbar
    void Relayout()
    {
        if (!_shown || _fsHid) return;
        CheckFullscreen();
        if (_suspended) return;
        EnsureOwner();
        KeepOnTop();
        if (LayoutWindow()) Render();
    }

    // Pil cuaca mengikuti perubahan posisi / lebar bar musik seketika
    void Follow()
    {
        if (_shown && !_suspended && !_fsHid && LayoutWindow(true)) Render();
    }

    public void RelayoutNow() => Follow();
    internal void CloseAllPopups() { var r = _anchor ?? this; r.ClosePopup(); r._pill?.ClosePopup(); }

    // Dipakai pil baterai: skala monitor bar utama dan kotak tampil (X meluncur) pil musik / pil cuaca
    internal float BarScale => _s;
    internal bool HostHidden => _suspended || _closing;                 // bukan _shown: pil lagu boleh tidak ada selama pil cuaca / baterai tampil
    internal bool TryShownRect(bool weather, out Rectangle r)
    {
        var f = weather ? _pill : this;
        r = default;
        if (f == null || f.IsDisposed || !f._shown || f._fsHid || f._suspended || f._closing || f._w <= 0) return false;
        if (!weather && f._info == null) return false;
        r = new Rectangle((int)Math.Round(f._vx), f._y, f._w, f._h);
        return true;
    }

    // Kelompok bar menempel di kiri area tray (Wi-Fi, baterai, jam); BarLeft memindahkannya ke sisi kiri taskbar
    static int GroupX(int rl, int rr, int right, int total, float s)
        => Settings.BarLeft ? rl + (int)Math.Round(12 * s) : right - total;

    int _pendX = int.MinValue; long _pendAt;     // peredam geser mendatar sesaat (area tray melebar sementara, mis. saat tangkap layar)

    // Tepi kanan (kiri area tray) sesaat berubah saat layar penuh / taskbar berpindah-pindah. Nilai baru baru dipakai bila bertahan 0,5 dtk,
    // dan keadaannya dipakai bersama oleh bar lagu dan pil cuaca supaya keduanya tidak pernah berbeda (celah mendadak di pil paling kanan).
    int _rStable = int.MinValue, _rCand = int.MinValue;
    long _rAt, _rHold;                           // _rHold: sampai kapan perubahan tepi kanan diabaikan (tangkap layar, keluar dari layar penuh)

    int StableRight(int right)
    {
        if (_anchor != null) return _anchor.StableRight(right);
        long now = Motion.Now;
        if (_rStable == int.MinValue || right == _rStable) { _rStable = right; _rCand = right; return right; }
        if (now < _rHold) { _rCand = right; _rAt = now; return _rStable; }           // selama / sesaat setelah tangkap layar area tray bisa berubah sementara: jangan ikut
        if (right != _rCand) { _rCand = right; _rAt = now; return _rStable; }
        if (now - _rAt < 500) return _rStable;
        _rStable = right;
        return right;
    }

    // Taskbar monitor kedua (Windows 11 / 10 memakai kelas Shell_SecondaryTrayWnd); dicari ulang paling sering tiap 1 dtk
    static IntPtr _secTb; static long _secTry;
    static IntPtr SecondaryTaskbar()
    {
        try
        {
            if (_secTb != IntPtr.Zero && IsWindow(_secTb) && IsWindowVisible(_secTb)) return _secTb;
            _secTb = IntPtr.Zero;
            long now = Motion.Now;
            if (now - _secTry < 1000) return IntPtr.Zero;
            _secTry = now;
            var sb = new System.Text.StringBuilder(64);
            IntPtr found = IntPtr.Zero;
            EnumWindows((h, _) => { sb.Clear(); GetClassName(h, sb, 64); if (sb.ToString() == "Shell_SecondaryTrayWnd" && IsWindowVisible(h)) { found = h; return false; } return true; }, IntPtr.Zero);
            _secTb = found;
        }
        catch { }
        return _secTb;
    }

    static float MonitorScale(IntPtr hmon, float fallback)
    {
        try { if (hmon != IntPtr.Zero && GetDpiForMonitor(hmon, 0, out uint dx, out _) == 0 && dx > 0) return Math.Max(1f, dx / 96f); }
        catch { }
        return fallback;
    }

    /// <summary>Taskbar tempat bar menempel. kind: 0 = taskbar utama, 1 = taskbar monitor kedua, 2 = tanpa taskbar (tepi bawah monitor kedua).
    /// Skala DPI diambil dari monitor tujuan itu sendiri, bukan dari jendela bar (yang masih mengira berada di monitor sebelumnya).</summary>
    bool TargetBar(out IntPtr tb, out RECT r, out int kind, out IntPtr mon)
    {
        tb = IntPtr.Zero; r = default; kind = 0; mon = IntPtr.Zero;
        if (MonIdx == 1)
        {
            var st = SecondaryTaskbar();
            if (st != IntPtr.Zero && GetWindowRect(st, out r)) { tb = st; kind = 1; mon = MonitorFromWindow(st, 2); return true; }
            var scr = Screen.AllScreens.FirstOrDefault(x => !x.Primary);
            if (scr != null)
            {
                var b = scr.Bounds;
                mon = MonitorFromPoint(new PT { X = b.Left + b.Width / 2, Y = b.Top + b.Height / 2 }, 2);
                int h = (int)Math.Round(48 * MonitorScale(mon, Math.Max(1f, DeviceDpi / 96f)));
                r = new RECT { Left = b.Left, Right = b.Right, Bottom = b.Bottom, Top = b.Bottom - h };
                kind = 2;
                return true;
            }
        }
        tb = FindWindow("Shell_TrayWnd", null);
        if (tb == IntPtr.Zero || !GetWindowRect(tb, out r)) return false;
        mon = MonitorFromWindow(tb, 2);
        return true;
    }

    IntPtr TaskbarWnd() { TargetBar(out var tb, out _, out _, out _); return tb; }

    IntPtr _lastMon, _barMon;

    static readonly int[] _sw = new int[3], _sx = new int[3];      // lebar target / X slot tiap pil (hanya utas UI)

    bool LayoutWindow(bool immediate = false)
    {
        if (_closing) return false;                        // sedang memudar: tetap di tempat
        bool haveTb = TargetBar(out var tb, out var r, out int kind, out var mon);
        float s = MonitorScale(mon, Math.Max(1f, DeviceDpi / 96f));
        _barMon = mon;                                     // layar penuh di monitor lain tidak menyembunyikan bar ini
        if (mon != _lastMon) { _lastMon = mon; var ro = _anchor ?? this; ro._rStable = int.MinValue; ro._rCand = int.MinValue; }        // pindah monitor: tepi kanan lama tidak berlaku
        int w = (int)Math.Ceiling(_totalW * s), h, x, y;
        bool groupChanged = false;                          // lebar pil lain / urutan berubah: pergeseran posisi akibatnya langsung berlaku

        if (haveTb && r.Bottom - r.Top < r.Right - r.Left)
        {
            // taskbar horizontal (di bawah layar)
            int gap = (int)Math.Round(GapToTray * s);
            int right = r.Right - gap;
            var tray = tb == IntPtr.Zero ? IntPtr.Zero : FindWindowEx(tb, IntPtr.Zero, "TrayNotifyWnd", null);
            RECT nr = default;
            bool trayOk = tray != IntPtr.Zero && GetWindowRect(tray, out nr) && nr.Left > r.Left;
            var root = _anchor ?? this;
            if (trayOk) right = nr.Left - gap;
            else if (kind == 0 && root._rStable != int.MinValue) right = root._rStable;       // area tray sesaat tak terbaca (taskbar sibuk): pakai posisi terakhir, bukan lompat ke ujung kanan
            else if (kind == 1) right = r.Right - gap - (int)Math.Round(76 * s);        // taskbar monitor kedua: sisakan tempat jam / tanggal di kanan (dulu 112 dip: celah kosong terlalu lebar)
            else if (kind == 2) right = r.Right - (int)Math.Round(12 * s);
            right = StableRight(right);
            h = r.Bottom - r.Top;
            x = GroupX(r.Left, r.Right, right, w, s);   // kiri = tempat widget Windows; tengah = pusat taskbar
            y = r.Top;
            int minX = r.Left, maxX = Math.Max(r.Left, right - w);
            _minX = minX; _maxX = maxX;                   // batas kanan = tepi kiri tray (Wi-Fi, baterai, jam): tidak bisa ditembus
            // Pil (lagu, cuaca) berurutan menurut PillOrder. Tiap bar menghitung slotnya sendiri dari lebar TARGET pil lain, dan merapat
            // kanan di slotnya, jadi lebar yang sedang beranimasi tetap menempel ke tetangga; pil muncul / hilang tidak menggeser yang tak terkait.
            var wb = _anchor == null ? _pill : this;
            var mb = _anchor ?? this;                                   // jendela pil musik
            bool musicHere = mb._info != null || mb._closing;           // pil musik ada (atau sedang memudar di tempat)
            bool wxHere = wb != null && Settings.WeatherBar && WeatherService.Data != null;
            int g = (int)Math.Round(GapToTray * s);
            int wp = 0;
            if (wxHere) { float wpT = wb!._totalT > 0 ? wb._totalT : (wb == this ? _totalW : 0f); wp = (int)Math.Ceiling(wpT * s); }
            _sw[0] = musicHere ? (int)Math.Ceiling(mb._totalT * s) : 0;     // lebar pil musik sebenarnya
            _sw[1] = 0;                                                     // slot cadangan (dulu pil baterai), tidak dipakai
            _sw[2] = wp;
            int kself = _anchor == null ? 0 : 2;
            int gtotal = PillOrder.Total(_sw, g);
            bool leftMode = Settings.BarLeft && musicHere;                  // cuaca sendirian tetap menempel ke tray
            int gx = leftMode ? GroupX(r.Left, r.Right, right, gtotal, s) : right - gtotal;
            PillOrder.Place(PillOrder.Current, _sw, g, gx, _sx);
            int grpSig = HashCode.Combine(_sw[0], _sw[1], _sw[2], PillOrder.Current, g);
            groupChanged = grpSig != _grpSig; _grpSig = grpSig;
            if (_sw[kself] > 0) x = _sx[kself] + _sw[kself] - w;
            if (!OnMirrorBar)
            {
                for (int k = 0; k < 3; k++) { PillOrder.LastW[k] = _sw[k]; PillOrder.LastX[k] = _sx[k]; }
                PillOrder.LastGx = gx; PillOrder.LastTotal = gtotal; PillOrder.LastGap = g;
            }
            if (_forceX is int fx) x = Math.Clamp(fx, minX, maxX);                      // sedang diseret: posisi ditentukan logika seretan
            x = Math.Clamp(x, minX, maxX);
        }
        else
        {
            // cadangan: taskbar tidak ditemukan / tidak di bawah
            var wa = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1280, 720);
            h = (int)Math.Round(48 * s);
            x = wa.Left + (wa.Width - w) / 2;
            y = wa.Bottom - h - (int)(8 * s);
        }

        bool scaleChanged = Math.Abs(s - _s) > 0.001f || _font == null;
        // Hanya posisi X yang berubah sedikit (mis. area tray melebar sementara): baru diikuti bila terukur sama lagi >= 1,5 dtk kemudian.
        // Perubahan ukuran / skala / Y / pengaturan tetap langsung.
        if (!immediate && !groupChanged && !scaleChanged && _w > 0 && w == _w && h == _h && y == _y && x != _x)
        {
            long nowMs = Motion.Now;
            if (_pendX != x) { _pendX = x; _pendAt = nowMs; return false; }
            if (nowMs - _pendAt < 1500) return false;
        }
        _pendX = int.MinValue;

        if (!scaleChanged && w == _w && h == _h && x == _x && y == _y) return false; // tidak berubah: tidak menyentuh jendela

        bool moveOnly = !scaleChanged && _shown && _w > 0 && w == _w && h == _h && y == _y && x != _x;     // hanya bergeser mendatar: meluncur halus, tanpa gambar ulang
        if (scaleChanged) ApplyScale(s);
        bool firstSize = _w <= 0 || !_shown;
        _w = w; _h = h; _x = x; _y = y;
        if (moveOnly) { if (_dragging) { _vx = x; Push(); } else _slide.Start(); }       // yang dipegang menempel di kursor; yang lain meluncur
        else { _vx = x; if (firstSize) SetBounds(x, y, w, h); _fullDirty = true; }          // jendela berlapis: posisi + ukuran diatur sekaligus oleh UpdateLayeredWindow (SetBounds sebelum gambar = kedip)
        _pill?.Follow();
        _anchor?.Follow();                                  // lebar pil berubah: bar lagu menyesuaikan slotnya (urutan terbalik)
        LayoutChanged?.Invoke();
        return !moveOnly;
    }

    // Pil baterai berdiri sendiri (tanpa pil lagu / cuaca): tepi kiri area tray, posisi vertikal taskbar, dan skala monitornya
    internal bool TrayEdge(out int right, out int y, out int h, out float s)
    {
        right = y = h = 0; s = 1f;
        if (!TargetBar(out var tb, out var r, out int kind, out var mon)) return false;
        if (r.Bottom - r.Top >= r.Right - r.Left) return false;            // taskbar vertikal: tidak didukung
        s = MonitorScale(mon, Math.Max(1f, DeviceDpi / 96f));
        int gap = (int)Math.Round(GapToTray * s);
        right = r.Right - gap;
        var root = _anchor ?? this;
        var tray = tb == IntPtr.Zero ? IntPtr.Zero : FindWindowEx(tb, IntPtr.Zero, "TrayNotifyWnd", null);
        RECT nr = default;
        bool trayOk = tray != IntPtr.Zero && GetWindowRect(tray, out nr) && nr.Left > r.Left;
        if (trayOk) right = nr.Left - gap;
        else if (kind == 0 && root._rStable != int.MinValue) right = root._rStable;
        else if (kind == 1) right = r.Right - gap - (int)Math.Round(76 * s);
        else if (kind == 2) right = r.Right - (int)Math.Round(12 * s);
        right = StableRight(right);
        y = r.Top; h = r.Bottom - r.Top;
        return true;
    }

    // Sama seperti syarat sembunyi bar: layar penuh / game, proses yang dikecualikan, taskbar tersembunyi
    internal bool BarsSuppressed()
        => _suspended || TaskbarGone() || (Settings.HideOnFullscreen && FsProbe.ForegroundCoversScreen(_barMon));

    // Pil baterai (jendela lain) memakai aturan yang sama: owner = taskbar, dan diangkat bila taskbar naik di atasnya
    IntPtr _extOwner;
    internal void KeepOnTopFor(IntPtr me)
    {
        if (me == IntPtr.Zero) return;
        var tb = TaskbarWnd();
        if (tb == IntPtr.Zero) return;
        if (tb != _extOwner)
        {
            _extOwner = tb;
            SetWindowLongPtr(me, GWLP_HWNDPARENT, tb);
            SetWindowPos(me, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
            return;
        }
        if (IsAbove(me, tb)) return;
        SetWindowPos(me, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
    }

    void KeepOnTop()
    {
        var me = Handle;
        var tb = TaskbarWnd();
        if (tb != IntPtr.Zero && IsAbove(me, tb)) return; // sudah di atas, jangan diapa-apakan
        SetWindowPos(me, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
    }

    static bool IsAbove(IntPtr me, IntPtr other)
    {
        var h = GetWindow(other, GW_HWNDPREV);
        int guard = 0;
        while (h != IntPtr.Zero && guard++ < 3000)
        {
            if (h == me) return true;
            h = GetWindow(h, GW_HWNDPREV);
        }
        return false;
    }

    IntPtr _ownerTried;

    // Jadikan taskbar sebagai "owner": jendela milik selalu di atas pemiliknya, jadi saat taskbar
    // naik ke depan (klik ikon), bar ikut naik tanpa berkedip.
    void EnsureOwner()
    {
        var me = Handle;
        var tb = TaskbarWnd();
        if (me != IntPtr.Zero && tb == IntPtr.Zero && _ownerTried != IntPtr.Zero)             // tanpa taskbar (tepi monitor kedua): lepas owner lama
        {
            SetWindowLongPtr(me, GWLP_HWNDPARENT, IntPtr.Zero); _ownerTried = IntPtr.Zero;
            SetWindowPos(me, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
            return;
        }
        if (me == IntPtr.Zero || tb == IntPtr.Zero || tb == _ownerTried) return;
        _ownerTried = tb;
        SetWindowLongPtr(me, GWLP_HWNDPARENT, tb);
        SetWindowPos(me, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
    }

    // Cadangan cek fullscreen tiap 500 ms (hanya bila ada musik); respons instan datang dari hook saat jendela aktif berubah ukuran (hook) (F11 / video layar penuh pada jendela yang sama tidak memicu event foreground)
    readonly System.Windows.Forms.Timer _fsT = new() { Interval = 400 };

    // Bar mengikuti taskbar: hilang seketika saat taskbar tidak terlihat (auto-hide meluncur turun, disembunyikan) dan ikut bergerak bersamanya
    readonly System.Windows.Forms.Timer _tbT = new() { Interval = 30 };
    long _tbFast;                                            // sampai kapan polling taskbar dibuat rapat (30 ms); selebihnya santai agar CPU bisa tidur
    bool _tbGone;
    RECT _tbRect;

    bool TaskbarGone()
    {
        if (!TargetBar(out var tb, out var r, out int kind, out _)) return true;
        if (kind == 2) return false;                                // tepi monitor kedua tanpa taskbar: tidak ada yang bisa "hilang"
        if (tb == IntPtr.Zero || !IsWindowVisible(tb)) return true;
        int w = r.Right - r.Left, h = r.Bottom - r.Top;
        if (h >= w || h <= 0) return false;                       // taskbar vertikal: tidak diatur di sini
        var scr = Screen.FromRectangle(new Rectangle(r.Left, r.Top, w, h)).Bounds;
        int vis = Math.Min(r.Bottom, scr.Bottom) - Math.Max(r.Top, scr.Top);
        if (vis < h * 0.5) return true;                            // sebagian besar di luar layar = sudah meluncur pergi
        if (Native.IsForegroundProcessIn(Builtin)) return false;   // overlay tangkap layar: bar tetap tampil
        return FsProbe.TaskbarOccluded(tb);                        // tertutup jendela lain (layar penuh dsb.)
    }

    void TaskbarTick()
    {
        if (IsPill || IsDisposed || !IsHandleCreated) return;
        if (Power.Idle) Power.WakeIfActive();                      // penanda Idle tersangkut: aktivitas pengguna menyalakannya lagi
        if (Power.Idle) { if (!IsMirror && _tbT.Interval != 1000) _tbT.Interval = 1000; return; }     // layar mati / terkunci: polling jarang
        var pe = Peer;
        bool vis = ((_shown || _pill?._shown == true) && !_suspended) || (pe != null && (pe._shown || pe._pill?._shown == true) && !pe._suspended);      // saat disembunyikan (layar penuh / game) polling santai
        int want = Motion.Now < Math.Max(_tbFast, pe?._tbFast ?? 0) ? 30
                 : !_tbHooked || pe != null || MonIdx == 1 ? (_tbGone || pe?._tbGone == true ? 30 : !vis ? 250 : 50)          // tanpa pemberitahuan Windows / dua monitor: polling seperti biasa
                 : _tbGone ? 100 : 250;                        // taskbar bergerak = Windows yang memberi tahu (HookTaskbar), jadi cukup dicek jarang
        if (!IsMirror && _tbT.Interval != want) _tbT.Interval = want;
        HookTaskbar();
        bool gone = TaskbarGone();
        if (gone != _tbGone) { _tbGone = gone; CheckFullscreen(); return; }
        if (!_suspended) ProbeClick();
        bool cov = Settings.HideOnFullscreen && FsProbe.ForegroundCoversScreen(_barMon);       // sisi jendela latar depan dicek tiap 30 ms: masuk / keluar layar penuh tanpa menunggu event
        if (cov != _covSeen) { _covSeen = cov; CheckFullscreen(); }
        if (gone || _suspended) return;
        if (!_shown && _pill?._shown != true) return;
        if (_rCand != _rStable) { _tbFast = Motion.Now + 800; Follow(); _pill?.Follow(); }     // tepi kanan baru menunggu stabil: coba lagi sampai dipakai
        if (TargetBar(out _, out var r, out _, out _) && (r.Left != _tbRect.Left || r.Top != _tbRect.Top || r.Right != _tbRect.Right || r.Bottom != _tbRect.Bottom))
        {
            _tbRect = r; _tbFast = Motion.Now + 800;
            Follow();                                              // taskbar bergeser (mis. auto-hide menaik): bar ikut posisinya
            _pill?.Follow();
        }
    }

    void ForegroundChanged()
    {
        if (IsDisposed) return;
        CheckFullscreen();
        WakeTaskbar(1500);
        if (!_shown || _suspended) return;
        KeepOnTop();
        _topBurst = Math.Max(_topBurst, 4);          // taskbar bisa naik ke atas bar beberapa saat setelah jendela lain diklik
        _topTimer.Stop();
        _topTimer.Start();   // cek ulang setelah taskbar selesai berpindah
    }

    // Taskbar bergeser / berubah ukuran: Windows memberi tahu, jadi posisinya tidak perlu ditanyakan 20x per detik
    IntPtr _hookTb; uint _tbTid; bool _tbHooked;
    WinEventDelegate? _tbProc;
    void HookTaskbar()
    {
        if (IsMirror) return;
        var tb = FindWindow("Shell_TrayWnd", null);
        uint tid = tb == IntPtr.Zero ? 0 : TbThread(tb, IntPtr.Zero);
        if (tid == _tbTid) return;                                 // Explorer dimulai ulang = thread baru: pasang lagi
        if (_hookTb != IntPtr.Zero) { UnhookWinEvent(_hookTb); _hookTb = IntPtr.Zero; }
        _tbTid = tid;
        if (tid != 0)
        {
            _tbProc ??= (_, _, hwnd, idObject, _, _, _) =>
            {
                if (idObject != 0 || hwnd == IntPtr.Zero || hwnd != FindWindow("Shell_TrayWnd", null)) return;
                WakeTaskbar(800);
            };
            _hookTb = SetWinEventHook(EVENT_OBJECT_LOCATIONCHANGE, EVENT_OBJECT_LOCATIONCHANGE, IntPtr.Zero, _tbProc, 0, tid, WINEVENT_OUTOFCONTEXT);
        }
        _tbHooked = _hookTb != IntPtr.Zero;
    }
    void WakeTaskbar(int ms)                                       // cek rapat (30 ms) selama ms ke depan
    {
        _tbFast = Math.Max(_tbFast, Motion.Now + ms);
        if (!IsMirror && _tbT.Interval > 30) _tbT.Interval = 30;
    }
    [DllImport("user32.dll", EntryPoint = "GetWindowThreadProcessId")] static extern uint TbThread(IntPtr h, IntPtr pid);

    IntPtr _hook, _hookLoc;
    WinEventDelegate? _locProc;
    WinEventDelegate? _hookProc; // simpan referensi agar tidak di-garbage-collect

    void InstallHook()
    {
        _hookProc = (_, _, _, _, _, _, _) =>
        {
            RehookLoc();
            ForegroundChanged();
            Peer?.ForegroundChanged();
        };
        // jendela aktif berubah posisi / ukuran (F11, video layar penuh): cek seketika, tanpa menunggu timer
        _locProc = (_, _, hwnd, idObject, _, _, _) =>
        {
            if (idObject == 0 && hwnd != IntPtr.Zero && hwnd == GetFg()) { CheckFullscreen(); Peer?.CheckFullscreen(); WakeTaskbar(300); }
        };
        RehookLoc();
        _hook = SetWinEventHook(EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND,
            IntPtr.Zero, _hookProc, 0, 0, WINEVENT_OUTOFCONTEXT);
    }

    // Hook perubahan posisi jendela hanya dipasang untuk proses jendela aktif (bukan seluruh sistem): tidak ada lalu lintas event dari jendela / game lain
    uint _locPid;
    void RehookLoc()
    {
        try
        {
            var fg = GetFg();
            uint pid = 0;
            if (fg != IntPtr.Zero) GetFgPid(fg, out pid);
            if (_hookLoc != IntPtr.Zero && pid == _locPid) return;
            if (_hookLoc != IntPtr.Zero) UnhookWinEvent(_hookLoc);
            _locPid = pid;
            _hookLoc = SetWinEventHook(EVENT_OBJECT_LOCATIONCHANGE, EVENT_OBJECT_LOCATIONCHANGE, IntPtr.Zero, _locProc!, pid, 0, WINEVENT_OUTOFCONTEXT);
        }
        catch { }
    }

    static void TrimMemory()
    {
        try
        {
            GC.Collect(2, GCCollectionMode.Forced, true, true);
            SetProcessWorkingSetSize(GetCurrentProcess(), new IntPtr(-1), new IntPtr(-1));
        }
        catch { }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _fsT.Dispose(); _tbT.Dispose(); _closeTm.Dispose(); _slide.Dispose(); _wAnim.Dispose(); _frame.Dispose(); _anim.Dispose(); _slow.Dispose(); _topTimer.Dispose(); WeatherService.Changed -= OnWeatherData;
            _pill?.Dispose(); _pill = null;
            _hoverT.Dispose(); _leaveT.Dispose(); _marqT.Dispose(); _mq[0].Clear(); _mq[1].Clear(); _mq[0].DropStrip(); _mq[1].DropStrip(); _mqTg0?.Dispose(); _mqTg1?.Dispose(); _prevBmp?.Dispose(); for (int k = 0; k < 2; k++) _mqTmp[k]?.Dispose(); _mqFmt.Dispose();
            Settings.Changed -= OnSettings;
            _mg?.Dispose(); _mBmp?.Dispose(); _mFont?.Dispose(); _mFontT?.Dispose();
            if (IsHandleCreated) { UnregisterHotKey(Handle, HkSeekBack); UnregisterHotKey(Handle, HkSeekFwd); }
            _popup?.Dispose();
            if (_idleHooked) { Power.IdleChanged -= OnIdleChanged; _idleHooked = false; }
            if (_pwrNotify != IntPtr.Zero) { try { UnregisterPowerSettingNotification(_pwrNotify); } catch { } _pwrNotify = IntPtr.Zero; }
            if (_hook != IntPtr.Zero) { UnhookWinEvent(_hook); _hook = IntPtr.Zero; }
            if (_hookTb != IntPtr.Zero) { UnhookWinEvent(_hookTb); _hookTb = IntPtr.Zero; }
            if (_hookLoc != IntPtr.Zero) { UnhookWinEvent(_hookLoc); _hookLoc = IntPtr.Zero; }
            if (_ownsAv) _audio.Dispose();
            FreeSurface();
            _cover?.Dispose(); _coverView?.Dispose();
            _font?.Dispose(); _fontTitle?.Dispose(); _fontWx?.Dispose(); _fontWxU?.Dispose(); _wxLayer?.Dispose();
            _wavePen?.Dispose(); _waveBrush?.Dispose();
            _hvPath?.Dispose(); _hvBrush?.Dispose(); _hvPen?.Dispose(); _wxTf?.Dispose(); _rainTm?.Dispose(); _wxSh?.Dispose(); _wxHalo?.Dispose(); _wxMf?.Dispose(); _wxSep?.Dispose(); _dimWx.Dispose(); _wavePath.Dispose();
            _white.Dispose(); _dim.Dispose();
            _placeholder.Dispose(); _clear.Dispose(); _fmt.Dispose();
        }
        base.Dispose(disposing);
    }

    //  Win32 (struct + gdi dari Native, sisanya khusus bar)
    const uint GW_HWNDPREV = 3;
    const int GWLP_HWNDPARENT = -8;
    const uint EVENT_SYSTEM_FOREGROUND = 0x0003, EVENT_OBJECT_LOCATIONCHANGE = 0x800B;
    const uint WINEVENT_OUTOFCONTEXT = 0;

    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }

    delegate void WinEventDelegate(IntPtr hook, uint evt, IntPtr hwnd, int idObject, int idChild, uint thread, uint time);

    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr hWnd, uint cmd);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr value);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string? title);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, uint flags);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(PT pt, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, System.Text.StringBuilder sb, int max);
    delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb, IntPtr l);
    [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr hmon, int type, out uint dx, out uint dy);
    [StructLayout(LayoutKind.Sequential)] struct PT { public int X, Y; }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string? title);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
    [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEventDelegate proc, uint pid, uint tid, uint flags);
    [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr hook);
    [DllImport("user32.dll", EntryPoint = "GetForegroundWindow")] static extern IntPtr GetFg();
    [DllImport("user32.dll", EntryPoint = "GetWindowThreadProcessId")] static extern uint GetFgPid(IntPtr hWnd, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint RegisterWindowMessage(string name);

    [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
    [DllImport("kernel32.dll")] static extern bool SetProcessWorkingSetSize(IntPtr proc, IntPtr min, IntPtr max);
}
