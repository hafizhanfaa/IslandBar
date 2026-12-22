using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Windows.Media.Control;
using Windows.Storage.Streams;

namespace IslandBar.Services;

/// <summary>
/// Info lagu untuk UI. <see cref="NewCover"/> hanya terisi saat <see cref="CoverChanged"/> = true;
/// kepemilikan bitmap berpindah ke penerima (UI yang meng-Dispose).
/// </summary>
public record MediaInfo(string Title, string Artist, string Album, TimeSpan Duration, bool IsPlaying,
                        string SourceApp, Color Accent, Bitmap? NewCover, bool CoverChanged);

/// <summary>
/// Membaca & mengontrol media yang sedang diputar di Windows (Spotify, browser, VLC, dll)
/// lewat GlobalSystemMediaTransportControls. Event berbasis push, tanpa polling.
/// </summary>
public class MediaService
{
    GlobalSystemMediaTransportControlsSessionManager? _manager;
    GlobalSystemMediaTransportControlsSession? _session;

    public event Action<MediaInfo?>? Changed;

    readonly SemaphoreSlim _gate = new(1, 1);
    int _pending, _relist;
    readonly List<GlobalSystemMediaTransportControlsSession> _sessions = new();   // semua sesi yang dipantau (hanya disentuh di dalam _gate)
    string? _coverKey;
    bool _coverOk;
    Color _accSmart = CoverColor.Default, _accAvg = CoverColor.Default;     // keduanya dihitung sekali per cover, jadi sakelar langsung berlaku
    bool _smart = Settings.SmartAccent;

    static Task<GlobalSystemMediaTransportControlsSessionManager>? _warm;

    // Minta session manager sejak awal supaya pil musik cepat terisi
    public static Task Warm() => _warm ??= GlobalSystemMediaTransportControlsSessionManager.RequestAsync().AsTask();

    public async Task InitAsync()
    {
        _ = Warm();
        _manager = await _warm!;
        Settings.Changed += () =>
        {
            if (_smart == Settings.SmartAccent) return;
            _smart = Settings.SmartAccent;
            Schedule();
        };
        _manager.SessionsChanged += (_, _) => Relist();
        _manager.CurrentSessionChanged += (_, _) => Relist();
        Relist();
    }

    // Daftar sesi berubah: dibaca ulang pada pembacaan berikutnya
    void Relist()
    {
        Interlocked.Exchange(ref _relist, 1);
        Schedule();
    }

    // Pantau putar / jeda semua sesi, bukan hanya sesi pilihan Windows
    void HookAll()
    {
        foreach (var o in _sessions)
            try { o.PlaybackInfoChanged -= OnChanged; } catch { }
        _sessions.Clear();
        if (_manager == null) return;
        foreach (var n in _manager.GetSessions())
            try { n.PlaybackInfoChanged += OnChanged; _sessions.Add(n); } catch { }
    }

    static string AppId(GlobalSystemMediaTransportControlsSession? s)
    {
        try { return s?.SourceAppUserModelId ?? ""; } catch { return ""; }
    }

    static GlobalSystemMediaTransportControlsSessionPlaybackStatus? StatusOf(GlobalSystemMediaTransportControlsSession? s)
    {
        try { return s?.GetPlaybackInfo()?.PlaybackStatus; } catch { return null; }
    }

    // Sesi yang tampil dipertahankan selama masih memutar (atau sedang berganti lagu). Bila tidak, pindah ke sesi lain yang
    // sedang memutar; bila tak ada yang memutar, tetap di sesi terakhir.
    GlobalSystemMediaTransportControlsSession? Pick()
    {
        if (_sessions.Count == 0) return null;

        // Windows bisa memberi objek baru untuk sesi yang sama, jadi sesi lama dicari lewat id aplikasinya
        string curId = AppId(_session);
        var same = _sessions.FindAll(x => curId.Length > 0 && AppId(x) == curId);
        var cur = same.Find(IsPlaying) ?? same.Find(x => ReferenceEquals(x, _session)) ?? same.FirstOrDefault();
        if (cur != null && (IsPlaying(cur) || StatusOf(cur) == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Changing)) return cur;

        string winId = "";
        try { winId = AppId(_manager?.GetCurrentSession()); } catch { }
        var win = _sessions.FindAll(x => winId.Length > 0 && AppId(x) == winId);
        return win.Find(IsPlaying) ?? _sessions.Find(IsPlaying) ?? cur ?? win.FirstOrDefault() ?? _sessions[0];
    }

