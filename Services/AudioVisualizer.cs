using System.Diagnostics;
using System.IO;
using NAudio.Wave;

namespace IslandBar.Services;

/// <summary>
/// Spektrum audio untuk wave. Hemat: tangkapan audio HANYA hidup saat musik diputar,
/// thread capture hanya menyalin sampel ke ring buffer, dan FFT dihitung sesuai permintaan UI
/// (±30x/detik, hanya saat ada data baru) - bukan setiap paket audio.
///
/// Akurat: skala dBFS terkalibrasi (sinus penuh = 0 dB), tiap pita menjumlahkan energi bin FFT
/// dengan bobot irisan (benar juga untuk pita yang lebih sempit dari 1 bin), tanpa normalisasi per pita
/// (bentuk spektrum asli terjaga), hanya penguat global yang lambat. Perataan waktu memakai waktu nyata
/// (naik cepat, turun halus) sehingga tidak bergantung pada jitter timer.
/// </summary>
public sealed class AudioVisualizer : IDisposable
{
    public const int BandCount = 14;
    const int N = 2048, M = 11, RingSize = 8192, RingMask = RingSize - 1;

    // Kalibrasi: sinus amplitudo 1 + jendela Hann -> |X| = N/4; energi 3 bin Hann = 1,5x
    const float Norm = (N / 4f) * (N / 4f) * 1.5f;
    const float RangeDb = 45f;          // rentang tampilan: 0 dB (penuh) .. -45 dB (kosong), setelah penguat
    const float TargetPeakDb = -10f;    // penguat global menjaga puncak spektrum di sekitar sini
    const float MaxGainDb = 18f;
    const float AttackMs = 25f, ReleaseMs = 140f;

    readonly object _lock = new();      // ring buffer
    readonly object _srcLock = new();   // ganti sumber
    readonly float[] _ringL = new float[RingSize], _ringR = new float[RingSize];
    readonly float[] _levels = new float[BandCount];
    readonly float[] _db = new float[BandCount];
    readonly float[] _pw = new float[N / 2 + 2];
    readonly float[] _re = new float[N], _im = new float[N];          // FFT radix-2 sendiri (skala diketahui pasti: tanpa 1/N)
    readonly int[] _rev = new int[N];
    readonly float[] _cos = new float[N / 2], _sin = new float[N / 2];
    readonly float[] _window = new float[N];
    float[] _tmpL = new float[4096], _tmpR = new float[4096];

    // mode posisi stereo
    const float StereoMinHz = 80f, StereoMaxHz = 12000f;
    const float StereoSpread = 1.5f;        // pelebaran posisi dari tengah (1 = apa adanya); instrumen jarang di-pan penuh
    const float StereoSmoothMs = 65f;       // perataan energi tiap bin, supaya posisi tidak melonjak akibat fase acak
    readonly float[] _smL = new float[N / 2 + 2], _smR = new float[N / 2 + 2];
    readonly float[] _pos = new float[BandCount];
    bool _stereo;

    // pita: bin pertama/terakhir + bobot irisan (diisi BuildBands)
    readonly int[] _k0 = new int[BandCount], _k1 = new int[BandCount], _off = new int[BandCount];
    float[] _wt = Array.Empty<float>();
    int _bandRate, _maxBin;

    WasapiLoopbackCapture? _sysCap;
    ProcessLoopbackCapture? _procCap;
    string? _sourceId;
    bool _on;
    int _gen;
    long _w, _lastW;        // jumlah sampel yang pernah ditulis / saat FFT terakhir
    long _lastData; double _lastUpd;
    int _sampleRate = 48000;
    float _peakDb = -30f;   // puncak spektrum (meluruh pelan 3 dB/detik)

    /// <summary>Kepekaan wave sebagai penguat amplitudo. 1,0 = apa adanya; 1,4 = +3 dB; 2,0 = +6 dB.</summary>
    public float Sensitivity { get; set; } = 1.4f;

    public AudioVisualizer()
    {
        for (int i = 0; i < N; i++)
        {
            _window[i] = (float)(0.5 * (1 - Math.Cos(2 * Math.PI * i / (N - 1))));
            int r = 0;
            for (int b = 0; b < M; b++) if ((i >> b & 1) != 0) r |= 1 << (M - 1 - b);
            _rev[i] = r;
        }
        for (int i = 0; i < N / 2; i++)
        {
            double a = -2 * Math.PI * i / N;
            _cos[i] = (float)Math.Cos(a);
            _sin[i] = (float)Math.Sin(a);
        }
    }

