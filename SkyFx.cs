namespace IslandBar;

/// <summary>
/// Efek cuaca semi-3D yang ditulis langsung ke piksel lapisan langit (ARGB penuh): hujan dan salju berkedalaman, kabut bervolume, petir bercabang
/// yang menerangi awan, bulan bertekstur menurut fase sebenarnya, matahari, dan bintang. Koordinat dalam satuan kartu; q = skala resolusi lapisan.
/// </summary>
internal static class SkyFx
{
    static float Hash(int i, int k)
    {
        unchecked
        {
            uint n = (uint)(i * 374761393 + k * 668265263 + 97);
            n = (n ^ (n >> 13)) * 1274126177u;
            return ((n ^ (n >> 16)) & 0xFFFFFF) / 16777215f;
        }
    }

    static float Ss(float a, float b, float x) { float t = Math.Clamp((x - a) / (b - a), 0f, 1f); return t * t * (3f - 2f * t); }

    static int Mix(int c, int r, int g, int b, float a)
    {
        int k = (int)(a * 256f), m = 256 - k;
        return -16777216 | ((((c >> 16) & 255) * m + r * k) >> 8) << 16 | ((((c >> 8) & 255) * m + g * k) >> 8) << 8 | ((c & 255) * m + b * k) >> 8;
    }

    static int Add(int c, int r, int g, int b)
    {
        return -16777216 | Math.Min(255, ((c >> 16) & 255) + r) << 16 | Math.Min(255, ((c >> 8) & 255) + g) << 8 | Math.Min(255, (c & 255) + b);
    }

    // Titik bulat lembut; soft = tepi memudar penuh (bokeh), selain itu cakram bertepi halus
    static void Dot(int[] px, int w, int h, float x, float y, float r, int cr, int cg, int cb, float a, bool soft)
    {
        if (a <= 0.004f) return;
        float e = soft ? r : r + 0.5f;
        int x0 = Math.Max(0, (int)MathF.Floor(x - e)), x1 = Math.Min(w - 1, (int)MathF.Ceiling(x + e));
        int y0 = Math.Max(0, (int)MathF.Floor(y - e)), y1 = Math.Min(h - 1, (int)MathF.Ceiling(y + e));
        for (int j = y0; j <= y1; j++)
            for (int i = x0; i <= x1; i++)
            {
                float dx = i + 0.5f - x, dy = j + 0.5f - y, d2 = dx * dx + dy * dy, c;
                if (soft) { c = 1f - d2 / (r * r); if (c <= 0f) continue; c *= c; }
                else { c = Math.Clamp(r + 0.5f - MathF.Sqrt(d2), 0f, 1f); if (c <= 0f) continue; }
                px[j * w + i] = Mix(px[j * w + i], cr, cg, cb, Math.Min(1f, a * c));
            }
    }

    // Satu tetes yang kabur karena gerak: ekor transparan, kepala terang; x, y = kepala
    static void Streak(int[] px, int w, int h, float x, float y, float slant, float len, float width, float a)
    {
        float hw = width * 0.5f * MathF.Sqrt(1f + slant * slant);
        int y0 = Math.Max(0, (int)(y - len)), y1 = Math.Min(h - 1, (int)y);
        for (int j = y0; j <= y1; j++)
        {
            float u = 1f - (y - j - 0.5f) / len;
            if (u <= 0f || u > 1.05f) continue;
            float k = a * u * u * (u > 0.93f ? 0.75f : 1f), xc = x + slant * (y - j - 0.5f);
            int xa = Math.Max(0, (int)MathF.Floor(xc - hw - 0.5f)), xb = Math.Min(w - 1, (int)MathF.Ceiling(xc + hw + 0.5f));
            for (int i = xa; i <= xb; i++)
            {
                float d = MathF.Abs(i + 0.5f - xc), c = Math.Min(1f, hw + 0.5f - d);
                if (c <= 0f) continue;
                if (hw > 1.1f) c *= 1f - 0.55f * (d / (hw + 0.5f));                 // tetes dekat: lembut di tepi
                px[j * w + i] = Mix(px[j * w + i], 214, 228, 248, Math.Min(1f, k * c));
            }
        }
    }

