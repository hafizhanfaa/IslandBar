using System.Runtime.InteropServices;

namespace IslandBar;

/// <summary>
/// Penghitung waktu sistem 1 ms, hanya hidup selama ada timer animasi yang berjalan (ref-count).
/// Tanpa ini timer WinForms 16 ms jatuh ke kelipatan tick sistem 15,6 ms (≈ 31 ms = 32 fps); dengan ini ±60 fps.
/// Begitu semua animasi berhenti, resolusi dikembalikan sehingga CPU bisa tidur dalam lagi (hemat baterai).
/// </summary>
internal static class Hires
{
    [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint ms);
    [DllImport("winmm.dll")] static extern uint timeEndPeriod(uint ms);

    static int _refs;
    static bool _on;
    static readonly object Lock = new();

    // Di baterai resolusi 1 ms tidak dinyalakan: itu memaksa CPU bangun ±1000x/dtk selama animasi
    public static void Acquire() { lock (Lock) { if (_refs++ == 0 && !Power.OnBattery) { try { timeBeginPeriod(1); _on = true; } catch { } } } }
    public static void Release() { lock (Lock) { if (_refs > 0 && --_refs == 0 && _on) { try { timeEndPeriod(1); } catch { } _on = false; } } }
}

/// <summary>Status daya: baterai / listrik, layar mati, dan sesi terkunci.</summary>
internal static class Power
{
    static bool _bat = Read();
    static bool Read() { try { return System.Windows.Forms.SystemInformation.PowerStatus.PowerLineStatus == System.Windows.Forms.PowerLineStatus.Offline; } catch { return false; } }
    public static bool OnBattery => _bat;
    /// <summary>true: laptop memakai baterai dan "Hemat baterai" aktif. Gerak latar dibatasi, transisi dan sentuhan tetap penuh.</summary>
    public static bool Save => _bat && Settings.BatterySaver;

    // Layar mati / terkunci: tidak ada yang melihat bar, jadi animasi, capture audio dan pembaruan cuaca dijeda
    static volatile bool _locked, _displayOff;
    public static bool Idle => _locked || _displayOff;
    public static event Action? IdleChanged;      // dipanggil dari thread mana pun
    public static event Action? Woke;             // layar menyala / sesi dibuka / laptop bangun

    [StructLayout(LayoutKind.Sequential)] struct LASTINPUT { public uint cbSize; public uint dwTime; }
    [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LASTINPUT p);
    static long _idleSince;

    // Penyembuh: bila penanda Idle tersangkut (pesan layar menyala / buka kunci terlewat), aktivitas pengguna membuktikan layar hidup
    public static void WakeIfActive()
    {
        if (!Idle) return;
        if (Environment.TickCount64 - _idleSince < 2500) return;
        var li = new LASTINPUT { cbSize = (uint)Marshal.SizeOf<LASTINPUT>() };
        if (!GetLastInputInfo(ref li)) return;
        if ((uint)Environment.TickCount - li.dwTime < 1500) ForceWake();
    }

    public static void ForceWake()
    {
        bool was = Idle;
        _locked = false; _displayOff = false;
        Raise(was);
    }

    public static void SetDisplayOff(bool off)
    {
        bool was = Idle;
        _displayOff = off;
        if (!was && Idle) _idleSince = Environment.TickCount64;
        Raise(was);
    }

    static void Raise(bool was)
    {
        bool now = Idle;
        if (was == now) return;
        try { IdleChanged?.Invoke(); } catch { }
        if (!now) try { Woke?.Invoke(); } catch { }
    }

    public static void Init()
    {
        Microsoft.Win32.SystemEvents.PowerModeChanged += (_, e) =>
        {
            _bat = Read();
            if (e.Mode == Microsoft.Win32.PowerModes.Resume) { _displayOff = false; try { Woke?.Invoke(); } catch { } }
        };
        Microsoft.Win32.SystemEvents.SessionSwitch += (_, e) =>
        {
            bool was = Idle;
            if (e.Reason == Microsoft.Win32.SessionSwitchReason.SessionLock) { _locked = true; if (!was) _idleSince = Environment.TickCount64; }
            else if (e.Reason == Microsoft.Win32.SessionSwitchReason.SessionUnlock) _locked = false;
            else return;
            Raise(was);
        };
    }
}

/// <summary>
/// Jam frame bersama: SATU thread latar menunggu vsync DWM (DwmFlush), lalu memposting satu pesan ke thread UI yang
/// menjalankan semua <see cref="FrameTimer"/> aktif. Frame jadi selaras layar (tidak tersendat seperti WM_TIMER)
/// dan hanya hidup selama ada animasi. Bila DWM tak tersedia, jatuh ke tidur 16 ms.
/// </summary>
internal static class FrameClock
{
    [DllImport("dwmapi.dll")] static extern int DwmFlush();

