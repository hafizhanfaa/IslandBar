namespace IslandBar;

/// <summary>Font angka suhu: Segoe UI Light (angka besar) / Semilight (angka sedang), tipis dan bersih. Bila tidak ada, font antarmuka bawaan. Ukuran dalam piksel.</summary>
static class TempFont
{
    static readonly Dictionary<int, Font> _c = new();
    static readonly string? _light = Pick("Segoe UI Light"), _semi = Pick("Segoe UI Semilight");

    internal static string? Pick(string name)
    {
        try { using var fc = new System.Drawing.Text.InstalledFontCollection(); return fc.Families.Any(f => f.Name == name) ? name : null; }
        catch { return null; }
    }

    public static Font Get(float px)
    {
        int k = (int)Math.Round(px * 4);
        lock (_c)
        {
            if (!_c.TryGetValue(k, out var f))
            {
                if (_c.Count > 24) { foreach (var o in _c.Values) o.Dispose(); _c.Clear(); }
                string? face = px >= 40f ? _light ?? _semi : _semi ?? _light;
                FontFamily fam;
                try { fam = face != null ? new FontFamily(face) : SystemFonts.MessageBoxFont?.FontFamily ?? FontFamily.GenericSansSerif; }
                catch { fam = FontFamily.GenericSansSerif; }
                _c[k] = f = new Font(fam, k / 4f, FontStyle.Regular, GraphicsUnit.Pixel);
            }
            return f;
        }
    }
}
