using Avalonia.Controls;
using Avalonia.Threading;
using GGCalendar.App.ViewModels;
using GGCalendar.App.Views;
using GGCalendar.Core.Localization;
using GGCalendar.Core.Models;
using GGCalendar.Core.Tests.Support;
using GGCalendar.Data;
using static GGCalendar.Core.Tests.GoogleCalendarUiTests;
using static GGCalendar.Core.Tests.Support.AppDriver;

namespace GGCalendar.Core.Tests;

/// <summary>
/// T557-T561: the intervals in the settings and in the running app, and the new attempt to send the changes written offline (issue #113).
/// </summary>
[Collection(CollectionName)]
public class SyncIntervalUiTests
{
    /// <summary>Runs the app with a fake Google after changing the saved settings; the file goes back as it was.</summary>
    private static async Task WithSettingsAsync(Action<AppSettings> change, FakeGoogle fake, Func<MainWindow, Task> test)
    {
        var store = new SettingsStore();
        var original = File.Exists(store.FilePath) ? File.ReadAllBytes(store.FilePath) : null;
        var settings = store.Load();
        change(settings);
        store.Save(settings);
        try
        {
            await InFakeGoogleAppAsync(fake, test);
        }
        finally
        {
            if (original is not null) File.WriteAllBytes(store.FilePath, original);
            else File.Delete(store.FilePath);
        }
    }

    private static async Task<SettingsWindow> OpenSettingsAsync(MainWindow window)
    {
        await WaitForQuietAsync(window);
        Click(FindButton(window, "Main.Settings"));
        return await WaitForAsync(() => window.OwnedWindows.OfType<SettingsWindow>().FirstOrDefault(), "la finestra delle impostazioni");
    }

    private static ComboBox SyncCombo(SettingsWindow dialog) => (ComboBox)FindById(dialog, "Settings.SyncIntervalIndex");

    private static async Task ChooseAndSaveAsync(MainWindow window, int minutes)
    {
        var dialog = await OpenSettingsAsync(window);
        SyncCombo(dialog).SelectedIndex = Array.IndexOf(SettingsViewModel.SyncIntervalOptions, minutes);
        Dispatcher.UIThread.RunJobs();
        Click(FindButton(dialog, "Settings.Save"));
        await WaitForAsync(() => window.OwnedWindows.Count == 0 ? window : null, "la chiusura delle impostazioni");
        await WaitForQuietAsync(window);
    }

    private static CalendarEvent Add(MainWindow window, string title)
    {
        var ev = new CalendarEvent(Guid.NewGuid().ToString("N"), FakeGoogle.LocalCalendarId, title, DateTime.Today.AddDays(2).AddHours(9), DateTime.Today.AddDays(2).AddHours(10)) { Reminders = [] };
        Vm(window).AddEvent(ev);
        return ev;
    }

    [Theory]
    [Trait("TestCase", "T557")]
    [InlineData("it")]
    [InlineData("en")]
    [InlineData("de")]
    [InlineData("es")]
    [InlineData("fr")]
    public Task T557_TheSettingsOfferTheNewIntervalsWithTheHoursSaidAsHours(string language) => HeadlessApp.RunAsync(() =>
    {
        var previous = new SettingsStore().Load().Language;
        try
        {
            L.Apply(language);
            var model = new SettingsViewModel(new AppSettings());

            Assert.Equal([0, 15, 30, 60, 120], SettingsViewModel.SyncIntervalOptions);
            Assert.Equal([L.T("settings.sync_never"), L.N("settings.sync_every", 15), L.N("settings.sync_every", 30),
                L.N("settings.sub_every_hour", 1), L.N("settings.sub_every_hour", 2)], model.SyncIntervalLabels);
            Assert.Equal([0, 30, 60, 120, 360, 720, 1440], SettingsViewModel.SubscriptionIntervalOptions);
            Assert.Equal(7, model.SubscriptionIntervalLabels.Length);
        }
        finally
        {
            L.Apply(previous);
        }

        return Task.CompletedTask;
    });

    [Fact]
    [Trait("TestCase", "T558")]
    public Task T558_AfterTheUpdateTheSettingsShowTheConvertedValuesAndSavingKeepsThem() =>
        WithSettingsAsync(s => (s.SyncIntervalMinutes, s.SubscriptionIntervalMinutes) = (5, 15), new FakeGoogle(), async window =>
        {
            var dialog = await OpenSettingsAsync(window);
            Assert.Equal(15, SettingsViewModel.SyncIntervalOptions[SyncCombo(dialog).SelectedIndex]);
            var publicCombo = (ComboBox)FindById(dialog, "Settings.SubscriptionIntervalIndex");
            Assert.Equal(30, SettingsViewModel.SubscriptionIntervalOptions[publicCombo.SelectedIndex]);

            Click(FindButton(dialog, "Settings.Save"));
            await WaitForAsync(() => window.OwnedWindows.Count == 0 ? window : null, "la chiusura delle impostazioni");

            var saved = new SettingsStore().Load();
            Assert.Equal((15, 30), (saved.SyncIntervalMinutes, saved.SubscriptionIntervalMinutes));
        });