    static readonly List<FrameTimer> Active = new();
    static readonly object Lock = new();
    static SynchronizationContext? _ui;
    static bool _running;
    static int _pending;
    static long _postedAt;
    static volatile float _period = 16.667f;
    /// <summary>Jarak antar refresh layar (ms), diukur dari vsync: 16,7 pada 60 Hz, 6,9 pada 144 Hz.</summary>
    public static float Period => _period;

    public static void Add(FrameTimer t)
    {
        lock (Lock)
        {
            if (!Active.Contains(t)) Active.Add(t);
            _ui ??= SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
            if (_running) return;
            _running = true;
        }
        Hires.Acquire();
        new Thread(Loop) { IsBackground = true, Name = "IslandBar.FrameClock" }.Start();
    }

    public static void Remove(FrameTimer t)
    {
        lock (Lock) Active.Remove(t);                 // thread berhenti sendiri saat daftar kosong
    }

    static void Loop()
    {
        double prev = 0.0, last = 0.0;
        bool held = true;                                              // Hires.Acquire() dipanggil saat thread dibuat
        while (true)
        {
            lock (Lock)
                if (Active.Count == 0) { _running = false; break; }

            if (Power.Idle)                                            // layar mati / terkunci: tidak ada frame, resolusi timer dilepas
            {
                if (held) { Hires.Release(); held = false; }
                Thread.Sleep(250);
                continue;
            }
            if (!held) { Hires.Acquire(); held = true; }

            int slow = 0;
            lock (Lock) { slow = int.MaxValue; foreach (var t in Active) slow = Math.Min(slow, t.Eff); }
            if (slow == int.MaxValue) continue;                            // timer terakhir baru saja berhenti: jangan tidur dengan angka ini
            int hr = 0;
            if (slow >= 30)                                                // semua yang aktif dibatasi: tidur sampai menjelang waktunya, lalu tetap menunggu vsync supaya jaraknya rata
            {
                Thread.Sleep(slow - 14);
                do
                {
                    try { hr = DwmFlush(); } catch { hr = -1; }
                    if (hr != 0) Thread.Sleep(8);
                }
                while (Motion.NowF - last < slow - 4);
                prev = 0.0;
            }
            else
            {
                try { hr = DwmFlush(); } catch { hr = -1; }
                if (hr != 0) Thread.Sleep(16);
                double at = Motion.NowF, gap = at - prev;
                prev = at;
                if (gap > 2.0 && gap < 40.0) _period += ((float)gap - _period) * 0.05f;
            }

            last = Motion.NowF;
            // Pesan yang hilang akan membekukan semua animasi (popup tetap transparan), jadi penanda kedaluwarsa setelah 500 ms
            if (Interlocked.Exchange(ref _pending, 1) == 0 || Environment.TickCount64 - _postedAt > 500)
            {
                _postedAt = Environment.TickCount64;
                try { _ui!.Post(_ => { Interlocked.Exchange(ref _pending, 0); Pump(); }, null); }
                catch { Interlocked.Exchange(ref _pending, 0); Thread.Sleep(100); }
            }
        }
        if (held) Hires.Release();
    }

    static void Pump()
    {
        FrameTimer[] snap;
        lock (Lock) snap = Active.ToArray();
        long now = Motion.Now;
        foreach (var t in snap) t.Fire(now);
    }
}

/// <summary>Pengganti Timer WinForms untuk animasi: berdetak selaras vsync (maks ±1 detak per <see cref="Interval"/>).</summary>
internal sealed class FrameTimer : IDisposable
{
    long _last;
    bool _on;

    public event EventHandler? Tick;
    public int Interval { get; set; } = 1;            // jarak minimum antar detak (ms); 1 = tiap refresh layar
    public bool Enabled => _on;
    public bool Ambient { get; set; }                 // gerak latar yang berjalan terus (spektrum, hujan, teks berjalan): ±30 fps saat hemat baterai
    internal int Eff => Ambient && Power.Save ? Math.Max(Interval, 33) : Interval;

    public void Start()
    {
        if (_on) return;
        _on = true;
        _last = 0;
        FrameClock.Add(this);
    }

    public void Stop()
    {
        if (!_on) return;
        _on = false;
        FrameClock.Remove(this);
    }

    internal void Fire(long now)
    {
        if (!_on) return;
        if (now - _last < (Eff >= 30 ? Eff - 7 : Eff - 4)) return;       // hanya berlaku bila Interval sengaja diperbesar
        _last = now;
        Tick?.Invoke(this, EventArgs.Empty);
    }

    public void Dispose() => Stop();
}