    static bool IsPlaying(GlobalSystemMediaTransportControlsSession s)
        => StatusOf(s) == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;

    void Select(GlobalSystemMediaTransportControlsSession? s)
    {
        var old = _session;
        if (ReferenceEquals(s, old)) return;
        if (old != null) try { old.MediaPropertiesChanged -= OnChanged; } catch { }
        if (AppId(old) != AppId(s)) _holding = false;
        _session = s;
        if (s != null) try { s.MediaPropertiesChanged += OnChanged; } catch { }
    }

    void OnChanged(object? sender, object args) => Schedule();

    // Windows sering mengirim beberapa event beruntun: gabungkan jadi satu pembacaan
    void Schedule()
    {
        if (Interlocked.Exchange(ref _pending, 1) == 1) return;
        _ = Task.Run(async () =>
        {
            await Task.Delay(120);
            Interlocked.Exchange(ref _pending, 0);
            await RefreshAsync();
        });
    }

    async Task RefreshAsync()
    {
        await _gate.WaitAsync();
        try
        {
            if (Interlocked.Exchange(ref _relist, 0) == 1) HookAll();
            Select(Pick());

            var s = _session;
            if (s == null)
            {
                _coverKey = null;
                _coverOk = false;
                Changed?.Invoke(null);
                return;
            }

            var props = await s.TryGetMediaPropertiesAsync();
            if (IsHoverPreview(s.SourceAppUserModelId ?? "", props.Title ?? ""))
            {
                Recheck();                  // bar tetap menampilkan video utama sampai pratinjaunya selesai
                return;
            }
            bool playing = s.GetPlaybackInfo()?.PlaybackStatus ==
                           GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;

            // Cover hanya dimuat saat lagu berganti (atau saat sebelumnya gagal dimuat)
            var key = $"{props.Artist}|{props.Title}|{props.AlbumTitle}";
            bool keyChanged = key != _coverKey;
            Bitmap? cover = null;
            bool coverChanged = false;

            if (keyChanged || !_coverOk)
            {
                cover = await LoadCover(props.Thumbnail);
                if (cover != null) { _accSmart = CoverColor.Accent(cover); _accAvg = CoverColor.Average(cover); }
                else if (keyChanged) _accSmart = _accAvg = CoverColor.Default;
                coverChanged = keyChanged || cover != null;
                _coverKey = key;
                _coverOk = cover != null;
            }

            var tl = s.GetTimelineProperties();
            Remember(s, props.Title ?? "", playing);
            Changed?.Invoke(new MediaInfo(props.Title ?? "", props.Artist ?? "", props.AlbumTitle ?? "",
                tl.EndTime - tl.StartTime, playing,
                s.SourceAppUserModelId ?? "", Settings.SmartAccent ? _accSmart : _accAvg, cover, coverChanged));
        }
        catch
        {
            Changed?.Invoke(null);
        }
        finally
        {
            _gate.Release();
        }
    }

    // ───── Pratinjau hover (YouTube memutar video lain saat kursor di atas thumbnail) ─────
    // Windows hanya melihat satu sesi per browser, jadi pratinjau tampak seperti ganti lagu. Pembedanya: judul jendela browser.
    // Video yang benar-benar dibuka muncul di judul jendela; pratinjau tidak.
    const long PreviewMaxMs = 45_000;                 // pengaman: judul baru yang bertahan selama ini tetap diterima
    string _accTitle = "", _accSource = "", _heldTitle = "";
    TimeSpan _accPos, _accDur;
    double _accRate = 1;
    bool _accPlaying, _holding;
    long _accAt, _heldSince;
    int _recheck;

