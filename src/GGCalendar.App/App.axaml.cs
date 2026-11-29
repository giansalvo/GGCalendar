using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using GGCalendar.App.ViewModels;
using GGCalendar.App.Views;

namespace GGCalendar.App;

public partial class App : Application
{
    /// <summary>The one running copy of the app (null in the tests, which start the app by themselves): a second start asks it to show the window.</summary>
    public static GGCalendar.App.Services.SingleInstance? Instance { get; set; }

    /// <summary>True when Windows started the app by itself (issue #31): it starts hidden in the tray.</summary>
    public static bool BackgroundStart { get; set; }

    private GGCalendar.App.Services.TrayController? _tray;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
        // Every dialog fits the screen and opens in its middle (issue #115).
        GGCalendar.App.Services.ScreenCentering.Register();
    }

    public override void OnFrameworkInitializationCompleted()
    {
        var store = new GGCalendar.Data.SettingsStore();
        var settings = store.Load();
        // The language comes first: the texts of the view model and of the window are made in it.
        GGCalendar.Core.Localization.L.Apply(settings.Language);
        GGCalendar.App.Services.AppFonts.Apply(settings.FontFamily);
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var main = CreateMainWindow();
            var autoStart = GGCalendar.App.Services.AutoStart.Create();
            main.AutoStart = autoStart;
            // Without the one running copy there is no tray, and a hidden window could not be opened.
            var background = BackgroundStart && Instance is not null;
            // The main window is made and loads at once; the splash opens on top of it when it is shown and closes by itself.
            // A hidden start does not use up the splash screen: it comes at the first start with the window.
            var splash = !background && GGCalendar.Data.SplashGate.Claim(store, settings, AppInfo.Version);
            var prompt = new GGCalendar.App.Services.AutoStartPrompt(autoStart, store);
            // The size and position of the window (issue #115): put back before it is first shown, saved when it is hidden or closed.
            var placement = new GGCalendar.App.Services.WindowPlacementKeeper(main, store);
            GGCalendar.App.Services.AppStartup.Begin(main, background, splash, window =>
            {
                placement.Restore();
                desktop.MainWindow = window;
            }, window => _ = prompt.RunAsync(window));
            // A window never shown is not closed by the end of the app: what it holds is released here.
            desktop.Exit += (_, _) => main.Release();

            if (Instance is not null)
            {
                // Closing the window hides it in the tray (issue #30): the app ends only with "Esci", so the lifetime must not end with the window.
                desktop.ShutdownMode = Avalonia.Controls.ShutdownMode.OnExplicitShutdown;
                _tray = new GGCalendar.App.Services.TrayController(main, store, () => desktop.Shutdown()) { BeforeShow = placement.BeforeShow };
                Instance.Activated += () => Avalonia.Threading.Dispatcher.UIThread.Post(_tray.Show);
                Instance.StartListening();
            }
        }

        base.OnFrameworkInitializationCompleted();
    }

    private static MainWindow CreateMainWindow() => new()
    {
        DataContext = new MainViewModel(new GGCalendar.Data.CalendarStore()),
    };
}
