namespace DuhanRPC.Models;

public sealed record TrackSnapshot(
    string Title,
    string Artist,
    string Album,
    string AlbumArtist,
    bool IsPlaying,
    TimeSpan Position,
    TimeSpan Duration,
    DateTimeOffset PositionTimestamp,
    byte[]? Thumbnail)
{
    public string Key => $"{Artist}\u001f{Title}\u001f{Album}";

    public bool IsPodcast => Artist.Length == 0 && (Album.Length > 0 || AlbumArtist.Length > 0);

    public string Subtitle =>
        Artist.Length > 0 ? Artist
        : AlbumArtist.Length > 0 ? AlbumArtist
        : Album;

    public TimeSpan CurrentPosition(DateTimeOffset now)
    {
        var pos = Position;
        if (IsPlaying)
            pos += now - PositionTimestamp;

        if (pos < TimeSpan.Zero)
            pos = TimeSpan.Zero;
        if (Duration > TimeSpan.Zero && pos > Duration)
            pos = Duration;
        return pos;
    }
}

public sealed record TrackMeta(string? CoverUrl, string? StoreUrl);

public sealed record SpotifyInfo(string? Url, string? CoverUrl);

public enum SpotifyStatus
{
    NotRunning,
    Idle,
    Paused,
    Playing,
    Ad
}

public enum DiscordState
{
    Off,
    Connecting,
    Connected,
    Unavailable
}

public enum LyricsStatus
{
    Off,
    Searching,
    Found,
    NotFound
}

public sealed record PresenceState(
    SpotifyStatus Spotify,
    TrackSnapshot? Track,
    string? CoverUrl,
    DiscordState Discord,
    LrcLyrics? Lyrics,
    int LyricIndex,
    LyricsStatus LyricsStatus,
    string? PlayUrl)
{
    public static PresenceState Empty { get; } =
        new(SpotifyStatus.NotRunning, null, null, DiscordState.Off, null, -1, LyricsStatus.Off, null);
}
