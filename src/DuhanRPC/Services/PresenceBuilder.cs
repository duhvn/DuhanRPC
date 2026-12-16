using System.Text;
using DiscordRPC;
using DuhanRPC.Models;

namespace DuhanRPC.Services;

internal static class PresenceBuilder
{
    public const string ButtonLabel = "Spotify üzerinden oynat";

    private const int MaxBytes = 128;

    public static RichPresence Build(
        TrackSnapshot track,
        string? coverUrl,
        string? playUrl,
        string? hoverText,
        AppSettings settings,
        DateTimeOffset start)
    {
        var presence = new RichPresence
        {
            Type = ActivityType.Listening,
            StatusDisplay = StatusDisplayType.State,
            Details = Fit(track.Title),
            State = Fit(track.Subtitle)
        };

        if (track.Duration > TimeSpan.Zero)
        {
            var end = start + track.Duration;
            presence.Timestamps = new Timestamps(start.UtcDateTime, end.UtcDateTime);
        }

        var imageKey = settings.ShowAlbumArt && !string.IsNullOrEmpty(coverUrl)
            ? coverUrl
            : AppConstants.FallbackImageKey;

        presence.Assets = new Assets
        {
            LargeImageKey = imageKey,
            LargeImageText = Fit(hoverText)
        };

        if (settings.ShowSpotifyButton)
        {
            presence.Buttons = new[]
            {
                new DiscordRPC.Button
                {
                    Label = ButtonLabel,
                    Url = playUrl ?? SearchUrl(track)
                }
            };
        }

        return presence;
    }

    public static string SearchUrl(TrackSnapshot track)
    {
        var query = $"{track.Subtitle} {track.Title}".Trim();
        if (query.Length > 200)
            query = query[..200];
        return "https://open.spotify.com/search/" + Uri.EscapeDataString(query);
    }

    private static string? Fit(string? text)
    {
        text = text?.Trim();
        if (string.IsNullOrEmpty(text))
            return null;

        if (Encoding.UTF8.GetByteCount(text) > MaxBytes)
        {
            while (text.Length > 0 && Encoding.UTF8.GetByteCount(text) > MaxBytes - 3)
                text = text[..^1];

            if (text.Length > 0 && char.IsHighSurrogate(text[^1]))
                text = text[..^1];

            text += "…";
        }

        if (text.Length < 2)
            text += "\u200B";

        return text;
    }
}
