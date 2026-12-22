using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace IslandBar;

/// <summary>Easing + blit murah yang dipakai bar dan popup.</summary>
internal static class Motion
{
    // Kurangi gerakan: mengikuti pengaturan Windows (Aksesibilitas > Efek visual > Efek animasi). Bila aktif, animasi berpindah seketika.
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SystemParametersInfo(uint action, uint param, ref bool value, uint flags);
    static volatile bool _reduced;
    public static bool Reduced => _reduced;
    public static void Init()
    {
        ReadReduced();
        Microsoft.Win32.SystemEvents.UserPreferenceChanged += (_, _) => ReadReduced();
    }
    static void ReadReduced()
    {
        try { bool on = true; if (SystemParametersInfo(0x1042 /* SPI_GETCLIENTAREAANIMATION */, 0, ref on, 0)) _reduced = !on; } catch { }
    }

    // arah transisi ganti lagu: +1 = berikutnya (lama keluar ke kiri), -1 = sebelumnya (lama keluar ke kanan)
    static int _dir = 1; static long _dirT;
    public static void NoteDir(int d) { _dir = d; _dirT = Environment.TickCount64; }
    public static int PeekDir() => Environment.TickCount64 - _dirT < 2500 ? _dir : 1;

    // Jam animasi. Environment.TickCount64 hanya maju tiap ±16 ms, sehingga pada layar 120 / 144 Hz beberapa frame mendapat waktu yang sama
    // lalu melompat. Jam ini memakai penghitung presisi tinggi dengan titik nol yang sama, jadi tiap refresh layar mendapat waktu sebenarnya.
    static readonly long _clk0 = Environment.TickCount64, _qpc0 = System.Diagnostics.Stopwatch.GetTimestamp();
    /// <summary>Waktu animasi dalam ms (pecahan).</summary>
    public static double NowF => _clk0 + (System.Diagnostics.Stopwatch.GetTimestamp() - _qpc0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
    /// <summary>Waktu animasi dalam ms; setara Environment.TickCount64 tetapi teliti sampai 1 ms.</summary>
    public static long Now => (long)NowF;

    /// <summary>Selang frame dalam satuan 16,7 ms (1 = 60 fps). Setelah jeda panjang (animasi baru mulai) dianggap 1 agar tak melompat.</summary>
    public static float Dt(ref long last)
    {
        long n = Now, gap = n - last;
        last = n;
        return gap <= 0 || gap > 60 ? 1f : Math.Clamp(gap / 16.667f, 0.1f, 3f);
    }
    /// <summary>Koefisien mendekati target per frame (k pada 60 fps) disesuaikan dengan selang frame: gerak sama pada fps berapa pun.</summary>
    public static float K(float k, float dt) => _reduced ? 1f : 1f - MathF.Pow(1f - k, dt);

    /// <summary>Mulai & akhir halus (sinus in-out), t = 0..1.</summary>
    public static float InOut(float t) { t = Math.Clamp(t, 0f, 1f); return 0.5f - 0.5f * MathF.Cos(MathF.PI * t); }
    /// <summary>Smoothstep 0..1 (untuk jendela waktu memudar yang saling tumpang).</summary>
    public static float Smooth(float t) { t = Math.Clamp(t, 0f, 1f); return t * t * (3f - 2f * t); }

    /// <summary>Melambat di akhir (cubic ease-out), t = 0..1.</summary>
    public static float EaseOut(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        float u = 1f - t;
        return 1f - u * u * u;
    }

    /// <summary>Melampaui sedikit lalu kembali (pegas halus), t = 0..1. Puncak ±1,04.</summary>
    public static float EaseOutBack(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        const float c1 = 1.1f, c3 = c1 + 1f;
        float u = t - 1f;
        return 1f + c3 * u * u * u + c1 * u * u;
    }

    /// <summary>ImageAttributes yang menggambar bitmap dengan opasitas a (0..1). Harus di-Dispose pemanggil.</summary>
    public static ImageAttributes AlphaAttr(float a)
    {
        var ia = new ImageAttributes();
        ia.SetColorMatrix(new ColorMatrix { Matrix33 = Math.Clamp(a, 0f, 1f) });
        return ia;
    }

    /// <summary>Salin bitmap lapisan statis ke kanvas piksel-demi-piksel (tanpa resampling).</summary>
    public static void Blit(Graphics g, Bitmap src, int w, int h)
    {
        var cm = g.CompositingMode; var im = g.InterpolationMode; var po = g.PixelOffsetMode;
        g.CompositingMode = CompositingMode.SourceCopy;
        g.InterpolationMode = InterpolationMode.NearestNeighbor;
        g.PixelOffsetMode = PixelOffsetMode.None;
        g.DrawImage(src, new Rectangle(0, 0, w, h), 0, 0, w, h, GraphicsUnit.Pixel);
        g.CompositingMode = cm; g.InterpolationMode = im; g.PixelOffsetMode = po;
    }
}
