using System;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Controls;
using GGCalendar.App.ViewModels;
using GGCalendar.App.Views;
using GGCalendar.Core.Localization;
using GGCalendar.Data;

namespace GGCalendar.App.Services;

/// <summary>
/// Asks once, inside the app, whether GGCalendar must start with Windows (issue #31): for the Store version, which has no installer, and for who
/// updates from a version without this choice.
/// </summary>
public sealed class AutoStartPrompt(IAutoStart autoStart, SettingsStore store)
{
    /// <summary>The question: true yes, false no, null closed without an answer. Replaceable: the tests answer without a window to click.</summary>
    public Func<Window, Task<bool?>> Ask { get; set; } = owner => CreateQuestion().ShowDialog<bool?>(owner);

    public static ConfirmWindow CreateQuestion() => new(L.T("autostart.ask_title"), L.T("autostart.ask_text"), L.T("autostart.ask_yes"), L.T("autostart.ask_no"));

    public async Task RunAsync(MainWindow window)
    {
        if (window.DataContext is not MainViewModel vm || vm.Settings.AutoStartAsked || !window.IsVisible) return;
        var state = await autoStart.GetStateAsync();
        if (state == AutoStartState.Unavailable) return; // asked another time
        // Already on, or decided in Windows: there is nothing to ask.
        if (state == AutoStartState.Disabled)
        {
            if (!window.IsVisible || await Ask(window) is not { } yes) return;
            if (yes && !(await autoStart.SetAsync(true)).IsOn())
                await new WarningWindow(L.T("autostart.title"), L.T("autostart.not_changed")).ShowDialog(window);
        }

        vm.Settings.AutoStartAsked = true;
        try { store.Save(vm.Settings); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
