using Avalonia.Threading;
using GGCalendar.App.Views;
using GGCalendar.Core.Tests.Support;
using GGCalendar.Data;
using static GGCalendar.Core.Tests.Support.AppDriver;

namespace GGCalendar.Core.Tests;

/// <summary>
/// T493-T496: the progress window of a long sending and the main window hidden in the tray (issue #111). A window that is not visible
/// cannot own another one: asking for it ended the app.
/// </summary>
[Collection(CollectionName)]
public class SyncProgressTrayTests
{
    /// <summary>
    /// Puts <paramref name="count"/> new events of the fake account in the queue and slows Google down, so that the sending can be watched.
    /// The fake pays the pause for each call of a batch, so a batch of 50 lasts about 5 s: time enough to hide and show the app between two
    /// batches. With 400 ms the 200 events of T496 needed 80 s of pauses alone, near the 90 s of the wait, and the CI ran out of it (issue #131).
    /// </summary>
    private static void Queue(FakeGoogle fake, int count)
    {
        var store = new CalendarStore();
        for (var i = 0; i < count; i++)
        {
            var ev = SyncRig.NewEvent(Guid.NewGuid().ToString("N"), "In coda " + i);
            store.UpsertEvent(ev);
            store.Enqueue(ev.Id, ev.CalendarId, OutboxOperation.Create, ev);
        }

        fake.Delay = TimeSpan.FromMilliseconds(100);
    }

    private static SyncProgressWindow? Progress(MainWindow window) => window.OwnedWindows.OfType<SyncProgressWindow>().FirstOrDefault();

    /// <summary>
    /// What the app and the fake Google were doing, to put in the message when a wait runs out (issue #131: T496 once waited 90 s for a
    /// sending that seemed to need about two seconds, and the log said nothing about why).
    /// </summary>
    private static string State(FakeGoogle fake, MainWindow window)
    {
        var vm = Vm(window);
        var progress = Progress(window);
        string queue;
        try { queue = new CalendarStore().CountPendingEvents().ToString(); } catch (Exception ex) { queue = "? (" + ex.GetType().Name + ")"; }
        return $"Stato alle {DateTime.UtcNow:HH:mm:ss.fff} UTC: IsSyncing {vm.IsSyncing}, messaggio \"{vm.SyncStatus}\", finestra principale visibile {window.IsVisible}, "
            + $"finestra di avanzamento {(progress is null ? "assente" : progress.IsVisible ? "visibile" : "nascosta")}, "
            + $"eventi arrivati a Google {fake.Ids.Count}, scritture {fake.Writes}, richieste {fake.Requests.Count}, in coda {queue}, "
            + $"ultime richieste: {string.Join(" | ", fake.Requests.TakeLast(4))}";
    }

    /// <summary>Like <see cref="AppDriver.WaitForAsync{T}"/>, but the message of a wait that runs out also tells the state of the app and of Google.</summary>
    private static async Task<T> WaitWithStateAsync<T>(FakeGoogle fake, MainWindow window, Func<T?> probe, string what, TimeSpan? timeout = null) where T : class
    {
        try
        {
            return await WaitForAsync(probe, what, timeout);
        }
        catch (Xunit.Sdk.XunitException ex)
        {
            throw new Xunit.Sdk.XunitException(ex.Message + " " + State(fake, window));
        }
    }

    private static async Task StartSyncAsync(MainWindow window)
    {
        await WaitForQuietAsync(window);
        Click(FindButton(window, "Main.SyncNow"));
        await WaitForAsync(() => Vm(window).IsSyncing ? Vm(window) : null, "l'inizio della sincronizzazione");
    }

    private static async Task SyncEndsAsync(FakeGoogle fake, MainWindow window)
    {
        await WaitWithStateAsync(fake, window, () => Vm(window).IsSyncing ? null : Vm(window), "la fine della sincronizzazione", SyncTimeout);
        Dispatcher.UIThread.RunJobs();
    }

    [Fact]
    [Trait("TestCase", "T493")]
    public async Task T493_AHiddenWindowSendsManyChangesWithoutTheProgressWindow()
    {
        var fake = new FakeGoogle();
        await GoogleCalendarUiTests.InFakeGoogleAppAsync(fake, async window =>
        {
            Queue(fake, 120);
            window.Hide();

            await StartSyncAsync(window);
            var seen = false;
            await WaitForAsync(() =>
            {
                seen |= Progress(window) is not null;
                return Vm(window).IsSyncing ? null : Vm(window);
            }, "la fine della sincronizzazione", SyncTimeout);
            Dispatcher.UIThread.RunJobs();

            Assert.False(seen);
            Assert.False(window.IsVisible);
            Assert.Equal(120, fake.Ids.Count);
            Assert.True(Vm(window).Status?.Is("status.synced"));
        });
    }

    [Fact]
    [Trait("TestCase", "T494")]
    public async Task T494_TheProgressWindowComesWhenTheAppIsShownAgainDuringTheSending()
    {
        var fake = new FakeGoogle();
        await GoogleCalendarUiTests.InFakeGoogleAppAsync(fake, async window =>
        {
            Queue(fake, 150); // three batches of 50: progress is told three times
            window.Hide();
            await StartSyncAsync(window);
            await WaitForAsync(() => Vm(window).Status?.Is("status.sending") == true ? Vm(window) : null, "il primo avanzamento");
            Assert.Null(Progress(window));

            window.Show();

            var progress = await WaitForAsync(() => Progress(window), "la finestra di avanzamento", SyncTimeout);
            Assert.True(progress.IsVisible);
            await SyncEndsAsync(fake, window);
            Assert.Null(Progress(window));
            Assert.Equal(150, fake.Ids.Count);
        });
    }

    [Theory]
    [Trait("TestCase", "T495")]
    [InlineData(30, false)]
    [InlineData(31, true)]
    public async Task T495_AVisibleWindowShowsTheProgressOnlyAboveThirtyChanges(int count, bool expected)
    {
        var fake = new FakeGoogle();
        await GoogleCalendarUiTests.InFakeGoogleAppAsync(fake, async window =>
        {
            Queue(fake, count);
            await StartSyncAsync(window);
            var seen = false;
            await WaitForAsync(() =>
            {
                seen |= Progress(window) is not null;
                return Vm(window).IsSyncing ? null : Vm(window);
            }, "la fine della sincronizzazione", SyncTimeout);
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(expected, seen);
            Assert.Null(Progress(window));
            Assert.Equal(count, fake.Ids.Count);
        });
    }

    [Fact]
    [Trait("TestCase", "T496")]
    public async Task T496_HidingTheAppWhileTheProgressWindowIsOpenAndShowingItAgainKeepsTheProgressInSight()
    {
        var fake = new FakeGoogle();
        await GoogleCalendarUiTests.InFakeGoogleAppAsync(fake, async window =>
        {
            Queue(fake, 200); // four batches of 50
            await StartSyncAsync(window);
            var first = await WaitWithStateAsync(fake, window, () => Progress(window), "la finestra di avanzamento", SyncTimeout);

            window.Hide();
            Dispatcher.UIThread.RunJobs();
            Assert.False(first.IsVisible); // it goes to the tray with the app

            window.Show();

            await WaitWithStateAsync(fake, window, () => Progress(window) is { IsVisible: true } p ? p : null, "la finestra di avanzamento di nuovo", SyncTimeout);
            await SyncEndsAsync(fake, window);
            Assert.Null(Progress(window));
            Assert.Equal(200, fake.Ids.Count);
        });
    }
}
