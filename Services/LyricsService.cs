using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace IslandBar.Services;

public record LyricLine(TimeSpan Time, string Text);

/// <summary>
/// Mengambil lirik tersinkron (format LRC) dari LRCLIB (https://lrclib.net),
/// database komunitas gratis tanpa API key. Perlu koneksi internet.
/// </summary>
public class LyricsService
{
    static readonly HttpClient Http = CreateClient();
    static readonly Regex Tag = new(@"\[(\d+):(\d+(?:\.\d+)?)\]", RegexOptions.Compiled);

    readonly Dictionary<string, List<LyricLine>?> _cache = new();

    static HttpClient CreateClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("IslandBar/1.0");
        return c;
    }

    public async Task<List<LyricLine>?> GetAsync(string artist, string title, string album, TimeSpan duration)
    {
        var key = $"{artist}|{title}";
        if (_cache.TryGetValue(key, out var cached)) return cached;

        try
        {
            var firstArtist = artist.Split(',', ';', '&')[0].Trim();
            var cleanTitle = Regex.Replace(title, @"\s*[\(\[].*?[\)\]]|\s+-\s+.*$", "").Trim();

            // 1) cocok persis
            var url = "https://lrclib.net/api/get" +
                      $"?artist_name={Uri.EscapeDataString(firstArtist)}" +
                      $"&track_name={Uri.EscapeDataString(title)}" +
                      $"&album_name={Uri.EscapeDataString(album)}" +
                      $"&duration={(int)duration.TotalSeconds}";
            var result = await FetchOne(url);

            // 2) cari dengan judul yang sudah dibersihkan
            if (result == null)
            {
                var surl = "https://lrclib.net/api/search" +
                           $"?track_name={Uri.EscapeDataString(cleanTitle)}" +
                           $"&artist_name={Uri.EscapeDataString(firstArtist)}";
                result = await FetchBest(surl, duration);
            }

            if (_cache.Count >= 24) _cache.Clear();   // batasi memori
            _cache[key] = result;
            return result;
        }
        catch
        {
            return null; // gagal jaringan: jangan di-cache, coba lagi nanti
        }
    }

    static async Task<List<LyricLine>?> FetchOne(string url)
    {
        using var resp = await Http.GetAsync(url);
        if (!resp.IsSuccessStatusCode) return null;
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
        return FromElement(doc.RootElement);
    }

    static async Task<List<LyricLine>?> FetchBest(string url, TimeSpan duration)
    {
        using var resp = await Http.GetAsync(url);
        if (!resp.IsSuccessStatusCode) return null;
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
        if (doc.RootElement.ValueKind != JsonValueKind.Array) return null;

        List<LyricLine>? best = null;
        double bestDiff = double.MaxValue;
        foreach (var el in doc.RootElement.EnumerateArray())
        {
            var lines = FromElement(el);
            if (lines == null) continue;
            double d = el.TryGetProperty("duration", out var dv) && dv.ValueKind == JsonValueKind.Number
                ? Math.Abs(dv.GetDouble() - duration.TotalSeconds) : 0;
            if (d < bestDiff) { best = lines; bestDiff = d; }
        }
        return best;
    }

    static List<LyricLine>? FromElement(JsonElement el)
    {
        if (!el.TryGetProperty("syncedLyrics", out var s) || s.ValueKind != JsonValueKind.String) return null;
        var text = s.GetString();
        if (string.IsNullOrWhiteSpace(text)) return null;
        var lines = ParseLrc(text);
        return lines.Count > 0 ? lines : null;
    }

    static List<LyricLine> ParseLrc(string lrc)
    {
        var list = new List<LyricLine>();
        foreach (var raw in lrc.Split('\n'))
        {
            var line = raw.Trim();
            var ms = Tag.Matches(line);
            if (ms.Count == 0) continue;
            var text = Tag.Replace(line, "").Trim();
            foreach (Match m in ms)
            {
                var t = TimeSpan.FromSeconds(
                    int.Parse(m.Groups[1].Value) * 60 +
                    double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture));
                list.Add(new LyricLine(t, text));
            }
        }
        list.Sort((a, b) => a.Time.CompareTo(b.Time));
        return list;
    }
}
