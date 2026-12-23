using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using IslandBar.Services;
using Microsoft.Win32;
using static IslandBar.Native;

namespace IslandBar;

/// <summary>
/// Popup lirik di atas bar saat di-hover.
///
/// Tampilan terinspirasi flyout media Windows 11: cover kotak membulat di kiri; di kanan judul + artis (rata tengah).
/// Di bawahnya lirik bergulir, slider progress, lalu baris tombol: [Lirik][Volume] ... sebelumnya / putar-jeda / berikutnya ...
/// [logo sumber pemutar]. Tombol Lirik menampilkan / menyembunyikan lirik (kartu memendek, pilihan diingat);
/// tombol Volume menampilkan slider volume sistem; logo / nama sumber diklik = masuk ke aplikasi pemutarnya.
/// Kartu berlatar gradasi linear dari warna cover dan agak transparan; tombol X di pojok kanan atas menutup popup.
///
/// Ringan:
///  - dibuat saat hover pertama; saat tertutup tidak ada timer, bitmap, atau jaringan;
///  - latar (bayangan, kartu, header) di-cache sebagai satu bitmap; tiap frame hanya blit + lirik + progres + tombol;
///  - timer animasi 16 ms hanya hidup selama membuka / menutup / lirik bergulir (±0,3 detik);
///  - di luar animasi, timer 200 ms menggambar ulang hanya jika baris / progres / detik berubah;
///  - lirik diunduh 1x per lagu (di-cache) hanya saat popup dibuka.
/// </summary>
public sealed partial class LyricsPopup : Form
{
    // Ukuran (DIP)
    const float W = 360, M = 14, Pad = 16, Radius = 18, CoverSz = 88, CoverR = 12;
    const float HeaderH = 120;
    const float LyrTop = 124, LyrStep = 26;
    const float HeadDy = 0;                        // header (cover + judul) diturunkan agar tidak ada area kosong di atas
    const float LyrExtraTop = 20, LyrExtraBot = 24; // area lirik melebar ke atas & turun sampai sejajar tombol Lirik
    const float CtlH = 40, PlayW = 40, PrevW = 34, NextW = 34, CtlGap = 6;   // tombol playback bulat (diameter)
    const float ColX = Pad + CoverSz + 16, ColR = W - Pad - 40;      // kolom teks header (rata tengah)
    const float GrpCx = W / 2;
    const float PrevCx = GrpCx - (PlayW / 2 + CtlGap + PrevW / 2), NextCx = GrpCx + (PlayW / 2 + CtlGap + NextW / 2);
    const float LyrBtnCx = Pad + 10, LyrBtnW = 28, LyrRowH = 28;     // tombol Lirik: di atas slider, sisi kiri
    const float SrcMinX = NextCx + NextW / 2 + 14;                   // ruang logo / nama sumber (kanan baris tombol)
    const float VolMuteCx = Pad + 9, VolX0 = Pad + 26, VolX1 = PrevCx - PrevW / 2 - 8;   // volume: kiri tombol playback (ikon + slider)
    const float CloseCx = W - 24, CloseCy = 22, CloseD = 24;
    const int CardAlpha = 0xF0;                        // 94%: agak transparan seperti panel Windows, tapi pekat
    const int OpenMs = 260, CloseMs = 130, LyrMs = 300, LyrToggleMs = 320, RipMs = 460;
    const int LeadMs = 200;      // lirik tampil sedikit lebih awal (animasi gulir butuh waktu)

    readonly MediaService _media;
    readonly LyricsService _lyrics = new();
    readonly System.Windows.Forms.Timer _tick = new() { Interval = 200 };   // posisi / progres
    readonly FrameTimer _anim = new() { Interval = 1 };     // gerak: satu detak per refresh layar (hidup hanya saat bergerak)

    public event Action? PointerEntered;
    public event Action? PointerLeft;
    /// <summary>Halaman popup berganti (0 = musik, 1 = cuaca): bar taskbar ikut berganti tampilan.</summary>
    public event Action<int>? PageChanged;
    public bool IsOpen => _visible && _openState != 2;

    MediaInfo? _info;
    Bitmap? _coverView, _coverSrc;
    float _coverScale;
    Color _accent = Color.White;
    string? _key;
    List<LyricLine>? _lines;
    string _status = "";
    float[]? _lineH;                   // cache tinggi tiap baris lirik (setelah dibungkus)
    readonly float[] _rc = new float[8];

    // lirik bergulir
    int _lyrIdx = -2;
    float _lyrFrom;
    long _lyrT0;
    bool _lyrAnim;

    int _lastPx = -1, _lastSec = -1;
    TimeSpan _dur, _syncPos;
    long _syncTick;
    bool _syncPlaying;
    double _rate = 1.0;
    long _holdSyncUntil;           // setelah seek: abaikan posisi basi dari Windows sebentar
    const int _offsetMs = 0;       // (offset manual dihapus; roda mouse sekarang menggulir lirik)
    float _bAmt;                   // 0..1 peralihan halus ke tampilan jelajah
    bool _browse;                  // mode jelajah: area lirik digulir manual (hanya tampilan; baris aktif tetap mengikuti lagu)
    float _viewAbs;                // posisi tampilan saat menjelajah (indeks baris, mutlak)
    bool _resync;                  // animasi kembali ke baris yang sedang diputar

    // tombol playback (0 = sebelumnya, 1 = putar/jeda, 2 = berikutnya)
    int _cHot = -1, _cDown = -1;
    // indeks: 0 sebelumnya, 1 putar/jeda, 2 berikutnya, 3 tutup, 4 Lirik, 5 sumber (logo / nama app), 6 tombol volume, 7 mute
    readonly float[] _cH = new float[128];     // 0..1 sorotan hover
    readonly float[] _cP = new float[128];     // 0..1 tekanan
    string _srcName = "";                    // nama aplikasi pemutar
    string _srcLogo = "";                    // layanan musik yang dikenali (Spotify, YouTube Music, ...): logonya digambar, bukan ikon browser
    string _lastSvcApp = "", _lastSvc = "";
    Bitmap? _srcIcon;                        // logo aplikasi sumber selain Spotify (dari exe-nya)
    string? _srcIconKey;
    // klik baris lirik = seek
    readonly float[] _hitY = new float[8], _hitH = new float[8];   // pusat & tinggi baris (px kartu) pada frame terakhir
    readonly int[] _hitJ = new int[8];
    int _hitN, _lyrDown = -1;

    // hotkey panah (aktif hanya saat kursor di atas popup)
    const int HkLeft = 0x4C01, HkRight = 0x4C02;
    bool _hkOn;

    // latar blur cover & transisi lagu
    Bitmap? _coverPrev;                      // cover lagu sebelumnya (crossfade label vinyl)
    Bitmap? _blurBmp, _bgPrev, _hdr, _hdrPrev;   // _hdr: lapisan teks header (judul/artis) terpisah dari latar, agar bisa bergeser tanpa menggeser latar
    bool _trans;
    long _transT0;
    const int TransMs = 260;

    Bitmap? _lyrBmp;                         // lapisan lirik sementara (untuk fade tepi)
    Graphics? _lyrG;
    byte[]? _fadeRow;
    RectangleF _srcRect;                     // area klik logo / nama sumber (DIP, relatif terhadap kartu)

    // volume utama Windows
    readonly VolumeService _vol = new();
    float _volLevel;
    bool _volMuted;
    bool _volDrag, _volHot;
    float _volH;                             // 0..1 animasi hover slider volume
    long _volPoll;

    // lirik bisa ditampilkan / disembunyikan (tombol Lirik); tinggi kartu mengikuti
    bool _showLyrics = LoadShowLyrics();
    bool _lyricsReq;                         // lirik lagu ini sudah diminta
    Rectangle _bar;                          // posisi bar (jangkar popup)
    float LyrH => 112f * _lyrAmt;            // tinggi area lirik (animasi 0..112); tepi atas & bawah dikaburkan
    float _lyrAmt = LoadShowLyrics() ? 1f : 0f;   // 0 = tersembunyi, 1 = tampil penuh (bergerak halus saat tombol Lirik ditekan)
    float _lyrFromAmt;
    bool _lyrMove;
    long _lyrMoveT0;
    bool _ripOn;                             // riak di tombol Lirik
    long _ripT0;
    float _rip;
    float LyrRowCy => LyrTop + LyrH + LyrRowH / 2 - 2;       // baris tombol Lirik (di atas slider, agak naik)
    float ProgY => LyrTop + LyrH + 4 + LyrRowH + 2;          // slider progress
    float CtlCy => ProgY + 50;               // baris playback (di bawah slider)
    float VolCy => CtlCy;                    // volume sebaris dengan tombol playback (di kirinya)
    float MusicH => CtlCy + CtlH / 2 + 16;
    float H => _info == null ? WxOnlyH : MusicH + (WxOnlyH - MusicH) * Math.Clamp(_pageAmt, 0f, 1f);        // tinggi kartu (tanpa musik: kartu cuaca saja)
    Color _card = Color.FromArgb(0x1A, 0x1A, 0x20), _cardTop = Color.FromArgb(0x30, 0x30, 0x3A), _cardBot = Color.FromArgb(0x1A, 0x1A, 0x20);
    Pen? _ctlPen;
    readonly SolidBrush _ctlBr = new(Color.White);
    readonly SolidBrush _hoverBr = new(Color.FromArgb(0x22, 255, 255, 255));
    readonly SolidBrush _accBr = new(Color.White);

    // slider: drag mengikuti kursor
    bool _scrub, _progHot;
    double _scrubRatio;
    float _progH;                  // 0..1 animasi hover (track menebal + titik muncul)

    // buka / tutup: 0 diam, 1 membuka, 2 menutup
    bool _visible, _firstShown;
    int _openState;
    long _openT0;
    byte _alpha = 255, _alphaStart;
    float _yOff;
    // Halaman Cuaca (halaman kedua popup; satu-satunya halaman bila tidak ada musik)
    int _page;                                           // 0 = Musik, 1 = Cuaca (halaman sebelah, geser kiri-kanan)
    float _pageAmt;                                      // 0..1 posisi halaman (animasi)
    int _swipeX = int.MinValue, _swipeY;
    bool _pick; float _pickAmt;                          // panel pemilih wilayah
    const float DotsCy = 9, PageMs = 380, WxOnlyH = 438;     // WxOnlyH: tinggi halaman cuaca, tetap (tak bergantung pada tinggi halaman musik); 18 terbawah = baris sumber data
    Bitmap? _lyM, _lyT;                                  // lapisan offscreen halaman saat berpindah (agar bisa memudar + bergeser halus)
    bool WxLive => _visible && _page == 1 && _openState != 2 && WeatherService.Data != null;     // efek cuaca bergerak: ikut jam frame vsync (_anim), satu gambar per frame
    double _animPrev; float _costMs; float _dtK = 1f;                 // selang frame (satuan 16,7 ms): easing eksponensial tidak bergantung pada fps
    float _vinylAng, _vinylW;                // sudut (derajat) & kecepatan putar piringan (derajat/dtk)
    long _vinylT;
    const float VinylDps = 60f;              // kecepatan putar saat lagu diputar
    float _scale = 1f;                       // skala kartu saat buka / tutup (pivot: tengah-bawah, dekat bar)
    IntPtr _memDc2, _dib2, _oldBmp2, _bits2; // permukaan kedua untuk menggambar versi berskala
    Bitmap? _canvas2;
    Graphics? _g2;

    // permukaan
    IntPtr _memDc, _dib, _oldBmp, _bits;
    Bitmap? _canvas, _bg;
    Graphics? _g, _bgG;
    bool _bgDirty = true;
    int _tdir = 1;
    float _coverLum = 0.3f;                  // luminans rata-rata cover (0..1) untuk menjaga kontras teks
    int _surfW, _surfH, _w, _h, _x, _y, _mx, _bw, _bh;
    float _s = 1f;

    // alat gambar
    float _fontScale = -1;
    Font? _fTitle, _fArtist, _fLyr, _fLyrU, _fTime, _fSrc;
    int _lyrHover = -1;                      // baris lirik di bawah kursor (diberi garis bawah)
    readonly SolidBrush _white = new(Color.FromArgb(0xF5, 255, 255, 255));
    readonly SolidBrush _dim = new(Color.FromArgb(0xB8, 255, 255, 255));
    readonly SolidBrush _lyrBr = new(Color.White);
    readonly SolidBrush _track = new(Color.FromArgb(0x30, 255, 255, 255));
    readonly SolidBrush _shadowBr = new(Color.FromArgb(4, 0, 0, 0));      // bayangan tipis
    readonly SolidBrush _placeholder = new(Color.FromArgb(0xFF, 0x33, 0x33, 0x33));
    readonly StringFormat _fmtL = new(StringFormat.GenericDefault)
    { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
    readonly StringFormat _fmtR = new(StringFormat.GenericDefault)
    { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
    readonly StringFormat _fmtC = new(StringFormat.GenericDefault)
    { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisWord };
    readonly StringFormat _fmtWL = new(StringFormat.GenericDefault)
    { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Near, Trimming = StringTrimming.EllipsisWord };

    public LyricsPopup(MediaService media)
    {
        _media = media;
        WeatherArt.Warm();
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        TopMost = true;
        Text = "IslandBar Lirik";
        Size = new Size(10, 10);

        _tick.Tick += OnTick;
        _anim.Tick += OnAnim;
        _pickT.Tick += (_, _) =>
        {
            _pickT.Stop();
            if (!_pick || _edit || Bounds.Contains(Cursor.Position)) return;
            _pick = false; StartAnim(); Redraw();
            PointerLeft?.Invoke();
        };
        _sugT.Tick += async (_, _) => await LoadSuggestions();
        WeatherService.Changed += OnWeatherSvc;
        Settings.Changed += OnSettings;
    }

    void OnSettings()
    {
        if (!Settings.KeyboardSeek) UnregisterArrows();
        _bgDirty = true;
        if (_visible) Redraw();
    }

    //  Jendela layered (sama seperti bar)
    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x80000 | 0x80 | 0x08000000 | 0x8; // LAYERED | TOOLWINDOW | NOACTIVATE | TOPMOST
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

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x0021 && !_edit) { m.Result = (IntPtr)3; return; } // MA_NOACTIVATE (kecuali saat mengetik wilayah)
        if (m.Msg == 0x02E0) { m.Result = IntPtr.Zero; return; }                   // WM_DPICHANGED: skala diatur BarForm (dari monitor tujuan), jangan diubah WinForms
        if (m.Msg == WM_HOTKEY)
        {
            int id = (int)m.WParam;
            if (id == HkLeft || id == HkRight) SeekBy(id == HkRight ? 1 : -1);
            return;
        }
        if (m.Msg == Touchpad.WM_INPUT) Touchpad.OnReport();                        // tetap diteruskan ke base (Windows membersihkan datanya)
        if (m.Msg == 0x020E && HScrollRegion((short)((long)m.WParam >> 16))) { m.Result = IntPtr.Zero; return; }      // WM_MOUSEHWHEEL: gulir mendatar (touchpad / roda miring)
        base.WndProc(ref m);
    }

    // Gulir mendatar di halaman cuaca = ganti wilayah. Delta kecil (touchpad) dikumpulkan. Setelah berpindah, SEMUA gulir (termasuk ekor inersia yang
    // jarang-jarang, sampai ratusan ms antar pesan) diabaikan sampai ada jeda HQuietMs tanpa pesan; jadi satu geseran = satu pindah, bukan dua.
    // Di halaman cuaca batas geseran dibaca langsung dari sentuhan jari (Touchpad): angkat jari lalu geser lagi = pindah lagi, tanpa menunggu.
    const long HQuietMs = 600, HQuietRegionMs = 350;
    int _hAcc; long _hLockUntil, _hEvt; bool _hTail;
    int _hSes = -1, _hSesUsed = -1;             // sentuhan yang sedang dikumpulkan, dan sentuhan yang sudah memindahkan wilayah
    int _swQ;                                   // geseran wilayah yang belum bisa dilayani (data masih dimuat); dijalankan begitu siap
    const int RegionStep = 90;                  // besar geseran untuk pindah wilayah (satu klik roda miring = 120)
    float _drag, _dragT;                        // isi halaman cuaca mengikuti jari (dip)
    bool HScrollRegion(int delta)
    {
        bool music = _info != null && _pageAmt < 0.5f;                      // halaman lagu: gulir mendatar = lagu berikutnya / sebelumnya
        if (_pick || _edit) return false;
        if (_cfg != 0) return true;
        if (!music && !WheelAxis(1, delta)) return true;                    // gerakan ini gulir ke bawah: abaikan bagian mendatarnya
        if (!music && OnForecast(PointToClient(Cursor.Position)))        // di atas kartu prakiraan (24 jam / 5 hari): tidak mengganti wilayah; grafik 24 jam menggulir mendatar
        {
            _hAcc = 0; _hEvt = Motion.Now;
            if (_wxHourly && WxD() is { } hd && HrMax(hd) > 0f) { _hrScrT = Math.Clamp(_hrScrT + delta / 120f * 120f, 0f, HrMax(hd)); StartAnim(); }
            return true;
        }
        long now = Motion.Now;
        long gap = now - _hEvt; _hEvt = now;
        if (gap >= (music ? HQuietMs : HQuietRegionMs)) _hTail = false;
        if (music)
        {
            if (now < _hLockUntil || _hTail) { _hAcc = 0; return true; }
        }
        else if (Touchpad.Recent)                                        // touchpad: satu sentuhan (beserta inersianya) = paling banyak satu wilayah
        {
            int ses = Touchpad.Session;
            if (ses == _hSesUsed) { _hAcc = 0; return true; }
            if (ses != _hSes) { _hSes = ses; _hAcc = 0; }
        }
        else if (_hTail)                                                 // roda miring / touchpad lama: tunggu jeda, kecuali klik roda berikutnya
        {
            if (now < _hLockUntil || Math.Abs(delta) < 120 || gap < 90) { _hAcc = 0; return true; }
            _hTail = false; _hAcc = 0;
        }
        if (_hAcc != 0 && Math.Sign(_hAcc) != Math.Sign(delta)) _hAcc = 0;
        _hAcc += delta;
        if (Math.Abs(_hAcc) < (music ? 120 : RegionStep))
        {
            if (!music && _slOld == null && _wxOld == null && RegionKeys().Count > 1) { _dragT = -_hAcc / (float)RegionStep * 30f; StartAnim(); }
            return true;
        }
        int dir = _hAcc > 0 ? 1 : -1;                          // kanan (nilai positif) = berikutnya
        _hAcc = 0; _hTail = true; _dragT = 0f;
        if (music)
        {
            _hLockUntil = now + 450;
            Motion.NoteDir(dir);
            _ = dir > 0 ? _media.NextAsync() : _media.PreviousAsync();
            return true;
        }
        _hLockUntil = now + 150;
        if (Touchpad.Recent) _hSesUsed = Touchpad.Session;
        SwipeRegion(dir);
        return true;
    }

    //  Buka / tutup
    public void ShowFor(MediaInfo? info, Bitmap? cover, Rectangle bar, float scale)
    {
        // Sudah terbuka penuh dengan isi & posisi yang sama (mis. kursor kembali ke bar): jangan diapa-apakan. Membuka ulang mereset awan, latar, dan ukuran = kedip.
        if (_visible && _openState == 0 && ReferenceEquals(_info, info) && _bar == bar && Math.Abs(_s - scale) < 0.001f) { _leaveSkip(); return; }
        bool reopen = _visible;                  // sedang menutup: batalkan, lanjut membuka
        _info = info;                            // null = tanpa musik: hanya halaman cuaca (tinggi kartu bergantung pada ini)
        _bar = bar;
        _s = scale;
        if (!reopen) NewTip();
        if (!reopen) { _fxT0 = Motion.Now; _fxDur = 500f; }                // awan hanya memudar masuk pada pembukaan baru, bukan tiap kali dibuka ulang
        ComputeGeometry();
        EnsureFonts();
        _lineH = null;
        if (info != null)
        {
            ApplyInfo(info, cover);
            if (_vol.Open()) RefreshVolume();
        }
        else if (!reopen) { _page = 1; _pageAmt = 1f; }
        Place();

        if (!_firstShown) { _firstShown = true; Show(); }
        ApplyBounds();

        SyncTimeline();
        _lyrIdx = FindIdx(CurrentPosition());
        _lyrAnim = false;
        _lastPx = _lastSec = -1;

        _lyrAmt = _showLyrics ? 1f : 0f; _lyrMove = false;
        _visible = true;
        WeatherService.PrefetchSaved();                  // wilayah tersimpan sudah ada di cache saat popup dibuka: geser / titik wilayah langsung meluncur
        _bgDirty = true;
        EnsureSurface();

        long now = Motion.Now;
        _openState = 1;
        if (reopen) _openT0 = now - (long)(OpenMs * (_alpha / 255f));
        else { _openT0 = now; _alpha = 0; _yOff = 0; _scale = 0.86f; }

        Draw();
        Push();
        ShowWindow(Handle, 4 /* SW_SHOWNOACTIVATE */);
        SetWindowPos(Handle, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);

        if (info != null) _tick.Start();
        if (info == null) { _page = 1; _pageAmt = 1f; PageChanged?.Invoke(1); }
        UpdateWxTick();
        Touchpad.Listen(Handle);
        StartAnim();
    }

    // Jendela berlapis: posisi + ukuran sebenarnya diatur UpdateLayeredWindow (Push). SetBounds hanya bila berubah, dan tidak pernah di antara dua gambar.
    int _sbX = int.MinValue, _sbY, _sbW, _sbH;
    void ApplyBounds()
    {
        if (_sbX == _x && _sbY == _y && _sbW == _w && _sbH == _h) return;
        _sbX = _x; _sbY = _y; _sbW = _w; _sbH = _h;
        SetBounds(_x, _y, _w, _h);
    }
    void _leaveSkip() { PointerEntered?.Invoke(); }                   // kursor kembali: batalkan penutupan yang tertunda di BarForm

    /// <summary>Lagu / status berubah saat popup terbuka.</summary>
    public void UpdateInfo(MediaInfo info, Bitmap? cover)
    {
        if (!_visible || _openState == 2) return;
        bool wasNone = _info == null;                                  // musik baru mulai saat popup cuaca terbuka
        bool newTrack = _info == null || info.Title != _info.Title || info.Artist != _info.Artist || !ReferenceEquals(cover, _coverSrc);
        _coverPrev?.Dispose(); _coverPrev = null;
        if (newTrack && Settings.TrackTransition && !Motion.Reduced && _bg != null && _coverView != null)
        { try { _coverPrev = new Bitmap(_coverView); } catch { _coverPrev = null; } }
        ApplyInfo(info, cover);
        if (wasNone)
        {
            if (_vol.Open()) RefreshVolume();
            _lyrAmt = _showLyrics ? 1f : 0f; _lyrMove = false;
            _page = 0; _pageAmt = 0f; PageChanged?.Invoke(0);          // musik mulai: popup kembali ke halaman musik
            ApplyLyrGeometry(true);                                    // tinggi kartu berubah dari kartu cuaca ke kartu musik
            if (!_tick.Enabled) _tick.Start();
        }
        else if (newTrack && Settings.TrackTransition && !Motion.Reduced && _bg != null) BeginTransition();
        SyncTimeline();
        _lyrIdx = FindIdx(CurrentPosition());
        _lyrAnim = false;
        _bgDirty = true;
        Redraw();
        if (_info?.IsPlaying == true) StartAnim();      // piringan mulai berputar lagi bila lagu dilanjutkan
    }

    public void HidePopup()
    {
        if (!_visible || _openState == 2) return;
        EndEdit(false);
        UnregisterArrows();
        _openState = 2;                          // menutup dengan fade singkat
        _openT0 = Motion.Now;
        _alphaStart = _alpha;
        _tick.Stop();
        StartAnim();
    }

    void ComputeGeometry()
    {
        _bw = (int)Math.Ceiling(W * _s);
        _bh = (int)Math.Ceiling(H * _s);
        _mx = (int)Math.Round(M * _s);           // margin untuk bayangan
        _w = _bw + 2 * _mx;
        _h = _bh + 2 * _mx;
    }

    // Tepat di atas bar, di tengah, tetap di dalam layar
    // Pil berpindah / berubah lebar saat popup terbuka: popup ikut supaya tetap di tengah pil
    public void Retarget(Rectangle bar)
    {
        if (!_visible || _openState == 2 || bar == _bar) return;
        _bar = bar;
        Place();
        ApplyBounds();
        Push();
    }

    void Place()
    {
        var scr = Screen.FromRectangle(_bar).Bounds;
        int m8 = (int)Math.Round(8 * _s);
        int minX = scr.Left + m8 - _mx;
        _x = Math.Clamp(_bar.X + _bar.Width / 2 - _w / 2, minX, Math.Max(minX, scr.Right - _w - m8 + _mx));
        _y = Math.Max(scr.Top, _bar.Y - m8 - _bh - _mx);
    }

    // Halaman Cuaca
    void OnWeatherSvc()
    {
        if (IsDisposed || !IsHandleCreated) return;
        try
        {
            BeginInvoke(new Action(() =>
            {
                var nd = WeatherService.Data;
                bool sw = WeatherService.Switching;
                RefreshDone();
                if (_mgWait && !sw)                                                                          // data wilayah pilihan tiba (atau gagal): kartu membesar jadi halaman
                {
                    _mgWait = false;
                    if (WeatherService.Peek(Settings.WeatherCity) == null) { Settings.WeatherCity = _mgPrevCity; Settings.Save(); WeatherService.Switch(); nd = WeatherService.Data; }
                    _pick = false; FreshClouds(); _pickPrev = Motion.NowF; StartAnim();
                }
                bool mg = _pick || _pickAmt > 0.01f;                                                         // perpindahan lewat layar kelola memakai transisi kartu, bukan blur
                if (_wxHold && !sw) WxReleaseHold();
                if (!mg && sw && !_wxHold && _wxOld == null && _slOld == null && _wxShown != null && _visible && _page == 1 && _openState != 2
                    && !string.Equals(Settings.WeatherCity, _wxKeyShown, StringComparison.OrdinalIgnoreCase))      // penyegaran data wilayah yang sama bukan pergantian: tanpa blur
                { _pendDir = 0; _wxOld = _wxShown; _wxSnapOf = null; _wxFadeT0 = 0; _wxHold = true; StartAnim(); }      // wilayah baru belum ada di cache: blur dulu, transisi setelah datanya tiba
                if (nd != null)
                {
                    if (_wxHold || mg) _wxShown = nd;
                    else if (_slOld != null) { }                                                   // luncur sudah berjalan (dimulai GoRegion)
                    else if (_wxShown != null && !ReferenceEquals(nd, _wxShown) && _visible && _page == 1 && !string.Equals(nd.Place, _wxShown.Place, StringComparison.OrdinalIgnoreCase))
                    {
                        if (_pendDir != 0 && Motion.Now - _pendAt < 2000) StartSlide(_wxShown, nd, _pendDir);        // geser / titik: luncur
                        else { _wxOld = _wxShown; _wxSnapOf = null; _wxFadeT0 = 0; StartAnim(); }       // ganti wilayah
                        _pendDir = 0;
                    }
                    _wxShown = nd;
                    if (!sw) _wxKeyShown = Settings.WeatherCity;
                }
                if (_visible && _page == 1 && _openState != 2) Redraw();
                UpdateWxTick();
            }));
        }
        catch { }
    }

    // Crossfade ganti wilayah + cache halaman cuaca (konten statis dirender sekali, hanya titik "langsung" & efek latar yang bergerak)
    const int WxBlurMs = 280, WxFadeMs = 620;          // lama: menjadi buram, lalu buram itu memudar ke yang baru
    Bitmap? _wxBlur; bool _wxHold;                      // _wxHold: buram ditahan sampai data wilayah baru tiba

    void WxReleaseHold()
    {
        _wxHold = false;
        long el = _wxFadeT0 == 0 ? 0 : Motion.Now - _wxFadeT0;
        if (_wxFadeT0 != 0 && el > WxBlurMs) _wxFadeT0 = Motion.Now - WxBlurMs;       // lanjut ke tahap 2 (buram memudar ke wilayah baru)
    }
    Bitmap? _wxSnap; WxData? _wxSnapOf;                // foto tampilan lama: dirender sekali, lalu hanya dipudarkan
    WxData? _wxShown, _wxOld;
    long _wxFadeT0;
    Bitmap? _wxPg;
    WxData? _wxPgD;
    int _wxPgW, _wxPgH, _wxPgU, _wxPgDay;
    float _wxPgS;
    // Halaman cadangan untuk tab lawan (24 jam <-> N hari): dirender di waktu senggang, lalu tinggal ditukar saat tab ditekan (tanpa render berat saat klik)
    Bitmap? _wxPg2;
    WxData? _wxPg2D;
    int _wxPg2W, _wxPg2H, _wxPg2U, _wxPg2Day;
    float _wxPg2S;
    long _wxAltDue;

    void SetWxTab(bool hourly)
    {
        if (_wxHourly == hourly) return;
        (_wxPg, _wxPg2) = (_wxPg2, _wxPg);
        (_wxPgD, _wxPg2D) = (_wxPg2D, _wxPgD);
        (_wxPgW, _wxPg2W) = (_wxPg2W, _wxPgW);
        (_wxPgH, _wxPg2H) = (_wxPg2H, _wxPgH);
        (_wxPgU, _wxPg2U) = (_wxPg2U, _wxPgU);
        (_wxPgDay, _wxPg2Day) = (_wxPg2Day, _wxPgDay);
        (_wxPgS, _wxPg2S) = (_wxPg2S, _wxPgS);
        _wxHourly = hourly;
        _hrScr = _hrScrT = 0f;
        _wxAltDue = Motion.Now + 350;
    }

    bool _wxHourly;                                  // kartu prakiraan: false = per hari, true = 24 jam

    // Grafik 24 jam bisa digulir mendatar: satu kolom per jam, jendela menampilkan sekitar 8 jam. Digulir dengan roda mouse atau diseret.
    const float HrStp = 48f, HrPad = 32f, HrVx0 = 0f;
    float _hrScr, _hrScrT, _hrDownScr; int _hrDownX = int.MinValue; bool _hrDragging; long _hrPrev;
    Bitmap? _hrBmp; WxData? _hrD; int _hrKey, _hrDay, _hrBw, _hrBh; float _hrS;
    int HrCount(WxData d) { int c = d.Ahead(25).Count; return c < 4 ? 0 : c; }
    float HrMax(WxData d) { int n = HrCount(d); return n == 0 ? 0f : Math.Max(0f, HrPad * 2 + (n - 1) * HrStp - (W - 2 * HrVx0)); }
    // Kartu prakiraan penuh (tab + grafik 24 jam / daftar 5 hari) di halaman cuaca
    bool OnForecast(Point p)
    {
        if (_pageAmt < 0.999f || _pick || WxD() is not { } d) return false;
        var ly = WxLayout(d);
        float wx = (p.X - _mx) / _s, wy = PageY(p);
        return wx >= 0f && wx <= W && wy >= ly.TabsY && wy <= ly.ContY + ly.ContH;
    }
    bool OnHrChart(Point p)
    {
        if (!_wxHourly || _pageAmt < 0.999f || _pick || WxD() is not { } d || HrCount(d) == 0) return false;
        var ly = WxLayout(d);
        float wx = (p.X - _mx) / _s, wy = PageY(p);
        return wx >= HrVx0 && wx <= W - HrVx0 && wy >= ly.ContY && wy <= ly.ContY + ly.ContH;
    }