    /// <summary>Hujan berkedalaman: jauh = halus, rapat, redup; dekat = besar, cepat, kabur. Lapisan tengah memercik di "tanah".</summary>
    public static void Rain(int[] px, int w, int h, float W, float H, float q, float s, double t, int kind, float dens)
    {
        bool drizzle = kind == 5;
        float slant = (kind == 8 ? 0.30f : kind == 6 ? 0.18f : 0.08f) + 0.03f * MathF.Sin((float)(t % 1000.0) * 0.5f), hs = slant * H;
        int n = (int)((drizzle ? 200 : kind == 6 ? 440 : 520) * dens);
        for (int i = 0; i < n; i++)
        {
            float h1 = Hash(i, 1), z = 0.34f + 0.92f * h1 * h1;                       // kedalaman: kebanyakan jauh
            float len = (drizzle ? 9f : 30f) * s * z * (0.75f + 0.5f * Hash(i, 2)), v = (drizzle ? 250f : 780f) * s * z * (0.9f + 0.2f * Hash(i, 3));
            float gy = H * (1f - (1.26f - z) * 0.11f), after = z > 0.55f ? 0.30f * v : 0f, period = gy + len + after;
            float m = (float)((Hash(i, 4) * (double)period + t * v) % period), x0 = Hash(i, 5) * (W + hs);
            bool near = z > 1.02f;
            float a = near ? 0.26f : 0.20f + 0.58f * z * (0.6f + 0.4f * Hash(i, 6));
            if (m < gy + len)
            {
                float hy = Math.Min(m, gy), cut = m - hy;                              // bagian yang sudah menyentuh tanah hilang
                Streak(px, w, h, (x0 - slant * hy) * q, hy * q, slant, Math.Max(0.5f, (len - cut) * q), Math.Max(0.75f, (near ? 2.8f : 1.35f * z) * s * q), a);
            }
            if (after > 0f && m > gy)
            {
                float u = Math.Min(1f, (m - gy) / (len + after)), iu = 1f - u, xi = x0 - slant * gy, rr = (1f + 9f * u) * s * z;
                for (int k = 0; k < 18; k++)                                           // riak pipih (perspektif)
                {
                    float an = k * 0.349f;
                    Dot(px, w, h, (xi + MathF.Cos(an) * rr) * q, (gy + MathF.Sin(an) * rr * 0.27f) * q, Math.Max(0.6f, 0.7f * s * q), 214, 228, 248, 0.34f * iu * iu * z, false);
                }
                if (u < 0.6f)
                    for (int k = 0; k < 4; k++)                                        // mahkota percikan
                    {
                        float ku = u / 0.6f, vx = (Hash(i * 5 + k, 7) - 0.5f) * 26f, up = 5f + 9f * Hash(i * 5 + k, 8);
                        Dot(px, w, h, (xi + vx * ku * s * z) * q, (gy - 4f * ku * (1f - ku) * up * s * z) * q, Math.Max(0.6f, 0.85f * s * z * q), 226, 238, 252, 0.6f * (1f - ku), false);
                    }
            }
        }
    }

