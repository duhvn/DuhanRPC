using System.Runtime.InteropServices;
using DuhanRPC.Models;
using DuhanRPC.Pages;
using DuhanRPC.Services;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Animation;
using Windows.Graphics;
using WinRT.Interop;

namespace DuhanRPC;

public sealed partial class MainWindow : Window
{
    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);

    private readonly TrayIcon _tray;

    public MainWindow()
    {
        InitializeComponent();

        Title = "DuhanRPC";
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);

        var hwnd = WindowNative.GetWindowHandle(this);
        var scale = GetDpiForWindow(hwnd) / 96.0;
        AppWindow.Resize(new SizeInt32((int)(980 * scale), (int)(680 * scale)));

        var iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "DuhanRPC.ico");
        if (File.Exists(iconPath))
            AppWindow.SetIcon(iconPath);

        _tray = new TrayIcon(hwnd, iconPath, "DuhanRPC")
        {
            SharingEnabled = SettingsService.Current.SharingEnabled
        };
        _tray.ShowRequested += ShowFromTray;
        _tray.ToggleSharingRequested += ToggleSharing;
        _tray.ExitRequested += App.Quit;

        AppWindow.Closing += AppWindow_Closing;
        Closed += OnClosed;

        ApplyTheme();
        SettingsService.Changed += OnSettingsChanged;
        if (App.Coordinator is not null)
            App.Coordinator.Updated += OnPresenceUpdated;

        Nav.SelectedItem = Nav.MenuItems[0];
    }

    private void AppWindow_Closing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        if (!App.IsExiting && SettingsService.Current.CloseToTray)
        {
            args.Cancel = true;
            sender.Hide();
            return;
        }

        App.Quit();
    }

    private void OnClosed(object sender, WindowEventArgs args)
    {
        SettingsService.Changed -= OnSettingsChanged;
        if (App.Coordinator is not null)
            App.Coordinator.Updated -= OnPresenceUpdated;

        _tray.Dispose();
    }

    private void ShowFromTray()
    {
        AppWindow.Show();
        if (AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized } presenter)
            presenter.Restore();
        Activate();
    }

    private static void ToggleSharing()
    {
        SettingsService.Current.SharingEnabled = !SettingsService.Current.SharingEnabled;
        SettingsService.Save();
    }

    private void OnSettingsChanged()
    {
        ApplyTheme();
        _tray.SharingEnabled = SettingsService.Current.SharingEnabled;
    }

    private void OnPresenceUpdated(PresenceState state)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            var track = state.Track;
            _tray.SetTooltip(state.Spotify == SpotifyStatus.Playing && track is not null
                ? $"DuhanRPC - {track.Subtitle} - {track.Title}"
                : "DuhanRPC");
        });
    }

    private void ApplyTheme()
    {
        if (Content is not FrameworkElement root)
            return;

        root.RequestedTheme = SettingsService.Current.Theme switch
        {
            "Light" => ElementTheme.Light,
            "Dark" => ElementTheme.Dark,
            _ => ElementTheme.Default
        };
    }

    private void Nav_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        var page = args.IsSettingsSelected ? typeof(SettingsPage) : typeof(HomePage);
        if (ContentFrame.CurrentSourcePageType != page)
            ContentFrame.Navigate(page, null, new EntranceNavigationTransitionInfo());
    }
}
