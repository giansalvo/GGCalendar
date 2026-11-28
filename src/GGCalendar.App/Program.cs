using Avalonia;
using GGCalendar.App.Services;
using System;

namespace GGCalendar.App;

sealed class Program
{
    // Initialization code. Don't use any Avalonia, third-party APIs or any
    // SynchronizationContext-reliant code before AppMain is called: things aren't initialized
    // yet and stuff might break.
    [STAThread]
    public static void Main(string[] args)
    {
        // Setup.exe asks to turn the start with Windows on or off (issue #31): it is done and nothing opens.
        if (AutoStartSetup.TryRun(args, AutoStart.Create, () => new GGCalendar.Data.SettingsStore())) return;
        var background = AutoStart.IsBackgroundStart(args);
        // A second start only asks the first one to show its window (issue #30), unless Windows made it by itself.
        using var instance = SingleInstance.TryAcquire(askToShow: !background);
        if (instance is null) return;
        App.Instance = instance;
        App.BackgroundStart = background;
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    // Avalonia configuration, don't remove; also used by visual designer.
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            // Popups drawn inside the window instead of separate native windows: with monitors at different scaling
            // (e.g. 150% and 225%) a native popup could be sized for one monitor and shown on the other, cutting menus.
            .With(new Win32PlatformOptions { OverlayPopups = true })
#if DEBUG
            .WithDeveloperTools()
#endif
            .WithAppFonts()
            .LogToTrace();
}