    /// <summary>Salju berkedalaman: kepingan jauh kecil dan tajam, yang dekat besar dan di luar fokus.</summary>
    public static void Snow(int[] px, int w, int h, float W, float H, float q, float s, double t)
    {
        for (int i = 0; i < 300; i++)
        {
            float h1 = Hash(i, 11), z = 0.28f + 1.05f * h1 * h1 * h1;
            bool near = z > 0.95f;
            float v = (24f + 22f * Hash(i, 12)) * s * (0.5f + z), span = H + 60f * s, r = (1.35f + 1.7f * Hash(i, 13)) * s * (0.45f + z * 0.8f);
            float y = (float)((Hash(i, 14) * (double)span + t * v) % span) - 30f * s;
            float ph = (float)(t % 6283.185) , x = Hash(i, 15) * (W + 40f * s) - 20f * s
                      + MathF.Sin(ph * (0.4f + 0.5f * Hash(i, 16)) + i * 1.3f) * 13f * s * z + MathF.Sin(ph * (1.1f + 0.7f * Hash(i, 17)) + i) * 3.5f * s * z;
            float a = near ? 0.34f : 0.45f + 0.50f * Math.Min(1f, z);
            if (near) Dot(px, w, h, x * q, y * q, r * 3.1f * q, 244, 249, 255, a, true);
            else
            {
                Dot(px, w, h, x * q, y * q, Math.Max(0.7f, r * q), 246, 250, 255, a, r * q > 1.6f);
                if (z > 0.6f) Dot(px, w, h, (x - r * 0.25f) * q, (y - r * 0.3f) * q, r * 0.55f * q, 255, 255, 255, a * 0.8f, true);      // sisi terang: kesan bulat
            }
        }
    }

    // Tekstur derau yang menyambung di tepinya, dipakai kabut dan pita bintang
    const int NW = 256, NH = 128;
    static byte[]? _noise;

    static float Tile(float x, float y, int px, int py, int seed)
    {
        int xi = (int)MathF.Floor(x), yi = (int)MathF.Floor(y);
        float fx = x - xi, fy = y - yi, u = fx * fx * (3f - 2f * fx), v = fy * fy * (3f - 2f * fy);
        int x0 = xi % px, x1 = (xi + 1) % px, y0 = yi % py, y1 = (yi + 1) % py;
        float a = Hash(x0 + y0 * 131, seed), b = Hash(x1 + y0 * 131, seed), c = Hash(x0 + y1 * 131, seed), d = Hash(x1 + y1 * 131, seed);
        return a + (b - a) * u + (c - a) * v + (a - b - c + d) * u * v;
    }

    static byte[] Noise()
    {
        if (_noise != null) return _noise;
        var n = new byte[NW * NH];
        for (int y = 0; y < NH; y++)
            for (int x = 0; x < NW; x++)
            {
                float sum = 0f, amp = 0.5f; int p = 4;
                for (int o = 0; o < 5; o++) { sum += amp * Tile(x * p / (float)NW, y * p / (float)NH, p, p, 40 + o); amp *= 0.55f; p *= 2; }
                n[y * NW + x] = (byte)(Math.Clamp((sum / 1.06f - 0.22f) * 1.75f, 0f, 1f) * 255f);
            }
        _noise = n;
        return n;
    }

    static float Sample(byte[] n, float x, float y)
    {
        int xi = (int)MathF.Floor(x), yi = (int)MathF.Floor(y);
        float fx = x - xi, fy = y - yi;
        int x0 = xi & (NW - 1), x1 = (xi + 1) & (NW - 1), y0 = (yi & (NH - 1)) * NW, y1 = ((yi + 1) & (NH - 1)) * NW;
        float a = n[y0 + x0] + (n[y0 + x1] - n[y0 + x0]) * fx, b = n[y1 + x0] + (n[y1 + x1] - n[y1 + x0]) * fx;
        return (a + (b - a) * fy) / 255f;
    }

