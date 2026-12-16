using DuhanRPC.Services;
using DuhanRPC.Services.Lyrics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace DuhanRPC.Pages;

public sealed partial class SettingsPage : Page
{
    private bool _loading;

    public SettingsPage()
    {
        InitializeComponent();
        Load();
    }

    private void Load()
    {
        _loading = true;
        var s = SettingsService.Current;

        ArtToggle.IsOn = s.ShowAlbumArt;
        LyricsToggle.IsOn = s.ShowLyrics;
        ButtonToggle.IsOn = s.ShowSpotifyButton;
        TrayToggle.IsOn = s.CloseToTray;
        StartupToggle.IsOn = StartupService.IsEnabled();

        foreach (var item in ThemeBox.Items.OfType<ComboBoxItem>())
        {
            if ((string?)item.Tag == s.Theme)
            {
                ThemeBox.SelectedItem = item;
                break;
            }
        }

        RefreshLyricsInfo();

        var version = typeof(App).Assembly.GetName().Version;
        VersionText.Text = version is null ? "DuhanRPC" : $"DuhanRPC sürüm {version.ToString(3)}";

        _loading = false;
    }

    private void RefreshLyricsInfo()
    {
        var (count, bytes) = LyricsService.GetSavedInfo();
        LyricsInfoText.Text = count == 0
            ? "Kayıtlı söz yok"
            : $"{count} şarkının sözü kayıtlı ({FormatSize(bytes)})";
        ClearLyricsButton.IsEnabled = count > 0;
    }

    private static string FormatSize(long bytes) =>
        bytes >= 1024 * 1024 ? $"{bytes / 1024.0 / 1024.0:0.0} MB" : $"{Math.Max(1, bytes / 1024)} KB";

    private void OpenLyricsButton_Click(object sender, RoutedEventArgs e) => LyricsService.OpenFolder();

    private async void ClearLyricsButton_Click(object sender, RoutedEventArgs e)
    {
        var (count, _) = LyricsService.GetSavedInfo();
        if (count == 0)
        {
            RefreshLyricsInfo();
            return;
        }

        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            RequestedTheme = ActualTheme,
            Title = "Kaydedilen sözler silinsin mi?",
            Content = $"{count} şarkının kayıtlı sözü silinecek. Bu işlem geri alınamaz. " +
                      "Sözler gerektiğinde yeniden indirilir.",
            PrimaryButtonText = "Sil",
            CloseButtonText = "Vazgeç",
            DefaultButton = ContentDialogButton.Close
        };

        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
        {
            LyricsService.ClearSaved();
            RefreshLyricsInfo();
        }
    }

    private void Toggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_loading)
            return;

        var s = SettingsService.Current;
        s.ShowAlbumArt = ArtToggle.IsOn;
        s.ShowLyrics = LyricsToggle.IsOn;
        s.ShowSpotifyButton = ButtonToggle.IsOn;
        s.CloseToTray = TrayToggle.IsOn;
        SettingsService.Save();
    }

    private void StartupToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_loading)
            return;

        StartupService.Set(StartupToggle.IsOn);
    }

    private void ThemeBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || ThemeBox.SelectedItem is not ComboBoxItem item)
            return;

        SettingsService.Current.Theme = (string?)item.Tag ?? "System";
        SettingsService.Save();
    }
}
