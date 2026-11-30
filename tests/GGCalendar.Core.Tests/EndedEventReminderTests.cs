using Avalonia.Threading;
using GGCalendar.App.Views;
using GGCalendar.Core.Models;
using GGCalendar.Core.Tests.Support;
using GGCalendar.Data;
using static GGCalendar.Core.Tests.Support.AppDriver;

namespace GGCalendar.Core.Tests;

/// <summary>
/// T563-T568 (issue #114): the notifications of an event that is over do not come back and close by themselves; the alarms are left as
/// they are. On the real app, with the clock of the reminders moved by the test.
/// </summary>
[Collection(CollectionName)]
public class EndedEventReminderTests
{
    private static readonly string Word = "concluso" + Guid.NewGuid().ToString("N")[..6];

    private static DateTime _clock;

    private static Task InClockAppAsync(Func<MainWindow, Task> test) => HeadlessApp.RunAsync(async () =>
    {
        var settingsFile = new SettingsStore().FilePath;
        var original = File.Exists(settingsFile) ? File.ReadAllBytes(settingsFile) : null;
        _clock = DateTime.Now;
        MainWindow.ReminderClock = () => _clock;
        var window = OpenApp();
        var visibility = new Dictionary<string, bool>();
        try
        {
            Clean(window);
            // Only the calendar of the test is shown, so that nothing else rings while the clock moves.
            var local = LocalCalendar(window);
            foreach (var c in Vm(window).Calendars.ToList())
            {
                visibility[c.Id] = c.IsVisible;
                c.IsVisible = c.Id == local;
            }

            Vm(window).Settings.DefaultReminderSound = null;
            Vm(window).Settings.SnoozeMinutes = 10;
            await test(window);
        }
        finally
        {
            foreach (var toast in Toasts().ToList()) toast.Close();
            window.Ringer.RemoveAll();
            Clean(window);
            foreach (var c in Vm(window).Calendars.Where(c => visibility.TryGetValue(c.Id, out var v) && c.IsVisible != v).ToList()) c.IsVisible = visibility[c.Id];
            window.Close();
            MainWindow.ReminderClock = null;
            if (original is not null) File.WriteAllBytes(settingsFile, original);
        }
    });

    private static void Clean(MainWindow window)
    {
        var vm = Vm(window);
        foreach (var ev in vm.AllEvents.Where(e => e.Title.Contains(Word, StringComparison.Ordinal) && e.SeriesMasterId is null).ToList()) vm.DeleteEvent(ev);
    }

    private static string LocalCalendar(MainWindow window) => Vm(window).Calendars.First(c => c.IsLocal && !c.Name.StartsWith(TestPrefix, StringComparison.Ordinal)).Id;

    private static EventReminder Popup(int minutes) => new(ReminderMethod.Popup, minutes);

    private static EventReminder Alarm(int minutes) => new(ReminderMethod.Alarm, minutes);

    /// <summary>An event that starts in 40 minutes and lasts <paramref name="minutes"/>, with a reminder 10 minutes before.</summary>
    private static CalendarEvent Add(MainWindow window, string title, int minutes, EventReminder? reminder = null)
    {
        var start = _clock + TimeSpan.FromMinutes(40);
        var ev = new CalendarEvent(Guid.NewGuid().ToString("N"), LocalCalendar(window), Word + " " + title, start, start.AddMinutes(minutes))
        {
            Reminders = [reminder ?? Popup(10)],
        };
        Vm(window).AddEvent(ev);
        Dispatcher.UIThread.RunJobs();
        return ev;
    }

    private static void Pass(MainWindow window, int minutes)
    {
        _clock += TimeSpan.FromMinutes(minutes);
        window.Scheduler!.Check();
        Dispatcher.UIThread.RunJobs();
    }

    private static ReminderNotificationWindow? Shown(string title) => ToastFor(Word + " " + title);

    private static async Task PressAsync(MainWindow window, string title, string button)
    {
        var toast = Shown(title)!;
        Click(FindButton(toast, button));
        await WaitForAsync(() => Toasts().Contains(toast) ? null : window, "la chiusura della notifica");
    }

    [Fact]
    [Trait("TestCase", "T563")]
    public Task T563_ASnoozedNotificationDueAfterTheEndDoesNotComeBack() => InClockAppAsync(async window =>
    {
        Add(window, "finito", minutes: 5);
        Pass(window, 31); // 9 minutes before the start
        await PressAsync(window, "finito", "Reminder.Snooze"); // back 1 minute after the start: still on
        Pass(window, 10);
        Assert.NotNull(Shown("finito"));
        await PressAsync(window, "finito", "Reminder.Snooze"); // back 11 minutes after the start: over
        Pass(window, 10);

        Assert.Null(Shown("finito"));
    });