    /// <summary>Kabut bervolume: tiga lapis derau dengan skala dan laju berbeda (dekat = besar, cepat, rendah). from = tinggi mulai (0..1).</summary>
    public static void Fog(int[] px, int w, int h, float W, float H, float q, float s, double t, float strength, float from, int cr, int cg, int cb)
    {
        var n = Noise();
        float inv = 1f / (q * s), o1 = (float)(t * 2.2 % 4096.0), o2 = (float)(t * 4.6 % 4096.0), o3 = (float)(t * 8.5 % 4096.0);
        int y0 = Math.Max(0, (int)(from * h)) & ~1;
        for (int j = y0; j < h; j += 2)
        {
            float v = (j + 1f) / h, y = (j + 1f) * inv, env = Ss(from, Math.Min(1f, from + 0.45f), v) * strength;
            if (env <= 0.003f) continue;
            float w1 = 0.9f - 0.5f * v, w2 = 0.8f, w3 = 1.3f * v;
            for (int i = 0; i < w; i += 2)
            {
                float x = (i + 1f) * inv;
                float d = w1 * Sample(n, x * 0.85f + o1, y * 1.15f) + w2 * Sample(n, x * 0.50f + 70f + o2, y * 0.74f + 31f) + w3 * Sample(n, x * 0.28f + 140f + o3, y * 0.46f + 77f);
                float a = Math.Clamp((d - 0.62f) * 0.62f, 0f, 0.92f) * env;
                if (a <= 0.004f) continue;
                float lum = 0.80f + 0.26f * d - 0.10f * v;                               // gumpalan tebal lebih terang di atas
                int r = Math.Min(255, (int)(cr * lum)), g = Math.Min(255, (int)(cg * lum)), b = Math.Min(255, (int)(cb * lum)), p = j * w + i;
                px[p] = Mix(px[p], r, g, b, a);
                if (i + 1 < w) px[p + 1] = Mix(px[p + 1], r, g, b, a);
                if (j + 1 < h) { px[p + w] = Mix(px[p + w], r, g, b, a); if (i + 1 < w) px[p + w + 1] = Mix(px[p + w + 1], r, g, b, a); }
            }
        }
    }

    /// <summary>Bintang dengan suhu warna dan kelip berbeda; yang terang berpendar.</summary>
    public static void Stars(int[] px, int w, int h, float W, float H, float q, float s, double t, int count, float mx, float my, float mr)
    {
        float ph = (float)(t % 6283.185);
        for (int i = 0; i < count; i++)
        {
            float m = Hash(i, 21), mag = m * m * m, tw = 0.72f + 0.28f * MathF.Sin(ph * (0.8f + 2.2f * Hash(i, 22)) + i * 1.7f), k = Hash(i, 23);
            float x = Hash(i, 24) * W, y = Hash(i, 25) * H * 0.72f, a = (0.22f + 0.78f * mag) * tw * (1f - 0.55f * y / (H * 0.72f));
            if ((x - mx) * (x - mx) + (y - my) * (y - my) < mr * mr) continue;               // tidak menembus bulan
            int r = k < 0.25f ? 255 : k < 0.6f ? 236 : 200, g = k < 0.25f ? 224 : k < 0.6f ? 240 : 218, b = k < 0.25f ? 190 : 255;
            Dot(px, w, h, x * q, y * q, Math.Max(0.55f, (0.5f + 0.75f * mag) * s * q), r, g, b, a, false);
            if (mag > 0.45f) Dot(px, w, h, x * q, y * q, 5.5f * s * q * mag, r, g, b, 0.22f * tw, true);
        }
    }

    /// <summary>Pita Bima Sakti samar untuk malam cerah.</summary>
    public static void MilkyWay(int[] px, int w, int h, float q, float s)
    {
        var n = Noise();
        for (int j = 0; j < h * 3 / 4; j++)
            for (int i = 0; i < w; i++)
            {
                float u = i / (float)w, v = j / (float)h, d = (v - 0.52f + 0.62f * u) / 0.20f, e = MathF.Exp(-d * d);
                if (e < 0.03f) continue;
                float f = Sample(n, i / (q * s) * 0.9f, j / (q * s) * 0.9f), dust = Sample(n, i / (q * s) * 0.5f + 90f, j / (q * s) * 0.6f + 40f);
                float a = e * (0.25f + 0.75f * f) * (1f - 0.75f * dust * MathF.Exp(-d * d * 6f)) * (1f - v);
                px[j * w + i] = Add(px[j * w + i], (int)(52f * a), (int)(54f * a), (int)(74f * a));
            }
    }

