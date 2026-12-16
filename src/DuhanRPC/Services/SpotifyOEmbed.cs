using System.Net;
using System.Text.Json;
using DuhanRPC.Models;

namespace DuhanRPC.Services;

internal static class SpotifyOEmbed
{
    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd(AppConstants.UserAgent);
        return client;
    }

    public static async Task<string?> GetThumbnailAsync(string spotifyUrl)
    {
        var url = "https://open.spotify.com/oembed?url=" + Uri.EscapeDataString(spotifyUrl);

        using var response = await Http.GetAsync(url);
        if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.BadRequest)
            return null;

        response.EnsureSuccessStatusCode();
        return ParseThumbnail(await response.Content.ReadAsStringAsync());
    }

    internal static string? ParseThumbnail(string json)
    {
        using var doc = JsonDocument.Parse(json);

        if (!doc.RootElement.TryGetProperty("thumbnail_url", out var value) ||
            value.ValueKind != JsonValueKind.String)
            return null;

        var thumbnail = value.GetString();
        if (!Uri.TryCreate(thumbnail, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            return null;

        var host = uri.Host;
        var trusted = host.EndsWith("spotifycdn.com", StringComparison.OrdinalIgnoreCase)
                      || host.EndsWith("scdn.co", StringComparison.OrdinalIgnoreCase);

        return trusted && thumbnail!.Length <= 256 ? thumbnail : null;
    }
}
