using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using GGCalendar.App.ViewModels;
using GGCalendar.App.Views;
using GGCalendar.Core.Models;
using GGCalendar.Core.Tests.Support;
using GGCalendar.Data;
using static GGCalendar.Core.Tests.Support.AppDriver;

namespace GGCalendar.Core.Tests;

/// <summary>
/// T579-T582 (issue #119): the groups of calendars at the left stay open or folded as the user left them, also after reopening the app,
/// and the incognito mode folds them all and then gives them back as they were. On the real app, with no Google account and no network.
/// </summary>
[Collection(CollectionName)]
public class CalendarFoldingUiTests
{
    private const string First = "[test] primo@example.org", Second = "[test] secondo@example.org", Third = "[test] terzo@example.org";

    private static Task InFoldingAppAsync(Func<MainWindow, Task> test) => HeadlessApp.RunAsync(async () =>
    {
        var settingsFile = new SettingsStore().FilePath;
        var original = File.Exists(settingsFile) ? File.ReadAllBytes(settingsFile) : null;
        var store = new CalendarStore();
        var added = new[] { First, Second, Third }.Select((account, i) => new CalendarInfo("folding-" + i, account, "Calendario " + i, "#1A73E8")).ToList();
        foreach (var calendar in added) store.DeleteCalendar(calendar.Id);
        store.UpsertCalendar(added[0]);
        store.UpsertCalendar(added[1]);
        // Every test starts with the mode off and every group open.
        var settings = new SettingsStore().Load();
        settings.Incognito = false;
        settings.FoldedAccounts = [];
        new SettingsStore().Save(settings);
        var window = OpenApp();
        try
        {
            await Vm(window).ReloadAsync();
            Settle(window);
            await test(window);
        }
        finally
        {
            var last = CurrentWindow ?? window;
            foreach (var owned in last.OwnedWindows.ToList()) owned.Close();
            last.Close();
            foreach (var calendar in added) store.DeleteCalendar(calendar.Id);
            if (original is not null) File.WriteAllBytes(settingsFile, original);
        }
    });

    private static void Settle(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private static AccountGroup Group(MainWindow window, string account) => Vm(window).Accounts.Single(g => g.AccountName == account);

    private static bool[] Open(MainWindow window, params string[] accounts) => accounts.Select(a => Group(window, a).IsExpanded).ToArray();

    /// <summary>Presses the arrow beside the name of the account.</summary>
    private static void Arrow(MainWindow window, string account)
    {
        Settle(window);
        var arrow = window.GetVisualDescendants().OfType<Button>().Single(b => b.Classes.Contains("nav") && ReferenceEquals(b.DataContext, Group(window, account)));
        Click(arrow);
        Settle(window);
    }

    private static List<string> Saved => new SettingsStore().Load().FoldedAccounts;

    [Fact]
    [Trait("TestCase", "T579")]
    public Task T579_AFoldedGroupStaysSoAfterAReloadSavingTheSettingsAndReopening() => InFoldingAppAsync(async window =>
    {
        Arrow(window, First);
        Assert.Equal([false, true], Open(window, First, Second));
        Assert.Equal([First], Saved);

        await Vm(window).ReloadAsync();
        Assert.Equal([false, true], Open(window, First, Second));

        Click(FindButton(window, "Main.Settings"));
        var dialog = await WaitForAsync(() => window.OwnedWindows.OfType<SettingsWindow>().FirstOrDefault(), "le impostazioni");
        Click(FindButton(dialog, "Settings.Save"));
        await WaitForAsync(() => window.OwnedWindows.Count == 0 ? window : null, "la chiusura delle impostazioni");
        Assert.Equal([false, true], Open(window, First, Second));
        Assert.Equal([First], Saved);

        window = await ReopenAsync(window);
        Assert.Equal([false, true], Open(window, First, Second));

        Arrow(window, First);
        Assert.Empty(Saved);
        window = await ReopenAsync(window);
        Assert.Equal([true, true], Open(window, First, Second));
    });

    [Fact]
    [Trait("TestCase", "T580")]
    public Task T580_TheIncognitoModeFoldsEveryGroupAndThenGivesThemBackAsTheyWere() => InFoldingAppAsync(async window =>
    {
        Arrow(window, First);
        var vm = Vm(window);

        vm.IncognitoMode = true;
        Assert.All(vm.Accounts, g => Assert.False(g.IsExpanded));
        await vm.ReloadAsync();
        Assert.All(vm.Accounts, g => Assert.False(g.IsExpanded));

        vm.IncognitoMode = false;
        Assert.Equal([false, true], Open(window, First, Second));
        Assert.Equal([First], Saved);
    });

    [Fact]
    [Trait("TestCase", "T581")]
    public Task T581_AGroupOpenedDuringTheModeStaysOpenThereAndChangesNothingOutside() => InFoldingAppAsync(async window =>
    {
        Arrow(window, First);
        var vm = Vm(window);
        vm.IncognitoMode = true;

        Arrow(window, First);
        await vm.ReloadAsync();
        Assert.Equal([true, false], Open(window, First, Second));
        Assert.Equal([First], Saved);

        vm.IncognitoMode = false;
        Assert.Equal([false, true], Open(window, First, Second));

        vm.IncognitoMode = true; // switched on again: everything folded
        Assert.Equal([false, false], Open(window, First, Second));

        // A calendar of a new account appears folded, and open once the mode is off.
        new CalendarStore().UpsertCalendar(new CalendarInfo("folding-2", Third, "Calendario 2", "#1A73E8"));
        await vm.ReloadAsync();
        Assert.False(Group(window, Third).IsExpanded);
        vm.IncognitoMode = false;
        Assert.True(Group(window, Third).IsExpanded);
    });

    [Fact]
    [Trait("TestCase", "T582")]
    public Task T582_StartedInTheModeEveryGroupIsFoldedAndTheChoiceOfBeforeComesBack() => InFoldingAppAsync(async window =>
    {
        Arrow(window, First);
        Vm(window).IncognitoMode = true;
        Arrow(window, Second); // opened during the mode: not saved

        window = await ReopenAsync(window);
        Assert.True(Vm(window).IncognitoMode);
        Assert.All(Vm(window).Accounts, g => Assert.False(g.IsExpanded));

        Vm(window).IncognitoMode = false;
        Assert.Equal([false, true], Open(window, First, Second));
    });
}