    // FFT iteratif radix-2 (decimation-in-time); input sudah diletakkan dalam urutan bit-reversed
    void Fft()
    {
        for (int size = 2; size <= N; size <<= 1)
        {
            int half = size >> 1, step = N / size;
            for (int start = 0; start < N; start += size)
            {
                for (int j = 0, k = 0; j < half; j++, k += step)
                {
                    int a = start + j, b = a + half;
                    float wr = _cos[k], wi = _sin[k];
                    float tr = _re[b] * wr - _im[b] * wi;
                    float ti = _re[b] * wi + _im[b] * wr;
                    _re[b] = _re[a] - tr; _im[b] = _im[a] - ti;
                    _re[a] += tr; _im[a] += ti;
                }
            }
        }
    }

    /// <summary>
    /// Nyalakan/matikan tangkapan audio. on=false (pause / tidak ada musik) menutup capture sepenuhnya.
    /// sourceAppId = SourceAppUserModelId dari Windows (wave mengikuti aplikasi itu).
    /// </summary>
    public void Apply(string? sourceAppId, bool on)
    {
        if (on == _on && (!on || sourceAppId == _sourceId)) return;
        _on = on;
        _sourceId = on ? sourceAppId : null;
        int gen = Interlocked.Increment(ref _gen);
        Task.Run(() => Restart(on ? sourceAppId : null, gen, on));
    }

    void Restart(string? id, int gen, bool on)
    {
        lock (_srcLock)
        {
            if (gen != Volatile.Read(ref _gen)) return; // sudah ada permintaan yang lebih baru
            StopAll();
            lock (_lock) { _w = 0; _lastW = 0; }
            if (!on) return;

            int pid = ResolvePid(id);
            if (pid > 0)
            {
                try
                {
                    _procCap = new ProcessLoopbackCapture(pid, Feed);
                    _procCap.Start();
                    _sampleRate = ProcessLoopbackCapture.SampleRate;
                    return;
                }
                catch
                {
                    try { _procCap?.Dispose(); } catch { }
                    _procCap = null;
                }
            }
            StartSystem();
        }
    }

    void StartSystem()
    {
        try
        {
            _sysCap = new WasapiLoopbackCapture();
            _sampleRate = _sysCap.WaveFormat.SampleRate;
            _sysCap.DataAvailable += OnSystemData;
            _sysCap.StartRecording();
        }
        catch { _sysCap = null; } // tanpa perangkat audio: wave tetap diam
    }

    void StopAll()
    {
        try { _procCap?.Dispose(); } catch { }
        _procCap = null;
        if (_sysCap != null)
        {
            try { _sysCap.DataAvailable -= OnSystemData; _sysCap.StopRecording(); _sysCap.Dispose(); } catch { }
            _sysCap = null;
        }
    }

    // "Spotify.exe" / "Chrome" / "SpotifyAB.SpotifyMusic_xxx!Spotify" -> id proses akar
    static int ResolvePid(string? aumid)
    {
        if (string.IsNullOrWhiteSpace(aumid)) return 0;
        try
        {
            string name = aumid;
            int bang = name.LastIndexOf('!');
            if (bang >= 0) name = name[(bang + 1)..];
            name = Path.GetFileNameWithoutExtension(name);

            var procs = Process.GetProcessesByName(name);
            if (procs.Length == 0) return 0;
            return procs.OrderBy(StartOf).First().Id; // proses tertua = akar pohon proses
        }
        catch { return 0; }
    }

    static DateTime StartOf(Process p)
    {
        try { return p.StartTime; } catch { return DateTime.MaxValue; }
    }

    // Masukan audio (thread capture: hanya menyalin ke ring buffer)
    void OnSystemData(object? sender, WaveInEventArgs e)
    {
        var cap = _sysCap;
        if (cap == null) return;
        var fmt = cap.WaveFormat;
        int ch = fmt.Channels, bytes = fmt.BitsPerSample / 8;
        if (ch <= 0 || (bytes != 4 && bytes != 2)) return;
        int frames = e.BytesRecorded / (bytes * ch);
        if (_tmpL.Length < frames) { _tmpL = new float[frames]; _tmpR = new float[frames]; }

        for (int f = 0; f < frames; f++)
        {
            float l = 0, r = 0;
            for (int c = 0; c < ch; c++)
            {
                int off = (f * ch + c) * bytes;
                float v = bytes == 4
                    ? BitConverter.ToSingle(e.Buffer, off)
                    : BitConverter.ToInt16(e.Buffer, off) / 32768f;
                // Urutan kanal Windows: FL FR | FC LFE BL BR SL SR. Tengah dibagi ke kedua sisi, LFE dilewati.
                if (ch == 1) { l = v; r = v; }
                else if (c == 0) l += v;
                else if (c == 1) r += v;
                else if (c == 2 && ch != 4) { l += 0.707f * v; r += 0.707f * v; }
                else if (c == 3 && ch != 4) continue;
                else if ((c & 1) == 0) l += 0.707f * v;
                else r += 0.707f * v;
            }
            _tmpL[f] = l;
            _tmpR[f] = r;
        }
        Feed(_tmpL, _tmpR, frames);
    }