    /// <summary>Matahari: cakram menyilaukan, halo yang jatuh seperti optik mata, dan berkas halus tak beraturan.</summary>
    public static void Sun(int[] px, int w, int h, float cx, float cy, float r, float a)
    {
        float e = r * 6.5f;
        int x0 = Math.Max(0, (int)(cx - e)), x1 = Math.Min(w - 1, (int)(cx + e)), y0 = Math.Max(0, (int)(cy - e)), y1 = Math.Min(h - 1, (int)(cy + e));
        for (int j = y0; j <= y1; j++)
            for (int i = x0; i <= x1; i++)
            {
                float dx = i + 0.5f - cx, dy = j + 0.5f - cy, d = MathF.Sqrt(dx * dx + dy * dy) / r;
                if (d >= 6.5f) continue;
                float an = (MathF.Atan2(dy, dx) / MathF.PI + 1f) * 0.5f;
                float ray = 0.55f * Tile(an * 22f, 0.5f, 22, 4, 61) + 0.45f * Tile(an * 58f, 0.5f, 58, 4, 62);
                float fade = Ss(6.5f, 2.0f, d), halo = 0.75f / (1f + d * d * 0.9f) * fade, beam = 0.30f * ray * ray * MathF.Exp(-d * 0.42f) * fade, core = Ss(1.12f, 0.80f, d);
                float k = (halo + beam) * a;
                int p = j * w + i;
                int c = Add(px[p], (int)(255f * k), (int)(214f * k), (int)(142f * k));
                px[p] = core > 0f ? Mix(c, 255, 252, 240, core * a) : c;
            }
    }

    // Bulan
    sealed class MoonShot { public float R, Phase; public int N; public byte[] A = Array.Empty<byte>(), L = Array.Empty<byte>(); }
    static readonly List<MoonShot> _moons = new();      // per ukuran: halaman biasa dan lapisan luncur

    static float MoonHeight(float x, float y, float z)
    {
        float hgt = 0f;
        for (int i = 0; i < 90; i++)                                                  // kawah: dasar cekung, bibir menonjol
        {
            float cz = Hash(i, 31) * 1.7f - 0.7f, an = Hash(i, 32) * 6.2832f, cr = MathF.Sqrt(Math.Max(0f, 1f - cz * cz)), sz = 0.035f + 0.15f * Hash(i, 33) * Hash(i, 34) * Hash(i, 35);
            float dx = x - cr * MathF.Cos(an), dy = y - cr * MathF.Sin(an), dz = z - cz, d = MathF.Sqrt(dx * dx + dy * dy + dz * dz) / sz;
            if (d < 1.5f) hgt += sz * (d < 1f ? 0.55f * d * d - 0.32f : 0.23f * Ss(1.5f, 1f, d));
        }
        return hgt;
    }

    static float Soft3(float x, float y, float z, int seed)
    {
        float a = Tile(x * 2.1f + 9f, y * 2.1f + 9f, 64, 64, seed), b = Tile(y * 2.1f + 21f, z * 2.1f + 21f, 64, 64, seed + 1), c = Tile(x * 5.3f + 33f, y * 5.3f + 33f, 64, 64, seed + 2);
        return a * 0.45f + b * 0.33f + c * 0.22f;
    }

    /// <summary>Fase bulan 0..1 (0 baru, 0,5 purnama) untuk hari sejak 6 Jan 2000 18:14 UTC.</summary>
    public static float MoonPhase(double days) { double p = days / 29.530588853; return (float)(p - Math.Floor(p)); }

