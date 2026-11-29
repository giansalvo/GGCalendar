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
    /// <summary>What the window had when it was hidden, until it has it back.</summary>
    private WindowPlacement? _atHide;
    /// <summary>True when Windows has been told it all before the showing.</summary>
    private bool _prepared;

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
            if (e.Property == Visual.IsVisibleProperty && !window.IsVisible)
            {
                Save();
                // From now until it is given back, what Windows does to the window is not captured.
                if (_restored && _normal is not null) _atHide ??= _normal with { Maximized = _maximized };
            }
        };
        window.Opened += (_, _) =>
        {
            _seen = true;
            // After the showing is over: Windows changes the size and the state of the window while it shows it.
            if (_atHide is not null) Dispatcher.UIThread.Post(Reapply, DispatcherPriority.Background);
        };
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
        Apply(placement);
        if (placement.Maximized) _window.WindowState = WindowState.Maximized;
    }

    /// <summary>To call before every showing of the window from the tray: the first one restores the saved placement.</summary>
    public void BeforeShow()
    {
        if (!_restored) Restore();
        else Prepare();
    }

    /// <summary>
    /// Gets the hidden window ready, so that it appears as it was when it was hidden. Windows would give it the size and position from before it
    /// was put against a side of the screen, also as the ones a maximized window goes back to, and could show a maximized window not maximized;
    /// and the screens may have changed in the meantime.
    /// </summary>
    private void Prepare()
    {
        _prepared = false;
        if (_atHide is not { } hidden || _window.IsVisible) return;
        var screens = _screens();
        if (WindowPlacementRules.Resolve(hidden, screens) is not { } placement) return;
        // Set again also when it already has the value: a window maximized with its button is otherwise shown not maximized.
        _window.WindowState = WindowState.Normal;
        if (placement.Maximized) _window.WindowState = WindowState.Maximized;
        else
        {
            _window.Width = placement.Width;
            _window.Height = placement.Height;
        }

        // The screen of the title bar says the scale.
        var screen = screens.FirstOrDefault(s => placement.X + 50 >= s.X && placement.X + 50 < s.Right && placement.Y + 10 >= s.Y && placement.Y + 10 < s.Bottom);
        _prepared = NativePlacement.TrySetNormalBounds(_window, placement, screen.Scaling > 0 ? screen.Scaling : _window.RenderScaling);
    }

    /// <summary>
    /// After the showing: if the window is not as it was when hidden, it is put right now (seen as a quick change). First the normal size and
    /// position, then the maximized state.
    /// </summary>
    private void Reapply()
    {
        if (_atHide is not { } hidden || !_window.IsVisible) return; // hidden again: at the next showing
        if (WindowPlacementRules.Resolve(hidden, _screens()) is not { } placement)
        {
            _atHide = null;
            return;
        }

        _normal = placement with { Maximized = false };
        _maximized = placement.Maximized;
        if (_prepared && IsAs(placement))
        {
            _atHide = null;
            return;
        }

        if (_window.WindowState != WindowState.Normal) _window.WindowState = WindowState.Normal;
        Apply(placement);
        // Posted: after the layout has given the window its size, which a maximized window would take instead of the whole screen.
        Dispatcher.UIThread.Post(() =>
        {
            if (!_window.IsVisible) return;
            if (placement.Maximized) _window.WindowState = WindowState.Maximized;
            _atHide = null;
        }, DispatcherPriority.Background);
    }

    private bool IsAs(WindowPlacement placement) => placement.Maximized
        ? _window.WindowState == WindowState.Maximized
        : _window.WindowState == WindowState.Normal
            && Math.Abs(_window.Position.X - placement.X) <= 2 && Math.Abs(_window.Position.Y - placement.Y) <= 2
            && Math.Abs(_window.ClientSize.Width - placement.Width) <= 2 && Math.Abs(_window.ClientSize.Height - placement.Height) <= 2;

    private void Apply(WindowPlacement placement)
    {
        // The position first: it says on which screen, so at which scale, the window is.
        _window.Position = new PixelPoint(placement.X, placement.Y);
        // A property that already has the value does nothing, also when the window has another size: it is first set to the size of the window.
        if (_window.IsVisible)
        {
            _window.Width = _window.ClientSize.Width;
            _window.Height = _window.ClientSize.Height;
        }

        _window.Width = placement.Width;
        _window.Height = placement.Height;
    }

    private void Capture()
    {
        if (!_restored || !_window.IsVisible || _atHide is not null) return;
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
