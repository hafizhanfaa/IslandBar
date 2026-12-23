using Microsoft.Win32;

namespace IslandBar;

/// <summary>Pengaturan aplikasi (disimpan di registry HKCU\Software\IslandBar). Perubahan langsung berlaku lewat <see cref="Changed"/>.</summary>
internal static class Settings
{
    const string Key = @"Software\IslandBar";

    /// <summary>Dipanggil (di thread UI) setelah pengaturan disimpan.</summary>
    public static event Action? Changed;

    public static bool BarLeft { get; set; } = false;              // bar di sisi kiri taskbar (menggantikan tempat widget Windows)
    public static int Monitor { get; set; } = 0;                   // monitor tempat bar tampil: 0 = taskbar utama, 1 = monitor kedua, 2 = kedua monitor
    public static int PopupMode { get; set; } = 0;                 // cara membuka popup: 0 = arahkan kursor (hover), 1 = klik
    public static int SpectrumMode { get; set; } = 1;              // 0 = frekuensi (bass kiri .. treble kanan), 1 = posisi stereo (kiri .. tengah .. kanan)
    public static bool BarDrag { get; set; } = false;              // posisi bar manual: bar bisa diseret sepanjang taskbar
    public static string BarOrder { get; set; } = "MBW";             // urutan pil kiri ke kanan: M lagu, B baterai, W cuaca (diatur dengan seret)
    public static bool CompactBar { get; set; } = false;           // bar lagu ringkas: cover + spektrum saja
    public static bool CompactWeather { get; set; } = false;       // pil cuaca ringkas: ikon saja
    public static int WeatherPill { get; set; } = 0;               // isi pil cuaca: 0 = ringkas (suhu), 1 = detail (suhu, kondisi, tertinggi / terendah, peluang hujan)
    public static bool BlurBackground { get; set; } = true;        // latar popup = cover diburamkan
    public static bool TrackTransition { get; set; } = true;       // crossfade saat lagu berganti
    public static bool SmartAccent { get; set; } = true;           // warna aksen: true = warna dominan cover, false = rata-rata cover
    public static bool ClickLyricSeek { get; set; } = true;        // klik baris lirik = lompat
    public static bool KeyboardSeek { get; set; } = true;          // panah / Ctrl+Alt+panah = seek
    public static int SeekStepSec { get; set; } = 5;
    public static int ScrollSpeed { get; set; } = 3;               // kepekaan gulir lirik 1-10 (3 = 0,15 baris per langkah roda)
    public static bool HideOnFullscreen { get; set; } = true;      // sembunyi saat game / video layar penuh
    public static bool MusicBar { get; set; } = true;              // pil lagu ditampilkan (mati = hanya pil cuaca)
    public static bool WeatherBar { get; set; } = true;            // tanpa musik: bar menampilkan cuaca
    public static string WeatherPlaces { get; set; } = "";         // wilayah tersimpan, dipisah "|"
    public static bool WeatherAlerts { get; set; } = true;         // spanduk peringatan cuaca buruk
    public static bool BatterySaver { get; set; } = true;          // saat memakai baterai: animasi latar (spektrum, awan, hujan) dibatasi ±30 fps
    public static int Lang { get; set; } = 0;                      // bahasa tampilan cuaca: 0 Indonesia, 1 English
    public static int Theme { get; set; } = 0;                     // tema menu tray dan jendela Pengaturan: 0 = ikut Windows, 1 = gelap, 2 = terang
    public static int TempUnit { get; set; } = 0;                  // 0 Celsius, 1 Fahrenheit, 2 Kelvin
    public static string WeatherCity { get; set; } = "";           // kosong = lokasi otomatis; (opsional) isi di registri untuk memilih kota

    static Settings() => Load();

    static bool B(RegistryKey? k, string n, bool d) => k?.GetValue(n) is int v ? v != 0 : d;

