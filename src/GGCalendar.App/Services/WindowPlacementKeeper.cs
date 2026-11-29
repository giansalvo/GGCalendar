using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using GGCalendar.App.ViewModels;
using GGCalendar.App.Views;
using GGCalendar.Core.Models;
using GGCalendar.Data;

namespace GGCalendar.App.Services;

/// <summary>
/// Opens the main window fitted to the screen and remembers its size and position (issue #115). <see cref="Restore"/> goes before the first
/// time the window is shown; the placement is saved when the window is hidden in the tray or closes ("Esci", end of Windows).
/// </summary>
public sealed class WindowPlacementKeeper
{
    private readonly MainWindow _window;
    private readonly SettingsStore _store;
    private readonly Func<IReadOnlyList<ScreenArea>> _screens;
    private WindowPlacement? _normal;
    private bool _maximized;
    private bool _restored;
    private bool _seen;

    /// <param name="screens">The screens; the tests give their own.</param>
    public WindowPlacementKeeper(MainWindow window, SettingsStore store, Func<IReadOnlyList<ScreenArea>>? screens = null)
    {
        _window = window;
        _store = store;
        _screens = screens ?? (() => window.Screens.All
            .Select(s => new ScreenArea(s.WorkingArea.X, s.WorkingArea.Y, s.WorkingArea.Width, s.WorkingArea.Height, s.Scaling, s.IsPrimary))
            .ToList());
        // Posted: while Windows maximizes a window, the new size and position can come before the new state.
        window.PositionChanged += (_, _) => Dispatcher.UIThread.Post(Capture);
        window.Resized += (_, _) => Dispatcher.UIThread.Post(Capture);
        window.PropertyChanged += (_, e) =>
        {
            if (e.Property == Window.WindowStateProperty) Dispatcher.UIThread.Post(Capture);
            if (e.Property == Visual.IsVisibleProperty && !window.IsVisible) Save();
        };
        window.Opened += (_, _) => _seen = true;
        window.Closing += (_, _) => Save();
    }

    /// <summary>Gives the window the saved placement, or the one of the first start. Only the first call does it.</summary>
    public void Restore()
    {
        if (_restored) return;
        _restored = true;
        if (WindowPlacementRules.Resolve(_store.Load().MainWindowPlacement, _screens()) is not { } placement) return;
        _normal = placement with { Maximized = false };
        _maximized = placement.Maximized;
        _window.WindowStartupLocation = WindowStartupLocation.Manual;
        // The position first: it says on which screen, so at which scale, the window is.
        _window.Position = new PixelPoint(placement.X, placement.Y);
        _window.Width = placement.Width;
        _window.Height = placement.Height;
        if (placement.Maximized) _window.WindowState = WindowState.Maximized;
    }

    private void Capture()
    {
        if (!_restored || !_window.IsVisible) return;
        switch (_window.WindowState)
        {
            case WindowState.Normal:
                _maximized = false;
                _normal = new WindowPlacement(_window.ClientSize.Width, _window.ClientSize.Height, _window.Position.X, _window.Position.Y);
                break;
            case WindowState.Maximized:
                _maximized = true; // the normal size and position stay the ones from before
                break;
        }
    }

    private void Save()
    {
        // A window never shown (start with --background) has nothing to say.
        if (!_seen || _window.DataContext is not MainViewModel vm) return;
        Capture();
        if (_normal is null) return;
        var placement = _normal with { Maximized = _maximized };
        if (vm.Settings.MainWindowPlacement == placement) return;
        vm.Settings.MainWindowPlacement = placement;
        try { _store.Save(vm.Settings); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