    void Feed(float[] left, float[] right, int count)
    {
        lock (_lock)
        {
            _lastData = Environment.TickCount64;
            long w = _w;
            for (int i = 0; i < count; i++)
            {
                int at = (int)(w++ & RingMask);
                _ringL[at] = left[i];
                _ringR[at] = right[i];
            }
            _w = w;
        }
    }

    // Spektrum
    // Pita berjarak logaritmik 50 Hz .. 14 kHz. Tiap pita = jumlah energi bin FFT x bobot irisan
    // (bin k menempati [k-0,5 .. k+0,5]); pita sempit di bass tetap benar tanpa pembulatan ke satu bin.
    void BuildBands()
    {
        double binHz = _sampleRate / (double)N;
        const double fMin = 50, fMax = 14000;
        var wt = new List<float>(64);
        int maxBin = 1;

        for (int b = 0; b < BandCount; b++)
        {
            double b0 = fMin * Math.Pow(fMax / fMin, b / (double)BandCount) / binHz;
            double b1 = fMin * Math.Pow(fMax / fMin, (b + 1) / (double)BandCount) / binHz;
            int k0 = Math.Max(1, (int)Math.Floor(b0 + 0.5));
            int k1 = Math.Min(N / 2 - 1, (int)Math.Floor(b1 + 0.5));
            if (k1 < k0) k1 = k0;

            _k0[b] = k0;
            _k1[b] = k1;
            _off[b] = wt.Count;
            for (int k = k0; k <= k1; k++)
                wt.Add((float)Math.Max(0.0, Math.Min(k + 0.5, b1) - Math.Max(k - 0.5, b0)));
            maxBin = Math.Max(maxBin, k1);
        }
        _wt = wt.ToArray();
        _maxBin = Math.Min(N / 2, maxBin + 1);
        _bandRate = _sampleRate;
    }

    /// <summary>
    /// Dipanggil timer UI. Mengisi dst (BandCount nilai 0..1). Jika tidak ada data baru,
    /// level meluruh ke nol dan tidak ada FFT yang dihitung.
    /// </summary>
    public void Update(float[] dst)
    {
        long now = Environment.TickCount64;
        double clk = Motion.NowF;                                 // jam teliti: TickCount64 hanya maju tiap ±16 ms, terlalu kasar untuk layar 120 / 144 Hz
        float dt = (float)Math.Clamp(clk - _lastUpd, 0.5, 100.0);  // waktu nyata sejak pembaruan terakhir
        _lastUpd = clk;

        bool stereo = Settings.SpectrumMode == 1;
        if (stereo != _stereo)
        {
            _stereo = stereo;
            Array.Clear(_smL);
            Array.Clear(_smR);
        }

        bool fresh;
        lock (_lock)
        {
            fresh = _w != _lastW && _w >= N;
            if (fresh)
            {
                long start = _w - N;
                for (int i = 0; i < N; i++)
                {
                    int r = _rev[i];
                    int at = (int)((start + i) & RingMask);
                    if (stereo) { _re[r] = _ringL[at] * _window[i]; _im[r] = _ringR[at] * _window[i]; }     // dua kanal dalam satu FFT kompleks
                    else { _re[r] = (_ringL[at] + _ringR[at]) * 0.5f * _window[i]; _im[r] = 0; }
                }
                _lastW = _w;
            }
        }

        if (fresh) ComputeSpectrum(dt);
        else if (now - Volatile.Read(ref _lastData) > 120)
        {
            float keep = MathF.Exp(-dt / ReleaseMs);
            for (int b = 0; b < BandCount; b++)
            {
                float v = _levels[b] * keep;
                _levels[b] = v < 0.004f ? 0f : v;
            }
        }

        Array.Copy(_levels, dst, Math.Min(dst.Length, BandCount));
    }

