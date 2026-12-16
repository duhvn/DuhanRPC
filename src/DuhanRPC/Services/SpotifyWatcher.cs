using DuhanRPC.Models;
using Windows.Media.Control;
using Windows.Storage.Streams;

namespace DuhanRPC.Services;

public sealed class SpotifyWatcher
{
    private GlobalSystemMediaTransportControlsSessionManager? _manager;

    private string? _thumbKey;
    private byte[]? _thumb;
    private int _thumbAttempts;

    public async Task<TrackSnapshot?> PollAsync()
    {
        _manager ??= await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();

        var session = _manager.GetSessions().FirstOrDefault(s =>
            s.SourceAppUserModelId.Contains("spotify", StringComparison.OrdinalIgnoreCase));

        if (session is null)
            return null;

        var props = await session.TryGetMediaPropertiesAsync();
        var playback = session.GetPlaybackInfo();
        var timeline = session.GetTimelineProperties();

        var title = props.Title ?? string.Empty;
        var artist = props.Artist ?? string.Empty;
        var album = props.AlbumTitle ?? string.Empty;
        var albumArtist = props.AlbumArtist ?? string.Empty;

        var key = $"{artist}\u001f{title}\u001f{album}";
        if (key != _thumbKey)
        {
            Log.Info($"SMTC: başlık='{title}' sanatçı='{artist}' albümSanatçısı='{albumArtist}' albüm='{album}'");
            _thumbKey = key;
            _thumb = null;
            _thumbAttempts = 0;
        }

        if (_thumb is null && _thumbAttempts < 5 && title.Length > 0)
        {
            _thumbAttempts++;
            _thumb = await ReadThumbnailAsync(props.Thumbnail);
        }

        var duration = timeline.EndTime - timeline.StartTime;
        var position = timeline.Position - timeline.StartTime;

        var now = DateTimeOffset.UtcNow;
        var stamp = timeline.LastUpdatedTime;
        var age = now - stamp;
        if (age < TimeSpan.Zero || age > TimeSpan.FromHours(2))
            stamp = now;

        var isPlaying = playback.PlaybackStatus ==
                        GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;

        return new TrackSnapshot(title, artist, album, albumArtist, isPlaying, position, duration, stamp, _thumb);
    }

    private static async Task<byte[]?> ReadThumbnailAsync(IRandomAccessStreamReference? reference)
    {
        if (reference is null)
            return null;

        try
        {
            using var stream = await reference.OpenReadAsync();
            var size = stream.Size;
            if (size == 0 || size > 8_000_000)
                return null;

            using var reader = new DataReader(stream);
            await reader.LoadAsync((uint)size);
            var buffer = new byte[size];
            reader.ReadBytes(buffer);
            return buffer;
        }
        catch
        {
            return null;
        }
    }
}