    /// <summary>Bulan sebagai bola: laut gelap, kawah berbayang di dekat garis malam, dan cahaya bumi samar di sisi gelap.</summary>
    public static void Moon(int[] px, int w, int h, float cx, float cy, float r, float phase, float a)
    {
        phase = phase < 0.5f ? Math.Clamp(phase, 0.09f, 0.5f) : Math.Clamp(phase, 0.5f, 0.91f);          // bulan baru tetap terlihat sebagai sabit tipis
        int n = (int)MathF.Ceiling(r) * 2 + 4;
        var shot = _moons.Find(m => m.R == r && MathF.Abs(m.Phase - phase) <= 0.004f);
        if (shot == null)
        {
            var ma = new byte[n * n]; var ml = new byte[n * n];
            float an = phase * 6.2832f, lx0 = MathF.Sin(an), lz = -MathF.Cos(an), lx = lx0 * 0.94f, ly = -lx0 * 0.34f;       // sedikit miring
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                {
                    float x = (i + 0.5f - n / 2f) / r, y = (j + 0.5f - n / 2f) / r, d2 = x * x + y * y, cov = Math.Clamp((1f - MathF.Sqrt(d2)) * r + 0.5f, 0f, 1f);
                    if (cov <= 0f) continue;
                    float z = MathF.Sqrt(Math.Max(0.0004f, 1f - Math.Min(1f, d2)));
                    float h0 = MoonHeight(x, y, z), hx = MoonHeight(x + 0.03f, y, z) - h0, hy = MoonHeight(x, y + 0.03f, z) - h0;
                    float nx = x - hx * 7f, ny = y - hy * 7f, nl = 1f / MathF.Sqrt(nx * nx + ny * ny + z * z);
                    float lam = Math.Max(0f, (nx * lx + ny * ly + z * lz) * nl);
                    float mare = Ss(0.40f, 0.70f, Soft3(x * 0.9f, y * 0.9f, z, 71)), alb = 1f - 0.34f * mare + 0.12f * (Soft3(x * 3f, y * 3f, z * 3f, 75) - 0.5f);
                    float lum = MathF.Pow(lam, 0.62f) * alb;
                    ml[j * n + i] = (byte)(Math.Clamp(lum + 0.055f * alb, 0f, 1f) * 255f);
                    ma[j * n + i] = (byte)(cov * 255f);
                }
            shot = new MoonShot { R = r, Phase = phase, N = n, A = ma, L = ml };
            if (_moons.Count >= 3) _moons.RemoveAt(0);
            _moons.Add(shot);
        }
        n = shot.N;
        int ox = (int)MathF.Round(cx - n / 2f), oy = (int)MathF.Round(cy - n / 2f);
        for (int j = 0; j < n; j++)
            for (int i = 0; i < n; i++)
            {
                int x = ox + i, y = oy + j;
                if (x < 0 || y < 0 || x >= w || y >= h || shot.A[j * n + i] == 0) continue;
                float l = shot.L[j * n + i] / 255f, c = shot.A[j * n + i] / 255f * a;
                int p = y * w + x;
                px[p] = Add(Mix(px[p], 10, 14, 28, c * 0.55f * Math.Min(1f, l * 4f)), (int)(246f * l * c), (int)(243f * l * c), (int)(232f * l * c));
            }
    }

    // Petir
    internal sealed class Bolt { public byte[] Core = Array.Empty<byte>(), Glow = Array.Empty<byte>(); public int W, H; public long Id; public float X, Y; }
    static Bolt? _bolt; static long _building = -1;

    /// <summary>Terang petir 0..1 pada ms ke-m sejak sambaran: rintisan redup, sambaran utama, lalu dua susulan yang makin lemah.</summary>
    public static float Pulse(float m)
    {
        if (m < 0f || m > 800f) return 0f;
        float v = m < 45f ? 0.16f * m / 45f : MathF.Exp(-(m - 45f) / 75f);
        if (m > 185f) v += 0.72f * MathF.Exp(-(m - 185f) / 60f);
        if (m > 330f) v += 0.42f * MathF.Exp(-(m - 330f) / 130f);
        return Math.Min(1f, v);
    }

    static void Stamp(float[] f, int w, int h, float x, float y, float r, float v)
    {
        int x0 = Math.Max(0, (int)(x - r - 1f)), x1 = Math.Min(w - 1, (int)(x + r + 1f)), y0 = Math.Max(0, (int)(y - r - 1f)), y1 = Math.Min(h - 1, (int)(y + r + 1f));
        for (int j = y0; j <= y1; j++)
            for (int i = x0; i <= x1; i++)
            {
                float dx = i + 0.5f - x, dy = j + 0.5f - y, c = Math.Clamp(r + 0.5f - MathF.Sqrt(dx * dx + dy * dy), 0f, 1f) * v;
                if (c > f[j * w + i]) f[j * w + i] = c;
            }
    }

