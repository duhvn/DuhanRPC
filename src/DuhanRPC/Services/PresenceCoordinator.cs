using DuhanRPC.Models;
using DuhanRPC.Services.Lyrics;

namespace DuhanRPC.Services;

public sealed class PresenceCoordinator : IDisposable
{
    private static readonly TimeSpan MinSendInterval = TimeSpan.FromSeconds(4);

    private static readonly TimeSpan SeekThreshold = TimeSpan.FromSeconds(3);

    private static readonly TimeSpan LyricsLead = TimeSpan.FromMilliseconds(500);

    private static readonly TimeSpan MaxWait = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan MinWait = TimeSpan.FromMilliseconds(40);

    private const string PodcastText = "Podcast";

    private readonly SpotifyWatcher _watcher = new();
    private readonly CoverArtService _cover = new();
    private readonly SpotifyLinkService _links = new();
    private readonly LyricsService _lyricsService = new();
    private readonly DiscordPresenceService _discord = new();
    private readonly CancellationTokenSource _cts = new();

    private volatile bool _forceRefresh;
    private TimeSpan _nextWait = MaxWait;

    private bool _lastActive;
    private string? _lastKey;
    private string? _lastCover;
    private string? _lastPlayUrl;
    private string? _lastHover;
    private DateTimeOffset _lastStart;
    private DateTimeOffset _lastSend = DateTimeOffset.MinValue;

    private string? _lyricsKey;
    private Task<LrcLyrics?>? _lyricsTask;
    private LrcLyrics? _lyrics;
    private DateTimeOffset _lyricsRetryAt = DateTimeOffset.MaxValue;

    public PresenceState Current { get; private set; } = PresenceState.Empty;

    public event Action<PresenceState>? Updated;

    public PresenceCoordinator()
    {
        SettingsService.Changed += OnSettingsChanged;
    }

    public void Start() => _ = Task.Run(() => LoopAsync(_cts.Token));

    private void OnSettingsChanged() => _forceRefresh = true;

