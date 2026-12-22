using System.Globalization;
using System.Text.Json;

namespace IslandBar.Services;

internal sealed record WxHour(DateTime Time, float Temp, int Code, bool IsDay, int Pop, float Uv = -1f, float Rain = 0f, float Press = 0f);
internal sealed record WxDay(DateTime Date, float Min, float Max, int Code);
internal sealed record WxAlert(string Type, int Level, string Text);

/// <summary>Cuaca satu wilayah. Suhu selalu dalam Celsius; satuan tampilan diatur lewat <see cref="WeatherService.Deg"/>.</summary>
internal sealed class WxData
{
    public string Place { get; init; } = "";
    public float Temp { get; init; }
    public float Feels { get; init; }
    public float Hi { get; init; }
    public float Lo { get; init; }
    public int Code { get; init; }
    public bool IsDay { get; init; } = true;
    public int Humidity { get; init; }
    public float Wind { get; init; }                 // km/j
    public int Cloud { get; init; }                  // tutupan awan, persen
    public float Rain { get; init; }                 // curah hujan saat ini, mm
    public int Aqi { get; init; } = -1;              // US AQI; -1 = tidak ada data
    public float Uv { get; init; }
    // Detail (gulir ke bawah); nilai bawaan = tidak ada data
    public float WindDir { get; init; } = -1f;       // derajat, arah asal angin
    public float Gust { get; init; }                 // km/j
    public float Press { get; init; }                // hPa, permukaan laut
    public float Vis { get; init; } = -1f;           // meter
    public float Dew { get; init; } = -999f;         // titik embun, Celsius
    public float RainSum { get; init; } = -1f;       // mm, hari ini
    public float Pm25 { get; init; } = -1f;
    public float Pm10 { get; init; } = -1f;
    public float O3 { get; init; } = -1f;
    public float No2 { get; init; } = -1f;
    public DateTime Sunrise { get; init; }
    public DateTime Sunset { get; init; }
    public DateTime Sunrise2 { get; init; }          // matahari terbit besok
    public DateTime Now { get; init; }               // jam setempat di wilayah itu
    public DateTime Updated { get; init; } = DateTime.Now;
    public List<WxHour> Hours { get; init; } = new();
    public List<WxDay> Days { get; init; } = new();

    /// <summary>Per jam mulai dari jam sekarang, paling banyak n entri.</summary>
    public List<WxHour> Ahead(int n)
    {
        var from = new DateTime(Now.Year, Now.Month, Now.Day, Now.Hour, 0, 0);
        return Hours.Where(h => h.Time >= from).Take(n).ToList();
    }
}

/// <summary>Cuaca dari Open-Meteo: lokasi otomatis lewat IP atau wilayah yang dipilih, di-cache per wilayah.</summary>
internal static class WeatherService
{
    static readonly HttpClient Http = MakeClient();
    static readonly object Lk = new();
    static readonly Dictionary<string, WxData> Cache = new();
    static readonly Dictionary<string, (double Lat, double Lon)> Geo = new(StringComparer.OrdinalIgnoreCase);
    static readonly HashSet<string> Loading = new();
    static (double Lat, double Lon, string City, long At)? _auto;
    static System.Threading.Timer? _timer;
    static WxData? _data;

    static readonly TimeSpan Fresh = TimeSpan.FromMinutes(15);

    /// <summary>Dipanggil (dari thread mana pun) saat data atau pengaturan tampilan berubah.</summary>
    public static event Action? Changed;

    public static WxData? Data => _data;
    public static bool Switching { get; private set; }
    public static bool Failed { get; private set; }