    // Garis patah acak (perpindahan titik tengah) yang menipis ke ujung; cabang tumbuh dari titik-titiknya
    static void Arc(float[] f, int w, int h, float x0, float y0, float x1, float y1, float width, float v, int level, int seed)
    {
        const int N = 64;
        var xs = new float[N + 1]; var ys = new float[N + 1];
        xs[0] = x0; ys[0] = y0; xs[N] = x1; ys[N] = y1;
        float len = MathF.Sqrt((x1 - x0) * (x1 - x0) + (y1 - y0) * (y1 - y0)), amp = len * 0.115f;
        for (int st = N; st > 1; st /= 2)
        {
            for (int i = 0; i < N; i += st)
            {
                int m = i + st / 2;
                float k = (Hash(seed + m, 41) - 0.5f) * 2f * amp, nx = -(y1 - y0) / len, ny = (x1 - x0) / len;
                xs[m] = (xs[i] + xs[i + st]) * 0.5f + nx * k; ys[m] = (ys[i] + ys[i + st]) * 0.5f + ny * k * 0.6f;
            }
            amp *= 0.56f;
        }
        for (int i = 0; i < N; i++)
        {
            float u = i / (float)N, dx = xs[i + 1] - xs[i], dy = ys[i + 1] - ys[i], l = MathF.Sqrt(dx * dx + dy * dy), tp = level == 0 ? 1f - 0.35f * u : 1f - 0.85f * u;
            int n = Math.Max(1, (int)(l * 1.6f));
            for (int k = 0; k < n; k++) Stamp(f, w, h, xs[i] + dx * k / n, ys[i] + dy * k / n, width * 0.5f * tp, v * (0.35f + 0.65f * tp));
            if (level < 3 && i > 5 && i < N - 6 && Hash(seed + i, 42 + level) < (level == 0 ? 0.15f : 0.07f))
            {
                float side = Hash(seed + i, 46) < 0.5f ? -1f : 1f, ang = MathF.Atan2(y1 - y0, x1 - x0) + side * (0.35f + 0.75f * Hash(seed + i, 47)), bl = len * (1f - u * 0.6f) * (0.14f + 0.30f * Hash(seed + i, 48));
                Arc(f, w, h, xs[i], ys[i], xs[i] + MathF.Cos(ang) * bl, ys[i] + MathF.Sin(ang) * bl, width * 0.55f, v * 0.55f, level + 1, seed * 3 + i * 17 + 5);
            }
        }
    }

    static void Blur(float[] f, float[] tmp, int w, int h, int r)
    {
        float k = 1f / (2 * r + 1);
        for (int pass = 0; pass < 2; pass++)
        {
            for (int y = 0; y < h; y++)
            {
                float sum = 0f; int o = y * w;
                for (int x = 0; x <= r && x < w; x++) sum += f[o + x];
                for (int x = 0; x < w; x++) { tmp[o + x] = sum * k; if (x + r + 1 < w) sum += f[o + x + r + 1]; if (x - r >= 0) sum -= f[o + x - r]; }
            }
            for (int x = 0; x < w; x++)
            {
                float sum = 0f;
                for (int y = 0; y <= r && y < h; y++) sum += tmp[y * w + x];
                for (int y = 0; y < h; y++) { f[y * w + x] = sum * k; if (y + r + 1 < h) sum += tmp[(y + r + 1) * w + x]; if (y - r >= 0) sum -= tmp[(y - r) * w + x]; }
            }
        }
    }