    public static void Load()
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(Key);
            BarLeft = B(k, nameof(BarLeft), false);
            SpectrumMode = k?.GetValue(nameof(SpectrumMode)) is int sm ? Math.Clamp(sm, 0, 1) : 1;
            SmartAccent = B(k, nameof(SmartAccent), true);
            PopupMode = k?.GetValue(nameof(PopupMode)) is int pm ? Math.Clamp(pm, 0, 1) : 0;
            Monitor = k?.GetValue(nameof(Monitor)) is int mo ? Math.Clamp(mo, 0, 2) : 0;
            CompactBar = B(k, nameof(CompactBar), false);
            CompactWeather = B(k, nameof(CompactWeather), false);
            WeatherPill = k?.GetValue(nameof(WeatherPill)) is int wp ? Math.Clamp(wp, 0, 1) : 0;
            BarDrag = B(k, nameof(BarDrag), false);
            BarOrder = PillOrder.Norm(k?.GetValue(nameof(BarOrder)) as string ?? (B(k, "PillSwap", false) ? "WBM" : "MBW"));
            BlurBackground = B(k, nameof(BlurBackground), true);
            TrackTransition = true;                                  // tak ada lagi di menu: selalu aktif
            ClickLyricSeek = B(k, nameof(ClickLyricSeek), true);
            KeyboardSeek = B(k, nameof(KeyboardSeek), true);
            HideOnFullscreen = B(k, nameof(HideOnFullscreen), true);
            SeekStepSec = k?.GetValue(nameof(SeekStepSec)) is int st ? Math.Clamp(st, 1, 60) : 5;
            ScrollSpeed = k?.GetValue(nameof(ScrollSpeed)) is int sp ? Math.Clamp(sp, 1, 10) : 3;
            MusicBar = B(k, nameof(MusicBar), true);
            WeatherBar = B(k, nameof(WeatherBar), true);
            WeatherAlerts = B(k, nameof(WeatherAlerts), true);
            BatterySaver = B(k, nameof(BatterySaver), true);
            Lang = k?.GetValue(nameof(Lang)) is int lg ? Math.Clamp(lg, 0, 1) : 0;
            Theme = k?.GetValue(nameof(Theme)) is int th ? Math.Clamp(th, 0, 2) : 0;
            TempUnit = k?.GetValue(nameof(TempUnit)) is int tu ? Math.Clamp(tu, 0, 2) : 0;
            WeatherCity = k?.GetValue(nameof(WeatherCity)) as string ?? "";
            WeatherPlaces = k?.GetValue(nameof(WeatherPlaces)) as string ?? "";
        }
        catch { }
    }

    public static void Save()
    {
        try
        {
            using var k = Registry.CurrentUser.CreateSubKey(Key);
            void W(string n, bool v) => k.SetValue(n, v ? 1 : 0, RegistryValueKind.DWord);
            W(nameof(BarLeft), BarLeft);
            k.SetValue(nameof(SpectrumMode), Math.Clamp(SpectrumMode, 0, 1), RegistryValueKind.DWord);
            k.SetValue(nameof(PopupMode), Math.Clamp(PopupMode, 0, 1), RegistryValueKind.DWord);
            k.SetValue(nameof(Monitor), Math.Clamp(Monitor, 0, 2), RegistryValueKind.DWord);
            W(nameof(CompactBar), CompactBar);
            W(nameof(CompactWeather), CompactWeather);
            k.SetValue(nameof(WeatherPill), Math.Clamp(WeatherPill, 0, 1), RegistryValueKind.DWord);
            W(nameof(BlurBackground), BlurBackground);
            W(nameof(TrackTransition), TrackTransition);
            W(nameof(SmartAccent), SmartAccent);
            W(nameof(ClickLyricSeek), ClickLyricSeek);
            W(nameof(KeyboardSeek), KeyboardSeek);
            W(nameof(HideOnFullscreen), HideOnFullscreen);
            k.SetValue(nameof(SeekStepSec), Math.Clamp(SeekStepSec, 1, 60), RegistryValueKind.DWord);
            k.SetValue(nameof(ScrollSpeed), Math.Clamp(ScrollSpeed, 1, 10), RegistryValueKind.DWord);
            W(nameof(BarDrag), BarDrag);
            k.SetValue(nameof(BarOrder), BarOrder ?? "MBW", RegistryValueKind.String);
            W(nameof(MusicBar), MusicBar);
            W(nameof(WeatherBar), WeatherBar);
            W(nameof(WeatherAlerts), WeatherAlerts);
            W(nameof(BatterySaver), BatterySaver);
            k.SetValue(nameof(Lang), Math.Clamp(Lang, 0, 1), RegistryValueKind.DWord);
            k.SetValue(nameof(Theme), Math.Clamp(Theme, 0, 2), RegistryValueKind.DWord);
            k.SetValue(nameof(TempUnit), Math.Clamp(TempUnit, 0, 2), RegistryValueKind.DWord);
            k.SetValue(nameof(WeatherCity), WeatherCity ?? "", RegistryValueKind.String);
            k.SetValue(nameof(WeatherPlaces), WeatherPlaces ?? "", RegistryValueKind.String);
        }
        catch { }
        Changed?.Invoke();
    }

    /// <summary>Kembalikan semua pengaturan ke nilai bawaan.</summary>
    public static void ResetDefaults()
    {
        PopupMode = 0; Monitor = 0; BarLeft = false; BarDrag = false; BarOrder = "MBW"; CompactBar = false; CompactWeather = false; WeatherPill = 0; SpectrumMode = 1; BlurBackground = true; TrackTransition = true; SmartAccent = true;
        ClickLyricSeek = true; KeyboardSeek = true; SeekStepSec = 5; ScrollSpeed = 3;
        HideOnFullscreen = true; MusicBar = true; WeatherBar = true; WeatherAlerts = true; BatterySaver = true; Lang = 0; Theme = 0; TempUnit = 0; WeatherCity = ""; WeatherPlaces = "";
        Save();
    }

    /// <summary>Wilayah cuaca tersimpan (maks. 4).</summary>
    public static List<string> PlaceList() => (WeatherPlaces ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
    public static void SetPlaces(List<string> l) => WeatherPlaces = string.Join("|", l);
}