    // Grafik 24 jam dirender sekali ke bitmap lebar, lalu tiap frame hanya mengambil irisan sesuai posisi gulir
    void DrawHourlyView(Graphics g, float s, WxData d)
    {
        int n = HrCount(d);
        if (n == 0) return;
        var ly = WxLayout(d);
        int day = DateTime.Today.DayOfYear, key = WxKey();
        int bw = (int)Math.Ceiling((HrPad * 2 + (n - 1) * HrStp) * s), bh = (int)Math.Ceiling(ly.ContH * s);
        if (_hrBmp == null || !ReferenceEquals(_hrD, d) || _hrS != s || _hrKey != key || _hrDay != day || _hrBw != bw || _hrBh != bh)
        {
            _hrBmp?.Dispose();
            _hrBmp = new Bitmap(bw, bh, PixelFormat.Format32bppPArgb);
            using (var lg = Graphics.FromImage(_hrBmp))
            {
                lg.SmoothingMode = g.SmoothingMode; lg.InterpolationMode = g.InterpolationMode; lg.PixelOffsetMode = g.PixelOffsetMode;
                lg.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                lg.TranslateTransform(0f, -ly.ContY * s);
                DrawHourly(lg, s, d, ly, n);
            }
            _hrD = d; _hrS = s; _hrKey = key; _hrDay = day; _hrBw = bw; _hrBh = bh;
        }
        int vw = (int)Math.Round((W - 2 * HrVx0) * s), sx = (int)Math.Round(Math.Clamp(_hrScr * s, 0f, Math.Max(0f, bw - vw)));
        var dst = new Rectangle((int)Math.Round(HrVx0 * s), (int)Math.Round(ly.ContY * s), Math.Min(vw, bw), bh);
        var im = g.InterpolationMode; var po = g.PixelOffsetMode;
        g.InterpolationMode = InterpolationMode.NearestNeighbor; g.PixelOffsetMode = PixelOffsetMode.None;
        g.DrawImage(_hrBmp, dst, sx, 0, dst.Width, bh, GraphicsUnit.Pixel);
        g.InterpolationMode = im; g.PixelOffsetMode = po;
    }
    float _t1a = 38, _t1b = 90, _t2a = 100, _t2b = 160;     // area klik tab (unit tak berskala)
    // Tata letak halaman cuaca (unit tak berskala); dipakai DrawWeatherPage dan area klik tab.
    readonly record struct WxLy(bool Tall, int Rows, float RowH, float TabsY, float ContY, float ContH, float BigPx, float CondY, float BannerY, float CardsY);
    const float WxTempY = 40f, WxCardH = 42f, WxFootH = 18f;      // WxFootH: margin bawah untuk baris sumber data
    WxData? _alD; int _alK = -1; List<WxAlert> _alL = new();
    List<WxAlert> AlertsOf(WxData d)                 // peringatan di-cache per data (dipakai tata letak & hit test)
    {
        int k = (Settings.WeatherAlerts ? 1 : 0) | (Settings.Lang << 1);
        if (!ReferenceEquals(_alD, d) || _alK != k) { _alL = WeatherService.Alerts(d); _alD = d; _alK = k; }
        return _alL;
    }
    // Urutan dari atas: lokasi, suhu, kondisi, peringatan, 3 kartu detail, tab + prakiraan. Bila ruang kurang: angka suhu mengecil; bila masih kurang, detail pindah ke kolom kanan suhu.
    WxLy WxLayout(WxData d)
    {
        const float hd = WxOnlyH;                    // tata letak cuaca berdiri sendiri: tidak bergantung pada tinggi kartu musik
        const bool tl = true;
        int rw = Math.Min(5, d.Days.Count);
        float rh = tl ? 28f : 26f, ch = rw * rh, cy = hd - 12f - WxFootH - ch, tabs = cy - 30f;
        bool al = AlertsOf(d).Count > 0;
        foreach (float bp in tl ? new[] { 72f, 60f, 52f } : new[] { 52f, 46f })
        {
            float cond = WxTempY + bp * 1.02f + 6f, ban = cond + 22f + 8f, af = ban + 24f + 8f;      // ruang peringatan selalu disediakan: posisi tiga kartu tidak berubah, ada peringatan atau tidak
            if (tabs - (af + WxCardH) >= 8f) return new WxLy(tl, rw, rh, tabs, cy, ch, bp, cond, al ? ban : -1f, af);
        }
        float bp0 = tl ? 64f : 52f, cond0 = WxTempY + bp0 * 1.02f + 6f, ban0 = cond0 + 22f + 8f;
        return new WxLy(tl, rw, rh, tabs, cy, ch, bp0, cond0, al && tabs - (ban0 + 24f) >= 8f ? ban0 : -1f, -1f);
    }
    float WxCardTop(WxData d) => WxLayout(d).TabsY;

    int WxKey() => Settings.TempUnit | (Settings.Lang << 2) | (_wxHourly ? 8 : 0) | ((int)(_cH[11] * 4f) << 4) ^ ((Settings.WeatherPlaces ?? "").GetHashCode() << 1);