    private async Task LoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await TickAsync();
            }
            catch (Exception ex)
            {
                Log.Error("Güncelleme döngüsünde hata", ex);
                _nextWait = MaxWait;
            }

            try
            {
                await Task.Delay(_nextWait, ct);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private async Task TickAsync()
    {
        var settings = SettingsService.Current;
        var now = DateTimeOffset.UtcNow;

        var force = _forceRefresh;
        _forceRefresh = false;
        _nextWait = MaxWait;

        var track = await _watcher.PollAsync();
        var isAd = track is not null && IsAd(track);

        var spotify = track is null ? SpotifyStatus.NotRunning
            : isAd ? SpotifyStatus.Ad
            : track.Title.Length == 0 ? SpotifyStatus.Idle
            : track.IsPlaying ? SpotifyStatus.Playing
            : SpotifyStatus.Paused;

        var usable = track is not null && !isAd && track.Title.Length > 0;
        var isPodcast = usable && track!.IsPodcast;

        if (!settings.SharingEnabled)
        {
            _discord.Disconnect();
            _lastActive = false;
            _lastKey = null;
            _lastCover = null;
            _lastPlayUrl = null;
            _lastHover = null;
        }
        else
        {
            _discord.Connect(AppConstants.DiscordApplicationId);
        }

        TrackMeta? meta = null;
        if (usable && (settings.ShowAlbumArt || settings.ShowSpotifyButton))
        {
            if (!_cover.TryGetCached(track!.Key, out meta))
            {
                var fetch = _cover.GetAsync(track);
                var finished = await Task.WhenAny(fetch, Task.Delay(2000));
                if (finished == fetch)
                    meta = await fetch;
            }
        }

        SpotifyInfo? spotifyInfo = null;
        if (usable && (settings.ShowSpotifyButton || settings.ShowAlbumArt) && !string.IsNullOrEmpty(meta?.StoreUrl))
        {
            if (!_links.TryGetCached(track!.Key, out spotifyInfo))
            {
                var fetch = _links.GetAsync(track.Key, meta!.StoreUrl!);
                var finished = await Task.WhenAny(fetch, Task.Delay(2000));
                if (finished == fetch)
                    spotifyInfo = await fetch;
            }
        }

        var cover = settings.ShowAlbumArt ? spotifyInfo?.CoverUrl ?? meta?.CoverUrl : null;
        var playUrl = settings.ShowSpotifyButton ? spotifyInfo?.Url : null;

        var lyricsWanted = usable && !isPodcast && settings.ShowLyrics;
        if (lyricsWanted)
            UpdateLyrics(track!, now);
        else
            ResetLyrics();

        var lyricsStatus = !lyricsWanted ? LyricsStatus.Off
            : _lyrics is not null ? LyricsStatus.Found
            : _lyricsTask is { IsCompleted: false } ? LyricsStatus.Searching
            : LyricsStatus.NotFound;

        var uiIndex = -1;
        var discordIndex = -1;
        string? line = null;
        if (lyricsWanted && _lyrics is not null && track!.IsPlaying)
        {
            var position = track.CurrentPosition(now);
            uiIndex = _lyrics.IndexAt(position);
            discordIndex = _lyrics.IndexAt(position + LyricsLead);
            if (discordIndex >= 0)
                line = _lyrics.Lines[discordIndex].Text;
        }
        else if (lyricsWanted && _lyrics is not null)
        {
            uiIndex = _lyrics.IndexAt(track!.CurrentPosition(now));
        }

        var hover = isPodcast ? PodcastText : usable ? line : null;

        var shouldShow = settings.SharingEnabled && usable && track!.IsPlaying;

        if (shouldShow)
        {
            var start = now - track!.CurrentPosition(now);
            var sameTrack = _lastActive && track.Key == _lastKey;
            var drift = (start - _lastStart).Duration();

            var changed = force
                          || !_lastActive
                          || track.Key != _lastKey
                          || cover != _lastCover
                          || playUrl != _lastPlayUrl
                          || hover != _lastHover
                          || drift > SeekThreshold;

            if (changed && now - _lastSend >= MinSendInterval)
            {
                var stamp = sameTrack && drift <= SeekThreshold ? _lastStart : start;

                _discord.SetPresence(PresenceBuilder.Build(track, cover, playUrl, hover, settings, stamp));

                _lastActive = true;
                _lastKey = track.Key;
                _lastCover = cover;
                _lastPlayUrl = playUrl;
                _lastHover = hover;
                _lastStart = stamp;
                _lastSend = now;
            }
        }
        else if (_lastActive)
        {
            _discord.SetPresence(null);
            _lastActive = false;
            _lastKey = null;
            _lastCover = null;
            _lastPlayUrl = null;
            _lastHover = null;
        }

        if (lyricsWanted && _lyrics is not null && track!.IsPlaying)
            _nextWait = ComputeWait(track, uiIndex, discordIndex, shouldShow, hover);

        var discordState = !settings.SharingEnabled ? DiscordState.Off : _discord.State;

        Current = new PresenceState(
            spotify,
            isAd ? null : track,
            cover,
            discordState,
            lyricsWanted ? _lyrics : null,
            uiIndex,
            lyricsStatus,
            playUrl);

        try
        {
            Updated?.Invoke(Current);
        }
        catch (Exception ex)
        {
            Log.Error("Arayüz güncellenemedi", ex);
        }
    }

    private TimeSpan ComputeWait(TrackSnapshot track, int uiIndex, int discordIndex, bool shouldShow, string? hover)
    {
        var lines = _lyrics!.Lines;
        var after = DateTimeOffset.UtcNow;
        var position = track.CurrentPosition(after);
        var wait = MaxWait;

        if (uiIndex + 1 < lines.Count)
            wait = Min(wait, lines[uiIndex + 1].Time - position);

        if (shouldShow)
        {
            var untilAllowed = MinSendInterval - (after - _lastSend);
            if (untilAllowed < TimeSpan.Zero)
                untilAllowed = TimeSpan.Zero;

            if (hover != _lastHover)
                wait = Min(wait, untilAllowed);
            else if (discordIndex + 1 < lines.Count)
                wait = Min(wait, lines[discordIndex + 1].Time - LyricsLead - position);
        }

        if (wait < MinWait) wait = MinWait;
        if (wait > MaxWait) wait = MaxWait;
        return wait;
    }

    private static TimeSpan Min(TimeSpan a, TimeSpan b) => a < b ? a : b;

    private void UpdateLyrics(TrackSnapshot track, DateTimeOffset now)
    {
        if (track.Key != _lyricsKey)
        {
            _lyricsKey = track.Key;
            _lyrics = null;
            _lyricsRetryAt = DateTimeOffset.MaxValue;
            _lyricsTask = _lyricsService.GetAsync(track);
        }

        if (_lyrics is null && _lyricsTask is { IsCompleted: true } done)
        {
            _lyrics = done.IsCompletedSuccessfully ? done.Result : null;
            if (_lyrics is null)
            {
                _lyricsTask = null;
                _lyricsRetryAt = now + TimeSpan.FromMinutes(2);
            }
        }
        else if (_lyrics is null && _lyricsTask is null && now >= _lyricsRetryAt)
        {
            _lyricsTask = _lyricsService.GetAsync(track);
            _lyricsRetryAt = DateTimeOffset.MaxValue;
        }
    }

    private void ResetLyrics()
    {
        _lyricsKey = null;
        _lyrics = null;
        _lyricsTask = null;
        _lyricsRetryAt = DateTimeOffset.MaxValue;
    }

    private static bool IsAd(TrackSnapshot track) =>
        string.Equals(track.Title, "Advertisement", StringComparison.OrdinalIgnoreCase)
        || (track.Artist.Length == 0 && track.Album.Length == 0 && track.AlbumArtist.Length == 0 && track.Title.Length > 0);

    public void Dispose()
    {
        SettingsService.Changed -= OnSettingsChanged;
        _cts.Cancel();
        _discord.Dispose();
    }
}