    static readonly string[] Browsers = { "chrome", "msedge", "microsoftedge", "brave", "opera", "vivaldi", "firefox", "308046b0af4a39cb", "6f193ccc56814779" };

    bool IsHoverPreview(string source, string title)
    {
        bool candidate = title.Length > 0 && _accTitle.Length > 0 && title != _accTitle && source == _accSource
                         && Array.Exists(Browsers, b => source.ToLowerInvariant().Contains(b));
        if (candidate && !NearEnd())
        {
            var windows = WindowTitles();
            bool opened = windows.Exists(w => w.Contains(title, StringComparison.OrdinalIgnoreCase));
            bool onYouTube = windows.Exists(w => w.Contains("YouTube", StringComparison.OrdinalIgnoreCase)
                                                 && !w.Contains("YouTube Music", StringComparison.OrdinalIgnoreCase));
            if (!opened && onYouTube)
            {
                if (!_holding || _heldTitle != title) { _heldTitle = title; _heldSince = Environment.TickCount64; }
                _holding = Environment.TickCount64 - _heldSince < PreviewMaxMs;
                return _holding;
            }
        }
        _holding = false;
        return false;
    }

    // Video utama hampir habis: pergantian berikutnya memang video selanjutnya
    bool NearEnd() => _accDur > TimeSpan.Zero && Estimated() >= _accDur - TimeSpan.FromSeconds(6);

    TimeSpan Estimated()
        => _accPlaying ? _accPos + TimeSpan.FromMilliseconds((Environment.TickCount64 - _accAt) * _accRate) : _accPos;

    void Remember(GlobalSystemMediaTransportControlsSession s, string title, bool playing)
    {
        var t = ReadTimeline(s);
        _accTitle = title;
        _accSource = s.SourceAppUserModelId ?? "";
        _accPos = t?.Position ?? TimeSpan.Zero;
        _accDur = t?.Duration ?? TimeSpan.Zero;
        _accRate = t?.Rate ?? 1;
        _accPlaying = playing;
        _accAt = Environment.TickCount64;
    }

    // Klik ke video yang sedang dipratinjau tidak selalu mengirim event baru: periksa lagi selama ditahan
    void Recheck()
    {
        if (Interlocked.Exchange(ref _recheck, 1) == 1) return;
        _ = Task.Run(async () =>
        {
            await Task.Delay(700);
            Interlocked.Exchange(ref _recheck, 0);
            Schedule();
        });
    }