    // Prakiraan 24 jam sebagai meteogram: kurva suhu per jam, pita malam, batang peluang hujan; ikon, suhu, dan jam tiap 3 jam
    void DrawHourly(Graphics g, float s, WxData d, WxLy ly, int n)
    {
        var hrs = d.Ahead(n);
        if (hrs.Count < n) n = hrs.Count;
        if (n < 2) return;
        float top = ly.ContY, ht = ly.ContH, lx = HrPad, rx = HrPad + (n - 1) * HrStp, stp = HrStp;
        bool tl = ly.Tall;
        float barMax = tl ? 14f : 10f, baseY = top + ht - 15f;
        float cy0 = top + (tl ? 49f : 22f), cy1 = baseY - barMax - (tl ? 16f : 6f);
        float tmin = hrs.Min(h => h.Temp), tmax = hrs.Max(h => h.Temp), trg = Math.Max(3f, tmax - tmin), tmid = (tmin + tmax) / 2f;
        var pts = new PointF[n];
        for (int i = 0; i < n; i++)
            pts[i] = new PointF((lx + i * stp) * s, (cy1 - ((hrs[i].Temp - tmid) / trg + 0.5f) * (cy1 - cy0)) * s);

        using var white = new SolidBrush(Color.White);
        using var dimB = new SolidBrush(Color.FromArgb(205, 255, 255, 255));
        using var rainB = new SolidBrush(Color.FromArgb(170, 0x9B, 0xD3, 0xFF));
        using var rainT = new SolidBrush(Color.FromArgb(255, 0xB5, 0xDF, 0xFF));
        int run = -1;                                                              // pita malam: satu persegi per rentang berturut-turut
        for (int i = 0; i <= n; i++)
        {
            bool night = i < n && !hrs[i].IsDay;
            if (night && run < 0) run = i;
            if (!night && run >= 0)
            {
                // Pita malam halus: tepi kiri / kanan memudar masuk dan keluar (berpusat di batas siang-malam), berhenti di garis dasar sehingga baris jam bersih
                float b0 = lx + run * stp - stp / 2f, b1 = lx + (i - 1) * stp + stp / 2f;
                float feather = Math.Min(stp * 2.4f, b1 - b0), x0 = b0 - feather / 2f, bw = b1 - b0 + feather, bh = baseY - top;
                if (bw > 1f && bh > 1f)
                {
                    float f = Math.Min(0.49f, feather / bw);
                    using var gb = new LinearGradientBrush(new RectangleF(x0 * s, top * s, bw * s, bh * s), Color.Transparent, Color.Transparent, LinearGradientMode.Horizontal)
                    {
                        InterpolationColors = new ColorBlend(4)
                        {
                            Positions = new[] { 0f, f, 1f - f, 1f },
                            Colors = new[] { Color.FromArgb(0, 4, 10, 30), Color.FromArgb(44, 4, 10, 30), Color.FromArgb(44, 4, 10, 30), Color.FromArgb(0, 4, 10, 30) },
                        }
                    };
                    g.FillRectangle(gb, x0 * s, top * s, bw * s, bh * s);
                }
                run = -1;
            }
        }
        using (var bl = new Pen(Color.FromArgb(56, 255, 255, 255), Math.Max(1f, s))) g.DrawLine(bl, lx * s, baseY * s, rx * s, baseY * s);
        for (int i = 0; i < n; i++)                                                // peluang hujan
        {
            int pp = hrs[i].Pop;
            if (pp < 10) continue;
            float bh = pp / 100f * barMax;
            g.FillRectangle(rainB, (lx + i * stp - 8f) * s, (baseY - bh) * s, 16f * s, bh * s);
        }
        using (var cp = new Pen(Color.White, Math.Max(1.6f, 2f * s)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            g.DrawCurve(cp, pts, 0.5f);

        var tf = Ui.F(12.5f * s, true); var hf = Ui.F(11f * s); var pf = Ui.F(10.5f * s, true);
        using var ring = new Pen(Color.FromArgb(150, 4, 10, 28), Math.Max(1f, 1.2f * s));
        for (int i = 0; i < n; i++)
        {
            var h = hrs[i];
            float px = pts[i].X, py = pts[i].Y, r = (i == 0 ? 3.8f : 2.4f) * s;
            g.FillEllipse(white, px - r, py - r, r * 2, r * 2);
            if (i == 0) g.DrawEllipse(ring, px - r, py - r, r * 2, r * 2);
            g.DrawString(DegS(h.Temp), tf, white, new RectangleF(px - 24 * s, py - 20 * s, 48 * s, 15 * s), _fmtC);
            if (tl) WeatherArt.Icon(g, WeatherService.Kind(h.Code), h.IsDay, px, (top + 20f) * s, 20 * s);
            if (tl && h.Pop >= 20) g.DrawString($"{h.Pop}%", pf, rainT, new RectangleF(px - 20 * s, (baseY - h.Pop / 100f * barMax - 12f) * s, 40 * s, 11 * s), _fmtC);
            string hl = i == 0 ? Tr.T("Kini", "Now") : $"{h.Time.Hour:00}:00";
            float hw = g.MeasureString(hl, hf, 1000, StringFormat.GenericTypographic).Width, hx = px;                                      // grafik lebar yang digulir: label tepat di bawah titiknya (tanpa dijepit ke tepi, itu yang membuat teks ujung bertumpuk)
            g.DrawString(hl, hf, i == 0 ? white : dimB, new RectangleF(hx - 24 * s, (baseY + 1.5f) * s, 48 * s, 13 * s), _fmtC);
        }
    }

    // Warna & ikon peringatan per jenis (level 2 lebih pekat / mendesak). Teks putih selalu >= 4,5:1 di atas warna isi.
    static (Color Fill, int IconKind) AlertStyle(string type, int level, int aqi)
    {
        bool hi = level >= 2;
        static Color C(int rgb) => Color.FromArgb(255, (rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255);
        return type switch
        {
            "storm" => (C(hi ? 0x6A1B9A : 0x4A2C7A), 8),
            "rain" => (C(hi ? 0x0B3F9E : 0x1F6FB5), 6),
            "wind" => (C(hi ? 0x075E6B : 0x0E7C86), -1),
            "heat" => (C(hi ? 0xB91C1C : 0xB45309), 0),
            "cold" => (C(hi ? 0x1E3A8A : 0x2B6CB0), 7),
            "uv" => (C(hi ? 0x6D28D9 : 0xB45F06), 0),
            "fog" => (C(hi ? 0x374151 : 0x4B5563), 4),
            "aqi" => (C(aqi >= 301 ? 0x7E0023 : 0x7E2A8A), -1),
            _ => (C(hi ? 0xA31D1D : 0x8A5A00), -1),
        };
    }

    // Pin lokasi (lingkaran + titik) berpusat di (cx, cy)
    static void DrawPin(Graphics g, Brush dot, float cx, float cy, float s, int alpha)
    {
        // panah lokasi (navigasi) mengarah ke kanan-atas
        using var br = new SolidBrush(Color.FromArgb(Math.Clamp(alpha, 0, 255), 255, 255, 255));
        var p = new[] { new PointF(5.2f, -5.2f), new PointF(-4.6f, -0.6f), new PointF(-0.8f, 0.8f), new PointF(0.6f, 4.8f) };
        for (int i = 0; i < p.Length; i++) p[i] = new PointF(cx + (p[i].X - 0.2f) * s, cy + (p[i].Y + 0.2f) * s);
        g.FillPolygon(br, p);
    }

    // Isi halaman cuaca (tanpa langit) sebagai gambar siap pakai di _wxPg
    void EnsureWxPage(Graphics g, float s, WxData d)
    {
        int day = DateTime.Today.DayOfYear;
        if (_wxPg == null || !ReferenceEquals(_wxPgD, d) || _wxPgW != _w || _wxPgH != _h || _wxPgS != s || _wxPgU != WxKey() || _wxPgDay != day)
        {
            KeepOldPage(d, s, day);
            var ready = TakePage(d, s, day);
            if (ready != null) { _wxPg?.Dispose(); _wxPg = ready; }
            else RenderLayer(ref _wxPg, g, lg => { lg.TranslateTransform(_mx, _mx); DrawWeatherPage(lg, s, d); });
            _wxPgD = d; _wxPgW = _w; _wxPgH = _h; _wxPgS = s; _wxPgU = WxKey(); _wxPgDay = day;
        }
    }

    void DrawWeatherCached(Graphics g, float s)
    {
        var d = WxD();
        bool cov = MgCovered;
        bool dyn = d == null;                                  // halaman selalu lewat gambar tersimpan (teks konsisten, tanpa kedip); menu wilayah digambar di atasnya
        g.ResetTransform();
        if (cov) { }
        else if (dyn)
        {
            g.TranslateTransform(_mx, _mx);
            DrawWeatherPage(g, s, d);
            g.ResetTransform();
        }
        else
        {
            int day = DateTime.Today.DayOfYear;
            EnsureWxPage(g, s, d!);
            var im = g.InterpolationMode; var po = g.PixelOffsetMode;
            g.InterpolationMode = InterpolationMode.NearestNeighbor; g.PixelOffsetMode = PixelOffsetMode.None;
            if (_slOld == null && Scrolled)
            {
                g.TranslateTransform(_drag * s, 0f);
                DrawScrolled(g, _wxPg!, d!, s);
                g.ResetTransform();
            }
            else if (_slOld == null)                             // saat ganti wilayah, isi digambar oleh DrawWxSlide
            {
                if (_drag == 0f) g.DrawImage(MixedPage() ?? _wxPg!, new Rectangle(0, 0, _w, _h), 0, 0, _w, _h, GraphicsUnit.Pixel);
                else
                {
                    using var card = RoundRect(new RectangleF(_mx, _mx, _bw, _bh), Radius * s);
                    var gs = g.Save();
                    g.SetClip(card, CombineMode.Intersect);
                    BlitLayerF(g, _wxPg!, _drag * s, DragAlpha(_drag));
                    g.Restore(gs);
                }
                DrawScrollChrome(g, d!, s);                      // sisa pudar setelah kembali ke paling atas
            }
            g.InterpolationMode = im; g.PixelOffsetMode = po;
            WarmAltTab(g, s, d!, day);
            WarmNeighbors(g, s, day);
            if (_openState == 0 && !_pick && _slOld == null && _wxOld == null && _vScr == _vScrT && Motion.Now - _openT0 > 900) Detail(d!);      // kartu detail disiapkan di waktu senggang
            if (_wxHourly && !Scrolled && _slOld == null && _wxOld == null) { g.TranslateTransform(_mx + _drag * s, _mx); DrawHourlyView(g, s, d!); g.ResetTransform(); }
        }
        if (_pickAmt > 0.0005f) { g.TranslateTransform(_mx, _mx); DrawPicker(g, s); g.ResetTransform(); }
        if (_wxOld != null) DrawWxFadeOld(g, s);
        if (_slOld != null) DrawWxSlide(g, s);
        DrawRegionDots(g, s);
        DrawScrollHint(g, s);
    }

    // Render tab lawan sekali saja di waktu senggang (tak ada animasi buka / geser / menu wilayah), setelah jeda singkat dari perubahan terakhir
    void WarmAltTab(Graphics g, float s, WxData d, int day)
    {
        if (_openState != 0 || _pick || _edit || _pickAmt > 0.01f || _wxOld != null || _slOld != null) return;
        bool wasHourly = _wxHourly;
        _wxHourly = !wasHourly;
        int k = WxKey();
        _wxHourly = wasHourly;
        if (_wxPg2 != null && ReferenceEquals(_wxPg2D, d) && _wxPg2W == _w && _wxPg2H == _h && _wxPg2S == s && _wxPg2U == k && _wxPg2Day == day) return;
        long now = Motion.Now;
        if (_wxAltDue == 0) _wxAltDue = now + 350;
        if (now < _wxAltDue) return;
        _wxHourly = !wasHourly;
        try { RenderLayer(ref _wxPg2, g, lg => { lg.TranslateTransform(_mx, _mx); DrawWeatherPage(lg, s, d); }); }
        finally { _wxHourly = wasHourly; }
        _wxPg2D = d; _wxPg2W = _w; _wxPg2H = _h; _wxPg2S = s; _wxPg2U = k; _wxPg2Day = day;
    }

    // Halaman wilayah tetangga (1-2 ke kiri dan kanan) dirender di waktu senggang, supaya geseran berturut-turut tidak tertahan render teks
    sealed class PageShot { public Bitmap Bmp = null!; public WxData D = null!; public int W, H, U, Day; public float S; }
    readonly List<PageShot> _near = new();
    long _nearDue;

    bool PageValid(PageShot p, WxData d, float s, int day) => ReferenceEquals(p.D, d) && p.W == _w && p.H == _h && p.S == s && p.U == WxKey() && p.Day == day;

    Bitmap? TakePage(WxData d, float s, int day)
    {
        int i = _near.FindIndex(p => PageValid(p, d, s, day));
        if (i < 0) return null;
        var b = _near[i].Bmp;
        _near.RemoveAt(i);
        return b;
    }

    void WarmNeighbors(Graphics g, float s, int day)
    {
        long now = Motion.Now;
        if (_openState != 0 || _pick || _edit || _pickAmt > 0.01f || _wxOld != null || _slOld != null || _drag != 0f || _cH[11] > 0f) { _nearDue = now + 350; return; }
        if (now < _nearDue) return;
        var keys = RegionKeys(); int n = keys.Count, cur = CurRegionIdx();
        if (n < 2) return;
        var want = new List<WxData>();
        foreach (int off in new[] { 1, -1, 2, -2 })
        {
            int i = ((cur + off) % n + n) % n;
            if (i != cur && WeatherService.Peek(keys[i]) is { } wd && !want.Contains(wd)) want.Add(wd);
        }
        for (int i = _near.Count - 1; i >= 0; i--)                               // buang yang usang atau sudah jauh
            if (!want.Exists(d => PageValid(_near[i], d, s, day))) { _near[i].Bmp.Dispose(); _near.RemoveAt(i); }
        foreach (var d in want)
        {
            if (_near.Exists(p => PageValid(p, d, s, day))) continue;
            Bitmap? b = null;
            RenderLayer(ref b, g, lg => { lg.TranslateTransform(_mx, _mx); DrawWeatherPage(lg, s, d, false); });
            _near.Add(new PageShot { Bmp = b!, D = d, W = _w, H = _h, S = s, U = WxKey(), Day = day });
            _nearDue = now + 200;                                                // satu halaman per giliran
            return;
        }
        _nearDue = now + 500;
    }

    void ClearNear()
    {
        foreach (var p in _near) p.Bmp.Dispose();
        _near.Clear();
    }

    void DrawWxFadeOld(Graphics g, float s)
    {
        var old = _wxOld;
        if (old == null) return;
        if (_wxFadeT0 == 0 && _wxSnapOf != null && ReferenceEquals(_wxSnapOf, old) && _wxBlur != null) _wxFadeT0 = Motion.Now;
        if (_wxHold && !WeatherService.Switching) WxReleaseHold();           // pengaman: data sudah tiba / gagal
        long el = _wxFadeT0 == 0 ? 0 : Motion.Now - _wxFadeT0;
        if (_wxHold && el >= WxBlurMs && _wxBlur != null) { BlitLayer(g, _wxBlur, 0, 1f); return; }     // menunggu data: tetap buram
        if (el >= WxBlurMs + WxFadeMs) { _wxOld = null; _wxHold = false; _wxSnap?.Dispose(); _wxSnap = null; _wxSnapOf = null; _wxBlur?.Dispose(); _wxBlur = null; return; }
        if (_wxSnap == null || !ReferenceEquals(_wxSnapOf, old) || _wxSnap.Width != _w || _wxSnap.Height != _h)
        {
            RenderLayer(ref _wxSnap, g, lg => { DrawWeatherBg(lg, 1f, old, 1f); lg.TranslateTransform(_mx, _mx); DrawWeatherPage(lg, s, old, false); });
            _wxSnapOf = old;
            _wxBlur?.Dispose(); _wxBlur = BlurCopy(_wxSnap!);
            _wxFadeT0 = Motion.Now;                                 // jam animasi baru mulai setelah persiapan berat selesai (tak ada patah di awal)
            el = 0;
        }
        if (el < WxBlurMs)                                                       // tahap 1: tajam -> buram
        {
            BlitLayer(g, _wxSnap!, 0, 1f);
            if (_wxBlur != null) BlitLayer(g, _wxBlur, 0, Motion.InOut(el / (float)WxBlurMs));
        }
        else                                                                     // tahap 2: wilayah baru naik dari bawah; buram lama tersapu ke atas dengan tepi lembut
        {
            var src = _wxBlur ?? _wxSnap!;
            float f2 = Motion.InOut((el - WxBlurMs) / (float)WxFadeMs), feather = 64f * s;
            float edge = (_mx + _bh) - f2 * (_bh + feather);
            if (edge > 0f) { g.SetClip(new RectangleF(0, 0, _w, edge)); BlitLayer(g, src, 0, 1f); g.ResetClip(); }
            const int n = 12;
            float sh = feather / n;
            for (int i = 0; i < n; i++)
            {
                float y0 = edge + i * sh;
                if (y0 + sh < 0f || y0 > _h) continue;
                g.SetClip(new RectangleF(0, y0, _w, sh + 1f));
                BlitLayer(g, src, 0, 1f - (i + 0.5f) / n);
                g.ResetClip();
            }
        }
    }

    // Buram murah: kecilkan lalu besarkan lagi dengan interpolasi halus (dua tahap)
    static Bitmap BlurCopy(Bitmap src)
    {
        int w = src.Width, h = src.Height;
        int w1 = Math.Max(8, w / 6), h1 = Math.Max(8, h / 6), w2 = Math.Max(4, w / 14), h2 = Math.Max(4, h / 14);
        using var a = new Bitmap(w1, h1, PixelFormat.Format32bppPArgb);
        using (var ga = Graphics.FromImage(a)) { ga.InterpolationMode = InterpolationMode.HighQualityBilinear; ga.PixelOffsetMode = PixelOffsetMode.Half; ga.DrawImage(src, new Rectangle(0, 0, w1, h1), 0, 0, w, h, GraphicsUnit.Pixel); }
        using var b = new Bitmap(w2, h2, PixelFormat.Format32bppPArgb);
        using (var gb = Graphics.FromImage(b)) { gb.InterpolationMode = InterpolationMode.HighQualityBilinear; gb.PixelOffsetMode = PixelOffsetMode.Half; gb.DrawImage(a, new Rectangle(0, 0, w2, h2), 0, 0, w1, h1, GraphicsUnit.Pixel); }
        var o = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
        using (var go = Graphics.FromImage(o)) { go.InterpolationMode = InterpolationMode.Bilinear; go.PixelOffsetMode = PixelOffsetMode.Half; go.DrawImage(b, new Rectangle(0, 0, w, h), 0, 0, w2, h2, GraphicsUnit.Pixel); }
        return o;
    }

    void UpdateWxTick()
    {
        if (WxLive) StartAnim();
    }

    // Satu halaman per popup: musik (dibuka dari bar lagu) atau cuaca (dibuka dari pil cuaca). Geser halaman & titik halaman dihapus.
    void SetPage(int p) { }

    // Titik penanda halaman (atas tengah): halaman aktif memanjang & terang
    void DrawPageDots(Graphics g, float s)
    {
        if (_info == null) return;
        float cx = _mx + W / 2f * s, cy = _mx + DotsCy * s;
        using (var back = RoundRect(new RectangleF(cx - 25 * s, cy - 7 * s, 50 * s, 14 * s), 7 * s))          // alas gelap tipis: titik terbaca di atas cover / langit terang
        using (var bb = new SolidBrush(Color.FromArgb(46, 0, 0, 0))) g.FillPath(bb, back);
        for (int i = 0; i < 2; i++)
        {
            float k = i == 0 ? 1f - _pageAmt : _pageAmt;          // 0..1 aktif
            float hv = _cH[9 + i];
            float w = (6f + 8f * k) * s, h = 6f * s;
            float x = cx + (i == 0 ? -10f : 10f) * s - w / 2f;
            using var p = RoundRect(new RectangleF(x, cy - h / 2f, w, h), h / 2f);
            using var b = new SolidBrush(Color.FromArgb(Math.Min(255, (int)(95 + 140 * k + 40 * hv)), 255, 255, 255));
            g.FillPath(b, p);
        }
    }

    record PickItem(int Id, string Label, bool Active, bool Del);
    const float PkTop = 46, PkRow = 30;

    const int MaxPlaces = 10;                                  // wilayah tersimpan maksimal (daftar Kelola wilayah bisa digulir)

    List<PickItem> PickItems()
    {
        var l = new List<PickItem> { new(12, Tr.T("Lokasi saya (otomatis)", "My location (auto)"), Settings.WeatherCity.Length == 0, false) };
        var ps = Settings.PlaceList();
        for (int i = 0; i < ps.Count; i++) l.Add(new(13 + i, ps[i], string.Equals(ps[i], Settings.WeatherCity, StringComparison.OrdinalIgnoreCase), true));
        if (ps.Count < MaxPlaces) l.Add(new(40, Tr.T("Tambah wilayah", "Add region"), false, false));
        return l;
    }

    void ApplyRegion(string city)
    {
        Settings.WeatherCity = city;
        Settings.Save();
        WeatherService.Switch();
    }

    // Layar "Kelola wilayah": halaman cuaca mengecil jadi kartu, pilih kartu = kartu membesar jadi halaman wilayah itu
    bool _mgWait;                                   // wilayah pilihan belum ada di cache: layar tetap terbuka sampai datanya tiba
    string _mgPrevCity = "";
    double _pickPrev;

    void OpenManager()
    {
        _swQ = 0; ResetScroll();
        _pick = true; _mgWait = false; _mgScr = _mgScrT = 0f; _mgDownY = int.MinValue; _mgDragging = false;
        WeatherService.PrefetchSaved();
        _pickPrev = Motion.NowF;
        StartAnim(); Redraw();
    }

    // fromMgr: dipilih dari layar kelola (transisi kartu -> halaman); dari titik indikator: transisi blur biasa
    void SelectRegion(string city, bool fromMgr)
    {
        if (string.Equals(city, Settings.WeatherCity, StringComparison.OrdinalIgnoreCase))
        {
            if (fromMgr && _mgWait) return;                       // data wilayah ini sedang dimuat pertama kali: tunggu saja
            if (fromMgr) { _pick = false; _mgRefresh = true; FreshClouds(); _pickPrev = Motion.NowF; }      // ketuk wilayah yang sedang aktif = segarkan; dimulai setelah kartu selesai membesar supaya geraknya tidak tersendat
            StartAnim(); Redraw(); return;
        }
        _mgRefresh = false;
        _mgPrevCity = Settings.WeatherCity;
        ResetScroll();
        _fxT0 = Motion.Now;
        if (fromMgr) FreshClouds();
        ApplyRegion(city);
        if (fromMgr)
        {
            if (WeatherService.Switching) _mgWait = true;
            else _pick = false;
        }
        _pickPrev = Motion.NowF;
        StartAnim(); Redraw();
    }

    void RegionPress(int i)
    {
        var ps = Settings.PlaceList();
        if (i == 11) { OpenManager(); return; }
        if (i >= 70 && i < 90) { int cur = CurRegionIdx(), to = i - 70; GoRegion(to, to > cur ? 1 : -1); return; }
        if (i == 60) { _pick = false; _mgWait = false; _pickPrev = Motion.NowF; StartAnim(); Redraw(); return; }
        if (i == 12) { SelectRegion("", true); return; }
        if (i >= 13 && i < 13 + ps.Count) { SelectRegion(ps[i - 13], true); return; }
        if (i >= 30 && i < 30 + ps.Count)
        {
            string gone = ps[i - 30];
            ps.RemoveAt(i - 30);
            Settings.SetPlaces(ps);
            if (string.Equals(gone, Settings.WeatherCity, StringComparison.OrdinalIgnoreCase)) ApplyRegion(""); else Settings.Save();
        }
        else if (i == 40) { BeginEdit(); return; }
        else if (i == 41) { SubmitEdit(); return; }
        else if (i == 42) { EndEdit(true, true); return; }
        else if (i >= 50 && i <= 52) { PickSug(i - 50); return; }
        StartAnim(); Redraw();
    }

    // Menambah wilayah langsung di popup: kolom teks digambar sendiri; jendela popup sementara boleh aktif agar menerima ketikan
    List<(string Name, string Sub)> _sug = new();                  // saran nama wilayah yang mirip dengan ketikan
    int _sugSel = -1;
    readonly System.Windows.Forms.Timer _sugT = new() { Interval = 320 };
    bool _edit, _editBusy, _editErr;
    string _editText = "", _editMsg = "";
    IntPtr _prevFg;
    public bool Editing => _edit || _pick;                       // pemilih / editor wilayah terbuka: popup jangan ditutup otomatis
    readonly System.Windows.Forms.Timer _pickT = new() { Interval = 4000 };   // pemilih dibiarkan terbuka saat kursor di luar: tutup setelah 4 dtk
    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] static extern IntPtr PopGetWL(IntPtr h, int i);
    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] static extern IntPtr PopSetWL(IntPtr h, int i, IntPtr v);
    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "SetForegroundWindow")] static extern bool PopSetFg(IntPtr h);
    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "GetForegroundWindow")] static extern IntPtr PopGetFg();

    void Typed()
    {
        _editErr = false; _editMsg = ""; _sugSel = -1;
        _sugT.Stop();
        if (_editText.Trim().Length < 2) { _sug.Clear(); return; }
        _sugT.Start();
    }

    async Task LoadSuggestions()
    {
        _sugT.Stop();
        string q = _editText.Trim();
        if (!_edit || q.Length < 2) return;
        var r = await WeatherService.SuggestAsync(q);
        if (!_edit || IsDisposed || q != _editText.Trim()) return;           // ketikan sudah berubah: abaikan
        _sug = r; _sugSel = -1;
        Redraw();
    }

    void PickSug(int i)
    {
        if (i < 0 || i >= _sug.Count) return;
        _editText = _sug[i].Name; _sug.Clear(); _sugSel = -1; _sugT.Stop();      // hanya mengisi kolom; disimpan lewat tombol Simpan / Enter
        _editErr = false; _editMsg = Tr.T("Wilayah dipilih. Tekan Simpan.", "Region selected. Press Save."); Redraw();
    }

    void BeginEdit()
    {
        _edit = true; _pick = true; _editBusy = false; _editErr = false; _editText = ""; _editMsg = ""; _sug.Clear(); _sugSel = -1;
        UnregisterArrows();
        _prevFg = PopGetFg();
        PopSetWL(Handle, -20, (IntPtr)((long)PopGetWL(Handle, -20) & ~0x08000000L));           // lepas NOACTIVATE
        PopSetFg(Handle); Activate();
        StartAnim(); Redraw();
    }

    void EndEdit(bool restoreFg, bool keepMgr = false)
    {
        if (!_edit) return;
        _edit = false; _pick = keepMgr; _sugT.Stop(); _sug.Clear();
        if (IsHandleCreated) PopSetWL(Handle, -20, (IntPtr)((long)PopGetWL(Handle, -20) | 0x08000000L));   // NOACTIVATE kembali
        if (restoreFg && _prevFg != IntPtr.Zero) PopSetFg(_prevFg);
        StartAnim(); Redraw();
        if (restoreFg && !Bounds.Contains(Cursor.Position)) PointerLeft?.Invoke();
    }

    async void SubmitEdit()
    {
        if (_editBusy) return;
        string q = _editText.Trim();
        if (q.Length == 0) { _editMsg = Tr.T("Ketik nama kota atau daerah", "Type a city or area name"); _editErr = true; Redraw(); return; }
        _sugT.Stop(); _sug.Clear(); _sugSel = -1;
        _editBusy = true; _editMsg = Tr.T("Mencari…", "Searching…"); _editErr = false; Redraw();
        string? name = await WeatherService.LookupAsync(q);
        _editBusy = false;
        if (!_edit || IsDisposed) return;
        if (name == null) { _editMsg = Tr.T("Wilayah tidak ditemukan. Coba nama kota atau kecamatan.", "Region not found. Try a city or district name."); _editErr = true; Redraw(); return; }
        var l = Settings.PlaceList();
        l.RemoveAll(x => string.Equals(x, name, StringComparison.OrdinalIgnoreCase));
        if (l.Count >= MaxPlaces) l.RemoveAt(0);
        l.Add(name);
        Settings.SetPlaces(l);
        _mgPrevCity = Settings.WeatherCity;
        FreshClouds();
        ApplyRegion(name);
        if (WeatherService.Switching) { _mgWait = true; EndEdit(true, true); }
        else EndEdit(true);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys k)
    {
        if (_edit)
        {
            if (k == Keys.Escape) { EndEdit(true, true); return true; }
            if (k == Keys.Down || k == Keys.Up)
            {
                if (_sug.Count > 0) { _sugSel = k == Keys.Down ? (_sugSel + 1) % _sug.Count : (_sugSel <= 0 ? _sug.Count - 1 : _sugSel - 1); Redraw(); }
                return true;
            }
            if (k == Keys.Enter) { if (_sugSel >= 0 && _sugSel < _sug.Count) PickSug(_sugSel); else SubmitEdit(); return true; }
            if (k == Keys.Back) { if (_editText.Length > 0 && !_editBusy) { _editText = _editText[..^1]; Typed(); Redraw(); } return true; }
            if (k == (Keys.Control | Keys.V))
            {
                try { if (Clipboard.ContainsText() && !_editBusy) { _editText = (_editText + Clipboard.GetText().Replace("\r", " ").Replace("\n", " ")).Trim(); if (_editText.Length > 36) _editText = _editText[..36]; Typed(); Redraw(); } } catch { }
                return true;
            }
        }
        return base.ProcessCmdKey(ref msg, k);
    }

    protected override void OnKeyPress(KeyPressEventArgs e)
    {
        if (_edit && !_editBusy && !char.IsControl(e.KeyChar) && _editText.Length < 36)
        { _editText += e.KeyChar; Typed(); e.Handled = true; Redraw(); }
        base.OnKeyPress(e);
    }

    protected override void OnDeactivate(EventArgs e)
    {
        base.OnDeactivate(e);
        if (_edit) { EndEdit(false); if (!Bounds.Contains(Cursor.Position)) PointerLeft?.Invoke(); }
    }

    float EdBtn() => _sug.Count > 0 ? 82 + 24 * _sug.Count + 6 : 108;                     // posisi tombol turun mengikuti jumlah saran
    RectangleF EdSave => new(W - 24 - 80 - 8 - 90, PkTop + EdBtn(), 90, 30);
    RectangleF EdCancel => new(W - 24 - 80, PkTop + EdBtn(), 80, 30);

    void DrawEditor(Graphics g, float s, float a, Color panelC, Color deepC)
    {
        float oy = (1f - a) * 6f, top = PkTop + oy;
        using (var pth = RoundRect(new RectangleF(12 * s, top * s, (W - 24) * s, (EdBtn() + 40) * s), 14 * s))
        {
            using (var pb = new SolidBrush(Color.FromArgb((int)(236 * a), panelC))) g.FillPath(pb, pth);
            using (var pl = new Pen(Color.FromArgb((int)(56 * a), 255, 255, 255), Math.Max(1f, s))) g.DrawPath(pl, pth);
        }
        using (var tb = new SolidBrush(Color.FromArgb((int)(255 * a), 255, 255, 255))) g.DrawString(Tr.T("Tambah wilayah", "Add region"), Ui.F(15f * s, true), tb, new RectangleF(26 * s, (top + 10) * s, (W - 52) * s, 22 * s), _fmtL);

        var fr = new RectangleF(24 * s, (top + 40) * s, (W - 48) * s, 38 * s);
        using (var fp = RoundRect(fr, 11 * s))
        {
            using (var fb = new SolidBrush(Color.FromArgb((int)(150 * a), deepC))) g.FillPath(fb, fp);
            using (var fl = new Pen(Color.FromArgb((int)(190 * a), 255, 255, 255), Math.Max(1f, 1.2f * s))) g.DrawPath(fl, fp);
        }
        using (var tf = new StringFormat(StringFormat.GenericTypographic) { LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.MeasureTrailingSpaces })
        {
            var ef = Ui.F(14f * s);
            var inner = new RectangleF(fr.X + 12 * s, fr.Y, fr.Width - 24 * s, fr.Height);
            float tw = _editText.Length == 0 ? 0f : g.MeasureString(_editText, ef, 10000, tf).Width;
            float off = Math.Min(0f, inner.Width - tw - 2 * s);
            using var oc = g.Clip;
            g.SetClip(inner, CombineMode.Intersect);
            if (_editText.Length == 0)
                using (var ph = new SolidBrush(Color.FromArgb((int)(120 * a), 255, 255, 255))) g.DrawString(Tr.T("mis. Bandung, Tangerang Selatan", "e.g. Bandung, London"), ef, ph, inner, tf);
            else
                using (var eb = new SolidBrush(Color.FromArgb((int)(255 * a), 255, 255, 255))) g.DrawString(_editText, ef, eb, new RectangleF(inner.X + off, inner.Y, 5000, inner.Height), tf);
            if (!_editBusy && (Motion.Now / 530) % 2 == 0)
                using (var cp = new Pen(Color.FromArgb((int)(240 * a), 255, 255, 255), Math.Max(1f, 1.4f * s)))
                    g.DrawLine(cp, inner.X + off + tw + 1 * s, fr.Y + 9 * s, inner.X + off + tw + 1 * s, fr.Bottom - 9 * s);
            g.Clip = oc;
        }
        for (int i = 0; i < _sug.Count; i++)                                                      // saran wilayah yang mirip
        {
            float ry = top + 82 + i * 24, my = (ry + 12) * s, sh = i == _sugSel ? 1f : _cH[50 + i];
            if (sh > 0.01f)
                using (var hp = RoundRect(new RectangleF(20 * s, ry * s, (W - 40) * s, 24 * s), 8 * s)) using (var hb = new SolidBrush(Color.FromArgb((int)(40 * sh * a), 255, 255, 255))) g.FillPath(hb, hp);
            using (var db = new SolidBrush(Color.FromArgb((int)(210 * a), 255, 255, 255))) g.FillEllipse(db, 30 * s, my - 3 * s, 6 * s, 6 * s);
            using (var nb = new SolidBrush(Color.FromArgb((int)(245 * a), 255, 255, 255))) g.DrawString(_sug[i].Name, Ui.F(13f * s), nb, new RectangleF(44 * s, ry * s, 150 * s, 24 * s), _fmtL);
            using (var qb = new SolidBrush(Color.FromArgb((int)(150 * a), 255, 255, 255))) g.DrawString(_sug[i].Sub, Ui.F(11.5f * s), qb, new RectangleF(196 * s, ry * s, (W - 196 - 26) * s, 24 * s), _fmtR);
        }
        if (_sug.Count == 0)
        using (var sb = new SolidBrush(_editErr ? Color.FromArgb((int)(255 * a), 0xFF, 0x8A, 0x80) : Color.FromArgb((int)(170 * a), 255, 255, 255)))
            g.DrawString(_editMsg.Length > 0 ? _editMsg : Tr.T("Tekan Enter untuk menambah, Esc untuk batal", "Press Enter to add, Esc to cancel"), Ui.F(12f * s), sb, new RectangleF(26 * s, (top + 84) * s, (W - 52) * s, 18 * s), _fmtL);

        foreach (var (id, r, label, primary) in new[] { (41, EdSave, Tr.T("Tambah", "Add"), true), (42, EdCancel, Tr.T("Batal", "Cancel"), false) })
        {
            float hv = _cH[id];
            var br = new RectangleF(r.X * s, (r.Y + oy) * s, r.Width * s, r.Height * s);
            int ba = primary ? (int)((_editBusy ? 140 : 225 + 30 * hv) * a) : (int)((34 + 34 * hv) * a);
            using (var bp = RoundRect(br, 10 * s)) using (var bb = new SolidBrush(primary ? Color.FromArgb(Math.Min(255, ba), 255, 255, 255) : Color.FromArgb(ba, 255, 255, 255))) g.FillPath(bb, bp);
            using var lb = new SolidBrush(primary ? Color.FromArgb((int)(255 * a), deepC) : Color.FromArgb((int)(255 * a), 255, 255, 255));
            g.DrawString(label, Ui.F(13f * s, true), lb, br, _fmtC);
        }
    }

    // Panel pemilih wilayah (kaca gelap) di atas halaman cuaca: lokasi otomatis, wilayah tersimpan (centang = aktif, x = hapus), tambah
    // Warna panel pemilih / editor mengikuti tema langit cuaca (gelap-berwarna dari warna langit, aksen putih)
    (Color Panel, Color Deep) PanelTheme()
    {
        var d = WeatherService.Data;
        var (top, _) = WeatherArt.Sky(d == null ? 0 : WeatherService.Kind(d.Code), d?.IsDay ?? true);
        static Color Mix(Color c, float k) => Color.FromArgb(255, (int)(c.R * k), (int)(c.G * k), (int)(c.B * k));
        return (Mix(top, 0.60f), Mix(top, 0.42f));
    }

    // gulir daftar wilayah (roda mouse / seret)
    float _mgScr, _mgScrT;                           // posisi gulir (dip): sekarang & target (dihaluskan di tick)
    int _mgDownY = int.MinValue; float _mgDownScr; bool _mgDragging;
    float MgMaxScroll() => Math.Max(0f, 98f + (1 + Settings.PlaceList().Count) * 60f + 6f - _bh / _s);

    // Ganti wilayah dengan geser / titik: halaman lama dan baru meluncur berdampingan (tanpa blur)
    List<string> RegionKeys() { var k = new List<string> { "" }; k.AddRange(Settings.PlaceList()); return k; }
    int CurRegionIdx()
    {
        var keys = RegionKeys();
        if (Settings.WeatherCity.Length == 0) return 0;
        int i = keys.FindIndex(k => string.Equals(k, Settings.WeatherCity, StringComparison.OrdinalIgnoreCase));
        return i < 0 ? 0 : i;
    }

    string _wxKeyShown = "";                         // kunci wilayah (Settings.WeatherCity) dari data yang sedang tampil
    int _pendDir; long _pendAt;                       // arah luncur yang menunggu data wilayah baru tiba (OnWeatherSvc)
    float _dotPos;                                    // posisi titik aktif (pecahan, dihaluskan)

    /// <summary>Pindah wilayah. false = belum bisa sekarang (data masih dimuat / transisi buram berjalan).</summary>
    bool GoRegion(int idx, int dir)
    {
        var keys = RegionKeys();
        if (idx < 0 || idx >= keys.Count || idx == CurRegionIdx()) return true;
        if (WeatherService.Switching || _wxOld != null || (_slOld != null && _slT0 == 0)) return false;
        var oldD = _wxShown ?? WeatherService.Data;
        var newD = WeatherService.Peek(keys[idx]);
        if (oldD != null && newD != null && !ReferenceEquals(oldD, newD) && _visible)
        {
            StartSlide(oldD, newD, dir);                                   // luncur dimulai SEBELUM data berganti: tidak ada satu frame pun yang menampilkan halaman baru lebih dulu
            _wxShown = newD; _wxKeyShown = keys[idx]; _pendDir = 0;        // popup sudah menganggap wilayah baru tampil: penyegaran / status Switching dari layanan tidak memicu transisi kedua (blur)
            _fxT0 = Motion.Now - 5000;                        // awan sudah penuh: tidak memudar ulang
            _mgPrevCity = Settings.WeatherCity;
            ApplyRegion(keys[idx]);                                        // (bukan SelectRegion: itu mereset awan)
            _pickPrev = Motion.NowF;
            StartAnim(); Redraw();
            return true;
        }
        if (_slOld != null) return false;                                  // sedang meluncur dan data berikutnya belum ada: tunggu luncur selesai
        _pendDir = dir; _pendAt = Motion.Now;                 // data belum ada di cache: jalur lama (luncur dimulai saat data tiba)
        SelectRegion(keys[idx], false);
        return true;
    }

    // Geser mendatar di halaman cuaca: wilayah berikutnya / sebelumnya (berputar)
    void SwipeRegion(int dir)
    {
        int n = RegionKeys().Count;
        if (n < 2) return;
        if (!GoRegion(((CurRegionIdx() + dir) % n + n) % n, dir)) _swQ = Math.Clamp(_swQ + dir, -3, 3);
    }

    // Ganti wilayah (geser / gulir / titik): latar langit saling memudar di tempat; isi halaman lama memudar keluar sambil bergeser tipis,
    // isi halaman baru memudar masuk (menyusul sedikit kemudian) dari sisi sebaliknya. Tidak ada halaman yang meluncur penuh.
    // Hemat: foto isi lama = cache halaman yang sudah ada (diambil alih), isi baru = cache halaman wilayah baru; hanya latar lama dirender sekali.
    WxData? _slOld, _slNew, _slKeep;

    // Data yang tampil di halaman cuaca. Selama luncur = data wilayah baru yang dikunci; layanan boleh sesaat mengosongkan / mengganti objek datanya
    // (Switch / penyegaran) tanpa membuat halaman kosong atau 'Memuat cuaca' sekejap (itu yang tampak sebagai kedip).
    WxData? WxD()
    {
        if (_slOld != null && _slNew != null) return _slNew;
        var d = WeatherService.Data;
        if (d != null) { _slKeep = null; return d; }
        return _slKeep;
    }
    Bitmap? _slApg, _slNpg; double _slT0;        // foto isi lama dan baru, termasuk grafik 24 jam
    float _slFromA = 1f; bool _slBaked;          // opasitas awal isi lama; _slBaked: grafik 24 jam sudah ada di fotonya
    Bitmap? _slBg, _slBgPrev; double _slBgAt;    // latar gabungan selama luncur; _slBgPrev = latar beku dari luncur yang disela
    const int SlideMs = 460;
    const float SlideDist = 64f, SlideBg = 34f;  // jarak luncur isi dan awan (dip)
    float _slFrom; int _slDir;                   // posisi isi lama saat jari melepas, dan arah luncur
    static float DragAlpha(float drag) => 1f - Math.Min(0.35f, Math.Abs(drag) / 90f);

    void StartSlide(WxData o, WxData n, int dir)
    {
        if (_slOld != null && _slNpg != null && _slT0 != 0)                      // digeser lagi saat masih meluncur: teruskan dari posisi yang sedang terlihat
        {
            float e = SlideEase(), t = SlideT(), step = _slDir * SlideDist;
            _slFrom = _slFrom + (-step - _slFrom) * e + step;
            _slFromA = SlideIn(t);
            _slApg?.Dispose(); _slApg = _slNpg; _slNpg = null; _slBaked = true;
            _slBgPrev?.Dispose(); _slBgPrev = _slBg; _slBg = null;
            _slOld = o; _slNew = n; _slKeep = n; _slT0 = 0; _slDir = dir; _drag = _dragT = 0f;
            StartAnim();
            return;
        }
        _slOld = o; _slNew = n; _slKeep = n; _slT0 = 0; _slBaked = false;
        _slDir = dir; _slFrom = _drag; _slFromA = DragAlpha(_drag); _drag = _dragT = 0f;
        _slBgPrev?.Dispose(); _slBgPrev = null;
        _slApg?.Dispose(); _slApg = null;
        _slNpg?.Dispose(); _slNpg = null;
        if (_wxPg != null && ReferenceEquals(_wxPgD, o) && _wxPg.Width == _w && _wxPg.Height == _h) { _slApg = _wxPg; _wxPg = null; _wxPgD = null; }      // ambil alih foto isi lama (tanpa render ulang)
        StartAnim();
    }

    void EndSlide()
    {
        _slOld = _slNew = null; _slT0 = 0;
        _slApg?.Dispose(); _slApg = null;
        _slNpg?.Dispose(); _slNpg = null;
        _slBg?.Dispose(); _slBg = null;
        _slBgPrev?.Dispose(); _slBgPrev = null;
        _laySl.Dispose(); _laySlOld.Dispose();
    }

    // Kemajuan luncur 0..1; 0 sampai semua gambar siap
    float SlideT() => Motion.Reduced ? 1f : _slT0 == 0 ? 0f : (float)Math.Clamp((Motion.NowF - _slT0) / SlideMs, 0.0, 1.0);
    static float SlideIn(float t) => Motion.Smooth((t - 0.02f) / 0.36f);          // opasitas isi baru
    float SlideEase() => Motion.EaseOut(SlideT());

    // Seperti BlitLayer, tetapi pada posisi pecahan piksel: ujung gerak yang lambat tidak melompat per piksel
    void BlitLayerF(Graphics g, Bitmap layer, float dx, float alpha)
    {
        using var ia = Motion.AlphaAttr(alpha);
        var im = g.InterpolationMode; var po = g.PixelOffsetMode;
        g.InterpolationMode = InterpolationMode.Bilinear; g.PixelOffsetMode = PixelOffsetMode.Half;
        g.DrawImage(layer, new[] { new PointF(dx, 0f), new PointF(dx + _w, 0f), new PointF(dx, _h) }, new RectangleF(0, 0, _w, _h), GraphicsUnit.Pixel, ia);
        g.InterpolationMode = im; g.PixelOffsetMode = po;
    }


    // Latar selama luncur: langit baru + langit lama yang memudar, keduanya tetap hidup. Digambar di resolusi lebih rendah pada setiap
    // refresh layar, serempak dengan isi halaman.
    void DrawSlideBg(Graphics g)
    {
        float q = _s >= 1.4f ? 0.5f : 0.67f;
        int w = Math.Max(1, (int)Math.Ceiling(_bw * q)), h = Math.Max(1, (int)Math.Ceiling(_bh * q));
        double now = Motion.NowF;
        if (_slBg == null || _slBg.Width != w || _slBg.Height != h || now - _slBgAt >= 5.0)
        {
            if (_slBg == null || _slBg.Width != w || _slBg.Height != h) { _slBg?.Dispose(); _slBg = new Bitmap(w, h, PixelFormat.Format32bppPArgb); }
            _slBgAt = now;
            using var lg = Graphics.FromImage(_slBg);
            lg.PixelOffsetMode = PixelOffsetMode.Half;
            var st = lg.Save();
            lg.ScaleTransform(w / (float)_bw, h / (float)_bh);
            lg.TranslateTransform(-_mx, -_mx);
            float a = 1f - Motion.Smooth(SlideT() / 0.85f), from = _slFrom * 0.5f;
            _layQ = q;
            try
            {
                DrawWeatherBg(lg, 1f, _slNew);
                if (a > 0.003f && _slBgPrev == null) DrawWeatherBg(lg, a, _slOld, 1f, (from + (-_slDir * SlideBg - from) * SlideEase()) * _s);
            }
            finally { _layQ = 1f; }
            lg.Restore(st);
            if (a > 0.003f && _slBgPrev != null)
                using (var ia = Motion.AlphaAttr(a)) lg.DrawImage(_slBgPrev, new Rectangle(0, 0, w, h), 0, 0, _slBgPrev.Width, _slBgPrev.Height, GraphicsUnit.Pixel, ia);
        }
        var im = g.InterpolationMode; var po = g.PixelOffsetMode;
        g.InterpolationMode = InterpolationMode.Bilinear; g.PixelOffsetMode = PixelOffsetMode.Half;
        using (var ia = new ImageAttributes())
        {
            ia.SetWrapMode(WrapMode.TileFlipXY);                                 // tepi tidak bercampur dengan piksel transparan
            g.DrawImage(_slBg, new Rectangle(_mx, _mx, _bw, _bh), 0, 0, w, h, GraphicsUnit.Pixel, ia);
        }
        g.InterpolationMode = im; g.PixelOffsetMode = po;
    }

    void DrawWxSlide(Graphics g, float s)
    {
        var o = _slOld; var n = _slNew;
        if (o == null || n == null) return;
        if (_slT0 == 0)                                                          // persiapan sekali, sebelum jam animasi mulai
        {
            if (_slApg == null || _slApg.Width != _w || _slApg.Height != _h)
                RenderLayer(ref _slApg, g, lg => { lg.TranslateTransform(_mx, _mx); DrawWeatherPage(lg, s, o, false); });
            bool scr = Scrolled && _wxPg != null;                                // halaman sedang digulir: posisi gulir dipertahankan di wilayah baru
            if (scr && !_slBaked)
            {
                Bitmap? c = null; var src = _slApg!;
                RenderLayer(ref c, g, lg => DrawScrolled(lg, src, o, s));
                src.Dispose(); _slApg = c;
            }
            else if (_wxHourly && !_slBaked)                                     // grafik 24 jam ikut meluncur bersama isi halamannya
                using (var ag = Graphics.FromImage(_slApg!)) { ag.TranslateTransform(_mx, _mx); DrawHourlyView(ag, s, o); }
            RenderLayer(ref _slNpg, g, lg =>
            {
                if (scr) { DrawScrolled(lg, _wxPg!, n, s); return; }
                if (_wxPg != null) lg.DrawImage(_wxPg, new Rectangle(0, 0, _w, _h), 0, 0, _w, _h, GraphicsUnit.Pixel);
                if (_wxHourly) { lg.TranslateTransform(_mx, _mx); DrawHourlyView(lg, s, n); }
            });
            _slT0 = Motion.NowF;
        }
        float t = SlideT();
        if (t >= 1f)                                                            // selesai: gambar halaman biasa di frame yang sama (tanpa frame kosong = tanpa kedip)
        {
            if (_slNpg != null) BlitLayer(g, _slNpg, 0f, 1f);
            EndSlide();
            return;
        }

        // isi lama dan baru bergerak sebagai satu kesatuan, meneruskan posisi jari; yang lama melebur ke yang baru di tengah gerak
        float e = SlideEase(), from = _slFrom * s, step = _slDir * SlideDist * s;
        float xOut = from + (-step - from) * e, xIn = xOut + step;                    // jarak keduanya tetap
        float aOut = _slFromA * (1f - Motion.Smooth(t / 0.36f)), aIn = SlideIn(t);
        using var clip = RoundRect(new RectangleF(_mx, _mx, _bw, _bh), Radius * s);
        var gs = g.Save();
        g.SetClip(clip, CombineMode.Intersect);
        if (aOut > 0.003f) BlitLayerF(g, _slApg!, xOut, aOut);
        if (_slNpg != null && aIn > 0.003f) BlitLayerF(g, _slNpg, xIn, aIn);
        g.Restore(gs);
    }

    // Titik wilayah (atas tengah): wilayah aktif memanjang & terang; ketuk titik = pindah
    float DotX(int i, int n, float s) => _mx + W / 2f * s + (i - (n - 1) / 2f) * 14f * s;
    void DrawRegionDots(Graphics g, float s)
    {
        int n = RegionKeys().Count;
        float ua = Motion.Smooth(_uiA);
        if (n < 2 || _edit || ua <= 0f || (_info != null && _pageAmt < 0.5f)) return;
        float cy = _mx + DotsCy * s;
        var sm = g.SmoothingMode; g.SmoothingMode = SmoothingMode.AntiAlias;
        for (int i = 0; i < n; i++)
        {
            float k = Math.Max(0f, 1f - Math.Abs(i - _dotPos));
            float hv = _cH[70 + Math.Min(i, 19)];
            float w = (5.5f + 8f * k) * s, h = 5.5f * s;
            using var p = RoundRect(new RectangleF(DotX(i, n, s) - w / 2f, cy - h / 2f, w, h), h / 2f);
            using var b = new SolidBrush(Color.FromArgb((int)(Math.Min(255f, 110 + 130 * k + 40 * hv) * ua), 255, 255, 255));
            g.FillPath(b, p);
        }
        g.SmoothingMode = sm;
    }

    Bitmap? _mgPage; WxData? _mgSnapD; int _mgSnapW, _mgSnapH; float _mgSnapS;
    bool MgCovered => _pickAmt > 0.0005f;      // layar kelola menutupi penuh: halaman di bawahnya tak perlu digambar
    static RectangleF MgCardR(int i, float s) => new(20 * s, (98 + i * 60) * s, (W - 40) * s, 54 * s);

    void DrawPicker(Graphics g, float s)
    {
        DrawManager(g, s);
        if (_edit)
        {
            float a = _pickAmt;
            var (panelC, deepC) = PanelTheme();
            using (var dm = new SolidBrush(Color.FromArgb((int)(130 * a), 0, 0, 0))) g.FillRectangle(dm, 0, 0, _bw, _bh);
            DrawEditor(g, s, a, panelC, deepC);
        }
    }

    // Layar Kelola wilayah: kartu per wilayah (warna langit, nama, kondisi, suhu); kartu aktif = tempat halaman cuaca mengecil / membesar
    void DrawManager(Graphics g, float s)
    {
        float e = _pickAmt;
        if (e <= 0.0005f) return;
        var ps = Settings.PlaceList();
        int n = 1 + ps.Count, act = 0;
        if (Settings.WeatherCity.Length > 0) { int fi = ps.FindIndex(p => string.Equals(p, Settings.WeatherCity, StringComparison.OrdinalIgnoreCase)); act = fi >= 0 ? fi + 1 : 0; }
        var body = new RectangleF(0, 0, _bw, _bh);
        float ca = Motion.Smooth((e - 0.42f) / 0.58f);
        bool morph = e < 0.9995f;                                               // kartu aktif sedang berubah jadi halaman (atau sebaliknya): digambar terakhir, di atas yang lain
        Color A(Color c, float k) => Color.FromArgb(Math.Clamp((int)(c.A * k), 0, 255), c.R, c.G, c.B);

        using (var bp = RoundRect(body, Radius * s)) using (var bb = new SolidBrush(Color.FromArgb(255, 0x0B, 0x0D, 0x13))) g.FillPath(bb, bp);

        // kepala: kembali, judul, kolom tambah
        float bh = _cH[60];
        using (var cp = new Pen(Color.FromArgb((int)((170 + 85 * bh) * ca), 255, 255, 255), Math.Max(1.6f, 2f * s)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            g.DrawLines(cp, new[] { new PointF(30 * s, 21 * s), new PointF(23 * s, 28 * s), new PointF(30 * s, 35 * s) });
        using (var tb = new SolidBrush(Color.FromArgb((int)(255 * ca), 255, 255, 255)))
            g.DrawString(Tr.T("Kelola wilayah", "Manage regions"), Ui.F(19f * s, true), tb, new RectangleF(44 * s, 12 * s, 270 * s, 32 * s), _fmtL);
        {
            const bool can = true;
            var sr = new RectangleF(20 * s, 52 * s, (W - 40) * s, 34 * s);
            using (var sp = RoundRect(sr, 10 * s)) using (var sb = new SolidBrush(Color.FromArgb((int)((can ? 30 + 22 * _cH[40] : 18) * ca), 255, 255, 255))) g.FillPath(sb, sp);
            using (var ip = new Pen(Color.FromArgb((int)(150 * ca), 255, 255, 255), Math.Max(1.2f, 1.5f * s)) { StartCap = LineCap.Round })
            {
                g.DrawEllipse(ip, 31 * s, 63 * s, 9 * s, 9 * s);
                g.DrawLine(ip, 39 * s, 71 * s, 43 * s, 75 * s);
            }
            using (var ph = new SolidBrush(Color.FromArgb((int)((can ? 165 : 110) * ca), 255, 255, 255)))
                g.DrawString(Tr.T("Masukkan lokasi", "Search for a place"), Ui.F(13.5f * s), ph, new RectangleF(52 * s, sr.Y, sr.Width - 40 * s, sr.Height), _fmtL);
        }

        // kartu wilayah (bisa digulir; kepala tetap di tempat)
        float mgMax = MgMaxScroll(), scrPx = _mgScr * s;
        var gClip = g.Save();
        g.SetClip(new RectangleF(0, 92 * s, _bw, _bh - 92 * s), CombineMode.Intersect);
        for (int i = 0; i < n; i++)
        {
            if (morph && i == act) continue;
            var cr = MgCardR(i, s); cr.Y += (i < act ? -1f : 1f) * (1f - e) * 30f * s - scrPx;      // kartu lain menyingkir pelan menjauhi kartu yang dipilih
            if (cr.Bottom < 92 * s || cr.Y > _bh) continue;                      // di luar layar: lewati
            CardBack(i, cr, 14 * s, ca, ca);
            CardText(i, cr, ca);
        }

        g.Restore(gClip);
        if (mgMax > 0.5f)                                                                  // penanda gulir tipis di tepi kanan
        {
            float trk = _bh - 100 * s, th = Math.Max(24 * s, trk * (_bh / s - 92f) / (_bh / s - 92f + mgMax));
            float ty = 96 * s + (trk - th) * (_mgScr / mgMax);
            using var sbb = new SolidBrush(Color.FromArgb((int)(70 * ca), 255, 255, 255));
            using var sbp = RoundRect(new RectangleF(_bw - 7 * s, ty, 3 * s, th), 1.5f * s);
            g.FillPath(sbb, sbp);
        }

        // kartu aktif <-> halaman cuaca: satu wadah yang berubah ukuran. Langitnya menyatu dengan warna kartu, nama wilayah bergerak ke tempatnya, isi lain menyusul.
        if (!morph) return;
        var sd = WeatherService.Peek(Settings.WeatherCity) ?? WeatherService.Data;
        var cr0 = MgCardR(act, s); cr0.Y -= scrPx;
        var dest = new RectangleF(cr0.X * e, cr0.Y * e, _bw + (cr0.Width - _bw) * e, _bh + (cr0.Height - _bh) * e);
        float drad = (Radius + (14f - Radius) * e) * s, edgeA = Motion.Smooth((e - 0.75f) / 0.25f);
        CardBack(act, dest, drad, 1f, edgeA);
        if (sd != null)
        {
            if (_mgPage == null || !ReferenceEquals(_mgSnapD, sd) || _mgSnapW != _w || _mgSnapH != _h || _mgSnapS != s)
            {
                var snapD = sd;
                var keep = g.Save();
                g.ResetTransform();
                EnsureWxPage(g, s, sd);
                RenderLayer(ref _mgPage, g, lg =>
                {
                    lg.DrawImage(_wxPg!, new Rectangle(0, 0, _w, _h), 0, 0, _w, _h, GraphicsUnit.Pixel);
                    if (_wxHourly) { lg.TranslateTransform(_mx, _mx); DrawHourlyView(lg, s, snapD); }
                });
                g.Restore(keep);
                _mgSnapD = sd; _mgSnapW = _w; _mgSnapH = _h; _mgSnapS = s;
                MainSky(sd, 0.0);
                _pickPrev = Motion.NowF;                                 // biaya render satu kali ini jangan dihitung sebagai waktu animasi
            }
            MainSky(sd, 12.0);                                           // langit yang sama dengan halaman: tetap bergerak, dan tidak ada pergantian gambar di akhir
            using var dpath = RoundRect(dest, drad);
            Fill(_lay.Bmp!, 0, dest.X + (dest.Width - _bw) / 2f, dest.Y + (dest.Height - _bh) * 0.12f, Motion.Smooth((1f - e) / 0.40f));
            Fill(_mgPage!, _mx, dest.X - 6f * e * s, dest.Y - 6f * e * s, Motion.Smooth((0.92f - e) / 0.62f));      // -6: di ukuran kartu, nama di halaman jatuh tepat di atas nama di kartu

            using (var ep = new Pen(Color.FromArgb((int)(60 * (1f - e)), 255, 255, 255), Math.Max(1f, s)))        // garis tepi halaman, supaya tidak muncul mendadak di akhir
            using (var eb = RoundRect(new RectangleF(dest.X + 0.5f, dest.Y + 0.5f, dest.Width - 1f, dest.Height - 1f), drad)) g.DrawPath(ep, eb);

            void Fill(Bitmap bmp, int src, float x, float y, float k)              // lewat kuas gambar, bukan clip: tepi halus dan gerak tidak dibulatkan ke piksel
            {
                if (k <= 0.004f) return;
                var gs = g.Save();
                g.InterpolationMode = InterpolationMode.Bilinear; g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.Half;
                using (var ia = Motion.AlphaAttr(k))
                using (var tb = new TextureBrush(bmp, new RectangleF(src, src, _bw, _bh), ia))
                {
                    tb.WrapMode = WrapMode.Clamp;
                    tb.TranslateTransform(x, y);
                    g.FillPath(tb, dpath);
                }
                g.Restore(gs);
            }
        }
        CardText(act, new RectangleF(dest.X + 6f * (1f - e) * s, dest.Y + 6f * (1f - e) * s, dest.Width - 6f * (1f - e) * s, cr0.Height), Motion.Smooth((e - 0.45f) / 0.45f));

        void CardBack(int i, RectangleF cr, float rad, float ka, float edge)
        {
            var wd = WeatherService.Peek(i == 0 ? "" : ps[i - 1]);
            Color t0 = Color.FromArgb(0x2E, 0x40, 0x5C), t1 = Color.FromArgb(0x22, 0x30, 0x48);
            if (wd != null) { var (st, sb2) = WeatherArt.Sky(WeatherService.Kind(wd.Code), wd.IsDay); static Color Dk(Color c) => Color.FromArgb(255, (int)(c.R * 0.84f), (int)(c.G * 0.84f), (int)(c.B * 0.84f)); t0 = Dk(st); t1 = Dk(sb2); }
            using (var cpth = RoundRect(cr, rad))
            {
                using (var gb = new LinearGradientBrush(cr, A(t0, ka), A(t1, ka), 90f)) g.FillPath(gb, cpth);
                int id = i == 0 ? 12 : 12 + i;
                float hv = _cH[id];
                if (hv > 0.01f) using (var hb = new SolidBrush(Color.FromArgb((int)(24 * hv * edge), 255, 255, 255))) g.FillPath(hb, cpth);
                if (i == act && edge > 0f) using (var op = new Pen(Color.FromArgb((int)(190 * edge), 255, 255, 255), Math.Max(1.4f, 1.6f * s))) g.DrawPath(op, cpth);
            }
        }

        void CardText(int i, RectangleF cr, float ka)
        {
            if (ka <= 0.004f) return;
            string key = i == 0 ? "" : ps[i - 1];
            var wd = WeatherService.Peek(key);
            bool wait = _mgWait && i == act;
            string name = i == 0 ? (wd?.Place ?? Tr.T("Lokasi saya", "My location")) : (wd?.Place ?? key);
            using var nb = new SolidBrush(Color.FromArgb((int)(255 * ka), 255, 255, 255));
            using var db2 = new SolidBrush(Color.FromArgb((int)(205 * ka), 255, 255, 255));
            var nf = Ui.F(15f * s, true);
            float nw = Math.Min((W - 40 - 148) * s, g.MeasureString(name, nf, 1000, StringFormat.GenericTypographic).Width + 2 * s);
            float noff = i == 0 ? 18 * s : 0f;
            g.DrawString(name, nf, nb, new RectangleF(cr.X + 14 * s + noff, cr.Y + 8 * s, (W - 40 - 148) * s - noff, 22 * s), _fmtL);
            if (i == 0) DrawPin(g, nb, cr.X + 14 * s + 5f * s, cr.Y + 19f * s, s, (int)(240 * ka));      // penanda lokasi otomatis, di kiri nama
            g.DrawString(wait || wd == null ? Tr.T("Memuat…", "Loading…") : WeatherService.Label(wd.Code), Ui.F(12f * s), db2, new RectangleF(cr.X + 14 * s, cr.Y + 30 * s, (W - 40 - 148) * s, 18 * s), _fmtL);
            if (wd != null && !wait)
            {
                WeatherArt.Icon(g, WeatherService.Kind(wd.Code), wd.IsDay, cr.Right - 117 * s, cr.Y + cr.Height / 2f, 27 * s, ka, wd.Rain);      // ikon cuaca, kolom rata antar kartu di kiri suhu
                g.DrawString(DegS(wd.Temp), TempFont.Get(26f * s), nb, new RectangleF(cr.Right - 142 * s, cr.Y + cr.Height / 2f - 17 * s, 98 * s, 34 * s), _fmtR);      // suhu di tengah tinggi kartu, kolom rata antar kartu
            }
            if (i > 0)                                                                     // tombol hapus wilayah: selalu terlihat (samar), terang saat disorot
            {
                float xh = _cH[30 + i - 1], dx = cr.Right - 24 * s, dy = cr.Y + cr.Height / 2f;                  // tombol hapus: di kanan suhu, sejajar tengah
                using var xb = new SolidBrush(Color.FromArgb((int)((46 + 90 * xh) * ka), 255, 255, 255));
                g.FillEllipse(xb, dx - 9 * s, dy - 9 * s, 18 * s, 18 * s);
                using var xp = new Pen(Color.FromArgb((int)((170 + 85 * xh) * ka), 255, 255, 255), Math.Max(1.2f, 1.5f * s)) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                g.DrawLine(xp, dx - 3.2f * s, dy - 3.2f * s, dx + 3.2f * s, dy + 3.2f * s); g.DrawLine(xp, dx - 3.2f * s, dy + 3.2f * s, dx + 3.2f * s, dy - 3.2f * s);
            }
            if (wait) g.DrawString("…", TempFont.Get(26f * s), nb, new RectangleF(cr.Right - 142 * s, cr.Y + cr.Height / 2f - 17 * s, 98 * s, 34 * s), _fmtR);
        }
    }

    // Teks di atas langit: bayangan tipis di belakang agar tetap terbaca pada latar terang (cerah, salju, kabut)
    void TxtS(Graphics g, string t, Font f, Brush b, RectangleF r, StringFormat fmt, float s, int sh = 70)
    {
        using (var sb = new SolidBrush(Color.FromArgb(sh, 8, 20, 48)))
            g.DrawString(t, f, sb, new RectangleF(r.X, r.Y + 1f * s, r.Width, r.Height), fmt);
        g.DrawString(t, f, b, r, fmt);
    }

    static string DegS(float t) => WeatherService.Deg(t);

    static string DayName(DateTime d, int idx) => Tr.En
        ? (idx == 0 ? "Today" : idx == 1 ? "Tomorrow" : d.ToString("dddd", System.Globalization.CultureInfo.InvariantCulture))
        : idx == 0 ? "Hari ini" : idx == 1 ? "Besok" : d.DayOfWeek switch
    {
        DayOfWeek.Sunday => "Minggu", DayOfWeek.Monday => "Senin", DayOfWeek.Tuesday => "Selasa", DayOfWeek.Wednesday => "Rabu",
        DayOfWeek.Thursday => "Kamis", DayOfWeek.Friday => "Jumat", _ => "Sabtu"
    };

    // Latar halaman cuaca: langit bergradasi menurut kondisi + siang / malam, dengan efek bergerak (cahaya, awan, hujan, salju, bintang)
    float _fxDur = 500f;
    // Wilayah diketuk: awan mulai dari tidak ada, lalu memudar masuk pelan sejak kartu membesar
    void FreshClouds() { _mgSnapD = null; _fxT0 = Motion.Now + 80; _fxDur = 1300f; }
    // Langit utama ke _lay tanpa menggambarnya ke layar; maxAge = umur gambar (ms) yang masih boleh dipakai ulang
    void MainSky(WxData d, double maxAge)
    {
        if (_lay.Bmp != null && ReferenceEquals(_lay.Tag, d) && _lay.Bmp.Width == _bw && _lay.Bmp.Height == _bh && Motion.NowF - _lay.At < maxAge) return;
        WeatherArt.CloudSettled = 1; WeatherArt.CloudShift = 0f; WeatherArt.CloudLift = 0f;
        WeatherArt.CloudRamp = Motion.Smooth((Motion.Now - _fxT0 - 100) / _fxDur);
        int hs = 17; foreach (char ch in d.Place ?? "") hs = hs * 31 + ch;
        WeatherArt.CloudSeed = hs & 0x7FFF;
        WeatherArt.Render(_lay, _bw, _bh, _bw, _bh, _s, WeatherService.Kind(d.Code), d.IsDay, d.Cloud, d.Rain, (float)DateTime.Now.TimeOfDay.TotalHours, d);
    }
    long _fxT0;                                       // awan menyusul setelah halaman tampil: 0,18 dtk jeda, lalu 0,8 dtk memudar masuk
    readonly WeatherArt.SkyLayer _lay = new(), _laySl = new(), _laySlOld = new();      // halaman biasa; selama luncur: wilayah baru dan lama (resolusi lebih rendah)
    float _layQ = 1f;                          // skala resolusi lapisan yang sedang digambar
    void DrawWeatherBg(Graphics g, float a, WxData? d, float fx = -1f, float shift = 0f)
    {
        bool main = fx < 0f;                              // latar utama; selain itu latar kedua (wilayah lama) atau foto lapisan
        WeatherArt.CloudSettled = main ? (_slOld != null || _pick || _pickAmt > 0f ? 1 : 0) : 2;
        WeatherArt.CloudShift = main ? (_slOld != null ? _slDir * SlideBg * _s * (1f - SlideEase()) : _drag * 0.5f * _s) : shift;
        WeatherArt.CloudLift = 60f * _s * (1f - MathF.Exp(-_vScr / 240f));      // terasa di awal gulir, lalu mereda
        WeatherArt.CloudRamp = fx >= 0f ? fx : Motion.Smooth((Motion.Now - _fxT0 - 100) / _fxDur);
        { int hs = 17; foreach (char ch in d?.Place ?? "") hs = hs * 31 + ch; WeatherArt.CloudSeed = (hs & 0x7FFF); }
        var body = new Rectangle(_mx, _mx, _bw, _bh);
        int kind = d == null ? 0 : WeatherService.Kind(d.Code);
        bool day = d?.IsDay ?? true;
        bool snap = !main && _layQ == 1f;                 // foto lapisan sekali pakai
        var lay = main ? (_layQ == 1f ? _lay : _laySl) : snap ? new WeatherArt.SkyLayer() : _laySlOld;
        int lw = Math.Max(1, (int)Math.Ceiling(_bw * _layQ)), lh = Math.Max(1, (int)Math.Ceiling(_bh * _layQ));
        if (main) KeepOldSky(lay, d, lw, lh);
        {
            WeatherArt.Render(lay, lw, lh, _bw, _bh, _s, kind, day, d == null ? 0 : d.Cloud, d?.Rain ?? 0f, (float)DateTime.Now.TimeOfDay.TotalHours, d);
        }
        {
            var im = g.InterpolationMode; var po = g.PixelOffsetMode;
            g.InterpolationMode = InterpolationMode.NearestNeighbor; g.PixelOffsetMode = PixelOffsetMode.Half;
            if (a >= 0.999f) g.DrawImage(lay.Bmp!, body, 0, 0, lw, lh, GraphicsUnit.Pixel);
            else using (var ia = Motion.AlphaAttr(a)) g.DrawImage(lay.Bmp!, body, 0, 0, lw, lh, GraphicsUnit.Pixel, ia);
            if (main && _skyOld != null)                                         // langit lama memudar di atas yang baru
                using (var ia = Motion.AlphaAttr(a * (1f - Motion.Smooth((float)((Motion.NowF - _skyT0) / SkyFadeMs))))) g.DrawImage(_skyOld, body, 0, 0, _skyOld.Width, _skyOld.Height, GraphicsUnit.Pixel, ia);
            g.InterpolationMode = im; g.PixelOffsetMode = po;
        }
        if (snap) lay.Dispose();
        using var pen = new Pen(Color.FromArgb((int)(60 * a), 255, 255, 255), Math.Max(1f, _s));
        using var bp = RoundRect(new RectangleF(_mx + 0.5f, _mx + 0.5f, _bw - 1, _bh - 1), Radius * _s);
        g.DrawPath(pen, bp);
    }

    // Halaman cuaca: tipografi sebagai pusat (angka suhu tipis & rapat), tanpa kartu / keping; hanya garis rambut.
    // Rata kiri, margin 20. Koordinat piksel (transform sudah digeser _mx).
    void DrawWeatherPage(Graphics g, float s, WxData? d, bool track = true)
    {
        if (d == null)
        {
            bool fail = WeatherService.Failed;
            using var nb = new SolidBrush(Color.FromArgb(240, 255, 255, 255));
            using var nb2 = new SolidBrush(Color.FromArgb(215, 255, 255, 255));
            g.DrawString(fail ? Tr.T("Tidak bisa memuat cuaca", "Can't load weather") : Tr.T("Memuat cuaca…", "Loading weather…"), Ui.F(15f * s, true), nb, new RectangleF(0, _bh / 2f - 22 * s, _bw, 24 * s), _fmtC);
            if (fail) g.DrawString(Tr.T("Periksa koneksi internet. Mencoba lagi otomatis.", "Check your internet connection. Retrying automatically."), Ui.F(12f * s), nb2, new RectangleF(20 * s, _bh / 2f + 4 * s, _bw - 40 * s, 36 * s), _fmtC);
            return;
        }
        var ly = WxLayout(d);
        float bigPx = ly.BigPx;

        using var white = new SolidBrush(Color.White);
        using var soft = new SolidBrush(Color.FromArgb(244, 255, 255, 255));
        using var dimB = new SolidBrush(Color.FromArgb(205, 255, 255, 255));

        // lokasi (kiri atas) + indeks kualitas udara (kanan atas)
        string aqT = d.Aqi >= 0 ? $"AQI {d.Aqi}  {AqiWord(d.Aqi)}" : "";
        {
            var pf = Ui.F(15f * s, true);
            bool auto = ReferenceEquals(WeatherService.Peek(""), d);                           // wilayah = lokasi otomatis: pin lokasi di KIRI nama
            float off = auto ? 18 * s : 0f, ay = 25.5f * s;
            float maxw = (W - 64 - 16) * s - off, nw = Math.Min(maxw, g.MeasureString(d.Place, pf, 1000, StringFormat.GenericTypographic).Width + 2 * s);
            float hv = _cH[11];
            if (auto) DrawPin(g, white, 20 * s + 5f * s, ay, s, 255);
            TxtS(g, d.Place, pf, white, new RectangleF(20 * s + off, 14 * s, maxw, 22 * s), _fmtL, s);
            float ax = 20 * s + off + nw + 14 * s;                              // titik tengah panah; sisakan jarak dari huruf terakhir
            using (var ap = new Pen(Color.FromArgb(150 + (int)(90 * hv), 255, 255, 255), Math.Max(1.2f, 1.5f * s)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                g.DrawLines(ap, new[] { new PointF(ax - 3.5f * s, ay - 1.5f * s), new PointF(ax, ay + 2f * s), new PointF(ax + 3.5f * s, ay - 1.5f * s) });
        }
        // suhu besar
        TxtS(g, DegS(d.Temp), TempFont.Get((Settings.TempUnit == 2 ? bigPx * 0.78f : bigPx) * s), white, new RectangleF(15 * s, WxTempY * s, 215 * s, bigPx * 1.24f * s), _fmtL, s, 56);
        string[] il = { Tr.T("Terasa", "Feels like"), Tr.T("Lembap", "Humidity"), Tr.T("Angin", "Wind") };
        string[] iv = { DegS(d.Feels), $"{d.Humidity}%", $"{(int)Math.Round(d.Wind)} {Tr.T("km/j", "km/h")}" };
        if (ly.CardsY < 0)                                                         // ruang sempit: keterangan di kanan angka suhu
        {
            var lf = Ui.F(12f * s); var vf = Ui.F(13f * s, true);
            float iy0 = WxTempY + (ly.Tall ? 16f : 10f), istp = ly.Tall ? 20f : 15f;
            for (int ii = 0; ii < 3; ii++)
            {
                var ir0 = new RectangleF(228 * s, (iy0 + ii * istp) * s, (W - 20 - 228) * s, 18 * s);
                g.DrawString(il[ii], lf, dimB, ir0, _fmtL);
                g.DrawString(iv[ii], vf, white, ir0, _fmtR);
            }
        }
        float condY = ly.CondY;
        {
            var cf = Ui.F(15.5f * s, true);
            string cl = WeatherService.Label(d.Code);
            float clw = g.MeasureString(cl, cf, 1000, StringFormat.GenericTypographic).Width;
            TxtS(g, cl, cf, soft, new RectangleF(20 * s, condY * s, (W - 40) * s, 22 * s), _fmtL, s);
            g.DrawString($"{DegS(d.Hi)} / {DegS(d.Lo)}", Ui.F(14f * s), dimB, new RectangleF(20 * s + clw + 12 * s, condY * s, 120 * s, 22 * s), _fmtL);
        }

        // peringatan cuaca buruk: ikon + teks, tanpa warna isi atau border
        var alerts = AlertsOf(d);
        const float Rh = 24f;
        float bannerY = ly.BannerY;
        if (bannerY >= 0f)
        {
            var al0 = alerts[0];
            var (_, ak) = AlertStyle(al0.Type, al0.Level, d.Aqi);
            var br2 = new RectangleF(20 * s, bannerY * s, (W - 40) * s, Rh * s);
            float icx = br2.X + 8 * s, icy = br2.Y + br2.Height / 2f;
            if (ak >= 0) WeatherArt.Icon(g, ak, true, icx, icy, 15f * s);
            else g.DrawString("!", Ui.F(13f * s, true), white, new RectangleF(icx - 8 * s, icy - 9 * s, 16 * s, 18 * s), _fmtC);
            float more = alerts.Count > 1 ? 30f : 0f;
            using var atf = new StringFormat(_fmtL) { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
            TxtS(g, al0.Text, Ui.F(12f * s, true), white, new RectangleF(br2.X + 22 * s, br2.Y, br2.Width - (22 + more) * s, br2.Height), atf, s);
            if (alerts.Count > 1) g.DrawString($"+{alerts.Count - 1}", Ui.F(12f * s, true), white, new RectangleF(br2.Right - 34 * s, br2.Y, 26 * s, br2.Height), _fmtR);
        }

        // tiga kartu detail: terasa, lembap, angin (di antara peringatan dan prakiraan)
        if (ly.CardsY >= 0)
        {
            float cg = 8f, cwu = (W - 40f - 2 * cg) / 3f;
            var lf2 = Ui.F(11.5f * s); var vf2 = Ui.F(15f * s, true);
            for (int ci = 0; ci < 3; ci++)
            {
                var cr = new RectangleF((20f + ci * (cwu + cg)) * s, ly.CardsY * s, cwu * s, WxCardH * s);
                using (var cpth = RoundRect(cr, 9 * s)) using (var cfb = new SolidBrush(Color.FromArgb(40, 255, 255, 255))) g.FillPath(cfb, cpth);
                g.DrawString(il[ci], lf2, dimB, new RectangleF(cr.X + 11 * s, cr.Y + 5 * s, cr.Width - 14 * s, 15 * s), _fmtL);
                g.DrawString(iv[ci], vf2, white, new RectangleF(cr.X + 11 * s, cr.Y + 20 * s, cr.Width - 14 * s, 19 * s), _fmtL);
            }
        }

        // tab: 24 jam | N hari, dan waktu pembaruan
        {
            string t1 = Tr.T("24 jam", "24 h"), t2 = Tr.T($"{ly.Rows} hari", $"{ly.Rows} days");
            var tf2 = Ui.F(13f * s, true);
            float w1 = g.MeasureString(t1, tf2, 1000, StringFormat.GenericTypographic).Width, w2 = g.MeasureString(t2, tf2, 1000, StringFormat.GenericTypographic).Width;
            float x1 = 20 * s, x2 = x1 + w1 + 20 * s, tyy = ly.TabsY;
            if (track) { _t1a = x1 / s - 6; _t1b = (x1 + w1) / s + 8; _t2a = x2 / s - 8; _t2b = (x2 + w2) / s + 8; }
            using (var hl = new Pen(Color.FromArgb(56, 255, 255, 255), Math.Max(1f, s))) g.DrawLine(hl, 20 * s, (tyy + 29f) * s, (W - 20) * s, (tyy + 29f) * s);
            for (int ti = 0; ti < 2; ti++)
            {
                bool act = (ti == 0) == _wxHourly;
                float hvv = 0f, tx = ti == 0 ? x1 : x2, tw = ti == 0 ? w1 : w2;
                using var tbr = new SolidBrush(act ? Color.White : Color.FromArgb((int)(150 + 90 * hvv), 255, 255, 255));
                g.DrawString(ti == 0 ? t1 : t2, tf2, tbr, new RectangleF(tx, tyy * s, tw + 6 * s, 28 * s), _fmtL);
                if (act) g.FillRectangle(white, tx, (tyy + 28f) * s, tw, Math.Max(1.5f, 2f * s));
            }
            if (d.Aqi >= 0)                                                                     // AQI di kanan baris tab (menggantikan waktu pembaruan): ikon putih + teks
            {
                var uf = Ui.F(12f * s, true);
                float uw = g.MeasureString(aqT, uf, 1000, StringFormat.GenericTypographic).Width, ur = (W - 20) * s;
                g.DrawString(aqT, uf, dimB, new RectangleF(ur - uw - 4 * s, tyy * s, uw + 8 * s, 28 * s), _fmtR);
                WeatherArt.AqiIcon(g, d.Aqi, ur - uw - 4 * s - 11 * s, (tyy + 14f) * s, 15f * s);
            }
        }

        if (_wxHourly && HrCount(d) > 0) { }                       // grafik 24 jam digambar terpisah (DrawHourlyView) agar bisa digulir
        else DrawDaily(g, s, d, ly);

    }

    // Kategori AQI (skala AS) dalam kata, agar makna tidak hanya lewat warna
    static string AqiWord(int a) => a <= 50 ? Tr.T("Baik", "Good") : a <= 100 ? Tr.T("Sedang", "Moderate") : a <= 150 ? Tr.T("Sensitif", "Sensitive") : a <= 200 ? Tr.T("Tidak sehat", "Unhealthy") : a <= 300 ? Tr.T("Sangat tidak sehat", "Very unhealthy") : Tr.T("Berbahaya", "Hazardous");

    // Prakiraan 5 hari: baris dipisah garis rambut, batang rentang putih, titik = suhu sekarang
    void DrawDaily(Graphics g, float s, WxData d, WxLy ly)
    {
        using var white = new SolidBrush(Color.White);
        using var soft = new SolidBrush(Color.FromArgb(244, 255, 255, 255));
        using var dimB = new SolidBrush(Color.FromArgb(205, 255, 255, 255));
        float wMin = d.Days.Min(dd => dd.Min), wMax = d.Days.Max(dd => dd.Max), rng = Math.Max(1f, wMax - wMin);
        const float Bx0 = 214f, Bx1 = 292f;
        for (int i = 0; i < ly.Rows; i++)
        {
            var dy = d.Days[i];
            float ry = ly.ContY + i * ly.RowH, my = ry + ly.RowH / 2f;
            if (i > 0) using (var sp = new Pen(Color.FromArgb(40, 255, 255, 255), Math.Max(1f, s))) g.DrawLine(sp, 20 * s, ry * s, (W - 20) * s, ry * s);
            g.DrawString(DayName(dy.Date, i), Ui.F(14f * s, true), white, new RectangleF(20 * s, ry * s, 96 * s, ly.RowH * s), _fmtL);
            WeatherArt.Icon(g, WeatherService.Kind(dy.Code), true, 140 * s, my * s, 22 * s);
            g.DrawString(DegS(dy.Min), Ui.F(14f * s), dimB, new RectangleF(160 * s, ry * s, 46 * s, ly.RowH * s), _fmtR);
            float f0 = (dy.Min - wMin) / rng, f1 = (dy.Max - wMin) / rng;
            float sx = (Bx0 + f0 * (Bx1 - Bx0)) * s, sw = Math.Max(6f * s, (f1 - f0) * (Bx1 - Bx0) * s);
            if (sx + sw > Bx1 * s) sx = Bx1 * s - sw;
            using (var tb = new SolidBrush(Color.FromArgb(64, 255, 255, 255))) g.FillRectangle(tb, Bx0 * s, (my - 1f) * s, (Bx1 - Bx0) * s, 2f * s);
            g.FillRectangle(white, sx, (my - 1.6f) * s, sw, 3.2f * s);
            if (i == 0)
            {
                float fx = Math.Clamp((d.Temp - wMin) / rng, 0f, 1f);
                float dx = (Bx0 + fx * (Bx1 - Bx0)) * s, r = 3.6f * s;
                using var dotRing = new Pen(Color.FromArgb(150, 4, 10, 28), Math.Max(1f, 1.2f * s));
                g.FillEllipse(white, dx - r, my * s - r, r * 2, r * 2);
                g.DrawEllipse(dotRing, dx - r, my * s - r, r * 2, r * 2);
            }
            g.DrawString(DegS(dy.Max), Ui.F(14f * s, true), white, new RectangleF((W - 20 - 42) * s, ry * s, 42 * s, ly.RowH * s), _fmtR);
        }
    }

    // Tombol Lirik: tampil / sembunyikan lirik. Bagian bawah kartu (tombol) tetap di tempatnya,
    // bagian atas naik / turun. Pilihan diingat untuk pemakaian berikutnya.
    void ToggleLyrics()
    {
        _showLyrics = !_showLyrics;
        _hitN = 0;
        SaveShowLyrics(_showLyrics);

        if (_showLyrics && _info != null && !_lyricsReq && _key != null)
        {
            _lyricsReq = true;
            _status = "Memuat lirik…";
            LoadLyrics(_info, _key);
        }

        // animasi: tinggi kartu mengembang / menyusut dari nilai sekarang, lirik memudar, ikon berubah warna + riak
        long now = Motion.Now;
        _lyrFromAmt = _lyrAmt;
        _lyrMove = true; _lyrMoveT0 = now;
        _ripOn = true; _ripT0 = now; _rip = 0f;
        _lyrAnim = false;
        _lyrIdx = FindIdx(CurrentPosition());
        _lastPx = _lastSec = -1;
        StartAnim();
    }

    // Terapkan tinggi kartu saat ini (bagian bawah tetap menempel di atas bar, bagian atas naik / turun)
    void ApplyLyrGeometry(bool last)
    {
        ComputeGeometry();
        Place();
        FreeSurface();
        EnsureSurface();
        _bgDirty = true;
        if (last) ApplyBounds();
    }

    const string PrefKey = @"Software\IslandBar";

    static bool LoadShowLyrics() => LoadFlag("ShowLyrics", true);
    static void SaveShowLyrics(bool on) => SaveFlag("ShowLyrics", on);

    static bool LoadFlag(string name, bool def)
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(PrefKey);
            return k?.GetValue(name) is int v ? v != 0 : def;
        }
        catch { return def; }
    }

    static void SaveFlag(string name, bool on)
    {
        try
        {
            using var k = Registry.CurrentUser.CreateSubKey(PrefKey);
            k.SetValue(name, on ? 1 : 0, RegistryValueKind.DWord);
        }
        catch { }
    }

    // Volume
    void RefreshVolume()
    {
        _volLevel = _vol.Level;
        _volMuted = _vol.Muted;
    }

    void SetVolume(float v)
    {
        v = Math.Clamp(v, 0f, 1f);
        _vol.SetLevel(v);
        _volLevel = v;
        _volMuted = _vol.Muted;
        Redraw();
    }

    void VolTo(int x) => SetVolume((float)((x - _mx - VolX0 * _s) / ((VolX1 - VolX0) * _s)));

    bool OnVolSlider(Point p)
    {
        float s = _s;
        if (_pageAmt > 0.001f) return false;
        float x = p.X - _mx, y = p.Y - _mx;
        return x >= VolX0 * s - 6 * s && x <= VolX1 * s + 6 * s && Math.Abs(y - VolCy * s) <= 11 * s;
    }

    void FinishHide()
    {
        _scrub = false;
        _progHot = false;
        _progH = 0;
        _volDrag = _volHot = false;
        _volH = 0;
        _vol.Close();
        _cHot = _cDown = -1;
        Array.Clear(_cH);
        Array.Clear(_cP);
        _visible = false;
        if (IsHandleCreated) Touchpad.Stop(Handle);
        _openState = 0;
        _dotPos = CurRegionIdx();
        _cfg = 0; _cfgAmt = 0f; _wxOld = null; _swQ = 0; ResetScroll(); EndSlide(); _drag = _dragT = 0f; _pendDir = 0; _wxHold = false; _mgWait = false; _scale = 1f; _lyrMove = false; _ripOn = false; _rip = 0f; _pick = false; _pickAmt = 0f;
        StartRefresh(); FreeRefreshFx();
        if (_page != 0) { _page = 0; PageChanged?.Invoke(0); }
        _pageAmt = 0f; _swipeX = int.MinValue;
        _anim.Stop();
        _tick.Stop();
        ShowWindow(Handle, 0 /* SW_HIDE */);
        UnregisterArrows();
        _trans = false;
        FreeSurface();
        _coverView?.Dispose(); _coverView = null;
        _blurBmp?.Dispose(); _blurBmp = null;
    }

    void ApplyInfo(MediaInfo info, Bitmap? cover)
    {
        _info = info;
        _accent = info.Accent;
        _cardTop = CoverColor.Card(_accent, 0.46);   // gradasi linear sesuai warna cover:
        _cardBot = CoverColor.Card(_accent, 0.24);   // lebih terang di atas, lebih gelap di bawah
        _card = _cardBot;                            // warna ikon pada tombol putar/jeda
        _srcLogo = DetectService(info);
        _srcName = _srcLogo.Length > 0 ? _srcLogo : FriendlyApp(info.SourceApp);
        _vol.SetTarget(info.SourceApp);                // slider volume mengatur volume aplikasi sumber
        if (_srcLogo.Length > 0)
        {
            _srcIcon?.Dispose(); _srcIcon = null; _srcIconKey = null;
        }
        else if (info.SourceApp != _srcIconKey)
        {
            _srcIconKey = info.SourceApp;
            _srcIcon?.Dispose();
            _srcIcon = AppLauncher.GetIcon(info.SourceApp);
        }
        _accBr.Color = _accent;

        if (!ReferenceEquals(cover, _coverSrc) || (_coverView == null && cover != null) || Math.Abs(_coverScale - _s) > 0.001f)
        {
            _coverView?.Dispose();
            _coverView = null;
            _coverSrc = cover;
            _coverScale = _s;
            _blurBmp?.Dispose(); _blurBmp = null;
            if (cover != null)
            {
                var bb = new Bitmap(24, 24, PixelFormat.Format32bppPArgb);      // kecil -> diperbesar = blur halus
                using (var gb = Graphics.FromImage(bb))
                {
                    gb.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    gb.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    gb.DrawImage(cover, new Rectangle(0, 0, 24, 24), 0, 0, cover.Width, cover.Height, GraphicsUnit.Pixel);
                }
                _blurBmp = bb;
                double lsum = 0; for (int yy = 0; yy < 24; yy += 2) for (int xx = 0; xx < 24; xx += 2) { var pc = bb.GetPixel(xx, yy); lsum += (0.2126 * pc.R + 0.7152 * pc.G + 0.0722 * pc.B) / 255.0; }
                _coverLum = (float)(lsum / 144.0);
            }
            if (cover != null)
            {
                int sz = Math.Max(1, (int)Math.Round(CoverSz * _s));
                var bmp = new Bitmap(sz, sz, PixelFormat.Format32bppPArgb);
                using (var g = Graphics.FromImage(bmp))
                using (var ia = new ImageAttributes())
                {
                    ia.SetWrapMode(WrapMode.TileFlipXY);
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.DrawImage(cover, new Rectangle(0, 0, sz, sz), 0, 0, cover.Width, cover.Height, GraphicsUnit.Pixel, ia);
                }
                _coverView = bmp;
            }
        }
        _bgDirty = true;

        // Lirik hanya diunduh saat popup dibuka untuk lagu yang belum punya lirik
        var key = $"{info.Artist}|{info.Title}";
        if (key != _key)
        {
            _key = key;
            _lines = null;
            _lineH = null;
            _lyrIdx = -2;
            _lyrAnim = false;
            _status = "Memuat lirik…";
            _browse = false;
            _lyricsReq = _showLyrics;
            if (_showLyrics) LoadLyrics(info, key);
        }
    }

    async void LoadLyrics(MediaInfo info, string key)
    {
        try
        {
            var lines = await _lyrics.GetAsync(info.Artist, info.Title, info.Album, info.Duration);
            if (IsDisposed || key != _key) return;
            _lines = lines;
            _lineH = null;
            bool ok = lines is { Count: > 0 };
            _status = ok ? "" : "Lirik tidak tersedia";
            _lyrIdx = ok ? FindIdx(CurrentPosition()) : -2;
            _lyrAnim = false;
            Redraw();
        }
        catch { }
    }

    //  Waktu & lirik
    /// <summary>
    /// Sinkron ke posisi Windows. Posisi lokal (mulus) hanya dikoreksi bila melenceng:
    /// selisih besar (seek dari luar) langsung diikuti, selisih kecil dikoreksi halus.
    /// </summary>
    void SyncTimeline()
    {
        var tl = _media.GetTimeline();
        if (tl is null) return;
        var (pos, dur, rate) = tl.Value;
        long now = Motion.Now;

        _dur = dur;
        _rate = rate;
        bool playing = _info?.IsPlaying == true;

        if (now < _holdSyncUntil) { _syncPlaying = playing; return; }   // baru seek: tunggu Windows menyusul

        var local = CurrentPosition();
        double diff = (pos - local).TotalMilliseconds;
        if (_syncTick == 0 || !_syncPlaying || Math.Abs(diff) > 150) _syncPos = pos;
        else _syncPos = local + TimeSpan.FromMilliseconds(diff * 0.3);

        _syncTick = now;
        _syncPlaying = playing;
    }

    TimeSpan CurrentPosition()
    {
        var pos = _syncPos;
        if (_syncPlaying) pos += TimeSpan.FromMilliseconds((Motion.Now - _syncTick) * _rate);
        if (_dur > TimeSpan.Zero && pos > _dur) pos = _dur;
        return pos;
    }

    /// <summary>Posisi yang ditampilkan: saat men-drag slider, mengikuti kursor.</summary>
    TimeSpan DisplayPosition() =>
        _scrub && _dur > TimeSpan.Zero ? TimeSpan.FromSeconds(_dur.TotalSeconds * _scrubRatio) : CurrentPosition();

    int FindIdx(TimeSpan pos)
    {
        if (_lyrAmt <= 0.02f || _lines is not { Count: > 0 } lines) return -2;
        var t = pos + TimeSpan.FromMilliseconds(LeadMs + _offsetMs);
        int lo = 0, hi = lines.Count - 1, idx = -1;
        while (lo <= hi)
        {
            int mid = (lo + hi) / 2;
            if (lines[mid].Time <= t) { idx = mid; lo = mid + 1; } else hi = mid - 1;
        }
        return idx;
    }

    /// <summary>Posisi tengah lirik (pecahan) - bergulir halus saat baris berganti.</summary>
    float LyricPos()
    {
        if (!_lyrAnim) return _lyrIdx;
        float t = Math.Min(1f, (Motion.Now - _lyrT0) / (float)LyrMs);
        return _lyrFrom + (_lyrIdx - _lyrFrom) * Motion.EaseOut(t);
    }

    void SetLyricIdx(int idx)
    {
        if (idx == _lyrIdx) return;
        float from = LyricPos();
        _lyrIdx = idx;
        if (_lines != null && Math.Abs(idx - from) <= 3)   // lompatan jauh (seek): langsung tanpa animasi
        {
            _lyrFrom = from;
            _lyrT0 = Motion.Now;
            _lyrAnim = true;
            StartAnim();
        }
        else _lyrAnim = false;
    }

    void OnTick(object? sender, EventArgs e)
    {
        if (!_visible || _openState == 2) return;
        long now = Motion.Now;
        if (!_scrub && now - _syncTick >= 1000) SyncTimeline();   // koreksi ke Windows tiap 1 detik

        var pos = DisplayPosition();
        int idx = FindIdx(pos);
        int px = _dur > TimeSpan.Zero ? (int)(Math.Clamp(pos / _dur, 0.0, 1.0) * (W - 2 * Pad) * _s) : 0;
        int sec = (int)pos.TotalSeconds;

        bool lineChanged = idx != _lyrIdx;
        if (lineChanged) SetLyricIdx(idx);             // animasi digambar oleh timer 16 ms


        // volume bisa diubah dari luar (tombol keyboard, mixer): cek ±2x / detik, hanya bila barisnya tampil
        bool volChanged = false;
        if (!_volDrag && now - _volPoll >= 400)
        {
            _volPoll = now;
            float l = _vol.Level; bool m = _vol.Muted;
            if (Math.Abs(l - _volLevel) > 0.004f || m != _volMuted) { _volLevel = l; _volMuted = m; volChanged = true; }
        }

        if (px != _lastPx || sec != _lastSec || volChanged)
        {
            _lastPx = px; _lastSec = sec;
            if (!lineChanged || !_lyrAnim) Redraw();
        }

        _tick.Interval = NextInterval(pos, idx);
    }

    // Jadwalkan tick berikutnya tepat saat baris lirik berikutnya jatuh tempo (bukan polling cepat)
    int NextInterval(TimeSpan pos, int idx)
    {
        int ms = 250;                                   // paling lambat: progres & waktu
        if (_syncPlaying && !_scrub && _lines is { Count: > 0 } lines && idx + 1 >= 0 && idx + 1 < lines.Count)
        {
            double toNext = (lines[idx + 1].Time.TotalMilliseconds - (pos.TotalMilliseconds + LeadMs + _offsetMs))
                            / Math.Max(0.25, _rate);
            ms = (int)Math.Clamp(toNext, 15, 250);
        }
        return ms;
    }

    //  Animasi (hanya hidup saat ada gerak)
    void StartAnim()
    {
        _anim.Interval = 1;                              // ada gerak baru: kembali ke tiap refresh
        if (!_anim.Enabled) { _animPrev = Motion.NowF - 16.0; _anim.Start(); }
    }

    void OnAnim(object? sender, EventArgs e)
    {
        if (!_visible) { _anim.Stop(); return; }

        long now = Motion.Now;
        double nowF = Motion.NowF;
        _dtK = (float)Math.Clamp((nowF - _animPrev) / 16.667, 0.1, 3.0); _animPrev = nowF;
        bool active = false;
        bool spin = false;                               // gerak latar saja (cuaca / piringan): tidak perlu tiap refresh

        if (_openState == 1)
        {
            float t = (now - _openT0) / (float)OpenMs;
            if (t >= 1f) { t = 1f; _openState = 0; }
            _alpha = (byte)(255 * Motion.EaseOut(Math.Min(1f, t * 1.6f)));      // fade cepat, gerak pegas lebih lama
            { float u = 1f - t; _scale = 0.90f + 0.10f * (1f - u * u * u * u); }   // tumbuh dari bar, melambat mulus tanpa melampaui (tidak bergetar di akhir)
            _yOff = 0;
            if (_openState == 1) active = true;
        }
        else if (_openState == 2)
        {
            float t = (now - _openT0) / (float)CloseMs;
            if (t >= 1f) { FinishHide(); return; }
            _alpha = (byte)(_alphaStart * (1f - t));
            _scale = 1f - 0.07f * Motion.EaseOut(t);                             // menyusut kembali ke bar
            active = true;
        }

        if (_lyrMove)
        {
            float t = (now - _lyrMoveT0) / (float)LyrToggleMs;
            bool end = t >= 1f;
            if (end) { t = 1f; _lyrMove = false; }
            float target = _showLyrics ? 1f : 0f;
            _lyrAmt = _lyrFromAmt + (target - _lyrFromAmt) * Motion.EaseOut(t);
            ApplyLyrGeometry(end);
            if (!end) active = true;
        }

        if (_ripOn)
        {
            float t = (now - _ripT0) / (float)RipMs;
            if (t >= 1f) { _ripOn = false; _rip = 0f; }
            else { _rip = t; active = true; }
        }

        if (_lyrAnim)
        {
            if (now - _lyrT0 >= LyrMs) _lyrAnim = false;  // frame terakhir digambar di bawah
            else active = true;
        }

        float bt = _browse ? 1f : 0f;
        if (_bAmt != bt)
        {
            _bAmt += (bt - _bAmt) * K(0.3f);
            if (Math.Abs(bt - _bAmt) < 0.02f) _bAmt = bt;
            active = true;
        }

        if (_resync)                                  // kembali halus ke baris aktif setelah tombol Sinkronkan ditekan
        {
            float tgt = Math.Max(0f, LyricPos());
            _viewAbs += (tgt - _viewAbs) * K(0.22f);
            if (Math.Abs(tgt - _viewAbs) < 0.01f) { _browse = false; _resync = false; }
            else active = true;
        }

        if (_trans && now - _transT0 < TransMs) active = true;

        float pth = (_progHot || _scrub) ? 1f : 0f;
        if (_progH != pth)
        {
            _progH += (pth - _progH) * K(0.3f);
            if (Math.Abs(pth - _progH) < 0.02f) _progH = pth;
            if (_progH != pth) active = true;
        }

        float vth = (_volHot || _volDrag) ? 1f : 0f;
        if (_volH != vth)
        {
            _volH += (vth - _volH) * K(0.3f);
            if (Math.Abs(vth - _volH) < 0.02f) _volH = vth;
            if (_volH != vth) active = true;
        }

        if (_cfg != 0 && (_pick || _edit || (_cfgKind == 1) != (_info == null || _pageAmt > 0.5f))) _cfg = 0;      // halaman berganti / menu lain terbuka
        { float ct = _cfg != 0 ? 1f : 0f; Approach(ref _cfgAmt, ct, 0.30f); if (_cfgAmt != ct) active = true; }
        for (int i = 0; i < _cH.Length; i++)
        {
            float th = _cHot == i ? 1f : 0f;
            float tp = (_cDown == i && _cHot == i) ? 1f : 0f;
            Approach(ref _cH[i], th, 0.30f);
            Approach(ref _cP[i], tp, 0.45f);
            if (_cH[i] != th || _cP[i] != tp) active = true;
        }

        // piringan vinyl: berputar saat lagu diputar, melambat halus saat dijeda
        {
            bool playingNow = _info?.IsPlaying == true;
            float dtv = Math.Clamp(now - _vinylT, 0L, 100L);
            _vinylT = now;
            float tgt = playingNow ? VinylDps : 0f;
            float tau = tgt > _vinylW ? 280f : 900f;                       // naik cepat, berhenti pelan seperti piringan sungguhan
            _vinylW += (tgt - _vinylW) * (1f - MathF.Exp(-dtv / tau));
            if (!playingNow && _vinylW < 0.3f) _vinylW = 0f;
            _vinylAng = (_vinylAng + _vinylW * dtv / 1000f) % 360f;
            if (playingNow || _vinylW > 0f) spin = true;
        }

        if (_wxOld != null || _slOld != null) active = true;                              // crossfade wilayah berjalan 60 fps

        if (_swQ != 0)                                                                    // geseran yang tertunda: jalankan begitu transisi / data selesai
        {
            active = true;
            if (_slOld == null && _wxOld == null && !WeatherService.Switching) { int qd = Math.Sign(_swQ); _swQ -= qd; SwipeRegion(qd); }
        }
        if (_dragT != 0f && now - _hEvt > 140) { _dragT = 0f; _hAcc = 0; }                // jari diangkat sebelum cukup jauh: isi kembali
        if (_drag != _dragT)
        {
            _drag += (_dragT - _drag) * K(0.35f);
            if (Math.Abs(_dragT - _drag) < 0.3f) _drag = _dragT;
        }
        if (_drag != 0f || _dragT != 0f) active = true;
        if (Scrolled && _slOld == null) _vScrT = Math.Min(_vScrT, VMaxNow());             // wilayah lain bisa punya isi yang lebih pendek
        if (_vScr != _vScrT)                                                              // gulir ke bawah: mengejar target dengan halus
        {
            _vScr += (_vScrT - _vScr) * K(0.30f);
            if (Math.Abs(_vScrT - _vScr) < 0.4f) _vScr = _vScrT;
            active = true;
        }
        if (TickRefresh()) active = true;
        if (TickChrome()) active = true;                                                  // suhu ringkas dan penanda gulir muncul / memudar

        float pkT = _pick ? 1f : 0f;
        if (_pickAmt != pkT)                                             // layar Kelola wilayah: gerak berbasis waktu, kurva SheetEase
        {
            float dtp = (float)Math.Clamp(Motion.NowF - _pickPrev, 0.0, 34.0);
            if (_pkTo != pkT || _pkEl >= PickMs) { _pkFrom = _pickAmt; _pkTo = pkT; _pkEl = 0f; }      // arah berbalik di tengah jalan: lanjut dari posisi sekarang
            _pkEl += dtp;
            _pickAmt = _pkEl >= PickMs || Motion.Reduced ? pkT : _pkFrom + (pkT - _pkFrom) * SheetEase(_pkEl / PickMs);
            active = true;
        }
        else if (_pickAmt == 0f)
        {
            if (_mgPage != null) { _mgPage.Dispose(); _mgPage = null; _mgSnapD = null; }
            StartRefresh();
        }
        {
            float dtg = CurRegionIdx(), dtd = (float)Math.Clamp(Motion.NowF - _pickPrev, 0.0, 34.0);
            if (Math.Abs(_dotPos - dtg) > 0.01f) { _dotPos += (dtg - _dotPos) * (1f - MathF.Exp(-dtd / 70f)); active = true; }
            else _dotPos = dtg;
        }
        if (_pick || _pickAmt > 0.01f)                                   // gulir daftar wilayah: mengejar target dengan easing berbasis waktu
        {
            float mx = MgMaxScroll();
            _mgScrT = Math.Clamp(_mgScrT, 0f, mx);
            if (_mgDragging) _mgScr = _mgScrT;
            else if (Math.Abs(_mgScrT - _mgScr) > 0.2f)
            {
                float dtm = (float)Math.Clamp(Motion.NowF - _pickPrev, 0.0, 34.0);
                _mgScr += (_mgScrT - _mgScr) * (1f - MathF.Exp(-dtm / 55f));
                active = true;
            }
            else _mgScr = _mgScrT;
        }
        if (_wxHourly && !_hrDragging && _hrScr != _hrScrT)                  // gulir grafik 24 jam: mengejar target dengan easing berbasis waktu
        {
            float dth = Math.Clamp(Motion.Now - _hrPrev, 1, 34);
            if (Math.Abs(_hrScrT - _hrScr) > 0.3f) { _hrScr += (_hrScrT - _hrScr) * (1f - MathF.Exp(-dth / 70f)); active = true; }
            else _hrScr = _hrScrT;
        }
        _hrPrev = Motion.Now;
        _pickPrev = Motion.NowF;

        Redraw();
        // Semua gerak berdetak tiap refresh layar, termasuk latar (awan, hujan, piringan).
        // Pengaman: bila satu gambar latar memakan lebih dari 70% jatah satu refresh, latar turun ke kelipatan refresh berikutnya supaya geraknya tetap rata.
        _costMs += ((float)(Motion.NowF - nowF) - _costMs) * 0.1f;
        bool amb = WxLive || (spin && _pageAmt < 0.999f);
        if (active) _anim.Interval = 1;
        else if (amb)
        {
            float per = FrameClock.Period;
            int n = _costMs <= per * 0.7f ? 1 : (int)Math.Ceiling(_costMs / (per * 0.7f));
            _anim.Interval = Math.Max(Power.Save ? 33 : 1, n == 1 ? 1 : n == 2 ? Math.Min(29, (int)(per * 2f)) : (int)(per * n));      // hemat baterai: latar ±30 fps
        }
        else _anim.Stop();
    }

    float K(float k) => 1f - MathF.Pow(1f - k, _dtK);

    void Approach(ref float v, float target, float k)
    {
        if (v == target) return;
        v += (target - v) * K(k);
        if (Math.Abs(target - v) < 0.02f) v = target;
    }

    //  Gambar
    void Redraw()
    {
        if (!_visible) return;
        EnsureSurface();
        Draw();
        Push();
    }

    static string Line(string s) => string.IsNullOrWhiteSpace(s) ? "♪" : s;

    static string Fmt(TimeSpan t) => $"{(int)t.TotalMinutes}:{t.Seconds:00}";

    void Draw()
    {
        var g = _g!;
        if (_bgDirty) { DrawBg(); _bgDirty = false; }

        g.ResetTransform();
        if (_trans && _bgPrev != null && _bgPrev.Width == _bg!.Width && _bgPrev.Height == _bg.Height)
        {
            float tt = (Motion.Now - _transT0) / (float)TransMs;
            if (tt >= 1f) { _trans = false; Motion.Blit(g, _bg!, _w, _h); }
            else
            {
                Motion.Blit(g, _bgPrev, _w, _h);           // lagu lama, lalu lagu baru memudar masuk di atasnya
                using var ia = Motion.AlphaAttr(Motion.EaseOut(tt));
                g.DrawImage(_bg!, new Rectangle(0, 0, _w, _h), 0, 0, _w, _h, GraphicsUnit.Pixel, ia);
            }
        }
        else Motion.Blit(g, _bg!, _w, _h);             // latar statis: 1 blit

        if (_pageAmt <= 0.001f) DrawMusicPage(g);                // jalur normal: tanpa lapisan tambahan
        else
        {
            float amt = _pageAmt, s = _s;
            using var pclip = RoundRect(new RectangleF(_mx, _mx, _bw, _bh), Radius * s);
            g.SetClip(pclip, CombineMode.Replace);
            if (_slOld != null && amt >= 0.999f && !MgCovered) DrawSlideBg(g);
            else if (!MgCovered || amt < 0.999f) DrawWeatherBg(g, Motion.Smooth(amt), WxD());                  // langit cuaca memudar masuk menutupi latar cover
            if (amt < 0.999f)
            {
                // dua lapisan saling tumpang: musik memudar keluar sambil bergeser sedikit ke kiri, cuaca memudar masuk dari kanan
                float ma = 1f - Motion.Smooth(amt / 0.6f), ta = Motion.Smooth((amt - 0.3f) / 0.7f);
                float shift = 26f * s;
                if (ma > 0.01f) { RenderLayer(ref _lyM, g, DrawMusicPage); BlitLayer(g, _lyM!, -amt * shift, ma); }
                if (ta > 0.01f)
                {
                    EnsureWxLayer(g, s, WeatherService.Data);
                    BlitLayer(g, _lyT!, (1f - amt) * shift, ta);
                }
            }
            else DrawWeatherCached(g, s);
            g.ResetClip();
        }
        DrawCfg(g);
    }

    // Halaman musik: teks header + vinyl + lirik + progres + kontrol (koordinat jendela, transform awal identitas)
    void DrawMusicPage(Graphics g)
    {
        if (_hdr != null)                                       // teks header: bergeser ke samping saat ganti lagu, latar tetap diam
        {
            var hr = new Rectangle(0, 0, _hdr.Width, _hdr.Height);
            if (_trans && _hdrPrev != null && _hdrPrev.Size == _hdr.Size)
            {
                float e = Motion.EaseOut(Math.Min(1f, (Motion.Now - _transT0) / (float)TransMs));
                int dxo = (int)Math.Round(18 * _s * e), dxn = (int)Math.Round(18 * _s * (1f - e));
                using (var ia = Motion.AlphaAttr(1f - e)) g.DrawImage(_hdrPrev, new Rectangle(-_tdir * dxo, 0, hr.Width, hr.Height), 0, 0, hr.Width, hr.Height, GraphicsUnit.Pixel, ia);
                using (var ib = Motion.AlphaAttr(e)) g.DrawImage(_hdr, new Rectangle(_tdir * dxn, 0, hr.Width, hr.Height), 0, 0, hr.Width, hr.Height, GraphicsUnit.Pixel, ib);
            }
            else g.DrawImage(_hdr, hr, 0, 0, hr.Width, hr.Height, GraphicsUnit.Pixel);
        }
        g.TranslateTransform(_mx, _mx);
        DrawVinyl(g, _s);
        if (_lyrAmt > 0.02f) DrawLyrics(g, _s);
        if (_lyrAmt > 0.9f && _browse && !_resync && _pageAmt <= 0.001f) DrawSyncBtn(g, _s);
        DrawProgress(g, _s);
        DrawControls(g, _s);
        g.ResetTransform();
        g.ResetClip();
    }

    // Lapisan halaman cuaca untuk transisi halaman: dirender sekali (tinggi penuh, tak bergantung tinggi kartu yang sedang berubah) lalu dipakai ulang tiap frame
    WxData? _lyTD; int _lyTW, _lyTH, _lyTU, _lyTDay; float _lyTS;
    void EnsureWxLayer(Graphics like, float s, WxData? d)
    {
        int fh = (int)Math.Ceiling(Math.Max(WxOnlyH, MusicH) * s) + 2 * _mx, day = DateTime.Today.DayOfYear, u = WxKey();
        bool same = _lyT != null && d != null && ReferenceEquals(_lyTD, d) && _lyTW == _w && _lyTH == fh && _lyTS == s && _lyTU == u && _lyTDay == day;
        if (same) return;
        if (_lyT == null || _lyT.Width != _w || _lyT.Height != fh) { _lyT?.Dispose(); _lyT = new Bitmap(_w, fh, PixelFormat.Format32bppPArgb); }
        using (var lg = Graphics.FromImage(_lyT))
        {
            lg.CompositingMode = CompositingMode.SourceCopy; lg.Clear(Color.Transparent); lg.CompositingMode = CompositingMode.SourceOver;
            lg.SmoothingMode = like.SmoothingMode; lg.InterpolationMode = like.InterpolationMode; lg.PixelOffsetMode = like.PixelOffsetMode;
            lg.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            lg.TranslateTransform(_mx, _mx); DrawWeatherPage(lg, s, d);
            if (d != null && _wxHourly) DrawHourlyView(lg, s, d);
        }
        _lyTD = d; _lyTW = _w; _lyTH = fh; _lyTS = s; _lyTU = u; _lyTDay = day;
    }

    void RenderLayer(ref Bitmap? bmp, Graphics like, Action<Graphics> draw)
    {
        if (bmp == null || bmp.Width != _w || bmp.Height != _h) { bmp?.Dispose(); bmp = new Bitmap(_w, _h, PixelFormat.Format32bppPArgb); }
        using var lg = Graphics.FromImage(bmp);
        lg.CompositingMode = CompositingMode.SourceCopy; lg.Clear(Color.Transparent); lg.CompositingMode = CompositingMode.SourceOver;
        lg.SmoothingMode = like.SmoothingMode; lg.InterpolationMode = like.InterpolationMode; lg.PixelOffsetMode = like.PixelOffsetMode;
        lg.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;                 // di atas piksel transparan: abu-abu, bukan ClearType
        draw(lg);
    }

    void BlitLayer(Graphics g, Bitmap layer, float dx, float alpha, float dy = 0f)
    {
        using var ia = Motion.AlphaAttr(alpha);
        g.DrawImage(layer, new Rectangle((int)Math.Round(dx), (int)Math.Round(dy), _w, _h), 0, 0, _w, _h, GraphicsUnit.Pixel, ia);
    }

    // Piringan vinyl realistis: badan hitam, alur rapat, kilau kerucut (anisotropik) berfeather, celah antar-trek, label berputar.
    // Piringan disimpan sebagai gambar jadi: badan (alur, kilau), label cover bulat, dan bagian atas (lubang, bibir tepi).
    // Tiap frame hanya label yang diputar; dulu puluhan lingkaran digambar ulang di setiap refresh layar.
    Bitmap? _vinA, _vinB, _vinL; Bitmap? _vinCover; float _vinS;
    void FreeVinyl()
    {
        _vinA?.Dispose(); _vinB?.Dispose(); _vinL?.Dispose();
        _vinA = _vinB = _vinL = null; _vinCover = null;
    }

    void DrawVinyl(Graphics g, float s)
    {
        float d = CoverSz * s, R = d / 2f, Rl = R * 0.52f;
        float cx = Pad * s + R, cy = (HeaderH - CoverSz) / 2 * s + HeadDy * s + R;
        int pad = (int)Math.Ceiling(8 * s), ox = (int)Math.Floor(cx - R) - pad, oy = (int)Math.Floor(cy - R) - pad, side = (int)Math.Ceiling(d) + 2 * pad;
        if (_vinA == null || _vinS != s)
        {
            FreeVinyl(); _vinS = s;
            _vinA = VinylShot(g, side, ox, oy, lg => DrawVinylBody(lg, s));
            _vinB = VinylShot(g, side, ox, oy, lg => DrawVinylTop(lg, s));
        }
        var im = g.InterpolationMode; var po = g.PixelOffsetMode;
        void Put(Bitmap b)
        {
            g.InterpolationMode = InterpolationMode.NearestNeighbor; g.PixelOffsetMode = PixelOffsetMode.None;
            g.DrawImage(b, new Rectangle(ox, oy, side, side), 0, 0, side, side, GraphicsUnit.Pixel);
            g.InterpolationMode = im; g.PixelOffsetMode = po;
        }
        Put(_vinA);
        if (_trans && _coverPrev != null) DrawVinylLabel(g, s);                            // crossfade ganti lagu
        else
        {
            int ls = (int)Math.Ceiling(Rl * 2f) + 2;
            if (_vinL == null || !ReferenceEquals(_vinCover, _coverView))
            {
                _vinL?.Dispose(); _vinCover = _coverView;
                _vinL = new Bitmap(ls, ls, PixelFormat.Format32bppPArgb);
                using var lg = Graphics.FromImage(_vinL);
                lg.SmoothingMode = SmoothingMode.AntiAlias; lg.InterpolationMode = InterpolationMode.HighQualityBicubic; lg.PixelOffsetMode = PixelOffsetMode.Half;
                using var sq = new Bitmap(ls, ls, PixelFormat.Format32bppPArgb);
                using (var sg = Graphics.FromImage(sq))
                {
                    sg.InterpolationMode = InterpolationMode.HighQualityBicubic; sg.PixelOffsetMode = PixelOffsetMode.Half;
                    if (_coverView != null) sg.DrawImage(_coverView, 0, 0, ls, ls); else sg.FillRectangle(_placeholder, 0, 0, ls, ls);
                }
                using var tb = new TextureBrush(sq, WrapMode.Clamp);
                lg.FillEllipse(tb, ls / 2f - Rl, ls / 2f - Rl, Rl * 2, Rl * 2);
            }
            var st = g.Save();
            g.TranslateTransform(cx, cy);
            g.RotateTransform(_vinylAng);
            g.InterpolationMode = InterpolationMode.Bilinear; g.PixelOffsetMode = PixelOffsetMode.Half;
            g.DrawImage(_vinL, -ls / 2f, -ls / 2f, (float)ls, (float)ls);
            g.Restore(st);
        }
        Put(_vinB!);
    }

    static Bitmap VinylShot(Graphics like, int side, int ox, int oy, Action<Graphics> draw)
    {
        var b = new Bitmap(side, side, PixelFormat.Format32bppPArgb);
        using var lg = Graphics.FromImage(b);
        lg.PixelOffsetMode = like.PixelOffsetMode;
        lg.TranslateTransform(-ox, -oy);
        draw(lg);
        return b;
    }

    void DrawVinylBody(Graphics g, float s)
    {
        float d = CoverSz * s, R = d / 2f;
        float cx = Pad * s + R, cy = (HeaderH - CoverSz) / 2 * s + HeadDy * s + R;
        var sm0 = g.SmoothingMode; g.SmoothingMode = SmoothingMode.AntiAlias;

        for (int i = 3; i >= 1; i--)                                                      // bayangan jatuh berlapis
            using (var sh = new SolidBrush(Color.FromArgb(16, 0, 0, 0)))
                g.FillEllipse(sh, cx - R - i * 0.6f * s, cy - R + i * 1.4f * s, d + i * 1.2f * s, d + i * 1.2f * s);

        // badan: hitam dengan gradasi radial halus (tengah sedikit lebih terang)
        using (var gp = new GraphicsPath())
        {
            gp.AddEllipse(cx - R, cy - R, d, d);
            using var pg = new PathGradientBrush(gp)
            {
                CenterColor = Color.FromArgb(255, 0x1E, 0x1E, 0x22),
                SurroundColors = new[] { Color.FromArgb(255, 0x08, 0x08, 0x0A) },
                CenterPoint = new PointF(cx, cy)
            };
            g.FillEllipse(pg, cx - R, cy - R, d, d);
        }

        // alur rapat: banyak cincin tipis, alpha bervariasi deterministik
        float gIn = R * 0.57f, gOut = R * 0.965f;
        float pw = Math.Max(0.5f, 0.55f * s);
        for (int i = 0, n = (int)((gOut - gIn) / (0.9f * s)); i <= n; i++)
        {
            float r = gIn + (gOut - gIn) * i / Math.Max(1, n);
            int a = 10 + ((i * 7919) % 11);                                               // 10..20
            using var p = new Pen(Color.FromArgb(a, 255, 255, 255), pw);
            g.DrawEllipse(p, cx - r, cy - r, r * 2, r * 2);
        }
        // celah antar-trek (lebih gelap + tepi terang tipis)
        foreach (float f in new[] { 0.68f, 0.77f, 0.87f })
        {
            float r = R * f;
            using var dark = new Pen(Color.FromArgb(150, 0, 0, 0), 1.6f * s);
            using var lite = new Pen(Color.FromArgb(34, 255, 255, 255), 0.6f * s);
            g.DrawEllipse(dark, cx - r, cy - r, r * 2, r * 2);
            g.DrawEllipse(lite, cx - r - 1.2f * s, cy - r - 1.2f * s, r * 2 + 2.4f * s, r * 2 + 2.4f * s);
        }

        // kilau kerucut: dua sektor berlawanan, tepi dilembutkan dengan menumpuk irisan makin sempit
        float hr = R * 0.97f;
        for (int k = 0; k < 2; k++)
            for (int j = 0; j < 9; j++)
            {
                float half = 34f - j * 3.6f;                                               // setengah lebar sudut
                using var wb = new SolidBrush(Color.FromArgb(7 + j, 255, 255, 255));
                g.FillPie(wb, cx - hr, cy - hr, hr * 2, hr * 2, (k == 0 ? -42f : 138f) - half, half * 2);
            }
        // pantulan tipis di tepi dalam alur
        using (var ring = new Pen(Color.FromArgb(18, 255, 255, 255), 0.8f * s))
            g.DrawEllipse(ring, cx - R * 0.575f, cy - R * 0.575f, R * 1.15f, R * 1.15f);
        g.SmoothingMode = sm0;
    }

    void DrawVinylLabel(Graphics g, float s)
    {
        float R = CoverSz * s / 2f;
        float cx = Pad * s + R, cy = (HeaderH - CoverSz) / 2 * s + HeadDy * s + R;
        var sm0 = g.SmoothingMode; g.SmoothingMode = SmoothingMode.AntiAlias;
        // label = cover (berputar)
        float Rl = R * 0.52f;
        var st = g.Save();
        g.TranslateTransform(cx, cy);
        g.RotateTransform(_vinylAng);
        using (var lp = new GraphicsPath())
        {
            lp.AddEllipse(-Rl, -Rl, Rl * 2, Rl * 2);
            g.SetClip(lp, CombineMode.Intersect);
            g.InterpolationMode = InterpolationMode.HighQualityBilinear;
            float ce = _trans ? Motion.EaseOut(Math.Min(1f, (Motion.Now - _transT0) / (float)TransMs)) : 1f;
            if (ce < 1f && _coverPrev != null)
            {
                g.DrawImage(_coverPrev, -Rl, -Rl, Rl * 2, Rl * 2);                          // cover lama, lalu cover baru memudar masuk (crossfade jelas)
                using var ca = Motion.AlphaAttr(ce);
                if (_coverView != null) g.DrawImage(_coverView, new Rectangle((int)-Rl, (int)-Rl, (int)(Rl * 2), (int)(Rl * 2)), 0, 0, _coverView.Width, _coverView.Height, GraphicsUnit.Pixel, ca);
                else { using var pb = new SolidBrush(Color.FromArgb((int)(255 * ce), 40, 40, 44)); g.FillRectangle(pb, -Rl, -Rl, Rl * 2, Rl * 2); }
            }
            else if (_coverView != null) g.DrawImage(_coverView, -Rl, -Rl, Rl * 2, Rl * 2);
            else g.FillRectangle(_placeholder, -Rl, -Rl, Rl * 2, Rl * 2);
        }
        g.Restore(st);
        g.SmoothingMode = sm0;
    }

    void DrawVinylTop(Graphics g, float s)
    {
        float d = CoverSz * s, R = d / 2f, Rl = R * 0.52f;
        float cx = Pad * s + R, cy = (HeaderH - CoverSz) / 2 * s + HeadDy * s + R;
        var sm0 = g.SmoothingMode; g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var lr = new Pen(Color.FromArgb(150, 0, 0, 0), Math.Max(1f, 1.2f * s)))
            g.DrawEllipse(lr, cx - Rl, cy - Rl, Rl * 2, Rl * 2);
        float Rs = Rl * 0.18f;                                                             // lubang spindel
        using (var hb = new SolidBrush(Color.FromArgb(0xFF, 0x09, 0x09, 0x0B)))
            g.FillEllipse(hb, cx - Rs, cy - Rs, Rs * 2, Rs * 2);
        using (var hp = new Pen(Color.FromArgb(140, 200, 200, 205), Math.Max(0.8f, 0.9f * s)))
            g.DrawEllipse(hp, cx - Rs, cy - Rs, Rs * 2, Rs * 2);

        // bibir tepi: bevel gelap luar + garis terang tipis
        using (var e1 = new Pen(Color.FromArgb(200, 0, 0, 0), 1.4f * s))
            g.DrawEllipse(e1, cx - R + 0.7f * s, cy - R + 0.7f * s, d - 1.4f * s, d - 1.4f * s);
        using (var e2 = new Pen(Color.FromArgb(48, 255, 255, 255), 0.8f * s))
            g.DrawEllipse(e2, cx - R + 1.8f * s, cy - R + 1.8f * s, d - 3.6f * s, d - 3.6f * s);
        g.SmoothingMode = sm0;
    }

    // Latar statis: bayangan, kartu gradasi linear (warna cover, sedikit transparan), tepi tipis, header
    void DrawBg()
    {
        var g = _bgG!;
        float s = _s;
        g.ResetTransform();
        g.CompositingMode = CompositingMode.SourceCopy;
        g.Clear(Color.Transparent);
        g.CompositingMode = CompositingMode.SourceOver;

        // Bayangan: lapisan tipis berurutan yang menumpuk menjadi tepi lembut (sedikit turun)
        int n = Math.Max(4, _mx - 5);
        float oy = 3 * s;
        using (var hole = RoundRect(new RectangleF(_mx + 0.5f, _mx + 0.5f, _bw - 1, _bh - 1), Radius * s))
        {
            g.SetClip(hole, CombineMode.Exclude);      // bayangan hanya di luar kartu (kartu transparan tidak ikut menggelap)
            for (int r = n; r >= 1; r--)
            {
                using var sp = RoundRect(new RectangleF(_mx - r, _mx - r + oy, _bw + 2 * r, _bh + 2 * r), Radius * s + r);
                g.FillPath(_shadowBr, sp);
            }
            g.ResetClip();
        }

        g.TranslateTransform(_mx, _mx);

        using var body = RoundRect(new RectangleF(0.5f, 0.5f, _bw - 1, _bh - 1), Radius * s);
        using (var br = new LinearGradientBrush(new RectangleF(0, 0, _bw, _bh),
                   Color.FromArgb(CardAlpha, _cardTop), Color.FromArgb(CardAlpha, _cardBot), 60f))   // gradasi linear, sedikit transparan
            g.FillPath(br, body);
        if (Settings.BlurBackground && _blurBmp != null)
        {
            // latar blur: cover kecil diperbesar menutupi kartu (bicubic = halus), lalu digelapkan agar teks tetap terbaca
            var st = g.Save();
            g.SetClip(body, CombineMode.Intersect);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            float side = Math.Max(_bw, _bh) * 1.3f;
            using (var ia = new ImageAttributes())
            {
                ia.SetWrapMode(WrapMode.TileFlipXY);
                ia.SetColorMatrix(new ColorMatrix { Matrix33 = 0.65f });
                g.DrawImage(_blurBmp, new Rectangle((int)((_bw - side) / 2), (int)((_bh - side) / 2), (int)side, (int)side),
                            0, 0, _blurBmp.Width, _blurBmp.Height, GraphicsUnit.Pixel, ia);
            }
            int lumBoost = (int)Math.Clamp((_coverLum - 0.40f) * 170f, 0f, 60f);      // cover terang -> lapisan gelap lebih tebal agar teks tetap terbaca
            using (var ov = new LinearGradientBrush(new RectangleF(0, 0, _bw, _bh), Color.FromArgb(60 + lumBoost, 0, 0, 0), Color.FromArgb(135 + lumBoost, 0, 0, 0), 90f))
                g.FillRectangle(ov, 0, 0, _bw, _bh);
            g.Restore(st);
        }
        using (var pen = new Pen(Color.FromArgb(0x30, 255, 255, 255), Math.Max(1f, s)))   // tepi tipis seperti kaca
            g.DrawPath(pen, body);

        // Header: cover di kiri, judul + artis rata tengah di kolom kanan (seperti flyout media Windows)
        // (cover digambar sebagai piringan vinyl berputar di Draw / DrawVinyl, bukan di latar statis)

        {
            int hh = Math.Min(_h, (int)(_mx + HeaderH * s) + 2);
            if (_hdr == null || _hdr.Width != _w || _hdr.Height != hh) { _hdr?.Dispose(); _hdr = new Bitmap(_w, hh, PixelFormat.Format32bppPArgb); }
            using var hg = Graphics.FromImage(_hdr);
            hg.CompositingMode = CompositingMode.SourceCopy; hg.Clear(Color.Transparent); hg.CompositingMode = CompositingMode.SourceOver;
            hg.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            hg.TranslateTransform(_mx, _mx);
            float tx = ColX * s, tw = (ColR - ColX) * s;
            string title = _info?.Title ?? "", artist = _info?.Artist ?? "";
            float hT = _fTitle!.GetHeight(hg), hA = _fArtist!.GetHeight(hg);
            int nT = CountLines(hg, title, _fTitle, tw, 2);
            float gapTA = 3 * s;                                       // jarak judul - artis
            float by = (HeaderH * s - (nT * hT + gapTA + hA)) / 2f + (HeadDy + 12) * s;    // blok teks sejajar cover, sedikit turun agar lega dari tombol ⋯ / X
            hg.DrawString(title, _fTitle, _white, new RectangleF(tx, by, tw, nT * hT), _fmtC);
            hg.DrawString(artist, _fArtist, _dim, new RectangleF(tx, by + nT * hT + gapTA, tw, hA), _fmtC);
        }

        g.ResetTransform();
    }

    // Sumber pemutar di kanan baris tombol (bisa diklik: membuka aplikasinya): logo Spotify (vektor) atau titik + nama aplikasi
    void DrawSource(Graphics g, float s)
    {
        _srcRect = RectangleF.Empty;
        if (_srcName.Length == 0) return;

        float hv = _cH[5], pr = _cP[5];
        float right = (W - Pad) * s, cyS = CtlCy * s;
        int ha = Math.Min(0x70, (int)(0x22 * hv + 0x30 * pr));

        if (_srcLogo.Length > 0)
        {
            float ld = 28 * s;
            _srcRect = new RectangleF((W - Pad) - 28, CtlCy - 14, 28, 28);
            if (hv > 0.01f)
            {
                _hoverBr.Color = Color.FromArgb(ha, 255, 255, 255);
                float hd = ld + 10 * s;
                g.FillEllipse(_hoverBr, right - ld / 2 - hd / 2, cyS - hd / 2, hd, hd);
            }
            DrawServiceLogo(g, _srcLogo, right - ld / 2, cyS, ld * (1f - 0.08f * pr));
        }
        else if (_srcIcon != null)
        {
            float ld = 26 * s * (1f - 0.08f * pr);
            float cxI = right - 14 * s;
            _srcRect = new RectangleF((W - Pad) - 28, CtlCy - 14, 28, 28);
            if (hv > 0.01f)
            {
                _hoverBr.Color = Color.FromArgb(ha, 255, 255, 255);
                float hd = 38 * s;
                g.FillEllipse(_hoverBr, cxI - hd / 2, cyS - hd / 2, hd, hd);
            }
            g.DrawImage(_srcIcon, new RectangleF(cxI - ld / 2, cyS - ld / 2, ld, ld));
        }
        else
        {
            float dd = 8 * s, gap = 6 * s, room = (W - Pad - SrcMinX) * s;
            float nw = Math.Min(g.MeasureString(_srcName, _fSrc!, 10000, StringFormat.GenericTypographic).Width, room - dd - gap);
            float x0 = right - (dd + gap + nw);
            float padX = 8 * s;
            _srcRect = new RectangleF((x0 - padX) / s, CtlCy - 14, (right - x0 + padX) / s, 28);
            if (hv > 0.01f)
            {
                _hoverBr.Color = Color.FromArgb(ha, 255, 255, 255);
                using var hp = RoundRect(new RectangleF(x0 - padX, cyS - 14 * s, right - x0 + padX + 4 * s, 28 * s), 9 * s);
                g.FillPath(_hoverBr, hp);
            }
            g.FillEllipse(_accBr, x0, cyS - dd / 2, dd, dd);
            g.DrawString(_srcName, _fSrc!, hv > 0.5f ? _white : _dim, new RectangleF(x0 + dd + gap, cyS - 11 * s, nw + 2 * s, 22 * s), _fmtL);
        }
    }

    // Lirik: semua baris satu ukuran, dibedakan oleh opasitas; bergulir halus saat berganti.
    // Digambar ke bitmap sementara lalu tepi atas & bawahnya dipudarkan (mask alpha) agar baris yang sudah lewat / belum
    // mulai menghilang halus, tanpa potongan keras.
    void DrawLyrics(Graphics g, float s)
    {
        float lx = Pad * s, inner = (W - 2 * Pad) * s;
        float top = (LyrTop - LyrExtraTop * _lyrAmt) * s, hgt = (LyrH + (LyrExtraTop + LyrExtraBot) * _lyrAmt) * s, step = LyrStep * s, cy = top + hgt / 2;
        float fadeIn = Math.Clamp((_lyrAmt - 0.25f) / 0.75f, 0f, 1f);     // lirik memudar masuk / keluar bersama gerak kartu

        g.SetClip(new RectangleF(0, top, _bw, hgt));

        if (_lines is { Count: > 0 } lines)
        {
            _hitN = 0;
            int bw = Math.Max(1, (int)_bw), bh = Math.Max(1, (int)Math.Ceiling((double)hgt));
            if (_lyrBmp == null || _lyrBmp.Width != bw || _lyrBmp.Height != bh)
            {
                _lyrG?.Dispose(); _lyrBmp?.Dispose();
                _lyrBmp = new Bitmap(bw, bh, PixelFormat.Format32bppPArgb);
                _lyrG = Graphics.FromImage(_lyrBmp);
                _lyrG.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            }
            var lg = _lyrG!;
            lg.CompositingMode = CompositingMode.SourceCopy;
            lg.Clear(Color.Transparent);
            lg.CompositingMode = CompositingMode.SourceOver;
            float cyL = bh / 2f;                                       // pusat area lirik pada bitmap sementara

            float act = LyricPos();                                                   // baris yang sedang diputar (selalu mengikuti lagu)
            float pos = _browse ? Math.Clamp(_viewAbs, 0f, lines.Count - 1) : act;   // posisi tampilan (digulir manual saat menjelajah)
            int b = (int)MathF.Floor(pos);
            float f = pos - b;
            float hs = _fLyr!.GetHeight(g) + 4 * s;                   // tinggi baris tunggal (baris virtual di luar daftar)
            float Hj(int j) => j < 0 || j >= lines.Count ? hs : LineHeight(j, g, inner);

            // pusat tiap baris relatif terhadap baris b; baris panjang (membungkus) mendapat ruang lebih
            _rc[3] = 0;
            for (int k = 4; k < 8; k++) { int j = b - 3 + k; _rc[k] = _rc[k - 1] + Hj(j - 1) / 2 + Hj(j) / 2; }
            for (int k = 2; k >= 0; k--) { int j = b - 3 + k; _rc[k] = _rc[k + 1] - Hj(j + 1) / 2 - Hj(j) / 2; }
            float shift = f * (_rc[4] - _rc[3]);

            for (int k = 0; k < 8; k++)
            {
                int j = b - 3 + k;
                if (j < 0 || j >= lines.Count) continue;
                // Opasitas turun bertahap menurut jarak dari baris aktif (lampau maupun akan datang): 100% -> 30% -> 16% -> 8% -> 0%
                static float Fa(float d) => d <= 1f ? 1f - 0.70f * d
                        : d <= 2f ? 0.30f - 0.14f * (d - 1f)
                        : d < 4f ? 0.16f - 0.08f * (d - 2f) : 0f;
                // opasitas selalu mengikuti jarak dari baris AKTIF (bukan dari posisi gulir), jadi tidak berubah saat digulir;
                // saat menjelajah beralih halus ke "redup rata" (50%) supaya semua baris terbaca, baris aktif tetap 100%
                float aF = Fa(MathF.Abs(j - act));
                float aN = aF * (1f - Math.Clamp(act - j, 0f, 1f));      // baris yang sudah lewat memudar habis; muncul lagi hanya saat digulir
                float a = aN + (MathF.Max(0.5f, aF) - aN) * _bAmt;
                if (a < 0.01f) continue;

                float hj = Hj(j) - 4 * s;
                float yc = cyL + _rc[k] - shift;
                if (yc + hj / 2 < 0 || yc - hj / 2 > bh) continue;     // di luar area

                if (a >= 0.05f && _hitN < _hitJ.Length)                // untuk klik baris lirik
                { _hitY[_hitN] = top + yc; _hitH[_hitN] = Math.Max(hj, 20 * s); _hitJ[_hitN] = j; _hitN++; }

                _lyrBr.Color = Color.FromArgb((int)(a * fadeIn * 0xF5), 255, 255, 255);
                lg.DrawString(Line(lines[j].Text), j == _lyrHover && Settings.ClickLyricSeek ? _fLyrU! : _fLyr, _lyrBr, new RectangleF(lx, yc - hj / 2, inner, hj), _fmtC);
            }

            FadeEdges(_lyrBmp, (int)(hgt * 0.30f), ref _fadeRow);
            g.DrawImageUnscaled(_lyrBmp, 0, (int)Math.Round(top));
        }
        else
        {
            _hitN = 0;
            _lyrBr.Color = Color.FromArgb((int)(0x99 * fadeIn), 255, 255, 255);
            g.DrawString(_status, _fLyr!, _lyrBr, new RectangleF(lx, cy - step / 2, inner, step), _fmtC);
        }

        g.ResetClip();
    }

    // Tombol "Sync": pil putih sejajar tombol Lirik, di tengah (ikon gelombang + teks), muncul saat lirik digulir manual
    RectangleF SyncRect() => new((W - 104) / 2f, LyrRowCy - 14, 104, 28);      // sejajar tombol Lirik, tetap di tengah

    void DrawSyncBtn(Graphics g, float s)
    {
        var r = SyncRect();
        var rc = new RectangleF(r.X * s, r.Y * s, r.Width * s, r.Height * s);
        using (var p = RoundRect(rc, rc.Height / 2f))
        {
            using var sh = new SolidBrush(Color.FromArgb(0x30, 0, 0, 0));          // bayangan tipis agar menonjol di atas lirik
            using (var sp = RoundRect(new RectangleF(rc.X, rc.Y + 1.5f * s, rc.Width, rc.Height), rc.Height / 2f)) g.FillPath(sh, sp);
            using var br = new SolidBrush(Color.FromArgb(0xFA, 255, 255, 255));
            g.FillPath(br, p);
        }

        var ink = Color.FromArgb(0xFF, 0x12, 0x12, 0x16);
        float[] hs = { 0.40f, 0.85f, 1f, 0.70f, 0.42f };                              // ikon: lima batang gelombang
        float bw = 2.2f * s, gap = 2.6f * s, ih = 15 * s;
        float ix = rc.X + 14 * s, icy = rc.Y + rc.Height / 2f;
        using (var pen = new Pen(ink, bw) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            for (int i = 0; i < 5; i++)
            {
                float x = ix + i * (bw + gap) + bw / 2, h = Math.Max(bw, ih * hs[i]);
                g.DrawLine(pen, x, icy - (h - bw) / 2, x, icy + (h - bw) / 2);
            }
        float tx = ix + 5 * bw + 4 * gap + 9 * s;
        using var tb = new SolidBrush(ink);
        using var sf = new StringFormat(_fmtL) { Trimming = StringTrimming.None, FormatFlags = StringFormatFlags.NoWrap };      // tidak boleh disingkat
        g.DrawString("Sync", Ui.F(14 * s, true), tb, new RectangleF(tx, rc.Y, rc.Right - tx, rc.Height), sf);
    }

    bool OnSync(Point p)
    {
        if (_pageAmt > 0.001f || !_browse || _resync || _lyrAmt <= 0.9f) return false;
        var r = SyncRect();
        float x = (p.X - _mx) / _s, y = (p.Y - _mx) / _s;
        return r.Contains(x, y);
    }

    // Pudarkan `fade` baris piksel teratas & terbawah (kurva smoothstep): alpha 0 di tepi -> penuh di dalam
    static void FadeEdges(Bitmap bmp, int fade, ref byte[]? rowBuf)
    {
        int w = bmp.Width, h = bmp.Height;
        fade = Math.Min(fade, h / 2);
        if (fade <= 0) return;
        if (rowBuf == null || rowBuf.Length != w * 4) rowBuf = new byte[w * 4];
        var row = rowBuf;

        var bd = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadWrite, PixelFormat.Format32bppPArgb);
        try
        {
            for (int i = 0; i < fade; i++)
            {
                float tt = (i + 0.5f) / fade;
                int fi = (int)(tt * tt * (3f - 2f * tt) * 256f);
                ScaleRow(bd, i, fi, row);
                ScaleRow(bd, h - 1 - i, fi, row);
            }
        }
        finally { bmp.UnlockBits(bd); }
    }

    static void ScaleRow(BitmapData bd, int y, int fi, byte[] row)
    {
        IntPtr ptr = bd.Scan0 + y * bd.Stride;
        Marshal.Copy(ptr, row, 0, row.Length);
        for (int x = 0; x < row.Length; x++) row[x] = (byte)((row[x] * fi) >> 8);   // PArgb: semua kanal ikut diskalakan
        Marshal.Copy(row, 0, ptr, row.Length);
    }

    // Warna dasar slider (progress & volume); berubah halus ke warna album saat hover / drag
    static readonly Color SliderBase = Color.FromArgb(0xEC, 255, 255, 255);

    static Color Lerp(Color a, Color b, float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return Color.FromArgb((int)(a.A + (b.A - a.A) * t), (int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
    }

    void DrawProgress(Graphics g, float s)
    {
        float lx = Pad * s, inner = (W - 2 * Pad) * s;
        var pos = DisplayPosition();
        float baseH = Math.Max(3f, 4 * s);
        float ph = baseH + 2 * s * _progH;                 // menebal saat hover / drag
        float py = ProgY * s + (baseH - ph) / 2;

        using (var tp = RoundRect(new RectangleF(lx, py, inner, ph), ph / 2))
            g.FillPath(_track, tp);

        float fw = _dur > TimeSpan.Zero ? (float)(inner * Math.Clamp(pos / _dur, 0.0, 1.0)) : 0;
        if (fw >= ph)
        {
            _hoverBr.Color = Lerp(SliderBase, _accent, _progH);      // putih -> warna album saat hover / drag
            using var fp = RoundRect(new RectangleF(lx, py, fw, ph), ph / 2);
            g.FillPath(_hoverBr, fp);
        }

        if (_progH > 0.02f && _dur > TimeSpan.Zero)        // titik geser mengikuti posisi
        {
            float r = 6.5f * s * _progH, cx = lx + fw, cy = py + ph / 2;
            g.FillEllipse(_white, cx - r, cy - r, r * 2, r * 2);
        }

        var tb = _scrub ? _white : _dim;
        float ty = ProgY * s + baseH + 6 * s;
        g.DrawString(Fmt(pos), _fTime!, tb, new RectangleF(lx, ty, inner / 2, 16 * s), _fmtL);
        if (_dur > TimeSpan.Zero)
            g.DrawString(Fmt(_dur), _fTime!, _dim, new RectangleF(lx + inner / 2, ty, inner / 2, 16 * s), _fmtR);
    }

    // Baris di bawah slider: Lirik | sebelumnya / putar-jeda (kotak berwarna aksen) / berikutnya | (logo sumber); plus tombol X
    void DrawControls(Graphics g, float s)
    {
        float cy = CtlCy * s;
        bool playing = _info?.IsPlaying == true;

        // sebelumnya / berikutnya: ikon putih, sorotan bulat saat hover
        for (int i = 0; i < 3; i += 2)
        {
            float hv = _cH[i], pr = _cP[i];
            float cx = (i == 0 ? PrevCx : NextCx) * s;
            if (hv > 0.01f)
            {
                _hoverBr.Color = Color.FromArgb(Math.Min(0x70, (int)(0x22 * hv + 0x30 * pr)), 255, 255, 255);
                float d = PrevW * s * (1f - 0.08f * pr);
                g.FillEllipse(_hoverBr, cx - d / 2, cy - d / 2, d, d);
            }
            var c = Color.FromArgb(Math.Min(255, (int)(0xD0 + 0x2F * hv)), 255, 255, 255);
            _ctlBr.Color = c;
            _ctlPen!.Color = c;
            DrawGlyph(g, i, cx, cy, 1f - 0.12f * pr, playing);
        }

        // putar / jeda: lingkaran berwarna aksen (warna album), ikon berwarna kartu; tetap di tengah
        {
            float hv = _cH[1], pr = _cP[1];
            float k = 1f + 0.05f * hv - 0.10f * pr;
            float cx = GrpCx * s, d = PlayW * s * k;
            g.FillEllipse(_accBr, cx - d / 2, cy - d / 2, d, d);
            using (var gp = new GraphicsPath())                    // sorot putih lembut di tengah tombol
            {
                gp.AddEllipse(cx - d / 2, cy - d / 2, d, d);
                using var pg = new PathGradientBrush(gp)
                {
                    CenterColor = Color.FromArgb((int)(36 + 16 * hv), 255, 255, 255),
                    SurroundColors = new[] { Color.FromArgb(0, 255, 255, 255) },
                    FocusScales = new PointF(0.12f, 0.12f)
                };
                g.FillEllipse(pg, cx - d / 2, cy - d / 2, d, d);
            }
            _ctlBr.Color = _card;
            _ctlPen!.Color = _card;
            DrawGlyph(g, 1, cx, cy, 1f - 0.10f * pr, playing);
        }

        // tombol Lirik: di atas slider, sisi kiri. Tanpa kotak; putih, berubah warna aksen album saat lirik aktif
        {
            float u = s * (1f - 0.08f * _cP[4] + 0.14f * MathF.Sin(MathF.PI * _rip));        // membal saat ditekan
            var ic = Ui.Mix(ToggleBox(g, LyrBtnCx * s, LyrRowCy * s, LyrBtnW, 4, false, s), _accent, _lyrAmt);   // warna ikut animasi
            if (_ripOn && _rip < 1f)                                                          // riak aksen memancar dari ikon
            {
                float rr = (7f + 17f * Motion.EaseOut(_rip)) * s;
                using var rp = new Pen(Color.FromArgb((int)(0x70 * (1f - _rip)), _accent), Math.Max(1.2f, 1.6f * s));
                g.DrawEllipse(rp, LyrBtnCx * s - rr, LyrRowCy * s - rr, rr * 2, rr * 2);
            }
            _ctlPen!.Color = ic;
            _ctlBr.Color = ic;
            DrawLyricsIcon(g, LyrBtnCx * s, LyrRowCy * s, u);
        }
        DrawSource(g, s);
        DrawVolumeRow(g, s);

        // tombol tutup (X) di pojok kanan atas
        {
            float hv = _cH[3], pr = _cP[3];
            float cx = CloseCx * s, cyc = CloseCy * s, r = 5 * s;
            if (hv > 0.01f)
            {
                _hoverBr.Color = Color.FromArgb(Math.Min(0x70, (int)(0x22 * hv + 0x30 * pr)), 255, 255, 255);
                float d = CloseD * s * (1f - 0.08f * pr);
                g.FillEllipse(_hoverBr, cx - d / 2, cyc - d / 2, d, d);
            }
            _ctlPen!.Color = Color.FromArgb(Math.Min(255, (int)(0xB0 + 0x4F * hv)), 255, 255, 255);
            g.DrawLine(_ctlPen, cx - r, cyc - r, cx + r, cyc + r);
            g.DrawLine(_ctlPen, cx - r, cyc + r, cx + r, cyc - r);
        }
    }

    // Pengaturan di popup: tombol ⋯ di kanan atas membuka panel pengaturan untuk halaman yang sedang tampil (cuaca / musik)
    int _cfg, _cfgKind; float _cfgAmt;                   // _cfg: 0 tutup, 1 cuaca, 2 musik; _cfgKind: isi terakhir (dipakai saat memudar keluar)
    const float CfgTop = 46, CfgHead = 40, CfgRowMax = 34, CfgRowMin = 22;
    readonly record struct CfgRow(string Label, string? Val, bool On, int Kind);      // Kind: 0 saklar, 1 pilihan, 2 tombol

    static float CfgBtnCx(bool wx) => wx ? W - 22 : W - 58;
    static float CfgBtnCy(bool wx) => wx ? 25 : CloseCy - 2;
    bool CfgWx => _info == null || _pageAmt > 0.5f;

    void ToggleCfg()
    {
        if (_cfg != 0) { _cfg = 0; StartAnim(); return; }
        if (_pick || _edit) return;
        _cfgKind = CfgWx ? 1 : 2; _cfg = _cfgKind;
        StartAnim(); Redraw();
    }
    void CloseCfg() { _cfg = 0; StartAnim(); Redraw(); }

    List<(CfgRow R, Action<int> A)> CfgRows()
    {
        var l = new List<(CfgRow R, Action<int> A)>();
        void Sw(string t, Func<bool> get, Action<bool> set, Action? post = null) =>
            l.Add((new CfgRow(t, null, get(), 0), _ => { set(!get()); Settings.Save(); post?.Invoke(); }));
        void Ch(string t, string v, Action<int> f, Action? post = null) =>
            l.Add((new CfgRow(t, v, false, 1), d => { f(d); Settings.Save(); post?.Invoke(); }));
        if (_cfgKind == 1)
        {
            l.Add((new CfgRow(Tr.T("Kelola wilayah", "Manage regions"), null, false, 2), _ => { _cfg = 0; OpenManager(); }));
            if (WeatherService.AutoSource != "Windows")                                                  // lokasi masih dari perkiraan IP: tawarkan jalan pintas ke pengaturan lokasi Windows
                l.Add((new CfgRow(Tr.T("Aktifkan lokasi akurat (Windows)", "Enable accurate location (Windows)"), null, false, 2), _ => { _cfg = 0; WeatherService.EnableAccurateLocation(); }));
            Sw(Tr.T("Peringatan cuaca buruk", "Severe weather alerts"), () => Settings.WeatherAlerts, v => Settings.WeatherAlerts = v, WeatherService.Notify);
            Sw(Tr.T("Pil cuaca compact", "Compact weather pill"), () => Settings.WeatherPill == 0, v => Settings.WeatherPill = v ? 0 : 1);
            Ch(Tr.T("Satuan suhu", "Temperature unit"), Settings.TempUnit == 1 ? "Fahrenheit" : Settings.TempUnit == 2 ? "Kelvin" : "Celsius",
                d => Settings.TempUnit = (Settings.TempUnit + (d >= 0 ? 1 : 2)) % 3, WeatherService.Notify);
        }
        else
        {
            Sw(Tr.T("Bar lagu compact", "Compact song bar"), () => Settings.CompactBar, v => Settings.CompactBar = v);
            Sw(Tr.T("Spektrum stereo (kiri ke kanan)", "Stereo spectrum (left to right)"), () => Settings.SpectrumMode == 1, v => Settings.SpectrumMode = v ? 1 : 0);
            Sw(Tr.T("Warna aksen cerdas", "Smart accent color"), () => Settings.SmartAccent, v => Settings.SmartAccent = v);
            Sw(Tr.T("Latar gambar cover album", "Album image cover background"), () => Settings.BlurBackground, v => Settings.BlurBackground = v);
            Sw(Tr.T("Klik baris lirik", "Click a lyric line"), () => Settings.ClickLyricSeek, v => Settings.ClickLyricSeek = v);
            Sw(Tr.T("Seek dengan keyboard", "Keyboard seek"), () => Settings.KeyboardSeek, v => Settings.KeyboardSeek = v);
            Ch(Tr.T("Kepekaan gulir lirik", "Lyrics scroll sensitivity"), Settings.ScrollSpeed.ToString(),
                d => Settings.ScrollSpeed = Math.Clamp(Settings.ScrollSpeed + (d >= 0 ? 1 : -1), 1, 10));
            Ch(Tr.T("Langkah seek", "Seek step"), Settings.SeekStepSec + " " + Tr.T("dtk", "s"),
                d => { int st = Settings.SeekStepSec, u = (d >= 0 ? st >= 10 : st > 10) ? 5 : 1; Settings.SeekStepSec = Math.Clamp(st + (d >= 0 ? u : -u), 1, 60); });
        }
        return l;
    }

    // Warna saklar: panel cuaca = warna langit saat ini; panel musik = warna latar / aksen album (jatuh ke warna langit bila aksen nyaris putih / abu)
    Color CfgOnColor()
    {
        Color b = Color.FromArgb(0x3B, 0x82, 0xF6);
        if (WeatherService.Data is { } d)
        {
            var (st, sb) = WeatherArt.Sky(WeatherService.Kind(d.Code), d.IsDay);
            b = Color.FromArgb(255, (st.R + sb.R) / 2, (st.G + sb.G) / 2, (st.B + sb.B) / 2);
        }
        if (_cfgKind == 2 && _accent.GetSaturation() > 0.18f) b = _accent;
        float h = b.GetHue(), sat = Math.Clamp(b.GetSaturation() * 1.3f, 0.5f, 0.9f), l = Math.Clamp(b.GetBrightness() + 0.2f, 0.46f, 0.6f);
        float c = (1f - Math.Abs(2f * l - 1f)) * sat, x = c * (1f - Math.Abs(h / 60f % 2f - 1f)), m = l - c / 2f;
        (float r, float g, float bl) = h < 60 ? (c, x, 0f) : h < 120 ? (x, c, 0f) : h < 180 ? (0f, c, x) : h < 240 ? (0f, x, c) : h < 300 ? (x, 0f, c) : (c, 0f, x);
        return Color.FromArgb(255, (int)((r + m) * 255), (int)((g + m) * 255), (int)((bl + m) * 255));
    }

    void CfgGeom(int n, out float top, out float ph, out float rh)
    {
        float h = _bh / _s - 12f;
        top = Math.Clamp(h - (CfgHead + n * CfgRowMin + 8f), 8f, CfgTop);      // kartu pendek (lirik disembunyikan): panel naik supaya semua baris muat
        float avail = h - top;
        rh = Math.Min(CfgRowMax, Math.Max(CfgRowMin, (avail - CfgHead - 8f) / Math.Max(1, n)));
        ph = Math.Min(avail, CfgHead + n * rh + 8f);
    }

    int CfgHit(float x, float y)
    {
        bool wx = _cfgKind == 1;
        if (Math.Abs(x - CfgBtnCx(wx)) <= 14 && Math.Abs(y - CfgBtnCy(wx)) <= 16) return 90;
        var rows = CfgRows();
        CfgGeom(rows.Count, out float top, out float ph, out float rh);
        if (x >= W - 12 - 40 && x <= W - 12 - 4 && y >= top + 4 && y <= top + CfgHead - 2) return 91;      // tombol tutup panel
        if (x < 12 || x > W - 12 || y < top || y > top + ph) return 99;
        float ry = top + CfgHead;
        if (y >= ry) { int k = (int)((y - ry) / rh); if (k < rows.Count) return 100 + k; }
        return 98;
    }

    void CfgPress(int k)
    {
        var rows = CfgRows();
        if (k < 0 || k >= rows.Count) return;
        var pt = PointToClient(Cursor.Position);
        float x = (pt.X - _mx) / _s;
        int dir = x >= W - 12 - 8 - 52 ? 1 : x >= W - 12 - 8 - 104 ? -1 : 1;                // pilihan: separuh kiri zona nilai = mundur
        rows[k].A(dir);
        StartAnim(); Redraw();
    }

    void DrawCfg(Graphics g)
    {
        float s = _s;
        bool wx = CfgWx, pageOk = _info == null || _pageAmt <= 0.001f || _pageAmt >= 0.999f;
        if (!pageOk || _pick || _edit || _pickAmt > 0.01f) return;
        float e = Motion.Smooth(_cfgAmt);
        var gs = g.Save();
        using (var clip = RoundRect(new RectangleF(_mx, _mx, _bw, _bh), Radius * s)) g.SetClip(clip, CombineMode.Intersect);
        g.TranslateTransform(_mx, _mx);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        // tombol ⋯
        {
            float hv = _cH[90], cx = CfgBtnCx(wx) * s, cy = CfgBtnCy(wx) * s, r = 1.7f * s, gap = 5.6f * s;
            if (hv > 0.01f || e > 0.01f)
                using (var hb = new SolidBrush(Color.FromArgb((int)(Math.Max(hv * 30, e * 40)), 255, 255, 255))) g.FillEllipse(hb, cx - 13 * s, cy - 13 * s, 26 * s, 26 * s);
            using var db = new SolidBrush(Color.FromArgb(Math.Clamp((int)(165 + 90 * Math.Max(hv, e)), 0, 255), 255, 255, 255));
            for (int i = -1; i <= 1; i++) g.FillEllipse(db, cx + i * gap - r, cy - r, 2 * r, 2 * r);
        }
        if (e > 0.01f)
        {
            var rows = CfgRows(); Color onC = CfgOnColor();
            CfgGeom(rows.Count, out float top, out float ph, out float rh);
            float oy = (1f - e) * -8f * s;
            var pr = new RectangleF(12 * s, top * s + oy, (W - 24) * s, ph * s);
            using (var pp = RoundRect(pr, 14 * s))
            {
                using var fb = new SolidBrush(Color.FromArgb((int)(242 * e), 0x0E, 0x11, 0x18)); g.FillPath(fb, pp);
                using var lp = new Pen(Color.FromArgb((int)(34 * e), 255, 255, 255), Math.Max(1f, s)); g.DrawPath(lp, pp);
            }
            {                                                                              // tombol tutup (X) di kanan atas panel
                float xh = _cH[91], cx = (W - 12 - 22) * s, cy = pr.Y + 20 * s, r = 4.5f * s;
                if (xh > 0.01f) using (var hb = new SolidBrush(Color.FromArgb((int)(34 * xh * e), 255, 255, 255))) g.FillEllipse(hb, cx - 13 * s, cy - 13 * s, 26 * s, 26 * s);
                using var xp = new Pen(Color.FromArgb((int)((170 + 85 * xh) * e), 255, 255, 255), Math.Max(1.4f, 1.7f * s)) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                g.DrawLine(xp, cx - r, cy - r, cx + r, cy + r); g.DrawLine(xp, cx - r, cy + r, cx + r, cy - r);
            }
            using var wb = new SolidBrush(Color.FromArgb((int)(255 * e), 255, 255, 255));
            using var dm = new SolidBrush(Color.FromArgb((int)(170 * e), 255, 255, 255));
            g.DrawString(_cfgKind == 1 ? Tr.T("Pengaturan cuaca", "Weather settings") : Tr.T("Pengaturan musik", "Music settings"), Ui.F(15f * s, true), wb,
                new RectangleF(28 * s, pr.Y + 6 * s, (W - 90) * s, 28 * s), _fmtL);
            for (int k = 0; k < rows.Count; k++)
            {
                var (r0, _) = rows[k];
                var rr = new RectangleF(18 * s, pr.Y + (CfgHead + k * rh) * s, (W - 36) * s, rh * s);
                float hv = _cH[100 + k];
                if (hv > 0.01f) using (var hb = new SolidBrush(Color.FromArgb((int)(18 * hv * e), 255, 255, 255))) using (var hp = RoundRect(rr, 8 * s)) g.FillPath(hb, hp);
                g.DrawString(r0.Label, Ui.F(13.5f * s), wb, new RectangleF(rr.X + 10 * s, rr.Y, rr.Width - 120 * s, rr.Height), _fmtL);
                float right = rr.Right - 10 * s, cy = rr.Y + rr.Height / 2f;
                if (r0.Kind == 0)
                {
                    float tw = 34 * s, th = 18 * s;
                    var tr = new RectangleF(right - tw, cy - th / 2f, tw, th);
                    using var tp = RoundRect(tr, th / 2f);
                    using (var tb = new SolidBrush(r0.On ? Color.FromArgb((int)(255 * e), onC) : Color.FromArgb((int)(60 * e), 255, 255, 255))) g.FillPath(tb, tp);
                    float kx = r0.On ? tr.Right - th / 2f : tr.X + th / 2f;
                    using (var kb = new SolidBrush(Color.FromArgb((int)(255 * e), 255, 255, 255))) g.FillEllipse(kb, kx - 7 * s, cy - 7 * s, 14 * s, 14 * s);
                }
                else if (r0.Kind == 1)
                {
                    g.DrawString(r0.Val ?? "", Ui.F(13f * s, true), wb, new RectangleF(right - 96 * s, rr.Y, 80 * s, rr.Height), _fmtC);
                    using var ap = new Pen(Color.FromArgb((int)(190 * e), 255, 255, 255), Math.Max(1.3f, 1.6f * s)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
                    float lx = right - 102 * s, rx = right - 8 * s;
                    g.DrawLines(ap, new[] { new PointF(lx + 3 * s, cy - 4.5f * s), new PointF(lx - 1 * s, cy), new PointF(lx + 3 * s, cy + 4.5f * s) });
                    g.DrawLines(ap, new[] { new PointF(rx - 3 * s, cy - 4.5f * s), new PointF(rx + 1 * s, cy), new PointF(rx - 3 * s, cy + 4.5f * s) });
                }
                else
                {
                    using var ap = new Pen(Color.FromArgb((int)(190 * e), 255, 255, 255), Math.Max(1.3f, 1.6f * s)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
                    g.DrawLines(ap, new[] { new PointF(right - 7 * s, cy - 5 * s), new PointF(right - 2 * s, cy), new PointF(right - 7 * s, cy + 5 * s) });
                }
            }
        }
        g.Restore(gs);
    }

    // Logo Spotify: lingkaran hijau + tiga busur hitam (tebal menurun). Koordinat dalam satuan jari-jari.
    static readonly float[,] SpotifyBands =
    {   // xKiri, yKiri, xKanan, yKanan, puncak, tebal
        { -0.60f, -0.20f, 0.62f, -0.10f, -0.30f, 0.22f },
        { -0.50f,  0.06f, 0.52f,  0.16f, -0.02f, 0.19f },
        { -0.42f,  0.32f, 0.40f,  0.42f,  0.26f, 0.16f },
    };

    // Kotak tombol toggle (Lirik / Volume): kotak aksen saat aktif, sorotan saat hover. Mengembalikan warna ikon.
    // Tombol toggle tanpa kotak / padding: hanya ikon. Aktif = warna aksen album; nonaktif = putih (lebih terang saat hover).
    Color ToggleBox(Graphics g, float cx, float cy, float wDip, int idx, bool on, float s)
    {
        if (on) return _accent;
        float hv = _cH[idx];
        return Color.FromArgb(Math.Min(255, (int)(0xB8 + 0x47 * hv)), 255, 255, 255);
    }

    // Ikon Lirik: tiga garis teks di kiri + not musik (kepala bulat, tiang, bendera). Koordinat asli 512x512, diskalakan ke u.
    void DrawLyricsIcon(Graphics g, float cx, float cy, float u)
    {
        float k = 17f * u / 395f;
        float X(float x) => cx + (x - 257f) * k;
        float Y(float y) => cy + (y - 267f) * k;

        using var pen = new Pen(_ctlPen!.Color, 44f * k) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        g.DrawLine(pen, X(72), Y(92), X(268), Y(92));
        g.DrawLine(pen, X(72), Y(155), X(268), Y(155));
        g.DrawLine(pen, X(72), Y(214), X(164), Y(214));
        g.DrawLine(pen, X(338), Y(92), X(338), Y(380));                         // tiang not
        g.DrawBezier(pen, X(338), Y(92), X(395), Y(92), X(447), Y(135), X(447), Y(192));   // bendera
        g.FillEllipse(_ctlBr, X(278) - 82 * k, Y(383) - 82 * k, 164 * k, 164 * k);          // kepala not
    }

    // Ikon speaker: badan + 0 / 1 / 2 gelombang sesuai level; level 0 (atau mute) = tanda silang
    void DrawVolumeIcon(Graphics g, float cx, float cy, float u, float level)
    {
        float bx = cx - 2.5f * u;                                  // badan + gelombang dipusatkan bersama
        Poly(g, new PointF(bx - 6f * u, cy - 2.6f * u), new PointF(bx - 2.6f * u, cy - 2.6f * u),
                new PointF(bx + 1.6f * u, cy - 6.2f * u), new PointF(bx + 1.6f * u, cy + 6.2f * u),
                new PointF(bx - 2.6f * u, cy + 2.6f * u), new PointF(bx - 6f * u, cy + 2.6f * u));

        if (level <= 0.001f)
        {
            g.DrawLine(_ctlPen!, bx + 4.6f * u, cy - 3f * u, bx + 9.6f * u, cy + 3f * u);
            g.DrawLine(_ctlPen!, bx + 4.6f * u, cy + 3f * u, bx + 9.6f * u, cy - 3f * u);
            return;
        }

        float r1 = 4f * u;
        g.DrawArc(_ctlPen!, bx + 1.6f * u - r1 + 1.2f * u, cy - r1, 2 * r1, 2 * r1, -50, 100);
        if (level > 0.4f)
        {
            float r2 = 7.6f * u;
            g.DrawArc(_ctlPen!, bx + 1.6f * u - r2 + 1.2f * u, cy - r2, 2 * r2, 2 * r2, -50, 100);
        }
    }

    // Volume (kiri tombol playback): [speaker = mute] -----o---
    void DrawVolumeRow(Graphics g, float s)
    {
        float cy = VolCy * s;

        {
            float hv = _cH[7], pr = _cP[7];
            float cx = VolMuteCx * s;
            if (hv > 0.01f)
            {
                _hoverBr.Color = Color.FromArgb(Math.Min(0x70, (int)(0x22 * hv + 0x30 * pr)), 255, 255, 255);
                float d = 22 * s * (1f - 0.08f * pr);
                g.FillEllipse(_hoverBr, cx - d / 2, cy - d / 2, d, d);
            }
            var c = Color.FromArgb(Math.Min(255, (int)(0xB8 + 0x47 * hv)), 255, 255, 255);
            _ctlBr.Color = c;
            _ctlPen!.Color = c;
            DrawVolumeIcon(g, cx, cy, s * 0.8f * (1f - 0.12f * pr), _volMuted ? 0f : _volLevel);
        }

        float lx = VolX0 * s, inner = (VolX1 - VolX0) * s;
        float baseH = Math.Max(3f, 4 * s);
        float ph = baseH + 2 * s * _volH;
        float py = cy - ph / 2;
        float shown = _volMuted ? 0f : _volLevel;

        using (var tp = RoundRect(new RectangleF(lx, py, inner, ph), ph / 2))
            g.FillPath(_track, tp);

        float fw = inner * shown;
        if (fw > 0.5f)
        {
            _hoverBr.Color = Lerp(SliderBase, _accent, _volH);       // putih -> warna album saat hover / drag
            using var fp = RoundRect(new RectangleF(lx, py, Math.Max(fw, ph), ph), ph / 2);
            g.FillPath(_hoverBr, fp);
        }
        if (_volH > 0.02f)
        {
            float r = 6f * s * _volH, tx = lx + fw;
            g.FillEllipse(_white, tx - r, cy - r, r * 2, r * 2);
        }
    }

    // Layanan musik: dari AUMID aplikasi; untuk browser / PWA dari judul jendela browser (mis. "... - YouTube Music")
    string DetectService(MediaInfo info)
    {
        string id = info.SourceApp ?? "";
        string low = id.ToLowerInvariant();
        if (low.Contains("spotify")) return "Spotify";
        if (low.Contains("soundcloud")) return "SoundCloud";
        if (low.Contains("applemusic") || low.Contains("itunes")) return "Apple Music";
        if (low.Contains("youtubemusic")) return "YouTube Music";

        string svc = "";
        if (AppLauncher.IsBrowserSource(id))
        {
            svc = AppLauncher.DetectWebService(info.Title);
            if (svc.Length == 0 && (info.Artist ?? "").EndsWith(" - Topic", StringComparison.OrdinalIgnoreCase)) svc = "YouTube Music";
            if (svc.Length == 0 && _lastSvcApp == id) svc = _lastSvc;     // tab sedang tidak aktif: pakai deteksi sebelumnya
        }
        _lastSvcApp = id;
        _lastSvc = svc;
        return svc;
    }

    static void DrawServiceLogo(Graphics g, string key, float cx, float cy, float d)
    {
        switch (key)
        {
            case "YouTube Music": DrawYtMusicLogo(g, cx, cy, d); break;
            case "YouTube": DrawYouTubeLogo(g, cx, cy, d); break;
            case "SoundCloud": DrawSoundCloudLogo(g, cx, cy, d); break;
            case "Apple Music": DrawAppleMusicLogo(g, cx, cy, d); break;
            default: DrawSpotifyLogo(g, cx, cy, d); break;
        }
    }

    // YouTube Music: lingkaran merah, cincin putih tipis, segitiga putih
    static void DrawYtMusicLogo(Graphics g, float cx, float cy, float d)
    {
        float r = d / 2;
        using var red = new SolidBrush(Color.FromArgb(0xFF, 0x00, 0x00));
        using var white = new SolidBrush(Color.White);
        g.FillEllipse(red, cx - r, cy - r, d, d);
        float rr = r * 0.66f;
        using (var pen = new Pen(Color.White, Math.Max(1f, d * 0.065f)))
            g.DrawEllipse(pen, cx - rr, cy - rr, rr * 2, rr * 2);
        g.FillPolygon(white, new[]
        {
            new PointF(cx - 0.16f * r, cy - 0.32f * r),
            new PointF(cx - 0.16f * r, cy + 0.32f * r),
            new PointF(cx + 0.36f * r, cy)
        });
    }

    // YouTube: kotak merah membulat + segitiga putih
    static void DrawYouTubeLogo(Graphics g, float cx, float cy, float d)
    {
        float w = d, h = d * 0.72f;
        using var red = new SolidBrush(Color.FromArgb(0xFF, 0x00, 0x00));
        using var white = new SolidBrush(Color.White);
        using (var p = RoundRect(new RectangleF(cx - w / 2, cy - h / 2, w, h), h * 0.28f))
            g.FillPath(red, p);
        g.FillPolygon(white, new[]
        {
            new PointF(cx - 0.12f * w, cy - 0.20f * h),
            new PointF(cx - 0.12f * w, cy + 0.20f * h),
            new PointF(cx + 0.18f * w, cy)
        });
    }

    // SoundCloud: lingkaran oranye, awan putih + batang gelombang di kiri
    static void DrawSoundCloudLogo(Graphics g, float cx, float cy, float d)
    {
        float r = d / 2;
        using var orange = new SolidBrush(Color.FromArgb(0xFF, 0x55, 0x00));
        using var white = new SolidBrush(Color.White);
        g.FillEllipse(orange, cx - r, cy - r, d, d);

        using (var pen = new Pen(Color.White, Math.Max(1f, r * 0.09f)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            float[] xs = { -0.60f, -0.46f, -0.32f }, hs = { 0.20f, 0.34f, 0.28f };
            for (int i = 0; i < 3; i++)
                g.DrawLine(pen, cx + xs[i] * r, cy + 0.26f * r - hs[i] * r, cx + xs[i] * r, cy + 0.26f * r);
        }
        g.FillEllipse(white, cx - 0.22f * r, cy - 0.10f * r, 0.50f * r, 0.50f * r);   // awan: tiga bulatan + dasar
        g.FillEllipse(white, cx + 0.02f * r, cy - 0.34f * r, 0.56f * r, 0.56f * r);
        g.FillEllipse(white, cx + 0.30f * r, cy - 0.06f * r, 0.42f * r, 0.42f * r);
        g.FillRectangle(white, cx - 0.01f * r, cy + 0.12f * r, 0.72f * r, 0.28f * r);
    }

    // Apple Music: kotak membulat gradasi merah-merah muda + not musik putih
    static void DrawAppleMusicLogo(Graphics g, float cx, float cy, float d)
    {
        float x = cx - d / 2, y = cy - d / 2;
        using (var p = RoundRect(new RectangleF(x, y, d, d), d * 0.24f))
        using (var br = new LinearGradientBrush(new RectangleF(x, y, d, d), Color.FromArgb(0xFB, 0x5C, 0x74), Color.FromArgb(0xFA, 0x23, 0x3B), 90f))
            g.FillPath(br, p);

        using var pen = new Pen(Color.White, Math.Max(1.2f, d * 0.075f)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        using var white = new SolidBrush(Color.White);
        float sx = cx + 0.14f * d;                                                  // tiang
        g.DrawLine(pen, sx, cy - 0.26f * d, sx, cy + 0.16f * d);
        g.DrawBezier(pen, sx, cy - 0.26f * d, sx + 0.14f * d, cy - 0.24f * d, sx + 0.14f * d, cy - 0.10f * d, sx + 0.14f * d, cy - 0.06f * d);   // bendera
        g.FillEllipse(white, sx - 0.24f * d, cy + 0.08f * d, 0.24f * d, 0.20f * d);   // kepala not
    }

    static void DrawSpotifyLogo(Graphics g, float cx, float cy, float d)
    {
        float r = d / 2;
        using (var gb = new SolidBrush(Color.FromArgb(0x1E, 0xD7, 0x60)))
            g.FillEllipse(gb, cx - r, cy - r, d, d);

        for (int i = 0; i < 3; i++)
        {
            float xl = SpotifyBands[i, 0], yl = SpotifyBands[i, 1], xr = SpotifyBands[i, 2], yr = SpotifyBands[i, 3];
            float yc = (4 * SpotifyBands[i, 4] - (yl + yr) / 2) / 3f;          // titik kontrol agar puncak busur tepat
            using var pen = new Pen(Color.FromArgb(0x12, 0x12, 0x12), SpotifyBands[i, 5] * r)
            { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawBezier(pen, cx + xl * r, cy + yl * r, cx + xl * 0.35f * r, cy + yc * r,
                              cx + xr * 0.35f * r, cy + yc * r, cx + xr * r, cy + yr * r);
        }
    }

    void DrawGlyph(Graphics g, int kind, float cx, float cy, float scale, bool playing)
    {
        float u = _s * scale;
        switch (kind)
        {
            case 0: // sebelumnya  |<
                FillBar(g, cx - 6.2f * u, cy - 5 * u, 1.9f * u, 10 * u);
                Poly(g, new PointF(cx + 5.8f * u, cy - 5.2f * u), new PointF(cx + 5.8f * u, cy + 5.2f * u),
                        new PointF(cx - 3f * u, cy));
                break;
            case 2: // berikutnya  >|
                FillBar(g, cx + 4.3f * u, cy - 5 * u, 1.9f * u, 10 * u);
                Poly(g, new PointF(cx - 5.8f * u, cy - 5.2f * u), new PointF(cx - 5.8f * u, cy + 5.2f * u),
                        new PointF(cx + 3f * u, cy));
                break;
            default: // jeda / putar
                if (playing)
                {
                    FillBar(g, cx - 5f * u, cy - 5.5f * u, 3.4f * u, 11 * u);
                    FillBar(g, cx + 1.6f * u, cy - 5.5f * u, 3.4f * u, 11 * u);
                }
                else
                {
                    Poly(g, new PointF(cx - 4f * u, cy - 6f * u), new PointF(cx - 4f * u, cy + 6f * u),
                            new PointF(cx + 6.2f * u, cy));
                }
                break;
        }
    }

    void FillBar(Graphics g, float x, float y, float w, float h)
    {
        using var p = RoundRect(new RectangleF(x, y, w, h), Math.Min(w, h) / 2);
        g.FillPath(_ctlBr, p);
    }

    void Poly(Graphics g, params PointF[] pts)
    {
        g.FillPolygon(_ctlBr, pts);
        g.DrawPolygon(_ctlPen!, pts);   // outline bergabung bulat -> sudut lembut
    }

    // 0 = sebelumnya, 1 = putar/jeda, 2 = berikutnya, 3 = tutup, 4 = Lirik, 5 = sumber (logo / nama app),
    // 7 = mute (ikon speaker di kiri playback); -1 = tidak ada
    int HitCtl(Point p)
    {
        float s = _s;
        float x = (p.X - _mx) / s, y = (p.Y - _mx) / s;
        const float T = 22f;                                                                       // target klik minimal 44 px
        if (_cfg != 0 && _cfgAmt > 0.5f) return CfgHit(x, y);                                       // panel pengaturan terbuka: modal
        if (_pageAmt > 0.001f || _info == null)                                                     // halaman cuaca: hanya nama wilayah (klik = ganti)
        {
            if (_pageAmt < 0.999f) return -1;
            if (_edit)
            {
                for (int i = 0; i < _sug.Count; i++) { float ry = PkTop + 82 + i * 24; if (y >= ry && y < ry + 24 && x >= 20 && x <= W - 20) return 50 + i; }
                return EdSave.Contains(x, y) ? 41 : EdCancel.Contains(x, y) ? 42 : -1;
            }
            if (_pick)                                                                                   // layar Kelola wilayah
            {
                if (x >= 8 && x <= 56 && y >= 8 && y <= 46) return 60;
                var pl = Settings.PlaceList();
                if (x >= 20 && x <= W - 20 && y >= 52 && y <= 86) return 40;
                for (int i = 0; i <= pl.Count; i++)
                {
                    float cy0 = 98 + i * 60 - _mgScr;
                    if (y < 92 || y < cy0 || y >= cy0 + 54 || x < 20 || x > W - 20) continue;
                    if (i > 0 && x >= W - 50 && Math.Abs(y - (cy0 + 27)) <= 15) return 30 + i - 1;
                    return i == 0 ? 12 : 12 + i;
                }
                return -1;
            }
            if (!_pick && !_edit && Math.Abs(x - CfgBtnCx(true)) <= 14 && Math.Abs(y - CfgBtnCy(true)) <= 16) return 90;      // tombol ⋯
            { int nn = RegionKeys().Count; if (nn >= 2 && y <= 18) for (int i = 0; i < nn && i < 20; i++) if (Math.Abs(x - (W / 2f + (i - (nn - 1) / 2f) * 14f)) <= 7f) return 70 + i; }
            if (x >= 8 && x <= W - 130 && y >= 8 && y <= 42) return 11;
            if (WeatherService.Data is { } wdt)                                                         // tab kartu prakiraan: Per jam / hari
            {
                float ct2 = WxCardTop(wdt);
                y = PageY(p);
                if (y >= ct2 - 6f && y <= ct2 + 34f)
                {
                    if (x >= _t1a && x <= _t1b) return 18;
                    if (x >= _t2a && x <= _t2b) return 19;
                }
            }
            return -1;
        }
        if (Math.Abs(x - CfgBtnCx(false)) <= 12 && Math.Abs(y - CfgBtnCy(false)) <= 16) return 90;           // tombol ⋯
        if (Math.Abs(x - CloseCx) <= 20 && Math.Abs(y - CloseCy) <= 20) return 3;
        if (Math.Abs(x - LyrBtnCx) <= 17 && Math.Abs(y - LyrRowCy) <= LyrRowH / 2 + 2) return 4;   // Lirik (di atas slider)
        if (Math.Abs(x - VolMuteCx) <= 16 && Math.Abs(y - CtlCy) <= T) return 7;                    // mute
        if (Math.Abs(y - CtlCy) > T) return -1;
        float dp = Math.Abs(x - PrevCx), dl = Math.Abs(x - GrpCx), dn = Math.Abs(x - NextCx);       // tombol terdekat, tanpa celah mati
        if (dp <= dl && dp <= dn) { if (dp <= T) return 0; }
        else if (dl <= dn) { if (dl <= T) return 1; }
        else if (dn <= T) return 2;
        if (_srcRect.Width > 0 && _srcRect.Contains(x, y)) return 5;
        return -1;
    }

    // Aksesibilitas: kontrol digambar manual, jadi dibuka ke pembaca layar lewat AccessibleObject
    protected override AccessibleObject CreateAccessibilityInstance() => new PopupAcc(this);

    RectangleF CtlRectPx(int id)
    {
        float s = _s, o = _mx;
        float cx, cy, w, h;
        switch (id)
        {
            case 3: cx = CloseCx; cy = CloseCy; w = 40; h = 40; break;
            case 4: cx = LyrBtnCx; cy = LyrRowCy; w = 34; h = LyrRowH + 4; break;
            case 11: cx = (8 + W - 130) / 2f; cy = 25; w = W - 138; h = 34; break;
            case 18: case 19:
            {
                float ct = WeatherService.Data is { } wd0 ? WxCardTop(wd0) : 0f, a0 = id == 18 ? _t1a : _t2a, b0 = id == 18 ? _t1b : _t2b;
                cx = (a0 + b0) / 2f; cy = ct + 14 - _vScr; w = b0 - a0; h = 28; break;
            }
            case 9: cx = W / 2f - 14; cy = DotsCy; w = 28; h = 24; break;
            case 10: cx = W / 2f + 14; cy = DotsCy; w = 28; h = 24; break;
            case 7: cx = VolMuteCx; cy = CtlCy; w = 32; h = 44; break;
            case 0: cx = PrevCx; cy = CtlCy; w = 44; h = 44; break;
            case 1: cx = GrpCx; cy = CtlCy; w = 44; h = 44; break;
            default: cx = NextCx; cy = CtlCy; w = 44; h = 44; break;
        }
        return new RectangleF(o + (cx - w / 2) * s, o + (cy - h / 2) * s, w * s, h * s);
    }

    sealed class PopupAcc : Control.ControlAccessibleObject
    {
        static readonly int[] Ids = { 3, 4, 9, 10, 7, 0, 1, 2, 11, 18, 19 };
        readonly LyricsPopup _p; readonly CtlAcc[] _k;
        public PopupAcc(LyricsPopup p) : base(p) { _p = p; _k = Array.ConvertAll(Ids, id => new CtlAcc(this, p, id)); }
        public override string? Name { get => _p._info == null ? "IslandBar" : $"{_p._info.Title} - {_p._info.Artist}"; set { } }
        public override AccessibleRole Role => AccessibleRole.Pane;
        public override int GetChildCount() => _k.Length;
        public override AccessibleObject? GetChild(int index) => index >= 0 && index < _k.Length ? _k[index] : null;
        public override AccessibleObject? HitTest(int x, int y)
        {
            int id = _p.HitCtl(_p.PointToClient(new Point(x, y)));
            foreach (var c in _k) if (c.Id == id) return c;
            return base.HitTest(x, y);
        }
    }

    sealed class CtlAcc : AccessibleObject
    {
        readonly PopupAcc _par; readonly LyricsPopup _p; public readonly int Id;
        public CtlAcc(PopupAcc par, LyricsPopup p, int id) { _par = par; _p = p; Id = id; }
        public override AccessibleObject? Parent => _par;
        public override AccessibleRole Role => AccessibleRole.PushButton;
        public override string? Name
        {
            get => Id switch
            {
                0 => "Lagu sebelumnya", 1 => _p._info?.IsPlaying == true ? "Jeda" : "Putar", 2 => "Lagu berikutnya",
                3 => "Tutup pemutar", 4 => "Tampilkan atau sembunyikan lirik", 9 => "Halaman musik", 10 => "Halaman cuaca", 11 => Tr.T("Pilih wilayah cuaca", "Choose weather region"), 18 => Tr.T("Prakiraan 24 jam", "24-hour forecast"), 19 => Tr.T("Prakiraan harian", "Daily forecast"), _ => "Bisukan atau aktifkan suara"
            };
            set { }
        }
        public override string? DefaultAction => "Tekan";
        public override void DoDefaultAction() => _p.BeginInvoke(new Action(() => _p.Press(Id)));
        public override Rectangle Bounds => _p.RectangleToScreen(Rectangle.Round(_p.CtlRectPx(Id)));
    }

    async void Press(int i)
    {
        if (i == 90) { ToggleCfg(); return; }
        if (i == 99 || i == 91) { CloseCfg(); return; }
        if (i == 98) return;
        if (i >= 100 && i < 120) { CfgPress(i - 100); return; }
        if (i == 3)   // X: hentikan musik dan tutup aplikasi pemutarnya
        {
            string? app = _info?.SourceApp, ti = _info?.Title, ar = _info?.Artist, logo = _srcLogo;
            HidePopup();
            try { await _media.StopAsync(); } catch { }
            AppLauncher.CloseApp(app, ti, ar, logo, "YouTube Music");
            return;
        }
        if ((i == 18 || i == 19) && !_pick && !_edit) { SetWxTab(i == 18); StartAnim(); Redraw(); return; }      // tab prakiraan; id 18 / 19 juga dipakai kartu wilayah ke-6 / 7 di menu kelola, jadi harus dicek lebih dulu
        if (i == 11 || i == 12 || (i >= 13 && i < 30) || (i >= 30 && i < 40) || i >= 40 && i <= 42 || i >= 50 && i <= 52 || i == 60 || (i >= 70 && i < 90)) { RegionPress(i); return; }
        if (i == 9) { SetPage(0); return; }
        if (i == 10) { SetPage(1); return; }
        if (i == 4) { ToggleLyrics(); return; }
        if (i == 5) { AppLauncher.Activate(_info?.SourceApp, _info?.Title, _info?.Artist, _srcLogo, "YouTube Music"); HidePopup(); return; }   // masuk ke aplikasi sumber
        if (i == 7) { _vol.ToggleMute(); RefreshVolume(); Redraw(); return; }
        try
        {
            if (i == 0) { Motion.NoteDir(-1); await _media.PreviousAsync(); }
            else if (i == 1) await _media.TogglePlayPauseAsync();
            else { Motion.NoteDir(1); await _media.NextAsync(); }
        }
        catch { }
    }

    // "Spotify.exe" / "Chrome" / "SpotifyAB.SpotifyMusic_xxx!Spotify" -> nama yang enak dibaca
    static string FriendlyApp(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return "";
        int bang = id.LastIndexOf('!');
        if (bang >= 0) id = id[(bang + 1)..];
        if (id.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) id = id[..^4];

        // Browser & PWA (mis. YouTube Music): "Chrome._crx_xxxx", "MSEdge._crx_xxxx", "Brave...", ...
        string low = id.ToLowerInvariant();
        foreach (var (key, label) in new[] { ("chrome", "Chrome"), ("msedge", "Edge"), ("edge", "Edge"), ("brave", "Brave"),
                                             ("opera", "Opera"), ("vivaldi", "Vivaldi"), ("firefox", "Firefox") })
            if (low.StartsWith(key)) return label;

        int dot = id.LastIndexOf('.');
        if (dot >= 0 && dot < id.Length - 1) id = id[(dot + 1)..];
        if (id.Length == 0 || id.Length > 16) return "Aplikasi";   // tetap tampil & bisa diklik
        return id.ToLowerInvariant() switch
        {
            "msedge" => "Edge",
            "zunemusic" => "Media Player",
            _ => char.ToUpperInvariant(id[0]) + id[1..]
        };
    }

    /// <summary>Jumlah baris yang dibutuhkan teks bila dibungkus pada lebar tertentu (min 1, maks max).</summary>
    int CountLines(Graphics g, string text, Font f, float width, int max)
    {
        if (string.IsNullOrEmpty(text)) return 1;
        var sz = g.MeasureString(text, f, new SizeF(width, 10000), _fmtWL);
        return Math.Clamp((int)Math.Round(sz.Height / f.GetHeight(g)), 1, max);
    }

    /// <summary>Tinggi baris lirik j (dibungkus maks 3 baris + celah), di-cache.</summary>
    float LineHeight(int j, Graphics g, float width)
    {
        if (_lineH == null || _lineH.Length != _lines!.Count)
        {
            _lineH = new float[_lines!.Count];
            Array.Fill(_lineH, float.NaN);
        }
        if (float.IsNaN(_lineH[j]))
        {
            float lh = _fLyr!.GetHeight(g);
            var sz = g.MeasureString(Line(_lines[j].Text), _fLyr, new SizeF(width, 10000), _fmtC);
            int n = Math.Clamp((int)Math.Round(sz.Height / lh), 1, 3);
            _lineH[j] = n * lh + 4 * _s;
        }
        return _lineH[j];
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

    void EnsureFonts()
    {
        if (Math.Abs(_fontScale - _s) < 0.001f && _fTitle != null) return;
        _fontScale = _s;
        foreach (var f in new Font?[] { _fTitle, _fArtist, _fLyr, _fLyrU, _fTime, _fSrc }) f?.Dispose();
        _ctlPen?.Dispose();
        _ctlPen = new Pen(Color.White, 1.4f * _s) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };

        string reg = BarForm.PickFont();
        var (semi, semiStyle) = BarForm.PickSemi();

        _fTitle = new Font(semi, 22f * _s, semiStyle, GraphicsUnit.Pixel);   // sebanding dengan cover 88
        _fArtist = new Font(reg, 16f * _s, FontStyle.Regular, GraphicsUnit.Pixel);
        _fLyr = new Font(semi, 17 * _s, semiStyle, GraphicsUnit.Pixel);
        _fLyrU = new Font(semi, 17 * _s, semiStyle | FontStyle.Underline, GraphicsUnit.Pixel);
        _fTime = new Font(reg, 11.5f * _s, FontStyle.Regular, GraphicsUnit.Pixel);
        _fSrc = new Font(reg, 12.5f * _s, FontStyle.Regular, GraphicsUnit.Pixel);
    }

    static void SetQuality(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;   // huruf lebih tajam
    }

    // Permukaan kedua (dibuat hanya saat animasi buka / tutup)
    bool EnsureScaled()
    {
        if (_canvas2 != null && _canvas2.Width == _w && _canvas2.Height == _h) return true;
        FreeScaled();
        var bi = new BITMAPINFOHEADER
        {
            biSize = (uint)Marshal.SizeOf<BITMAPINFOHEADER>(),
            biWidth = _w,
            biHeight = -_h,
            biPlanes = 1,
            biBitCount = 32
        };
        _memDc2 = CreateCompatibleDC(IntPtr.Zero);
        _dib2 = CreateDIBSection(_memDc2, ref bi, 0, out _bits2, IntPtr.Zero, 0);
        if (_dib2 == IntPtr.Zero) { FreeScaled(); return false; }
        _oldBmp2 = SelectObject(_memDc2, _dib2);
        _canvas2 = new Bitmap(_w, _h, _w * 4, PixelFormat.Format32bppPArgb, _bits2);
        _g2 = Graphics.FromImage(_canvas2);
        _g2.SmoothingMode = SmoothingMode.AntiAlias;
        return true;
    }

    void FreeScaled()
    {
        _g2?.Dispose(); _g2 = null;
        _canvas2?.Dispose(); _canvas2 = null;
        if (_memDc2 != IntPtr.Zero)
        {
            SelectObject(_memDc2, _oldBmp2);
            if (_dib2 != IntPtr.Zero) DeleteObject(_dib2);
            DeleteDC(_memDc2);
        }
        _memDc2 = _dib2 = _oldBmp2 = _bits2 = IntPtr.Zero;
    }

    void EnsureSurface()
    {
        if (_canvas != null && _surfW == _w && _surfH == _h) return;
        FreeSurface();

        var bi = new BITMAPINFOHEADER
        {
            biSize = (uint)Marshal.SizeOf<BITMAPINFOHEADER>(),
            biWidth = _w,
            biHeight = -_h,
            biPlanes = 1,
            biBitCount = 32
        };
        _memDc = CreateCompatibleDC(IntPtr.Zero);
        _dib = CreateDIBSection(_memDc, ref bi, 0, out _bits, IntPtr.Zero, 0);
        _oldBmp = SelectObject(_memDc, _dib);

        _canvas = new Bitmap(_w, _h, _w * 4, PixelFormat.Format32bppPArgb, _bits);
        _g = Graphics.FromImage(_canvas);
        SetQuality(_g);

        _bg = new Bitmap(_w, _h, PixelFormat.Format32bppPArgb);
        _bgG = Graphics.FromImage(_bg);
        SetQuality(_bgG);

        _surfW = _w; _surfH = _h;
        _bgDirty = true;
    }

    void FreeSurface()
    {
        FreeScaled();
        ClearNear(); EndSlide(); _lay.Dispose(); FreeVinyl(); ClearDetail();
        _bgPrev?.Dispose(); _bgPrev = null; _hdr?.Dispose(); _hdr = null; _hdrPrev?.Dispose(); _hdrPrev = null; _coverPrev?.Dispose(); _coverPrev = null; _lyM?.Dispose(); _lyM = null; _lyT?.Dispose(); _lyT = null; _wxPg?.Dispose(); _wxPg = null; _wxPgD = null; _wxPg2?.Dispose(); _wxPg2 = null; _wxPg2D = null; _wxSnap?.Dispose(); _wxSnap = null; _wxSnapOf = null; _wxBlur?.Dispose(); _wxBlur = null;
        _lyrG?.Dispose(); _lyrG = null;
        _lyrBmp?.Dispose(); _lyrBmp = null;
        _g?.Dispose(); _g = null;
        _bgG?.Dispose(); _bgG = null;
        _canvas?.Dispose(); _canvas = null;
        _bg?.Dispose(); _bg = null;
        if (_memDc != IntPtr.Zero)
        {
            SelectObject(_memDc, _oldBmp);
            if (_dib != IntPtr.Zero) DeleteObject(_dib);
            DeleteDC(_memDc);
        }
        _memDc = _dib = _oldBmp = _bits = IntPtr.Zero;
        _surfW = _surfH = 0;
    }

    void Push()
    {
        if (_memDc == IntPtr.Zero) return;
        var dst = new POINT { X = _x, Y = _y + (int)_yOff };
        var size = new SIZE { cx = _w, cy = _h };
        var src = new POINT();
        var bf = new BLENDFUNCTION { BlendOp = 0, BlendFlags = 0, SourceConstantAlpha = _alpha, AlphaFormat = 1 };
        IntPtr dc = _memDc;

        if (Math.Abs(_scale - 1f) > 0.003f && EnsureScaled())     // buka / tutup: kartu berskala dengan pivot tengah-bawah
        {
            var g2 = _g2!;
            g2.CompositingMode = CompositingMode.SourceCopy;
            g2.Clear(Color.Transparent);
            float dw = _w * _scale, dh = _h * _scale;
            g2.InterpolationMode = InterpolationMode.HighQualityBilinear;
            g2.DrawImage(_canvas!, new RectangleF((_w - dw) / 2f, _h - dh, dw, dh), new RectangleF(0, 0, _w, _h), GraphicsUnit.Pixel);
            dc = _memDc2;
        }
        UpdateLayeredWindow(Handle, IntPtr.Zero, ref dst, ref size, dc, ref src, 0, ref bf, 2 /* ULW_ALPHA */);
    }

    //  Mouse: tetap terbuka saat kursor di popup, klik progres = seek
    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _pickT.Stop(); RegisterArrows(); PointerEntered?.Invoke(); }
    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        UnregisterArrows();
        if (_lyrHover != -1) { _lyrHover = -1; Redraw(); }
        if (_progHot && !_scrub) { _progHot = false; StartAnim(); }
        if (_volHot && !_volDrag) { _volHot = false; StartAnim(); }
        if (_cHot != -1 && _cDown == -1) { _cHot = -1; StartAnim(); }
        if (_pick && !_edit) _pickT.Start();
        PointerLeft?.Invoke();
    }

    bool OnProgress(Point p)
    {
        float s = _s;
        if (_pageAmt > 0.001f) return false;
        float x = p.X - _mx, y = p.Y - _mx;
        return _dur > TimeSpan.Zero && x >= Pad * s - 4 * s && x <= (W - Pad) * s + 4 * s
               && y >= ProgY * s - 10 * s && y <= ProgY * s + 14 * s;
    }

    // Mulai drag: titik & progres langsung mengikuti kursor; seek dikirim saat tombol dilepas
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        if (OnSync(e.Location)) { _resync = true; StartAnim(); return; }
        int c = HitCtl(e.Location);
        if (c == 18 || c == 19 || c == 9 || c == 10) { _cDown = -1; Press(c); return; }                    // tab prakiraan: berpindah saat ditekan, tanpa menunggu tombol dilepas
        if (OnHrChart(e.Location)) { _hrDownX = e.X; _hrDownScr = _hrScrT; _hrDragging = false; _swipeX = int.MinValue; return; }   // grafik 24 jam: seret = gulir (bukan pindah halaman)
        if (_pick && !_edit && _pageAmt > 0.999f) { _mgDownY = e.Y; _mgDownScr = _mgScrT; _mgDragging = false; }      // awal seret-gulir daftar wilayah
        if (c >= 0) { _cDown = c; StartAnim(); return; }
        if (_pick && !_edit && e.Y > _mx + 92 * _s && MgMaxScroll() > 0.5f) return;                        // celah antar kartu: bisa dipakai menyeret
        if (_pick && !_edit) { _pick = false; _pickT.Stop(); StartAnim(); Redraw(); return; }      // klik area kosong: tutup menu wilayah
        if (OnVolSlider(e.Location)) { _volDrag = true; VolTo(e.X); StartAnim(); return; }
        int ln = LineAt(e.Location);
        if (ln >= 0) { _lyrDown = ln; _swipeX = e.X; _swipeY = e.Y; return; }          // di area lirik: klik = seek, geser = pindah halaman
        if (!OnProgress(e.Location)) { _swipeX = e.X; _swipeY = e.Y; return; }
        _scrub = true;
        ScrubTo(e.X);
        StartAnim();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_hrDownX != int.MinValue && (e.Button & MouseButtons.Left) != 0)
        {
            int dxh = e.X - _hrDownX;
            if (!_hrDragging && Math.Abs(dxh) > 4 * _s) _hrDragging = true;
            if (_hrDragging && WxD() is { } hd)
            {
                _hrScrT = Math.Clamp(_hrDownScr - dxh / _s, 0f, HrMax(hd)); _hrScr = _hrScrT;
                StartAnim(); Redraw();
                return;
            }
        }
        if (_mgDownY != int.MinValue && (e.Button & MouseButtons.Left) != 0 && _pick)
        {
            int dyy = e.Y - _mgDownY;
            if (!_mgDragging && Math.Abs(dyy) > 6 * _s && MgMaxScroll() > 0.5f) { _mgDragging = true; _cDown = -1; }
            if (_mgDragging) { _mgScrT = Math.Clamp(_mgDownScr - dyy / _s, 0f, MgMaxScroll()); StartAnim(); Redraw(); return; }
        }
        int c = (_scrub || _volDrag) ? -1 : HitCtl(e.Location);
        if (c != _cHot) { _cHot = c; StartAnim(); }
        bool on = OnProgress(e.Location);
        bool vo = OnVolSlider(e.Location);
        Cursor = (on || _scrub || (c >= 0 && c != 98) || vo || _volDrag || OnSync(e.Location) || (!_scrub && LineAt(e.Location) >= 0)) ? Cursors.Hand : Cursors.Default;
        if (_scrub) ScrubTo(e.X);                      // mouse di-capture: tetap mengikuti walau kursor keluar jendela
        if (_volDrag) VolTo(e.X);
        int hl = (_scrub || _volDrag || c >= 0 || OnSync(e.Location)) ? -1 : LineAt(e.Location);
        if (hl != _lyrHover) { _lyrHover = hl; Redraw(); }
        if (on != _progHot) { _progHot = on; StartAnim(); }
        if (vo != _volHot) { _volHot = vo; StartAnim(); }
    }

    void ScrubTo(int x)
    {
        _scrubRatio = Math.Clamp((x - _mx - Pad * _s) / ((W - 2 * Pad) * _s), 0.0, 1.0);
        SetLyricIdx(FindIdx(DisplayPosition()));       // lirik ikut berpindah saat drag
        Redraw();
    }

    protected override async void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (_hrDownX != int.MinValue)
        {
            _hrDownX = int.MinValue;
            if (_hrDragging) { _hrDragging = false; _cDown = -1; _swipeX = int.MinValue; StartAnim(); return; }
        }
        if (_mgDownY != int.MinValue)
        {
            _mgDownY = int.MinValue;
            if (_mgDragging) { _mgDragging = false; _cDown = -1; _swipeX = int.MinValue; StartAnim(); return; }      // habis menyeret: bukan klik
        }
        if (_volDrag)
        {
            if (e.Button == MouseButtons.Left) { VolTo(e.X); _volDrag = false; _volHot = OnVolSlider(e.Location); StartAnim(); }
            return;
        }
        if (_lyrDown >= 0)
        {
            int j = _lyrDown;
            _lyrDown = -1;
            int ldx = e.X - _swipeX, ldy = e.Y - _swipeY; _swipeX = int.MinValue;
            if (e.Button != MouseButtons.Left) return;
            if (Math.Abs(ldx) > 56 * _s && Math.Abs(ldx) > 1.6f * Math.Abs(ldy)) { SetPage(ldx < 0 ? 1 : 0); return; }     // geser mendatar: pindah halaman, bukan seek
            if (LineAt(e.Location) == j) SeekToLine(j);
            return;
        }
        if (_cDown >= 0)
        {
            int pressed = _cDown;
            _cDown = -1;
            StartAnim();
            if (e.Button == MouseButtons.Left && HitCtl(e.Location) == pressed) Press(pressed);
            return;
        }
        if (_swipeX != int.MinValue && e.Button == MouseButtons.Left)
        {
            _swipeX = int.MinValue;                                           // wilayah cuaca hanya berpindah lewat gulir mendatar / titik, bukan seret mouse
            return;
        }
        if (!_scrub || e.Button != MouseButtons.Left) return;

        ScrubTo(e.X);
        _scrub = false;
        var target = TimeSpan.FromSeconds(_dur.TotalSeconds * _scrubRatio);
        long now = Motion.Now;
        _syncPos = target;                             // umpan balik instan
        _syncTick = now;
        _holdSyncUntil = now + 1500;                   // jangan tertimpa posisi lama dari Windows
        SetLyricIdx(FindIdx(target));
        _progHot = OnProgress(e.Location);
        StartAnim();
        Redraw();
        try { await _media.SeekAsync(target); } catch { }
    }

    // Klik baris lirik & seek keyboard
    // Indeks baris lirik di bawah kursor (berdasar posisi baris pada frame terakhir), -1 bila tidak ada
    int LineAt(Point p)
    {
        if (_pageAmt > 0.001f || !Settings.ClickLyricSeek || !_showLyrics || _lines is not { Count: > 0 }) return -1;
        float x = p.X - _mx, y = p.Y - _mx;
        float top = (LyrTop - LyrExtraTop * _lyrAmt) * _s, bot = top + (LyrH + (LyrExtraTop + LyrExtraBot) * _lyrAmt) * _s;
        if (x < 0 || x > _bw || y < top || y > bot) return -1;
        int best = -1; float bd = float.MaxValue;
        for (int i = 0; i < _hitN; i++)
        {
            float d = Math.Abs(y - _hitY[i]);
            if (d <= _hitH[i] / 2 && d < bd) { bd = d; best = _hitJ[i]; }
        }
        return best;
    }

    void SeekToLine(int j)
    {
        if (_lines == null || j < 0 || j >= _lines.Count) return;
        // +15 ms agar posisi jatuh tepat di dalam baris itu (setelah dikurangi lead & offset)
        _browse = false;
        SeekTo(_lines[j].Time - TimeSpan.FromMilliseconds(LeadMs + _offsetMs) + TimeSpan.FromMilliseconds(15));
    }

    void SeekBy(int dir) => SeekTo(DisplayPosition() + TimeSpan.FromSeconds(dir * Settings.SeekStepSec));

    async void SeekTo(TimeSpan target)
    {
        if (target < TimeSpan.Zero) target = TimeSpan.Zero;
        if (_dur > TimeSpan.Zero && target > _dur) target = _dur;
        long now = Motion.Now;
        _syncPos = target;                             // umpan balik instan
        _syncTick = now;
        _holdSyncUntil = now + 1500;                   // jangan tertimpa posisi lama dari Windows
        SetLyricIdx(FindIdx(target));
        StartAnim();
        Redraw();
        try { await _media.SeekAsync(target); } catch { }
    }

    void RegisterArrows()
    {
        if (_hkOn || _edit || !Settings.KeyboardSeek || !IsHandleCreated) return;
        bool a = RegisterHotKey(Handle, HkLeft, 0, 0x25 /* VK_LEFT */);
        bool b = RegisterHotKey(Handle, HkRight, 0, 0x27 /* VK_RIGHT */);
        _hkOn = a || b;
    }

    void UnregisterArrows()
    {
        if (!_hkOn) return;
        _hkOn = false;
        if (!IsHandleCreated) return;
        UnregisterHotKey(Handle, HkLeft);
        UnregisterHotKey(Handle, HkRight);
    }

    void BeginTransition()
    {
        if (_bg == null) return;
        int w = _bg.Width, h = _bg.Height;
        if (_bgPrev == null || _bgPrev.Width != w || _bgPrev.Height != h)
        {
            _bgPrev?.Dispose();
            _bgPrev = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
        }
        using (var pg = Graphics.FromImage(_bgPrev))
        {
            pg.CompositingMode = CompositingMode.SourceCopy;
            pg.DrawImage(_bg, new Rectangle(0, 0, w, h), 0, 0, w, h, GraphicsUnit.Pixel);
        }
        if (_hdr != null)
        {
            if (_hdrPrev == null || _hdrPrev.Size != _hdr.Size) { _hdrPrev?.Dispose(); _hdrPrev = new Bitmap(_hdr.Width, _hdr.Height, PixelFormat.Format32bppPArgb); }
            using var hp = Graphics.FromImage(_hdrPrev);
            hp.CompositingMode = CompositingMode.SourceCopy;
            hp.DrawImage(_hdr, 0, 0, _hdr.Width, _hdr.Height);
        }
        _tdir = Motion.PeekDir();
        _trans = true;
        _transT0 = Motion.Now;
        StartAnim();
    }

    // Roda mouse: geser sinkron lirik per 0,1 dtk (+ = lebih awal), diingat selama lagu yang sama
    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (_cfg != 0) return;
        if (_pick && !_edit && _pageAmt > 0.999f) { _mgScrT = Math.Clamp(_mgScrT - e.Delta / 120f * 56f, 0f, MgMaxScroll()); StartAnim(); return; }      // gulir daftar wilayah
        if (_pageAmt > 0.999f && !_pick && !_edit)       // halaman cuaca: gulir ke bawah = kartu detail. Grafik 24 jam hanya bergeser dengan gulir mendatar, seret, atau Shift + roda
        {
            if ((ModifierKeys & Keys.Shift) != 0 && OnHrChart(e.Location) && WxD() is { } hd && HrMax(hd) > 0f)
            {
                _hrScrT = Math.Clamp(_hrScrT - e.Delta / 120f * 120f, 0f, HrMax(hd));
                StartAnim();
            }
            else ScrollPage(e.Delta);
            return;
        }
        if (_pageAmt > 0.001f) return;

        // di atas baris volume / tombol volume: roda mengatur volume (5% per langkah)
        float wx = (e.X - _mx) / _s, wy = (e.Y - _mx) / _s;
        bool overVol = Math.Abs(wy - CtlCy) <= 14 && wx >= VolMuteCx - 12 && wx <= VolX1 + 6;
        if (overVol)
        {
            SetVolume(_vol.Level + (e.Delta > 0 ? 0.05f : -0.05f));
            return;
        }

        // roda mouse di area lirik = gulir lirik (jelajahi baris); tombol "Sinkronkan" mengembalikan ke baris yang sedang diputar
        if (!_showLyrics || _lines is not { Count: > 0 } lines) return;
        float basePos = Math.Max(0f, LyricPos());
        _resync = false;
        if (!_browse) { _browse = true; _viewAbs = basePos; }
        _viewAbs = Math.Clamp(_viewAbs - e.Delta / 120f * 0.05f * Settings.ScrollSpeed, 0f, lines.Count - 1);   // kepekaan dari Pengaturan (1-10; 4 = 0,2 baris per langkah)
        StartAnim();
        Redraw();
        int hl2 = LineAt(PointToClient(Cursor.Position));                    // baris di bawah kursor berubah saat digulir
        if (hl2 != _lyrHover) { _lyrHover = hl2; Redraw(); }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { WeatherService.Changed -= OnWeatherSvc; _sugT.Dispose(); _pickT.Dispose(); }
        if (disposing)
        {
            if (IsHandleCreated) Touchpad.Stop(Handle);
            _tick.Dispose(); _anim.Dispose();
            _vol.Dispose();
            _srcIcon?.Dispose();
            _blurBmp?.Dispose();
            Settings.Changed -= OnSettings;
            UnregisterArrows();
            FreeSurface();
            _coverView?.Dispose();
            foreach (var f in new Font?[] { _fTitle, _fArtist, _fLyr, _fLyrU, _fTime, _fSrc }) f?.Dispose();
            _white.Dispose(); _dim.Dispose(); _lyrBr.Dispose(); _track.Dispose();
            _ctlPen?.Dispose(); _ctlBr.Dispose(); _hoverBr.Dispose(); _accBr.Dispose();
            _shadowBr.Dispose(); _placeholder.Dispose();
            _fmtL.Dispose(); _fmtR.Dispose(); _fmtC.Dispose(); _fmtWL.Dispose();
        }
        base.Dispose(disposing);
    }
}
