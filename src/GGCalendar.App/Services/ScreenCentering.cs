using System;
using System.Runtime.CompilerServices;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Threading;
using GGCalendar.App.Views;
using GGCalendar.Core.Models;
using PixelPoint = Avalonia.PixelPoint;

namespace GGCalendar.App.Services;

/// <summary>
/// Every dialog of the app is no bigger than the screen of the main window and opens in the middle of it (issue #115). It is done here for all of
/// them, the future ones too. Left out: the main window (it remembers its place), the splash screen (already in the middle) and the
/// notifications of the reminders (at the bottom right on purpose).
/// </summary>
public static class ScreenCentering
{
    private static readonly ConditionalWeakTable<Window, object> Handled = [];
    private static bool _registered;

    /// <summary>The screen a dialog goes on; replaceable: the tests give their own.</summary>
    public static Func<Window, ScreenArea?> ScreenOf { get; set; } = ScreenOfMainWindow;

    public static void Register()
    {
        if (_registered) return;
        _registered = true;
        // Raised while the window is being shown, before its first layout.
        Window.WindowOpenedEvent.AddClassHandler(typeof(Window), OnOpening);
    }

    private static void OnOpening(object? sender, RoutedEventArgs e)
    {
        if (sender is not Window window || !Applies(window) || Handled.TryGetValue(window, out _)) return;
        Handled.Add(window, window);
        window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        // A window as tall as its content scrolls when the screen is lower than it.
        if (window.SizeToContent.HasFlag(SizeToContent.Height) && window.Content is Control content and not ScrollViewer)
        {
            window.Content = null;
            window.Content = new ScrollViewer { Content = content, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        }

        window.Opened += (_, _) => Fit(window);
        // Content that grows or shrinks (the preview of a public calendar) changes the middle too.
        window.SizeChanged += (_, _) =>
        {
            if (window.SizeToContent != SizeToContent.Manual) Dispatcher.UIThread.Post(() => Centre(window));
        };
    }

    private static bool Applies(Window window) =>
        window.GetType().Assembly == typeof(ScreenCentering).Assembly && window is not (MainWindow or SplashWindow or ReminderNotificationWindow);

    private static void Fit(Window window)
    {
        if (ScreenOf(window) is not { } screen) return;
        var (width, height) = WindowPlacementRules.DialogLimit(screen, window.MinWidth, window.MinHeight);
        // With a frame of Windows there is also its thin visible line, at the sides and at the bottom.
        if (window.FrameSize is not null)
        {
            width = Math.Max(window.MinWidth, width - 2);
            height = Math.Max(window.MinHeight, height - 1);
        }

        var sizes = window.SizeToContent;
        if (sizes.HasFlag(SizeToContent.Width)) window.MaxWidth = width;
        else if (window.Width > width) window.Width = width;
        if (sizes.HasFlag(SizeToContent.Height)) window.MaxHeight = height;
        else if (window.Height > height) window.Height = height;
        // Posted: after the layout with the new size.
        Dispatcher.UIThread.Post(() => Centre(window));
    }

    private static void Centre(Window window)
    {
        if (!window.IsVisible || window.WindowState != WindowState.Normal || ScreenOf(window) is not { } screen) return;
        var (x, y) = WindowPlacementRules.CentreDialog(window.ClientSize.Width, window.ClientSize.Height, screen, window.FrameSize?.Width);
        window.Position = new PixelPoint(x, y);
    }

    private static ScreenArea? ScreenOfMainWindow(Window window)
    {
        var root = window;
        while (root.Owner is Window owner) root = owner;
        var screen = root.Screens.ScreenFromWindow(root) ?? root.Screens.Primary;
        if (screen is null) return null;
        var area = screen.WorkingArea;
        return new ScreenArea(area.X, area.Y, area.Width, area.Height, screen.Scaling, screen.IsPrimary);
    }
}
