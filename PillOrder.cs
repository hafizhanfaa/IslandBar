namespace IslandBar;

/// <summary>Urutan pil (M = lagu, W = cuaca; B = slot cadangan yang tidak dipakai) dari kiri ke kanan, tata letak berurutan, dan logika seretan bersama.</summary>
internal static class PillOrder
{
    public const string Default = "MBW";

    public static string Current => Norm(Settings.BarOrder);

    public static string Norm(string? s)
        => s is { Length: 3 } && s.Contains('M') && s.Contains('B') && s.Contains('W') ? s : Default;

    public static int Idx(char c) => c == 'M' ? 0 : c == 'B' ? 1 : 2;
    public static char Ch(int k) => k == 0 ? 'M' : k == 1 ? 'B' : 'W';

    // Posisi terakhir yang dihitung tata letak (piksel layar); dipakai seretan
    public static readonly int[] LastW = new int[3];       // lebar tiap pil (0 = tidak ada)
    public static readonly int[] LastX = new int[3];       // X slot tiap pil
    public static int LastGx, LastTotal, LastGap;

    /// <summary>X slot tiap jenis, berurutan dari <paramref name="start"/> ke kanan; jenis yang tidak ada (lebar 0) dilewati.</summary>
    public static void Place(string order, int[] width, int gap, int start, int[] xs)
    {
        int cur = start;
        foreach (char c in order)
        {
            int k = Idx(c);
            if (width[k] <= 0) { xs[k] = int.MinValue; continue; }
            xs[k] = cur;
            cur += width[k] + gap;
        }
    }

    public static int Total(int[] width, int gap)
    {
        int n = 0, t = 0;
        for (int k = 0; k < 3; k++) if (width[k] > 0) { n++; t += width[k]; }
        return n == 0 ? 0 : t + gap * (n - 1);
    }

    // Seretan: bar yang dipegang menempel di kursor, yang lain langsung meluncur ke slot baru saat tepi depan bar yang dipegang melewati titik tengahnya
    public static bool Active;
    public static int Self;
    public static readonly int?[] ForceX = new int?[3];
    public static readonly float[] BlurT = new float[3];
    static string _startOrder = Default, _newOrder = Default;
    static readonly int[] _w = new int[3], _x0 = new int[3];
    static int _gx, _total, _gap, _selfX0;

    public static bool Present(int k) => Active && _w[k] > 0;

    public static bool Begin(int self, int selfX)
    {
        int n = 0;
        for (int k = 0; k < 3; k++) { _w[k] = LastW[k]; _x0[k] = LastX[k]; if (_w[k] > 0) n++; }
        if (n < 2 || _w[self] <= 0) return false;
        _gx = LastGx; _total = LastTotal; _gap = LastGap;
        _startOrder = _newOrder = Current;
        _selfX0 = selfX; Self = self; Active = true;
        Array.Clear(ForceX); Array.Clear(BlurT);
        return true;
    }

    /// <summary>X bar yang dipegang untuk geseran dx; mengisi ForceX / BlurT bar lain.</summary>
    public static int Move(int dx)
    {
        int ws = _w[Self];
        int want = Math.Clamp(_selfX0 + dx, _gx, Math.Max(_gx, _gx + _total - ws));
        int si = _startOrder.IndexOf(Ch(Self));
        var lNot = new List<int>(); var rPass = new List<int>(); var lPass = new List<int>(); var rNot = new List<int>();
        for (int i = 0; i < 3; i++)
        {
            int k = Idx(_startOrder[i]);
            if (k == Self || _w[k] <= 0) continue;
            int mid = _x0[k] + _w[k] / 2;
            bool left = i < si;
            bool passed = left ? want < mid : want + ws > mid;
            (left ? (passed ? lPass : lNot) : (passed ? rPass : rNot)).Add(k);
        }
        var seq = new List<int>(); seq.AddRange(lNot); seq.AddRange(rPass); seq.Add(Self); seq.AddRange(lPass); seq.AddRange(rNot);

        int cur = _gx;
        foreach (int k in seq)
        {
            if (k != Self)
            {
                ForceX[k] = cur;
                int ov = Math.Min(want + ws, cur + _w[k]) - Math.Max(want, cur);
                float f = Math.Clamp(ov / (float)Math.Max(1, Math.Min(ws, _w[k])) * 1.6f, 0f, 1f);
                BlurT[k] = f * f * (3f - 2f * f);
            }
            cur += _w[k] + _gap;
        }

        // urutan baru ditulis ke slot jenis yang hadir; jenis yang tidak hadir tetap di tempatnya
        var chars = _startOrder.ToCharArray(); int n = 0;
        for (int i = 0; i < 3; i++) if (_w[Idx(_startOrder[i])] > 0) chars[i] = Ch(seq[n++]);
        _newOrder = new string(chars);
        return want;
    }

    /// <summary>Dilepas: simpan urutan baru (bila berubah).</summary>
    public static void End()
    {
        if (!Active) return;
        Active = false;
        Array.Clear(ForceX); Array.Clear(BlurT);
        if (_newOrder != _startOrder) Settings.BarOrder = _newOrder;
        Settings.Save();
    }
}
