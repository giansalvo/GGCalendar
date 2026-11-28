using System;
using Avalonia.Controls;
using Avalonia.Threading;
using GGCalendar.App.Views;

namespace GGCalendar.App.Services;

/// <summary>How the main window starts: shown, or hidden in the tray when Windows started the app (issue #31).</summary>
public static class AppStartup
{
    /// <param name="background">True: nothing is shown (no window, no splash screen, no question), but reminders, alarms and sync start.</param>
    /// <param name="splash">Whether the splash screen is due.</param>
    /// <param name="show">Makes the window the one the application opens by itself.</param>
    /// <param name="ready">Called once, when the window is on screen and the splash screen is gone.</param>
    public static void Begin(MainWindow main, bool background, bool splash, Action<Window> show, Action<MainWindow>? ready = null, TimeSpan? splashDuration = null)
    {
        if (background)
        {
            // Posted, so that it runs on the message loop like the opening of a window.
            Dispatcher.UIThread.Post(main.StartHidden);
            return;
        }

        // Posted: the setup of the window (its Opened) has run, and a window closed with the splash screen is really gone.
        void Ready() => Dispatcher.UIThread.Post(() => ready?.Invoke(main));
        if (splash)
        {
            SplashWindow.ShowWhenOpened(main, splashDuration, Ready);
        }
        else
        {
            void Once(object? sender, EventArgs e)
            {
                main.Opened -= Once;
                Ready();
            }

            main.Opened += Once;
        }

        show(main);
    }
}