    static HttpClient MakeClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("IslandBar/1.9");
        return c;
    }

    static string Cur() => Settings.WeatherCity ?? "";
    static void Raise() { try { Changed?.Invoke(); } catch { } }

    static string DiskPath => System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "IslandBar", "weather.json");

    sealed class DiskEntry { public string Key { get; set; } = ""; public WxData? Data { get; set; } }

    // Cuaca terakhir dibaca dari disk saat start: bar cuaca langsung tampil, data terbaru menyusul dari jaringan
    static void LoadDisk()
    {
        try
        {
            string key = Cur();
            if (Peek(key) != null || !File.Exists(DiskPath)) return;
            var e = System.Text.Json.JsonSerializer.Deserialize<DiskEntry>(File.ReadAllText(DiskPath));
            if (e?.Data != null && e.Key == key) lock (Lk) Cache[key] = e.Data;
        }
        catch { }
    }

    static void SaveDisk(string key, WxData d)
    {
        try
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(DiskPath)!);
            File.WriteAllText(DiskPath, System.Text.Json.JsonSerializer.Serialize(new DiskEntry { Key = key, Data = d }));
        }
        catch { }
    }

    /// <summary>Baca cuaca terakhir dari disk lebih awal (thread latar) supaya pil cuaca langsung tampil saat start.</summary>
    public static void Preload() => LoadDisk();

    public static void Start()
    {
        LoadDisk();
        Switch();
        _timer ??= new System.Threading.Timer(_ => TimerRefresh(), null, Fresh, Fresh);
        if (!_wakeHooked)
        {
            _wakeHooked = true; _barOn = Settings.WeatherBar;
            Settings.Changed += () =>
            {
                bool on = Settings.WeatherBar, turnedOn = on && !_barOn;
                _barOn = on;
                if (turnedOn) { Switch(); PrefetchSaved(); }        // dinyalakan lagi: muat data yang tertunda
            };
            Power.Woke += () => { var d = _data; if (d == null || DateTime.Now - d.Updated > Fresh) Refresh(); };
        }
        if (Cur().Length == 0) _ = LoadAsync("");               // lokasi otomatis: selalu dideteksi ulang tiap aplikasi menyala (cache disk bisa berisi lokasi lama)
        _ = Task.Run(async () => { await Task.Delay(5000).ConfigureAwait(false); PrefetchSaved(); });      // wilayah lain dimuat diam-diam setelah wilayah aktif
    }

    /// <summary>Wilayah aktif (Settings.WeatherCity) berganti: pakai cache bila ada, kalau tidak muat dulu.</summary>
    public static void Switch()
    {
        string key = Cur();
        WxData? c = Peek(key);
        if (c != null)
        {
            _data = c; Switching = false; Failed = false;
            Raise();
            if (DateTime.Now - c.Updated > Fresh) _ = LoadAsync(key);
            return;
        }
        Switching = true; Failed = false;
        _ = LoadAsync(key);
    }

    /// <summary>Lokasi otomatis dideteksi ulang dari awal (lupakan hasil lama); data lama tetap tampil sampai yang baru tiba.</summary>
    public static void RedetectLocation()
    {
        _auto = null; _wlFailAt = long.MinValue;
        if (Cur().Length == 0) _ = LoadAsync("");
        else lock (Lk) Cache.Remove("");
    }

    /// <summary>Penyegaran yang diminta pengguna: lokasi otomatis dideteksi ulang, wilayah lain diambil ulang.</summary>
    public static void RefreshNow() { if (Cur().Length == 0) RedetectLocation(); else Refresh(); }
    /// <summary>Bertambah tiap pengambilan data wilayah aktif selesai; LastOk = berhasil atau tidak.</summary>
    public static int Loads { get; private set; }
    public static bool LastOk { get; private set; }

    static bool _wakeHooked, _barOn;

    // Pembaruan berkala: dilewati saat layar mati / terkunci (segar lagi begitu bangun), dan di baterai hanya tiap 30 menit
    static void TimerRefresh()
    {
        if (Power.Idle) return;
        var d = _data;
        if (Power.OnBattery && d != null && DateTime.Now - d.Updated < TimeSpan.FromMinutes(28)) return;
        Refresh();
    }

    /// <summary>Muat ulang wilayah aktif (data lama tetap tampil sampai yang baru tiba).</summary>
    public static void Refresh() => _ = LoadAsync(Cur());

    public static void Notify() => Raise();

    public static void ClearCache()
    {
        lock (Lk) Cache.Clear();
    }

    public static WxData? Peek(string? key)
    {
        lock (Lk) return Cache.TryGetValue(key ?? "", out var d) ? d : null;
    }

    /// <summary>Muat semua wilayah tersimpan di latar agar perpindahan wilayah instan.</summary>
    public static void PrefetchSaved()
    {
        foreach (var k in Settings.PlaceList())
            if (Peek(k) == null) _ = LoadAsync(k);
        if (Peek("") == null) _ = LoadAsync("");
    }

    static async Task LoadAsync(string key)
    {
        if (!Settings.WeatherBar) return;                        // pil cuaca dimatikan: tidak ada permintaan cuaca / lokasi
        lock (Lk) { if (!Loading.Add(key)) return; }
        WxData? d = null;
        try { d = await FetchAsync(key).ConfigureAwait(false); } catch { }
        finally { lock (Lk) Loading.Remove(key); }

        if (d != null) { lock (Lk) Cache[key] = d; if (key == Cur()) SaveDisk(key, d); }
        if (key == Cur())
        {
            if (d != null) { _data = d; Failed = false; }
            else if (_data == null || Switching) Failed = true;
            Switching = false;
            LastOk = d != null; Loads++;
            Raise();
            if (d == null) _ = RetryAsync(key);
        }
        else if (d != null) Raise();
    }

    static async Task RetryAsync(string key)
    {
        await Task.Delay(TimeSpan.FromSeconds(20)).ConfigureAwait(false);
        if (key == Cur() && Peek(key) == null) await LoadAsync(key).ConfigureAwait(false);
    }

    // Lokasi

    static long _wlFailAt = long.MinValue;
    /// <summary>Sumber lokasi otomatis terakhir: "Windows" (layanan lokasi) atau "IP" (perkiraan kasar dari alamat IP).</summary>
    public static string AutoSource { get; private set; } = "";
    /// <summary>true bila akses lokasi Windows ditolak / dimatikan: lokasi jatuh ke perkiraan IP yang kasar.</summary>
    public static bool LocationDenied { get; private set; }
    /// <summary>Alasan singkat lokasi Windows gagal (untuk label kartu / diagnosis); kosong bila berhasil.</summary>
    public static string LocationNote { get; private set; } = "";

    /// <summary>Buka pengaturan lokasi Windows dan siapkan percobaan ulang lokasi akurat (dipanggil dari menu cuaca).</summary>
    public static void EnableAccurateLocation()
    {
        _wlFailAt = long.MinValue; _auto = null; LocationDenied = false;
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ms-settings:privacy-location") { UseShellExecute = true }); } catch { }
        _ = Task.Delay(20_000).ContinueWith(_ => Refresh());                               // setelah kamu sempat menyalakannya, ambil ulang
    }

    // Lokasi dari layanan lokasi Windows. Gagal (dimatikan / ditolak / waktu habis) = null, dan tidak dicoba lagi selama 10 menit; pemanggil memakai IP.
    static async Task<(double Lat, double Lon, string Place)?> WindowsLocationAsync()
    {
        if (_wlFailAt != long.MinValue && Environment.TickCount64 - _wlFailAt < 120_000) return null;                  // coba lagi tiap 2 menit (dulu 10): begitu lokasi Windows diaktifkan, langsung terpakai
        try
        {
            try
            {
                var acc = await Windows.Devices.Geolocation.Geolocator.RequestAccessAsync().AsTask().ConfigureAwait(false);
                LocationDenied = acc == Windows.Devices.Geolocation.GeolocationAccessStatus.Denied;
                if (LocationDenied) { _wlFailAt = Environment.TickCount64; LocationNote = "izin ditolak"; return null; }
                if (acc != Windows.Devices.Geolocation.GeolocationAccessStatus.Allowed) LocationNote = acc.ToString();
            }
            catch (Exception ex) { LocationNote = ex.GetType().Name; }
            var gl = new Windows.Devices.Geolocation.Geolocator { DesiredAccuracy = Windows.Devices.Geolocation.PositionAccuracy.Default };      // akurasi bawaan (Wi-Fi / sensor): meminta meter tertentu bisa membuat PC tanpa GPS kehabisan waktu
            var pos = await gl.GetGeopositionAsync(TimeSpan.FromMinutes(10), TimeSpan.FromSeconds(15)).AsTask().ConfigureAwait(false);
            double lat = pos.Coordinate.Point.Position.Latitude, lon = pos.Coordinate.Point.Position.Longitude;
            string name = "";
            try
            {
                string u = "https://api.bigdatacloud.net/data/reverse-geocode-client?latitude=" + lat.ToString(CultureInfo.InvariantCulture) +
                           "&longitude=" + lon.ToString(CultureInfo.InvariantCulture) + "&localityLanguage=" + (Settings.Lang == 1 ? "en" : "id");
                using var doc = JsonDocument.Parse(await Http.GetStringAsync(u).ConfigureAwait(false));
                var r = doc.RootElement;
                string city = r.TryGetProperty("city", out var c1) ? c1.GetString() ?? "" : "";
                string loc = r.TryGetProperty("locality", out var c2) ? c2.GetString() ?? "" : "";
                name = city.Length > 0 ? city : loc;
            }
            catch { }
            if (name.Length == 0) name = _auto?.City ?? "";
            _wlFailAt = long.MinValue; LocationNote = "";
            return (lat, lon, name);
        }
        catch (Exception ex) { _wlFailAt = Environment.TickCount64; LocationNote = ex is UnauthorizedAccessException || (uint)ex.HResult == 0x80070005 ? "izin ditolak (0x80070005)" : ex is TimeoutException || ex is TaskCanceledException || (uint)ex.HResult == 0x800705B4 ? "waktu habis" : (uint)ex.HResult == 0x80070490 ? "tak ada sumber lokasi" : "0x" + ((uint)ex.HResult).ToString("X8"); return null; }
    }

    static async Task<(double Lat, double Lon, string Place)?> ResolveAsync(string key)
    {
        if (key.Length == 0)
        {
            if (_auto is { } a && Environment.TickCount64 - a.At < (AutoSource == "IP" ? 180_000 : 3_600_000)) return (a.Lat, a.Lon, a.City);      // hasil IP cuma disimpan 3 menit agar lokasi akurat segera dicoba lagi
            if (await WindowsLocationAsync().ConfigureAwait(false) is { } wl)                     // layanan lokasi Windows (Wi-Fi / GPS): jauh lebih akurat daripada IP
            {
                _auto = (wl.Lat, wl.Lon, wl.Place, Environment.TickCount64); AutoSource = "Windows";
                return wl;
            }
            foreach (var url in new[] { "https://ipwho.is/", "https://ipapi.co/json/" })
            {
                try
                {
                    using var doc = JsonDocument.Parse(await Http.GetStringAsync(url).ConfigureAwait(false));
                    var r = doc.RootElement;
                    if (!r.TryGetProperty("latitude", out var la) || !r.TryGetProperty("longitude", out var lo)) continue;
                    string city = r.TryGetProperty("city", out var ci) ? ci.GetString() ?? "" : "";
                    _auto = (la.GetDouble(), lo.GetDouble(), city, Environment.TickCount64); AutoSource = "IP";
                    return (la.GetDouble(), lo.GetDouble(), city);
                }
                catch { }
            }
            return _auto is { } old ? (old.Lat, old.Lon, old.City) : null;
        }

        (double Lat, double Lon) g;
        bool have;
        lock (Lk) have = Geo.TryGetValue(key, out g);
        if (!have)
        {
            var found = await GeocodeAsync(key, 1).ConfigureAwait(false);
            if (found.Count == 0) return null;
            lock (Lk) g = Geo[key] = (found[0].Lat, found[0].Lon);
        }
        return (g.Lat, g.Lon, key);
    }

    static async Task<List<(string Name, string Sub, double Lat, double Lon)>> GeocodeAsync(string q, int count)
    {
        var res = new List<(string, string, double, double)>();
        string url = "https://geocoding-api.open-meteo.com/v1/search?name=" + Uri.EscapeDataString(q) +
                     "&count=" + count.ToString(CultureInfo.InvariantCulture) + "&language=" + (Tr.En ? "en" : "id") + "&format=json";
        using var doc = JsonDocument.Parse(await Http.GetStringAsync(url).ConfigureAwait(false));
        if (!doc.RootElement.TryGetProperty("results", out var arr)) return res;
        foreach (var e in arr.EnumerateArray())
        {
            string name = e.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
            if (name.Length == 0) continue;
            string admin = e.TryGetProperty("admin1", out var a1) ? a1.GetString() ?? "" : "";
            string country = e.TryGetProperty("country", out var co) ? co.GetString() ?? "" : "";
            string sub = admin.Length > 0 && country.Length > 0 ? admin + ", " + country : admin + country;
            res.Add((name, sub, e.GetProperty("latitude").GetDouble(), e.GetProperty("longitude").GetDouble()));
        }
        return res;
    }

    /// <summary>Nama resmi wilayah untuk ketikan q, atau null bila tidak ditemukan / gagal.</summary>
    public static async Task<string?> LookupAsync(string q)
    {
        try
        {
            var r = await GeocodeAsync(q, 1).ConfigureAwait(false);
            if (r.Count == 0) return null;
            lock (Lk) Geo[r[0].Name] = (r[0].Lat, r[0].Lon);
            return r[0].Name;
        }
        catch { return null; }
    }

    public static async Task<List<(string Name, string Sub)>> SuggestAsync(string q)
    {
        var l = new List<(string Name, string Sub)>();
        try
        {
            foreach (var r in await GeocodeAsync(q, 6).ConfigureAwait(false))
            {
                if (l.Any(x => string.Equals(x.Name, r.Name, StringComparison.OrdinalIgnoreCase))) continue;
                l.Add((r.Name, r.Sub));
                lock (Lk) Geo.TryAdd(r.Name, (r.Lat, r.Lon));
                if (l.Count == 5) break;
            }
        }
        catch { }
        return l;
    }

    // Data

    static string Q(double v) => v.ToString("F4", CultureInfo.InvariantCulture);

    static async Task<WxData?> FetchAsync(string key)
    {
        var loc = await ResolveAsync(key).ConfigureAwait(false);
        if (loc == null) return null;
        var (lat, lon, place) = loc.Value;
        string ll = "latitude=" + Q(lat) + "&longitude=" + Q(lon);
        string url = "https://api.open-meteo.com/v1/forecast?" + ll +
            "&current=temperature_2m,apparent_temperature,relative_humidity_2m,weather_code,wind_speed_10m,is_day,cloud_cover,precipitation{0}" +
            "&hourly=temperature_2m,weather_code,precipitation_probability,is_day{1}" +
            "&daily=weather_code,temperature_2m_max,temperature_2m_min,uv_index_max{2}" +
            "&timezone=auto&forecast_days=7&wind_speed_unit=kmh";
        string full = url.Replace("{0}", ",wind_direction_10m,wind_gusts_10m,pressure_msl,dew_point_2m,visibility").Replace("{1}", ",uv_index,precipitation,pressure_msl").Replace("{2}", ",sunrise,sunset,precipitation_sum");
        string basic = url.Replace("{0}", "").Replace("{1}", "").Replace("{2}", "");

        var air = new Air(-1, -1f, -1f, -1f, -1f);
        var aqTask = AqiAsync(ll);
        string json;
        try { json = await Http.GetStringAsync(full).ConfigureAwait(false); }
        catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.BadRequest) { json = await Http.GetStringAsync(basic).ConfigureAwait(false); }      // data tambahan ditolak: cuaca utama tetap tampil
        using var doc = JsonDocument.Parse(json);
        try { air = await aqTask.ConfigureAwait(false); } catch { }

        var root = doc.RootElement;
        var cur = root.GetProperty("current");
        var hr = root.GetProperty("hourly");
        var dl = root.GetProperty("daily");

        var hours = new List<WxHour>();
        var ht = hr.GetProperty("time"); var hT = hr.GetProperty("temperature_2m"); var hC = hr.GetProperty("weather_code");
        var hP = hr.GetProperty("precipitation_probability"); var hD = hr.GetProperty("is_day");
        for (int i = 0; i < ht.GetArrayLength(); i++)
            hours.Add(new WxHour(Time(ht[i]), F(hT[i]), I(hC[i]), I(hD[i]) != 0, I(hP[i]), At(hr, "uv_index", i, -1f), At(hr, "precipitation", i, 0f), At(hr, "pressure_msl", i, 0f)));

        var days = new List<WxDay>();
        var dt = dl.GetProperty("time"); var dC = dl.GetProperty("weather_code");
        var dMax = dl.GetProperty("temperature_2m_max"); var dMin = dl.GetProperty("temperature_2m_min");
        for (int i = 0; i < dt.GetArrayLength(); i++)
            days.Add(new WxDay(Time(dt[i]).Date, F(dMin[i]), F(dMax[i]), I(dC[i])));
        if (days.Count == 0) return null;

        float uv = 0f;
        if (dl.TryGetProperty("uv_index_max", out var uvs) && uvs.GetArrayLength() > 0) uv = F(uvs[0]);

        return new WxData
        {
            Place = place,
            Temp = F(cur.GetProperty("temperature_2m")),
            Feels = F(cur.GetProperty("apparent_temperature")),
            Hi = days[0].Max,
            Lo = days[0].Min,
            Code = I(cur.GetProperty("weather_code")),
            IsDay = I(cur.GetProperty("is_day")) != 0,
            Humidity = I(cur.GetProperty("relative_humidity_2m")),
            Wind = F(cur.GetProperty("wind_speed_10m")),
            Cloud = I(cur.GetProperty("cloud_cover")),
            Rain = F(cur.GetProperty("precipitation")),
            Aqi = air.Aqi, Pm25 = air.Pm25, Pm10 = air.Pm10, O3 = air.O3, No2 = air.No2,
            WindDir = One(cur, "wind_direction_10m", -1f), Gust = One(cur, "wind_gusts_10m", 0f), Press = One(cur, "pressure_msl", 0f),
            Vis = One(cur, "visibility", -1f), Dew = One(cur, "dew_point_2m", -999f), RainSum = At(dl, "precipitation_sum", 0, -1f),
            Sunrise = TimeAt(dl, "sunrise", 0), Sunset = TimeAt(dl, "sunset", 0), Sunrise2 = TimeAt(dl, "sunrise", 1),
            Uv = uv,
            Now = Time(cur.GetProperty("time")),
            Updated = DateTime.Now,
            Hours = hours,
            Days = days
        };
    }

    sealed record Air(int Aqi, float Pm25, float Pm10, float O3, float No2);

    // Nilai yang mungkin tidak ada di jawaban: kembalikan nilai bawaan, jangan gagal
    static float One(JsonElement o, string name, float def) => o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? (float)v.GetDouble() : def;
    static float At(JsonElement o, string name, int i, float def) =>
        o.TryGetProperty(name, out var a) && a.ValueKind == JsonValueKind.Array && i < a.GetArrayLength() && a[i].ValueKind == JsonValueKind.Number ? (float)a[i].GetDouble() : def;
    static DateTime TimeAt(JsonElement o, string name, int i) =>
        o.TryGetProperty(name, out var a) && a.ValueKind == JsonValueKind.Array && i < a.GetArrayLength() && a[i].ValueKind == JsonValueKind.String
        && DateTime.TryParse(a[i].GetString(), CultureInfo.InvariantCulture, DateTimeStyles.None, out var t) ? t : default;

    static async Task<Air> AqiAsync(string ll)
    {
        using var doc = JsonDocument.Parse(await Http.GetStringAsync("https://air-quality-api.open-meteo.com/v1/air-quality?" + ll + "&current=us_aqi,pm2_5,pm10,ozone,nitrogen_dioxide").ConfigureAwait(false));
        var c = doc.RootElement.GetProperty("current");
        return new Air((int)Math.Round(One(c, "us_aqi", -1f)), One(c, "pm2_5", -1f), One(c, "pm10", -1f), One(c, "ozone", -1f), One(c, "nitrogen_dioxide", -1f));
    }

    static float F(JsonElement e) => e.ValueKind == JsonValueKind.Number ? (float)e.GetDouble() : 0f;
    static int I(JsonElement e) => e.ValueKind == JsonValueKind.Number ? (int)Math.Round(e.GetDouble()) : 0;
    static DateTime Time(JsonElement e) =>
        DateTime.TryParse(e.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.None, out var t) ? t : DateTime.Now;

    // Tampilan

    /// <summary>Kategori ikon / langit WeatherArt: 0 cerah, 1 cerah berawan, 2 berawan, 3 mendung, 4 kabut, 5 gerimis, 6 hujan, 7 salju, 8 badai.</summary>
    public static int Kind(int code) => code switch
    {
        0 or 1 => 0,
        2 => 1,
        3 => 3,
        45 or 48 => 4,
        51 or 53 or 55 or 56 or 57 or 61 or 80 => 5,
        63 or 65 or 66 or 67 or 81 or 82 => 6,
        71 or 73 or 75 or 77 or 85 or 86 => 7,
        95 or 96 or 99 => 8,
        _ => 2
    };

    public static string Label(int code) => code switch
    {
        0 or 1 => Tr.T("Cerah", "Clear"),
        2 => Tr.T("Cerah berawan", "Partly cloudy"),
        3 => Tr.T("Mendung", "Overcast"),
        45 or 48 => Tr.T("Berkabut", "Foggy"),
        51 or 53 or 55 => Tr.T("Gerimis", "Drizzle"),
        56 or 57 => Tr.T("Gerimis beku", "Freezing drizzle"),
        61 or 80 => Tr.T("Hujan ringan", "Light rain"),
        63 or 81 => Tr.T("Hujan", "Rain"),
        65 or 82 => Tr.T("Hujan lebat", "Heavy rain"),
        66 or 67 => Tr.T("Hujan beku", "Freezing rain"),
        71 or 73 or 75 or 77 => Tr.T("Salju", "Snow"),
        85 or 86 => Tr.T("Hujan salju", "Snow showers"),
        95 => Tr.T("Badai petir", "Thunderstorm"),
        96 or 99 => Tr.T("Badai petir dan hujan es", "Thunderstorm with hail"),
        _ => Tr.T("Berawan", "Cloudy")
    };

    /// <summary>Suhu (input Celsius) dalam satuan pilihan: "26°", "79°", atau "299 K".</summary>
    public static string Deg(float c)
    {
        switch (Settings.TempUnit)
        {
            case 1: return Math.Round(c * 9f / 5f + 32f).ToString("0", CultureInfo.InvariantCulture).Replace("-0", "0") + "°";
            case 2: return Math.Round(c + 273.15f).ToString("0", CultureInfo.InvariantCulture) + " K";
            default: return Math.Round(c).ToString("0", CultureInfo.InvariantCulture).Replace("-0", "0") + "°";
        }
    }

    /// <summary>Peringatan cuaca buruk dari kondisi saat ini, paling berat di depan. Kosong bila dimatikan di pengaturan.</summary>
    public static List<WxAlert> Alerts(WxData d)
    {
        var l = new List<WxAlert>();
        if (!Settings.WeatherAlerts) return l;
        if (d.Code is 95 or 96 or 99)
            l.Add(new("storm", d.Code == 95 ? 1 : 2, d.Code == 95 ? Tr.T("Badai petir", "Thunderstorm") : Tr.T("Badai petir disertai hujan es", "Thunderstorm with hail")));
        if (d.Code is 65 or 67 or 82)
            l.Add(new("rain", 2, Tr.T("Hujan lebat", "Heavy rain")));
        else if (d.Rain >= 4f)
            l.Add(new("rain", 1, Tr.T("Hujan cukup deras", "Rain is heavy")));
        if (d.Wind >= 40f)
            l.Add(new("wind", d.Wind >= 60f ? 2 : 1, Tr.T($"Angin kencang {(int)Math.Round(d.Wind)} km/j", $"Strong wind {(int)Math.Round(d.Wind)} km/h")));
        if (d.Temp >= 35f)
            l.Add(new("heat", d.Temp >= 40f ? 2 : 1, Tr.T("Cuaca sangat panas", "Very hot weather")));
        if (d.Temp <= 0f)
            l.Add(new("cold", d.Temp <= -10f ? 2 : 1, Tr.T("Cuaca sangat dingin", "Very cold weather")));
        if (d.Uv >= 8f)
            l.Add(new("uv", d.Uv >= 11f ? 2 : 1, Tr.T("Indeks UV tinggi", "High UV index")));
        if (d.Code is 45 or 48)
            l.Add(new("fog", 1, Tr.T("Berkabut, jarak pandang terbatas", "Fog, low visibility")));
        if (d.Aqi >= 151)
            l.Add(new("aqi", d.Aqi >= 201 ? 2 : 1, Tr.T("Kualitas udara tidak sehat", "Unhealthy air quality")));
        l.Sort((a, b) => b.Level.CompareTo(a.Level));
        return l;
    }
}
