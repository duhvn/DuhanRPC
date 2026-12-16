using System.Numerics;
using System.Runtime.InteropServices.WindowsRuntime;
using DuhanRPC.Models;
using DuhanRPC.Services;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Foundation;
using Windows.Storage.Streams;
using Windows.System;
using Windows.UI;

namespace DuhanRPC.Pages;

public sealed partial class HomePage : Page
{
    private static readonly Brush Good = new SolidColorBrush(Color.FromArgb(255, 46, 160, 67));
    private static readonly Brush Warn = new SolidColorBrush(Color.FromArgb(255, 210, 153, 34));
    private static readonly Brush Bad = new SolidColorBrush(Color.FromArgb(255, 248, 81, 73));
    private static readonly Brush Neutral = new SolidColorBrush(Color.FromArgb(255, 139, 148, 158));

    private static readonly TimeSpan LyricAnimation = TimeSpan.FromMilliseconds(320);
    private static readonly Vector3 InactiveScale = new(0.92f, 0.92f, 1f);

    private bool _loading;
    private byte[]? _artBytes;
    private TrackSnapshot? _track;
    private string? _playUrl;

    private readonly List<TextBlock> _lineBlocks = new();
    private LrcLyrics? _shownLyrics;
    private int _shownIndex = int.MinValue;

    public HomePage()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        SettingsService.Changed += ApplySettings;
        ApplySettings();