    [Fact]
    [Trait("TestCase", "T559")]
    public Task T559_TheAutomaticSyncFollowsTheChosenInterval() =>
        WithSettingsAsync(s => s.SyncIntervalMinutes = 15, new FakeGoogle(), async window =>
        {
            Assert.Equal(TimeSpan.FromMinutes(15), window.SyncPeriod);

            await ChooseAndSaveAsync(window, 120);
            Assert.Equal(TimeSpan.FromMinutes(120), window.SyncPeriod);

            await ChooseAndSaveAsync(window, 0);
            Assert.Null(window.SyncPeriod);
        });

    [Fact]
    [Trait("TestCase", "T560")]
    public async Task T560_WithNeverNothingIsSentByItselfNotEvenAfterBeingOffline()
    {
        var fake = new FakeGoogle();
        var delay = MainWindow.OfflineRetryDelay;
        MainWindow.OfflineRetryDelay = TimeSpan.FromSeconds(1);
        try
        {
            // The app starts with the sync on (the helper waits for the first one), then "never" is chosen.
            await WithSettingsAsync(s => s.SyncIntervalMinutes = 15, fake, async window =>
            {
                await ChooseAndSaveAsync(window, 0);
                fake.Offline = true;
                var ev = Add(window, "Solo a mano");
                await PauseAsync(TimeSpan.FromSeconds(4)); // longer than the wait after a change
                Assert.DoesNotContain(ev.Id, fake.Ids);

                Click(FindButton(window, "Main.SyncNow"));
                await WaitForAsync(() => !Vm(window).IsSyncing && Vm(window).Status?.Is("status.offline") == true ? Vm(window) : null, "la sincronizzazione senza rete", SyncTimeout);
                Assert.Null(window.OfflineRetryPeriod);

                fake.Offline = false;
                await PauseAsync(TimeSpan.FromSeconds(3));
                Assert.DoesNotContain(ev.Id, fake.Ids);

                await SyncNowAsync(window);
                Assert.Contains(ev.Id, fake.Ids);
            });
        }
        finally
        {
            MainWindow.OfflineRetryDelay = delay;
        }
    }

    [Fact]
    [Trait("TestCase", "T561")]
    public async Task T561_AChangeWrittenOfflineIsSentByItselfWhenTheNetworkIsBack()
    {
        Assert.Equal(TimeSpan.FromMinutes(5), MainWindow.OfflineRetryDelay);
        var fake = new FakeGoogle();
        var delay = MainWindow.OfflineRetryDelay;
        MainWindow.OfflineRetryDelay = TimeSpan.FromSeconds(2);
        try
        {
            await WithSettingsAsync(s => s.SyncIntervalMinutes = 120, fake, async window =>
            {
                await WaitForQuietAsync(window);
                fake.Offline = true;
                var ev = Add(window, "Scritto senza rete");
                await WaitForAsync(() => window.OfflineRetryPeriod is not null ? window : null, "il nuovo tentativo programmato", SyncTimeout);
                Assert.Equal(TimeSpan.FromSeconds(2), window.OfflineRetryPeriod);

                // Still without network: it keeps trying.
                var requests = fake.Requests.Count;
                await WaitForAsync(() => fake.Requests.Count > requests ? fake : null, "un altro tentativo", SyncTimeout);
                Assert.DoesNotContain(ev.Id, fake.Ids);

                fake.Offline = false;
                await WaitForAsync(() => fake.Ids.Contains(ev.Id) && window.OfflineRetryPeriod is null ? fake : null, "l'invio senza interventi", SyncTimeout);

                // Offline with nothing waiting: no new attempt.
                fake.Offline = true;
                await WaitForQuietAsync(window);
                Click(FindButton(window, "Main.SyncNow"));
                await WaitForAsync(() => !Vm(window).IsSyncing && Vm(window).Status?.Is("status.offline") == true ? Vm(window) : null, "la sincronizzazione senza rete", SyncTimeout);
                Assert.Null(window.OfflineRetryPeriod);
                fake.Offline = false;
            });
        }
        finally
        {
            MainWindow.OfflineRetryDelay = delay;
        }
    }
}