    static Bolt BuildBolt(int w, int h, float s, long id, float x0, float y0)
    {
        int sd = (int)(id % 100003) * 37 + 11;
        float x1 = x0 + w * 0.34f * (Hash(sd, 53) - 0.5f), y1 = h * (0.70f + 0.16f * Hash(sd, 54));
        var f = new float[w * h]; var tmp = new float[w * h];
        Arc(f, w, h, x0, y0, x1, y1, 2.3f * s, 1f, 0, sd);
        var b = new Bolt { W = w, H = h, Id = id, X = x0 / w, Y = y0 / h, Core = new byte[w * h], Glow = new byte[w * h] };
        for (int i = 0; i < f.Length; i++) {
            f[i] *= Ss(y0 - 2f * s, y0 + h * 0.07f, i / w);                           // pangkalnya muncul dari dalam awan, bukan ujung yang terpotong
            b.Core[i] = (byte)(Math.Min(1f, f[i]) * 255f);
        }
        var sum = new float[w * h];
        for (int p = 0; p < 3; p++)                                                   // pendar bertingkat: rapat, sedang, lebar
        {
            Blur(f, tmp, w, h, Math.Max(1, (int)((p == 0 ? 1.6f : p == 1 ? 5f : 15f) * s)));
            float k = p == 0 ? 0.85f : p == 1 ? 1.35f : 2.1f;
            for (int i = 0; i < f.Length; i++) sum[i] += f[i] * k;
        }
        for (int i = 0; i < sum.Length; i++) b.Glow[i] = (byte)(Math.Min(1f, sum[i]) * 255f);
        return b;
    }

    /// <summary>Petir untuk sambaran ke-id dari titik (x0, y0); disiapkan di latar sebelum waktunya (ahead). Null bila belum siap.</summary>
    public static Bolt? GetBolt(int w, int h, float s, long id, float x0, float y0, bool ahead)
    {
        var b = _bolt;
        if (b != null && b.Id == id) return b;
        if (!ahead) return null;
        if (System.Threading.Interlocked.Exchange(ref _building, id) != id)
            Task.Run(() => { try { _bolt = BuildBolt(w, h, s, id, x0, y0); } catch { } finally { System.Threading.Interlocked.Exchange(ref _building, -1); } });
        return null;
    }

    /// <summary>Gambar petir (dijumlahkan ke langit); grow 0..1 = seberapa jauh rintisannya sudah turun.</summary>
    public static void DrawBolt(int[] px, int w, int h, Bolt b, float v, float grow)
    {
        float sx = b.W / (float)w, sy = b.H / (float)h;
        int gl = (int)(v * 256f), y1 = Math.Min(h, (int)(h * (b.Y + (1f - b.Y) * grow)));
        for (int j = 0; j < y1; j++)
        {
            int o = Math.Min(b.H - 1, (int)((j + 0.5f) * sy)) * b.W;
            for (int i = 0; i < w; i++)
            {
                int p = o + Math.Min(b.W - 1, (int)((i + 0.5f) * sx)), g = b.Glow[p];
                if (g == 0) continue;
                g = g * gl >> 8; int c = b.Core[p] * gl >> 8;
                px[j * w + i] = Add(px[j * w + i], (g * 132 >> 8) + c, (g * 150 >> 8) + c, (g * 235 >> 8) + c);
            }
        }
    }

    /// <summary>Cahaya kilat dari dalam awan: menerangi yang sudah tergambar di sekitar (cx, cy), makin jauh makin lemah.</summary>
    public static void FlashLight(int[] px, int w, int h, float cx, float cy, float v)
    {
        float ir = 1f / (w * 0.62f);
        for (int j = 0; j < h; j++)
        {
            float dy = (j - cy) * ir * 1.35f;
            for (int i = 0; i < w; i++)
            {
                float dx = (i - cx) * ir, k = v * (0.16f + 1.05f / (1f + 5f * (dx * dx + dy * dy)));
                int c = px[j * w + i], m = 256 + (int)(k * 300f), a = (int)(k * 26f);
                px[j * w + i] = -16777216 | Math.Min(255, ((((c >> 16) & 255) * m) >> 8) + a) << 16 | Math.Min(255, ((((c >> 8) & 255) * m) >> 8) + a + (a >> 3)) << 8 | Math.Min(255, (((c & 255) * m) >> 8) + a + (a >> 1));
            }
        }
    }
}
