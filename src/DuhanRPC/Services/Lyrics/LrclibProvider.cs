using System.Net;
using System.Text.Json;
using DuhanRPC.Models;

namespace DuhanRPC.Services.Lyrics;

public sealed class LrclibProvider : ILyricsProvider
{
    private const string BaseUrl = "https://lrclib.net/api";

    private static readonly HttpClient Http = CreateClient();

    public string Name => "LRCLIB";

    internal sealed record Candidate(string Title, string Artist, double Duration, string Synced);

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"{AppConstants.UserAgent} (https://github.com)");
        return client;
    }

    public async Task<string?> FetchSyncedAsync(TrackSnapshot track)
    {
        var artist = CoverArtService.FirstArtist(track.Artist);
        var seconds = (int)Math.Round(track.Duration.TotalSeconds);

        if (track.Album.Length > 0 && seconds > 0)
        {
            var url = $"{BaseUrl}/get?artist_name={Uri.EscapeDataString(artist)}" +
                      $"&track_name={Uri.EscapeDataString(TextFolding.Fold(track.Title))}" +
                      $"&album_name={Uri.EscapeDataString(TextFolding.Fold(track.Album))}&duration={seconds}";

            using var response = await Http.GetAsync(url);
            if (response.IsSuccessStatusCode)
            {
                await using var stream = await response.Content.ReadAsStreamAsync();
                using var doc = await JsonDocument.ParseAsync(stream);
                var synced = GetString(doc.RootElement, "syncedLyrics");
                if (!string.IsNullOrWhiteSpace(synced))
                    return synced;
            }
            else if (response.StatusCode != HttpStatusCode.NotFound)
            {
                response.EnsureSuccessStatusCode();
            }
        }

        var title = CoverArtService.CleanTitle(track.Title);
        var searchUrl = $"{BaseUrl}/search?track_name={Uri.EscapeDataString(title)}" +
                        $"&artist_name={Uri.EscapeDataString(artist)}";

        using var searchResponse = await Http.GetAsync(searchUrl);
        searchResponse.EnsureSuccessStatusCode();
        await using var searchStream = await searchResponse.Content.ReadAsStreamAsync();
        using var searchDoc = await JsonDocument.ParseAsync(searchStream);

        var candidates = new List<Candidate>();
        if (searchDoc.RootElement.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in searchDoc.RootElement.EnumerateArray())
            {
                var synced = GetString(item, "syncedLyrics");
                if (string.IsNullOrWhiteSpace(synced))
                    continue;

                var duration = item.TryGetProperty("duration", out var d) && d.ValueKind == JsonValueKind.Number
                    ? d.GetDouble()
                    : 0;

                candidates.Add(new Candidate(
                    GetString(item, "trackName") ?? string.Empty,
                    GetString(item, "artistName") ?? string.Empty,
                    duration,
                    synced));
            }
        }

        return Pick(candidates, title, artist, seconds);
    }

    internal static string? Pick(IEnumerable<Candidate> candidates, string title, string artist, int seconds)
    {
        var wantTitle = CoverArtService.Normalize(CoverArtService.CleanTitle(title));
        var wantArtist = CoverArtService.Normalize(CoverArtService.FirstArtist(artist));

        string? best = null;
        var bestScore = -1.0;

        foreach (var c in candidates)
        {
            var cTitle = CoverArtService.Normalize(CoverArtService.CleanTitle(c.Title));
            var cArtist = CoverArtService.Normalize(c.Artist);

            var titleOk = cTitle.Length > 0 && wantTitle.Length > 0 &&
                          (cTitle == wantTitle || cTitle.Contains(wantTitle) || wantTitle.Contains(cTitle));
            var artistOk = cArtist.Length > 0 && wantArtist.Length > 0 &&
                           (cArtist.Contains(wantArtist) || wantArtist.Contains(cArtist));
            if (!titleOk || !artistOk)
                continue;

            var diff = seconds > 0 && c.Duration > 0 ? Math.Abs(c.Duration - seconds) : 0;
            if (diff > 5)
                continue;

            var score = (cTitle == wantTitle ? 10 : 5) - diff;
            if (score > bestScore)
            {
                bestScore = score;
                best = c.Synced;
            }
        }

        return best;
    }

    private static string? GetString(JsonElement item, string name) =>
        item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
}