    delegate bool EnumProc(IntPtr hwnd, IntPtr lParam);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb, IntPtr lParam);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder sb, int max);

    static List<string> WindowTitles()
    {
        var list = new List<string>();
        var sb = new StringBuilder(512);
        EnumWindows((h, _) =>
        {
            if (IsWindowVisible(h) && GetWindowText(h, sb, sb.Capacity) > 0) list.Add(sb.ToString());
            return true;
        }, IntPtr.Zero);
        return list;
    }

    // Decode sekali, perkecil ke 128x128 (crop tengah): cukup tajam, memori hanya ±64 KB
    static async Task<Bitmap?> LoadCover(IRandomAccessStreamReference? thumb)
    {
        if (thumb == null) return null;
        try
        {
            using var raw = await thumb.OpenReadAsync();
            using var stream = raw.AsStreamForRead();
            using var ms = new MemoryStream();
            await stream.CopyToAsync(ms);
            ms.Position = 0;

            using var img = Image.FromStream(ms);
            const int S = 128;
            var bmp = new Bitmap(S, S, PixelFormat.Format32bppPArgb);
            using var g = Graphics.FromImage(bmp);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            int side = Math.Min(img.Width, img.Height);
            g.DrawImage(img, new Rectangle(0, 0, S, S),
                (img.Width - side) / 2, (img.Height - side) / 2, side, side, GraphicsUnit.Pixel);
            return bmp;
        }
        catch { return null; }
    }

    /// <summary>Posisi lagu saat ini, durasi, dan kecepatan putar (hanya dipanggil popup lirik).</summary>
    public (TimeSpan Position, TimeSpan Duration, double Rate)? GetTimeline()
    {
        var s = _session;
        if (s == null) return null;
        if (_holding) return (Estimated() > _accDur ? _accDur : Estimated(), _accDur, _accRate);     // jangan pakai posisi pratinjau
        return ReadTimeline(s);
    }

    static (TimeSpan Position, TimeSpan Duration, double Rate)? ReadTimeline(GlobalSystemMediaTransportControlsSession s)
    {
        try
        {
            var t = s.GetTimelineProperties();
            var info = s.GetPlaybackInfo();
            bool playing = info?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            double rate = info?.PlaybackRate ?? 1.0;
            if (rate <= 0) rate = 1.0;

            var pos = t.Position - t.StartTime;
            if (playing)
            {
                // Windows hanya mencatat posisi pada LastUpdatedTime: tambahkan waktu yang sudah berlalu
                double elapsedMs = (DateTimeOffset.Now - t.LastUpdatedTime).TotalMilliseconds;
                if (elapsedMs > 0 && elapsedMs < 3_600_000) pos += TimeSpan.FromMilliseconds(elapsedMs * rate);
            }
            var dur = t.EndTime - t.StartTime;
            if (pos < TimeSpan.Zero) pos = TimeSpan.Zero;
            if (dur > TimeSpan.Zero && pos > dur) pos = dur;
            return (pos, dur, rate);
        }
        catch { return null; }
    }

    public Task SeekAsync(TimeSpan position) => _session?.TryChangePlaybackPositionAsync(position.Ticks).AsTask() ?? Task.CompletedTask;
    public Task SeekByAsync(double seconds)
    {
        if (GetTimeline() is not { } t || t.Duration <= TimeSpan.Zero) return Task.CompletedTask;
        var target = t.Position + TimeSpan.FromSeconds(seconds);
        if (target < TimeSpan.Zero) target = TimeSpan.Zero;
        if (target > t.Duration) target = t.Duration;
        return SeekAsync(target);
    }

    // Tidak semua pemutar mendukung Stop: kalau ditolak, jeda saja
    public async Task StopAsync()
    {
        var s = _session;
        if (s != null && !await s.TryStopAsync()) await s.TryPauseAsync();
    }

    public Task TogglePlayPauseAsync() => _session?.TryTogglePlayPauseAsync().AsTask() ?? Task.CompletedTask;
    public Task NextAsync() => _session?.TrySkipNextAsync().AsTask() ?? Task.CompletedTask;
    public Task PreviousAsync() => _session?.TrySkipPreviousAsync().AsTask() ?? Task.CompletedTask;
}

/// <summary>Warna aksen (untuk audio wave) dari cover; cover monokrom memberi aksen netral.</summary>
static class CoverColor
{
    public static readonly Color Default = Color.FromArgb(0xC9, 0xC9, 0xFF);

    /// <summary>Warna kartu popup: versi gelap & pekat dari warna aksen; v = kecerahan (atas lebih terang, bawah lebih gelap untuk gradasi).</summary>
    public static Color Card(Color accent, double v = 0.36)
    {
        ToHsv(accent, out var h, out var s, out _);
        double s2 = s < 0.08 ? s : Math.Clamp(s + 0.15, 0.35, 0.8);
        return FromHsv(h, s2, v);
    }