    void ComputeSpectrum(float dt)
    {
        Fft();
        float frameMax = _stereo ? StereoLevels(dt) : FrequencyLevels();

        // Penguat global lambat (lagu pelan tetap terlihat) + kepekaan; bentuk spektrum antar-batang tidak diubah
        _peakDb = Math.Max(_peakDb - 3f * dt / 1000f, frameMax);
        float gain = Math.Clamp(TargetPeakDb - _peakDb, 0f, MaxGainDb)
                     + 20f * MathF.Log10(Math.Max(0.1f, Sensitivity));

        // Perataan berbasis waktu nyata: naik cepat, turun halus
        float aA = 1f - MathF.Exp(-dt / AttackMs), aR = 1f - MathF.Exp(-dt / ReleaseMs);
        for (int b = 0; b < BandCount; b++)
        {
            float tgt = Math.Clamp((_db[b] + gain + RangeDb) / RangeDb, 0f, 1f);
            float cur = _levels[b];
            cur += (tgt - cur) * (tgt > cur ? aA : aR);
            _levels[b] = cur < 0.004f ? 0f : cur;
        }
    }

    // Batang = pita frekuensi (bass kiri .. treble kanan). Mengisi _db, mengembalikan puncaknya.
    float FrequencyLevels()
    {
        if (_bandRate != _sampleRate) BuildBands();

        for (int i = 1; i <= _maxBin; i++)
            _pw[i] = _re[i] * _re[i] + _im[i] * _im[i];

        // Energi tiap pita -> dBFS
        float frameMax = -120f;
        for (int b = 0; b < BandCount; b++)
        {
            float e = 0;
            int o = _off[b];
            for (int k = _k0[b], j = 0; k <= _k1[b]; k++, j++) e += _pw[k] * _wt[o + j];

            float db = 10f * MathF.Log10(e / Norm + 1e-12f);
            _db[b] = db;
            if (db > frameMax) frameMax = db;
        }
        return frameMax;
    }

    // Batang = posisi suara (kiri .. tengah .. kanan). Tiap bin FFT ditaruh di batang sesuai perbandingan amplitudo kanan : kiri.
    float StereoLevels(float dt)
    {
        float binHz = _sampleRate / (float)N;
        int k0 = Math.Max(1, (int)MathF.Ceiling(StereoMinHz / binHz));
        int k1 = Math.Min(N / 2 - 1, (int)(StereoMaxHz / binHz));
        float aS = 1f - MathF.Exp(-dt / StereoSmoothMs);
        Array.Clear(_pos);

        for (int k = k0; k <= k1; k++)
        {
            // Pisahkan lagi kedua kanal dari FFT kompleks: kiri = bagian genap, kanan = bagian ganjil
            int m = N - k;
            float lr = (_re[k] + _re[m]) * 0.5f, li = (_im[k] - _im[m]) * 0.5f;
            float rr = (_im[k] + _im[m]) * 0.5f, ri = (_re[m] - _re[k]) * 0.5f;
            _smL[k] += (lr * lr + li * li - _smL[k]) * aS;
            _smR[k] += (rr * rr + ri * ri - _smR[k]) * aS;
            float pl = _smL[k], pr = _smR[k];
            if (pl + pr < 1e-9f) continue;

            // Sudut pan daya konstan: 0 = kiri, 0,5 = tengah, 1 = kanan
            float pan = MathF.Atan2(MathF.Sqrt(pr), MathF.Sqrt(pl)) * (2f / MathF.PI);
            pan = Math.Clamp(0.5f + (pan - 0.5f) * StereoSpread, 0f, 1f);

            // Kompensasi 1,5 dB/oktaf supaya bass (hampir selalu di tengah) tidak menutupi yang lain
            float e = (pl + pr) * 0.5f * MathF.Sqrt(k * binHz / 1000f);
            float x = Math.Clamp(pan * BandCount - 0.5f, 0f, BandCount - 1f);
            int i = Math.Min(BandCount - 2, (int)x);
            float f = x - i;
            _pos[i] += e * (1f - f);
            _pos[i + 1] += e * f;
        }

        // Sebar tipis ke batang tetangga: suara mono menjadi bukit di tengah, bukan dua batang tegak
        float frameMax = -120f;
        for (int b = 0; b < BandCount; b++)
        {
            float e = _pos[b];
            if (b > 0) e += 0.22f * _pos[b - 1];
            if (b < BandCount - 1) e += 0.22f * _pos[b + 1];
            if (b > 1) e += 0.02f * _pos[b - 2];
            if (b < BandCount - 2) e += 0.02f * _pos[b + 2];
            float db = 10f * MathF.Log10(e / (1.48f * Norm) + 1e-12f);
            _db[b] = db;
            if (db > frameMax) frameMax = db;
        }
        return frameMax;
    }

    public void Dispose()
    {
        Interlocked.Increment(ref _gen);
        lock (_srcLock) { StopAll(); }
    }
}