    [Fact]
    [Trait("TestCase", "T564")]
    public Task T564_ASnoozedNotificationComesBackWhenTheEventWasMadeLonger() => InClockAppAsync(async window =>
    {
        var ev = Add(window, "allungato", minutes: 5);
        Pass(window, 39); // 1 minute before the start
        await PressAsync(window, "allungato", "Reminder.Snooze"); // back 9 minutes after the start

        Vm(window).UpdateEvent(ev with { End = ev.Start.AddHours(1) });
        Dispatcher.UIThread.RunJobs();
        Pass(window, 10);

        Assert.NotNull(Shown("allungato"));
    });

    [Fact]
    [Trait("TestCase", "T565")]
    public Task T565_ANotificationClosesWhenItsEventEndsAndNotBefore() => InClockAppAsync(async window =>
    {
        Add(window, "chiusura", minutes: 5);
        Pass(window, 31);
        Pass(window, 13); // 4 minutes after the start
        Assert.NotNull(Shown("chiusura"));
        var status = Vm(window).SyncStatus;

        Pass(window, 1); // the end

        Assert.Null(Shown("chiusura"));
        Assert.Equal(status, Vm(window).SyncStatus); // nothing is said
        Assert.Empty(window.Scheduler!.Pending()); // and nothing was put off
        Pass(window, 15);
        Assert.Null(Shown("chiusura"));
        await Task.CompletedTask;
    });

    [Fact]
    [Trait("TestCase", "T565")]
    public Task T565_ANotificationClosesAlsoWithTheNotificationsOffAndAfterItsEventIsDeleted() => InClockAppAsync(async window =>
    {
        Add(window, "spente", minutes: 5);
        var deleted = Add(window, "eliminato", minutes: 5);
        Pass(window, 31);
        window.Scheduler!.Enabled = false;
        Vm(window).DeleteEvent(deleted);
        Dispatcher.UIThread.RunJobs();
        Pass(window, 1);
        Assert.NotNull(Shown("eliminato")); // deleted, but its time is not over

        Pass(window, 13);

        Assert.Null(Shown("spente"));
        Assert.Null(Shown("eliminato"));
        window.Scheduler.Enabled = true;
        await Task.CompletedTask;
    });

    [Fact]
    [Trait("TestCase", "T566")]
    public Task T566_TheClosingFollowsTheNewEndOfTheEvent() => InClockAppAsync(async window =>
    {
        var longer = Add(window, "più lungo", minutes: 5);
        var shorter = Add(window, "più corto", minutes: 60);
        Pass(window, 31);

        Vm(window).UpdateEvent(longer with { End = longer.Start.AddHours(1) });
        Vm(window).UpdateEvent(shorter with { End = shorter.Start.AddMinutes(5) });
        Dispatcher.UIThread.RunJobs();
        Pass(window, 15); // 6 minutes after the start

        Assert.NotNull(Shown("più lungo"));
        Assert.Null(Shown("più corto"));
        await Task.CompletedTask;
    });

    [Fact]
    [Trait("TestCase", "T567")]
    public Task T567_NothingIsSaidOfANotificationPutOffPastTheEnd() => InClockAppAsync(async window =>
    {
        Add(window, "oltre", minutes: 5);
        Add(window, "dentro", minutes: 60);
        Pass(window, 39);

        var before = Vm(window).SyncStatus;
        await PressAsync(window, "oltre", "Reminder.Snooze");
        Assert.Equal(before, Vm(window).SyncStatus);

        await PressAsync(window, "dentro", "Reminder.Snooze");
        Assert.True(Vm(window).Status?.Is("reminder.snoozed_status") == true);
        Assert.Contains(Word + " dentro", Vm(window).SyncStatus);
    });

    [Fact]
    [Trait("TestCase", "T568")]
    public Task T568_AlarmsStayAndRingAfterTheEndAndCanBePutOffPastIt() => InClockAppAsync(async window =>
    {
        Add(window, "sveglia uno", minutes: 5, Alarm(10));
        Add(window, "sveglia due", minutes: 5, Alarm(10));
        Pass(window, 31);
        Pass(window, 20); // both events are over

        Assert.NotNull(Shown("sveglia uno"));
        Assert.NotNull(Shown("sveglia due"));
        Assert.Equal(2, window.Ringer.Items.Count); // one rings, one waits its turn
        await PressAsync(window, "sveglia uno", "Reminder.Snooze");
        Assert.True(Vm(window).Status?.Is("reminder.snoozed_status") == true);
        Assert.Contains(Word + " sveglia due", window.Ringer.Current!.Reminder.Event.Title);
        Assert.Single(window.Scheduler!.Pending());

        Pass(window, 10);

        Assert.NotNull(Shown("sveglia uno"));
        Assert.Equal(2, window.Ringer.Items.Count);
    });
}