        if (App.Coordinator is { } coordinator)
        {
            coordinator.Updated += OnPresenceUpdated;
            Refresh(coordinator.Current);
        }
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        SettingsService.Changed -= ApplySettings;
        if (App.Coordinator is { } coordinator)
            coordinator.Updated -= OnPresenceUpdated;
    }

    private void OnPresenceUpdated(PresenceState state) =>
        DispatcherQueue.TryEnqueue(() => Refresh(state));

    private void ApplySettings()
    {
        _loading = true;
        var s = SettingsService.Current;

        ShareToggle.IsOn = s.SharingEnabled;
        ArtBorder.Visibility = s.ShowAlbumArt ? Visibility.Visible : Visibility.Collapsed;
        SearchButton.Visibility = s.ShowSpotifyButton ? Visibility.Visible : Visibility.Collapsed;

        _loading = false;
    }

    private void ShareToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_loading)
            return;

        SettingsService.Current.SharingEnabled = ShareToggle.IsOn;
        SettingsService.Save();
    }

    private async void SearchButton_Click(object sender, RoutedEventArgs e)
    {
        if (_track is null)
            return;

        try
        {
            await Launcher.LaunchUriAsync(new Uri(_playUrl ?? PresenceBuilder.SearchUrl(_track)));
        }
        catch (Exception ex)
        {
            Log.Error("Spotify bağlantısı açılamadı", ex);
        }
    }

    private void Refresh(PresenceState state)
    {
        var track = state.Track;
        _track = track;
        _playUrl = state.PlayUrl;

        (SpotifyStatusText.Text, SpotifyDot.Fill) = state.Spotify switch
        {
            SpotifyStatus.Playing => ("Çalıyor", Good),
            SpotifyStatus.Paused => ("Duraklatıldı", Warn),
            SpotifyStatus.Idle => ("Çalan şarkı yok", Neutral),
            SpotifyStatus.Ad => ("Reklam (paylaşılmıyor)", Warn),
            _ => ("Spotify açık değil", Neutral)
        };

        (DiscordStatusText.Text, DiscordDot.Fill) = state.Discord switch
        {
            DiscordState.Connected => ("Bağlı", Good),
            DiscordState.Connecting => ("Bağlanıyor…", Warn),
            DiscordState.Unavailable => ("Discord açık değil, bekleniyor", Bad),
            _ => ("Paylaşım kapalı", Neutral)
        };

        RefreshLyrics(state);

        if (track is null || track.Title.Length == 0)
        {
            TrackTitle.Text = "Çalan bir şey yok";
            TrackArtist.Text = "Spotify'da bir şarkı başlat";
            PosText.Text = "0:00";
            DurText.Text = "0:00";
            TimeBar.Maximum = 1;
            TimeBar.Value = 0;
            SearchButton.IsEnabled = false;
            _ = SetArtAsync(null);
            ShareHint.Text = string.Empty;
            return;
        }

        TrackTitle.Text = track.Title;
        TrackArtist.Text = track.Subtitle;

        var duration = track.Duration;
        var position = track.CurrentPosition(DateTimeOffset.UtcNow);
        PosText.Text = FormatTime(position);
        DurText.Text = FormatTime(duration);
        TimeBar.Maximum = duration > TimeSpan.Zero ? duration.TotalSeconds : 1;
        TimeBar.Value = duration > TimeSpan.Zero ? position.TotalSeconds : 0;

        SearchButton.IsEnabled = true;
        _ = SetArtAsync(track.Thumbnail);

        ShareHint.Text = state.Discord switch
        {
            DiscordState.Off => "Paylaşım kapalı",
            DiscordState.Unavailable => "Discord bağlı değil",
            _ when !track.IsPlaying => "Duraklatıldığı için gizli",
            _ => "Discord'da görünüyor"
        };
    }

    private void RefreshLyrics(PresenceState state)
    {
        if (state.LyricsStatus == LyricsStatus.Off)
        {
            LyricsCard.Visibility = Visibility.Collapsed;
            _shownLyrics = null;
            _shownIndex = int.MinValue;
            return;
        }

        LyricsCard.Visibility = Visibility.Visible;

        if (state.LyricsStatus != LyricsStatus.Found || state.Lyrics is null)
        {
            _shownLyrics = null;
            _shownIndex = int.MinValue;
            LyricsScroll.Visibility = Visibility.Collapsed;
            LyricsMessage.Visibility = Visibility.Visible;
            LyricsMessage.Text = state.LyricsStatus == LyricsStatus.Searching
                ? "Sözler aranıyor…"
                : "Bu şarkı için senkronize söz bulunamadı";
            return;
        }

        LyricsMessage.Visibility = Visibility.Collapsed;
        LyricsScroll.Visibility = Visibility.Visible;

        var rebuilt = false;
        if (!ReferenceEquals(_shownLyrics, state.Lyrics))
        {
            BuildLyrics(state.Lyrics);
            _shownLyrics = state.Lyrics;
            _shownIndex = int.MinValue;
            rebuilt = true;
        }

        if (state.LyricIndex != _shownIndex)
        {
            _shownIndex = state.LyricIndex;
            HighlightLine(state.LyricIndex);
            ScrollToLine(state.LyricIndex, animate: !rebuilt);
        }
    }

    private void BuildLyrics(LrcLyrics lyrics)
    {
        LyricsPanel.Children.Clear();
        _lineBlocks.Clear();

        foreach (var line in lyrics.Lines)
        {
            var block = new TextBlock
            {
                Text = line.Text,
                FontSize = 28,
                FontWeight = FontWeights.Bold,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 22),
                Opacity = 0.28,
                Scale = InactiveScale
            };

            block.SizeChanged += (_, _) => block.CenterPoint = new Vector3(0, (float)(block.ActualHeight / 2), 0);

            block.OpacityTransition = new ScalarTransition { Duration = LyricAnimation };
            block.ScaleTransition = new Vector3Transition { Duration = LyricAnimation };

            _lineBlocks.Add(block);
            LyricsPanel.Children.Add(block);
        }
    }

    private void HighlightLine(int index)
    {
        for (var i = 0; i < _lineBlocks.Count; i++)
        {
            var distance = Math.Abs(i - index);
            var block = _lineBlocks[i];

            if (distance == 0)
            {
                block.Opacity = 1.0;
                block.Scale = Vector3.One;
            }
            else
            {
                block.Opacity = distance == 1 ? 0.5 : 0.28;
                block.Scale = InactiveScale;
            }
        }
    }

    private void ScrollToLine(int index, bool animate)
    {
        if (_lineBlocks.Count == 0)
            return;

        if (index < 0)
        {
            LyricsScroll.ChangeView(null, 0, null, !animate);
            return;
        }

        index = Math.Min(index, _lineBlocks.Count - 1);

        try
        {
            LyricsPanel.UpdateLayout();
            var block = _lineBlocks[index];
            var top = block.TransformToVisual(LyricsPanel).TransformPoint(new Point(0, 0)).Y;
            var target = top + block.ActualHeight / 2 - LyricsScroll.ViewportHeight / 2;
            LyricsScroll.ChangeView(null, Math.Max(0, target), null, !animate);
        }
        catch (Exception ex)
        {
            Log.Error("Söz satırına kaydırılamadı", ex);
        }
    }

    private async Task SetArtAsync(byte[]? bytes)
    {
        if (ReferenceEquals(bytes, _artBytes))
            return;

        _artBytes = bytes;

        if (bytes is null || bytes.Length == 0)
        {
            ArtImage.Source = null;
            return;
        }

        try
        {
            using var stream = new InMemoryRandomAccessStream();
            await stream.WriteAsync(bytes.AsBuffer());
            stream.Seek(0);

            var bitmap = new BitmapImage();
            await bitmap.SetSourceAsync(stream);

            if (ReferenceEquals(bytes, _artBytes))
                ArtImage.Source = bitmap;
        }
        catch (Exception ex)
        {
            Log.Error("Kapak resmi gösterilemedi", ex);
        }
    }

    private static string FormatTime(TimeSpan time) =>
        $"{(int)time.TotalMinutes}:{time.Seconds:00}";
}