    /// <summary>Aksen cerdas: warna dominan cover, dicerahkan bila terlalu gelap untuk terbaca di atas pil.</summary>
    public static Color Accent(Bitmap src)
    {
        try
        {
            const int S = 32, Bins = 24;
            using var small = new Bitmap(S, S, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(small))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(src, new Rectangle(0, 0, S, S));
            }

            // Histogram rona: piksel pekat dan terang berbobot lebih; hitam, putih, dan abu-abu tidak ikut
            var wt = new double[Bins]; var r = new double[Bins]; var gr = new double[Bins]; var b = new double[Bins];
            int colored = 0;
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    var c = small.GetPixel(x, y);
                    ToHsv(c, out var ph, out var ps, out var pv);
                    if (ps < 0.2 || pv < 0.15) continue;
                    colored++;
                    int i = Math.Min(Bins - 1, (int)(ph / 360 * Bins));
                    double w = ps * pv;
                    wt[i] += w; r[i] += c.R * w; gr[i] += c.G * w; b[i] += c.B * w;
                }
            if (colored < S * S * 0.04) return FromHsv(0, 0, 0.95);

            // Rona terkuat beserta kedua tetangganya (rona melingkar), supaya warna di batas dua pita tidak terbelah
            int best = 0; double top = -1;
            for (int i = 0; i < Bins; i++)
            {
                double w = wt[i] + 0.5 * (wt[(i + Bins - 1) % Bins] + wt[(i + 1) % Bins]);
                if (w > top) { top = w; best = i; }
            }
            int p = (best + Bins - 1) % Bins, n = (best + 1) % Bins;
            double sum = wt[p] + wt[best] + wt[n];
            var dom = Color.FromArgb((int)((r[p] + r[best] + r[n]) / sum), (int)((gr[p] + gr[best] + gr[n]) / sum), (int)((b[p] + b[best] + b[n]) / sum));

            ToHsv(dom, out var h, out var sat, out _);
            double s = Math.Clamp(sat, 0.35, 0.6);
            var acc = FromHsv(h, s, 0.95);
            while (s > 0.2 && Luminance(acc) < 0.30) { s -= 0.04; acc = FromHsv(h, s, 0.95); }      // biru / ungu pekat tampak gelap
            return acc;
        }
        catch { return Default; }
    }

    static double Luminance(Color c)
    {
        static double L(byte v) { double x = v / 255.0; return x <= 0.04045 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4); }
        return 0.2126 * L(c.R) + 0.7152 * L(c.G) + 0.0722 * L(c.B);
    }

    /// <summary>Aksen dari rata-rata seluruh cover (dipakai saat aksen cerdas dimatikan).</summary>
    public static Color Average(Bitmap src)
    {
        try
        {
            using var small = new Bitmap(8, 8, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(small))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(src, new Rectangle(0, 0, 8, 8));
            }

            double r = 0, gr = 0, b = 0;
            for (int y = 0; y < 8; y++)
                for (int x = 0; x < 8; x++)
                {
                    var c = small.GetPixel(x, y);
                    r += c.R; gr += c.G; b += c.B;
                }
            ToHsv(Color.FromArgb((int)(r / 64), (int)(gr / 64), (int)(b / 64)), out var h, out var sat, out _);
            return FromHsv(h, sat < 0.12 ? 0 : Math.Clamp(sat, 0.35, 0.6), 0.95);
        }
        catch { return Default; }
    }

    static void ToHsv(Color c, out double h, out double s, out double v)
    {
        double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), d = max - min;
        v = max;
        s = max == 0 ? 0 : d / max;
        if (d == 0) h = 0;
        else if (max == r) h = 60 * (((g - b) / d) % 6);
        else if (max == g) h = 60 * ((b - r) / d + 2);
        else h = 60 * ((r - g) / d + 4);
        if (h < 0) h += 360;
    }

    static Color FromHsv(double h, double s, double v)
    {
        double c = v * s, x = c * (1 - Math.Abs((h / 60) % 2 - 1)), m = v - c, r, g, b;
        if (h < 60) { r = c; g = x; b = 0; }
        else if (h < 120) { r = x; g = c; b = 0; }
        else if (h < 180) { r = 0; g = c; b = x; }
        else if (h < 240) { r = 0; g = x; b = c; }
        else if (h < 300) { r = x; g = 0; b = c; }
        else { r = c; g = 0; b = x; }
        return Color.FromArgb((byte)((r + m) * 255), (byte)((g + m) * 255), (byte)((b + m) * 255));
    }
}
