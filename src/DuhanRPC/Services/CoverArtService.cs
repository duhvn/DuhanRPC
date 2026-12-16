using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using DuhanRPC.Models;

namespace DuhanRPC.Services;

public sealed partial class CoverArtService
{
    private static readonly string[] Countries = { "TR", "US" };
    private static readonly TimeSpan MissTtl = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan IncompleteTtl = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan ErrorTtl = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan SourceCooldown = TimeSpan.FromSeconds(90);

    private static readonly HttpClient Http = CreateClient();
    private static readonly ConcurrentDictionary<string, DateTimeOffset> Cooldowns = new();

    private readonly ConcurrentDictionary<string, Entry> _cache = new();
    private readonly ConcurrentDictionary<string, Task<TrackMeta?>> _pending = new();

    internal sealed record Candidate(string Title, string Artist, string Album, string Url, string? StoreUrl);

    private sealed record Entry(TrackMeta? Meta, DateTimeOffset Expires);

    private sealed record FindResult(TrackMeta? Meta, string Source, bool Reached, bool Incomplete);

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd(AppConstants.UserAgent);
        return client;
    }

    public bool TryGetCached(string key, out TrackMeta? meta)
    {
        if (_cache.TryGetValue(key, out var entry) && entry.Expires > DateTimeOffset.UtcNow)
        {
            meta = entry.Meta;
            return true;
        }

        meta = null;
        return false;
    }

    public Task<TrackMeta?> GetAsync(TrackSnapshot track)
    {
        var key = track.Key;
        if (TryGetCached(key, out var cached))
            return Task.FromResult(cached);

        return _pending.GetOrAdd(key, _ => FetchAsync(key, track));
    }

    private async Task<TrackMeta?> FetchAsync(string key, TrackSnapshot track)
    {
        var label = $"{track.Subtitle} - {track.Title}";

        try
        {
            var result = track.IsPodcast ? await FindPodcastAsync(track) : await FindMusicAsync(track);

            if (result.Meta is not null)
            {
                _cache[key] = new Entry(result.Meta, DateTimeOffset.MaxValue);
                Log.Info($"Kapak bulundu ({result.Source}): {label}");
            }
            else
            {
                var ttl = !result.Reached ? ErrorTtl : result.Incomplete ? IncompleteTtl : MissTtl;
                _cache[key] = new Entry(null, DateTimeOffset.UtcNow + ttl);
                Log.Info(!result.Reached
                    ? $"Kapak aranamadı (kaynaklara ulaşılamadı): {label}"
                    : $"Kapak bulunamadı: {label} (albüm: {track.Album})");
            }

            return result.Meta;
        }
        catch (Exception ex)
        {
            Log.Error("Kapak araması başarısız", ex);
            _cache[key] = new Entry(null, DateTimeOffset.UtcNow + ErrorTtl);
            return null;
        }
        finally
        {
            _pending.TryRemove(key, out _);
        }
    }

    private sealed class Runner
    {
        public bool Reached;
        public bool Incomplete;

        public async Task<Candidate?> Run(string name, string source, Func<Task<Candidate?>> search)
        {
            if (Cooldowns.TryGetValue(source, out var until) && until > DateTimeOffset.UtcNow)
            {
                Incomplete = true;
                return null;
            }

            try
            {
                var result = await search();
                Reached = true;
                return result;
            }
            catch (Exception ex)
            {
                Incomplete = true;
                Cooldowns[source] = DateTimeOffset.UtcNow + SourceCooldown;
                Log.Error($"Kapak kaynağı hatası ({name}); {source} {SourceCooldown.TotalSeconds:0} sn dinlendirilecek", ex);
                return null;
            }
        }
    }

    private static FindResult Done(Runner r, Candidate? hit, string source) =>
        new(hit is null ? null : new TrackMeta(hit.Url, hit.StoreUrl), source, r.Reached, r.Incomplete);

    private static async Task<FindResult> FindMusicAsync(TrackSnapshot track)
    {
        var title = CleanTitle(track.Title);
        var artist = FirstArtist(track.Artist);
        var album = CleanTitle(track.Album);
        var r = new Runner();
        Candidate? hit;

        foreach (var country in Countries)
        {
            hit = await r.Run($"iTunes {country}", "itunes", async () =>
                PickSong(await ItunesAsync($"{artist} {title}", "music", "song", country), title, artist, album));
            if (hit is not null)
                return Done(r, hit, $"iTunes {country}");
        }

        hit = await r.Run("Deezer", "deezer", async () =>
            PickSong(await DeezerAsync($"artist:\"{artist}\" track:\"{title}\""), title, artist, album));
        if (hit is not null)
            return Done(r, hit, "Deezer");

        hit = await r.Run("Deezer (düz)", "deezer", async () =>
            PickSong(await DeezerAsync($"{artist} {title}"), title, artist, album));
        if (hit is not null)
            return Done(r, hit, "Deezer (düz)");

        if (album.Length > 0)
        {
            foreach (var country in Countries)
            {
                hit = await r.Run($"iTunes başlık+albüm {country}", "itunes", async () =>
                    PickSong(await ItunesAsync($"{title} {album}", "music", "song", country), title, artist, album));
                if (hit is not null)
                    return Done(r, hit, $"iTunes başlık+albüm {country}");
            }

            hit = await r.Run("Deezer başlık+albüm", "deezer", async () =>
                PickSong(await DeezerAsync($"track:\"{title}\" album:\"{album}\""), title, artist, album));
            if (hit is not null)
                return Done(r, hit, "Deezer başlık+albüm");

            foreach (var country in Countries)
            {
                hit = await r.Run($"iTunes albüm {country}", "itunes", async () =>
                    PickAlbum(await ItunesAsync($"{artist} {album}", "music", "album", country), artist, album));
                if (hit is not null)
                    return Done(r, hit, $"iTunes albüm {country}");
            }
        }

        return Done(r, null, string.Empty);
    }

    private static async Task<FindResult> FindPodcastAsync(TrackSnapshot track)
    {
        var title = TextFolding.Fold(track.Title);
        var show = TextFolding.Fold(track.Subtitle);
        var r = new Runner();
        Candidate? hit;

        foreach (var country in Countries)
        {
            hit = await r.Run($"iTunes podcast bölümü {country}", "itunes", async () =>
                PickEpisode(await ItunesAsync($"{title} {show}", "podcast", "podcastEpisode", country), title, show));
            if (hit is not null)
                return Done(r, hit, $"iTunes podcast bölümü {country}");
        }

        foreach (var country in Countries)
        {
            hit = await r.Run($"iTunes podcast {country}", "itunes", async () =>
                PickShow(await ItunesAsync(show, "podcast", "podcast", country), show));
            if (hit is not null)
                return Done(r, hit, $"iTunes podcast {country}");
        }

        return Done(r, null, string.Empty);
    }

    private static async Task<List<Candidate>> ItunesAsync(string term, string media, string entity, string country)
    {
        var url = $"https://itunes.apple.com/search?term={Uri.EscapeDataString(term)}" +
                  $"&media={media}&entity={entity}&limit=15&country={country}";

        using var doc = await GetJsonAsync(url);
        var list = new List<Candidate>();

        if (!doc.RootElement.TryGetProperty("results", out var results))
            return list;

        foreach (var item in results.EnumerateArray())
        {
            var art = GetArtwork(item);
            if (art is null)
                continue;

            list.Add(new Candidate(
                GetString(item, "trackName") ?? string.Empty,
                GetString(item, "artistName") ?? string.Empty,
                GetString(item, "collectionName") ?? string.Empty,
                art,
                GetString(item, "trackViewUrl") ?? GetString(item, "collectionViewUrl")));
        }

        return list;
    }

    private static string? GetArtwork(JsonElement item)
    {
        var big = GetString(item, "artworkUrl600");
        if (big is not null)
            return big;

        var small = GetString(item, "artworkUrl100");
        if (small is not null)
            return small.Replace("100x100bb", "600x600bb", StringComparison.Ordinal);

        return GetString(item, "artworkUrl160");
    }

    private static async Task<List<Candidate>> DeezerAsync(string query)
    {
        var url = $"https://api.deezer.com/search?q={Uri.EscapeDataString(query)}&limit=15";

        using var doc = await GetJsonAsync(url);
        var list = new List<Candidate>();

        if (!doc.RootElement.TryGetProperty("data", out var data))
            return list;

        foreach (var item in data.EnumerateArray())
        {
            if (!item.TryGetProperty("album", out var album) || !item.TryGetProperty("artist", out var artist))
                continue;

            var art = GetString(album, "cover_xl") ?? GetString(album, "cover_big");
            if (art is null)
                continue;

            list.Add(new Candidate(
                GetString(item, "title") ?? string.Empty,
                GetString(artist, "name") ?? string.Empty,
                GetString(album, "title") ?? string.Empty,
                art,
                GetString(item, "link")));
        }

        return list;
    }

    private static async Task<JsonDocument> GetJsonAsync(string url)
    {
        using var response = await Http.GetAsync(url);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync();
        return await JsonDocument.ParseAsync(stream);
    }

    internal static Candidate? PickSong(IEnumerable<Candidate> candidates, string title, string artist, string album)
    {
        var wantTitle = Normalize(CleanTitle(title));
        var wantArtist = Normalize(FirstArtist(artist));
        var wantAlbum = Normalize(CleanTitle(album));

        Candidate? best = null;
        var bestScore = 0;

        foreach (var c in candidates)
        {
            var cTitle = Normalize(CleanTitle(c.Title));
            var cArtist = Normalize(c.Artist);
            var cAlbum = Normalize(CleanTitle(c.Album));

            var score = 0;

            if (cTitle.Length > 0 && wantTitle.Length > 0)
            {
                if (cTitle == wantTitle) score += 4;
                else if (cTitle.Contains(wantTitle) || wantTitle.Contains(cTitle)) score += 2;
            }

            if (cArtist.Length > 0 && wantArtist.Length > 0 &&
                (cArtist.Contains(wantArtist) || wantArtist.Contains(cArtist)))
                score += 3;

            if (cAlbum.Length > 0 && wantAlbum.Length > 0 && cAlbum == wantAlbum)
                score += 2;

            if (score > bestScore)
            {
                bestScore = score;
                best = c;
            }
        }

        return bestScore >= 5 ? best : null;
    }

    internal static Candidate? PickAlbum(IEnumerable<Candidate> candidates, string artist, string album)
    {
        var wantArtist = Normalize(FirstArtist(artist));
        var wantAlbum = Normalize(CleanTitle(album));
        if (wantAlbum.Length == 0)
            return null;

        Candidate? best = null;
        var bestScore = 0;

        foreach (var c in candidates)
        {
            var cArtist = Normalize(c.Artist);
            var cAlbum = Normalize(CleanTitle(c.Album));

            var score = 0;
            if (cAlbum.Length > 0)
            {
                if (cAlbum == wantAlbum) score += 5;
                else if (cAlbum.Contains(wantAlbum) || wantAlbum.Contains(cAlbum)) score += 3;
            }

            if (cArtist.Length > 0 && wantArtist.Length > 0 &&
                (cArtist.Contains(wantArtist) || wantArtist.Contains(cArtist)))
                score += 3;

            if (score > bestScore)
            {
                bestScore = score;
                best = c;
            }
        }

        return bestScore >= 6 ? best : null;
    }

    internal static Candidate? PickEpisode(IEnumerable<Candidate> candidates, string title, string show)
    {
        var wantTitle = Normalize(title);
        var wantShow = Normalize(show);

        Candidate? best = null;
        var bestScore = 0;

        foreach (var c in candidates)
        {
            var cTitle = Normalize(c.Title);
            var cShow = Normalize(c.Album);
            var cPublisher = Normalize(c.Artist);

            var score = 0;
            if (cTitle.Length > 0 && wantTitle.Length > 0)
            {
                if (cTitle == wantTitle) score += 4;
                else if (cTitle.Contains(wantTitle) || wantTitle.Contains(cTitle)) score += 2;
            }

            if (wantShow.Length > 0)
            {
                if (cShow == wantShow || cPublisher == wantShow) score += 3;
                else if ((cShow.Length > 0 && (cShow.Contains(wantShow) || wantShow.Contains(cShow))) ||
                         (cPublisher.Length > 0 && (cPublisher.Contains(wantShow) || wantShow.Contains(cPublisher))))
                    score += 2;
            }

            if (score > bestScore)
            {
                bestScore = score;
                best = c;
            }
        }

        return bestScore >= 6 ? best : null;
    }

    internal static Candidate? PickShow(IEnumerable<Candidate> candidates, string show)
    {
        var want = Normalize(show);
        if (want.Length == 0)
            return null;

        Candidate? best = null;
        var bestScore = 0;

        foreach (var c in candidates)
        {
            var cShow = Normalize(c.Album);
            var cPublisher = Normalize(c.Artist);

            var score = 0;
            if (cShow == want) score = 6;
            else if (cPublisher == want) score = 5;
            else if ((cShow.Length > 0 && (cShow.Contains(want) || want.Contains(cShow))) ||
                     (cPublisher.Length > 0 && (cPublisher.Contains(want) || want.Contains(cPublisher))))
                score = 3;

            if (score > bestScore)
            {
                bestScore = score;
                best = c;
            }
        }

        return bestScore >= 5 ? best : null;
    }

    private static string? GetString(JsonElement item, string name) =>
        item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    internal static string FirstArtist(string artists)
    {
        artists = TextFolding.Fold(artists);
        var index = artists.IndexOfAny(new[] { ',', ';', '&' });
        return index > 0 ? artists[..index].Trim() : artists.Trim();
    }

    internal static string CleanTitle(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return string.Empty;

        var original = TextFolding.Fold(text);
        var t = BracketPattern().Replace(original, string.Empty);

        var dash = t.IndexOf(" - ", StringComparison.Ordinal);
        if (dash > 0)
            t = t[..dash];

        t = FeaturingPattern().Replace(t, string.Empty).Trim();
        return t.Length > 0 ? t : original;
    }

    internal static string Normalize(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return string.Empty;

        var sb = new StringBuilder(text.Length);
        foreach (var ch in TextFolding.Fold(text).Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark)
                continue;
            if (!char.IsLetterOrDigit(ch))
                continue;

            var lower = char.ToLowerInvariant(ch);
            sb.Append(lower == 'ı' ? 'i' : lower);
        }

        return sb.ToString();
    }

    [GeneratedRegex(@"\s*[\(\[][^\)\]]*[\)\]]")]
    private static partial Regex BracketPattern();

    [GeneratedRegex(@"\s+(feat\.?|ft\.?|featuring)\s+.*$", RegexOptions.IgnoreCase)]
    private static partial Regex FeaturingPattern();
}
