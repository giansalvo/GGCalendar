using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using GGCalendar.Core.Localization;

namespace GGCalendar.App.Views;

/// <summary>The window with the list of the alarms (issue #18), in the middle of the screen like the other dialogs (issue #115).</summary>
public sealed class AlarmsWindow : Window
{
    public AlarmsWindow(AlarmsPanel panel)
    {
        Title = L.T("alarms.title");
        Width = 480;
        Height = 600;
        MinWidth = 420;
        MinHeight = 300;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        AutomationProperties.SetAutomationId(this, "Alarms.Window");
        var host = new Border { Padding = new Avalonia.Thickness(16), Child = panel };
        Content = host;
        KeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            e.Handled = true;
            Close();
        };
        // The panel is the same every time: the next window takes it.
        Closed += (_, _) => host.Child = null;
    }
}
