using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using DuhanRPC.Models;

namespace DuhanRPC.Services;

public sealed class SpotifyLinkService
{
    public static bool Enabled { get; } = false;

    private static readonly TimeSpan MissTtl = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan ErrorTtl = TimeSpan.FromMinutes(2);
    private static readonly HttpClient Http = CreateClient();

    private static readonly TimeSpan DisableTime = TimeSpan.FromHours(6);
    private static DateTimeOffset _disabledUntil = DateTimeOffset.MinValue;

    private readonly ConcurrentDictionary<string, Entry> _cache = new();
    private readonly ConcurrentDictionary<string, Task<SpotifyInfo?>> _pending = new();

    private sealed record Entry(SpotifyInfo? Info, DateTimeOffset Expires);

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd(AppConstants.UserAgent);
        return client;
    }

    public bool TryGetCached(string key, out SpotifyInfo? info)
    {
        if (_cache.TryGetValue(key, out var entry) && entry.Expires > DateTimeOffset.UtcNow)
        {
            info = entry.Info;
            return true;
        }

        info = null;
        return false;
    }

    public Task<SpotifyInfo?> GetAsync(string key, string storeUrl)
    {
        if (TryGetCached(key, out var cached))
            return Task.FromResult(cached);

        if (!Enabled || _disabledUntil > DateTimeOffset.UtcNow)
            return Task.FromResult<SpotifyInfo?>(null);

        return _pending.GetOrAdd(key, _ => FetchAsync(key, storeUrl));
    }

    private async Task<SpotifyInfo?> FetchAsync(string key, string storeUrl)
    {
        var label = key.Replace('\u001f', '|');

        try
        {
            var spotifyUrl = await ResolveSpotifyUrlAsync(storeUrl);
            if (spotifyUrl is null)
            {
                _cache[key] = new Entry(null, DateTimeOffset.UtcNow + MissTtl);
                Log.Info($"Spotify bağlantısı bulunamadı: {label}");
                return null;
            }

            string? cover = null;
            var coverFailed = false;
            try
            {
                cover = await SpotifyOEmbed.GetThumbnailAsync(spotifyUrl);
            }
            catch (Exception ex)
            {
                coverFailed = true;
                Log.Error("Spotify oEmbed kapağı alınamadı", ex);
            }

            var info = new SpotifyInfo(spotifyUrl, cover);

            _cache[key] = new Entry(info, coverFailed ? DateTimeOffset.UtcNow + ErrorTtl : DateTimeOffset.MaxValue);
            Log.Info($"Spotify bağlantısı bulundu: {spotifyUrl} (kapak: {(cover is null ? "yok" : "Spotify oEmbed")})");
            return info;
        }
        catch (HttpRequestException ex) when (ex.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            _disabledUntil = DateTimeOffset.UtcNow + DisableTime;
            Log.Info($"song.link anahtar istiyor ({(int)ex.StatusCode!.Value}); {DisableTime.TotalHours:0} saat devre dışı. " +
                     "Düğme Spotify aramasını, kapak iTunes/Deezer kapağını kullanacak.");
            return null;
        }
        catch (Exception ex)
        {
            Log.Error("Spotify bağlantısı çözülemedi", ex);
            _cache[key] = new Entry(null, DateTimeOffset.UtcNow + ErrorTtl);
            return null;
        }
        finally
        {
            _pending.TryRemove(key, out _);
        }
    }

    private static async Task<string?> ResolveSpotifyUrlAsync(string storeUrl)
    {
        var url = "https://api.song.link/v1-alpha.1/links?userCountry=TR&url=" + Uri.EscapeDataString(storeUrl);

        using var response = await Http.GetAsync(url);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync();
        using var doc = await JsonDocument.ParseAsync(stream);

        if (doc.RootElement.TryGetProperty("linksByPlatform", out var platforms) &&
            platforms.TryGetProperty("spotify", out var entry) &&
            entry.TryGetProperty("url", out var link) &&
            link.ValueKind == JsonValueKind.String)
        {
            var value = link.GetString();
            if (value is not null && value.StartsWith("https://open.spotify.com/", StringComparison.Ordinal))
                return value;
        }

        return null;
    }
}
