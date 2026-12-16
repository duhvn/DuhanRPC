using DuhanRPC.Services;
using Microsoft.UI.Xaml;

namespace DuhanRPC;

public partial class App : Application
{
    private static Mutex? _singleInstance;

    public static PresenceCoordinator? Coordinator { get; private set; }
    public static MainWindow? MainWindow { get; private set; }
    public static bool IsExiting { get; private set; }

    public App()
    {
        SettingsService.Load();
        InitializeComponent();
        UnhandledException += (_, e) => Log.Error("Yakalanmamış hata", e.Exception);
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        _singleInstance = new Mutex(true, @"Local\DuhanRPC.SingleInstance", out var created);
        if (!created)
        {
            Exit();
            return;
        }

        Coordinator = new PresenceCoordinator();
        Coordinator.Start();

        MainWindow = new MainWindow();

        var background = Environment.GetCommandLineArgs()
            .Contains(StartupService.BackgroundArg, StringComparer.OrdinalIgnoreCase);
        if (!background)
            MainWindow.Activate();
    }

    public static void Quit()
    {
        if (IsExiting)
            return;

        IsExiting = true;
        try { Coordinator?.Dispose(); }
        catch (Exception ex) { Log.Error("Kapatma hatası", ex); }

        Current.Exit();
    }
}
