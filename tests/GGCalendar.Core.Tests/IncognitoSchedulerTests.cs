using GGCalendar.App.Services;
using GGCalendar.Core.Models;
using GGCalendar.Core.Reminders;
using GGCalendar.Data;

namespace GGCalendar.Core.Tests;

/// <summary>T575-T576 (issue #119): what the scheduler holds while it is suspended (incognito mode) and what comes out afterwards.</summary>
public sealed class IncognitoSchedulerTests : IDisposable
{
    private static readonly DateTime T0 = new(2026, 11, 30, 9, 0, 0);

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "ggcal-incognito-" + Guid.NewGuid().ToString("N")[..8]);
    private DateTime _now = T0;
    private readonly List<CalendarEvent> _events = [];
    private readonly List<DueReminder> _fired = [];

    public IncognitoSchedulerTests() => Directory.CreateDirectory(_folder);

    public void Dispose()
    {
        try { Directory.Delete(_folder, true); } catch (IOException) { }
    }

    private ReminderScheduler NewScheduler(bool suspended = false)
    {
        var scheduler = new ReminderScheduler(() => _events.ToList(), new ReminderStateStore(Path.Combine(_folder, "reminders.json")), now: () => _now)
        {
            Suspended = suspended,
        };
        scheduler.Fired += _fired.Add;
        return scheduler;
    }

    private void Add(string id, TimeSpan startsIn, TimeSpan lasts, params EventReminder[] reminders) =>
        _events.Add(new CalendarEvent(id, "c", "Evento " + id, T0 + startsIn, T0 + startsIn + lasts) { Reminders = reminders });

    private static EventReminder Alarm(int minutes) => new(ReminderMethod.Alarm, minutes);

    private static EventReminder Popup(int minutes) => new(ReminderMethod.Popup, minutes);

    private void Advance(TimeSpan span, ReminderScheduler scheduler)
    {
        _now += span;
        scheduler.Check();
    }

    private string[] Fired => _fired.Select(f => f.Event.Id).Order().ToArray();

    [Fact]
    [Trait("TestCase", "T575")]
    public void T575_WhatComesDueIsHeldAndShowsAtTheEndIfItsEventIsNotOver()
    {
        Add("in corso", TimeSpan.FromMinutes(20), TimeSpan.FromHours(2), Popup(10));
        Add("sveglia", TimeSpan.FromMinutes(20), TimeSpan.FromHours(2), Alarm(10));
        Add("finito", TimeSpan.FromMinutes(20), TimeSpan.FromMinutes(10), Popup(10), Alarm(10));
        var scheduler = NewScheduler();
        scheduler.Suspended = true;

        Advance(TimeSpan.FromMinutes(15), scheduler);
        Advance(TimeSpan.FromMinutes(30), scheduler);
        Assert.Empty(_fired);

        scheduler.Suspended = false;
        scheduler.Check();
        Assert.Equal(["in corso", "sveglia"], Fired);

        Advance(TimeSpan.FromMinutes(1), scheduler);
        Assert.Equal(2, _fired.Count); // once
    }

    [Fact]
    [Trait("TestCase", "T575")]
    public void T575_NoMoreThanADayIsGoneBackEvenIfTheAppStayedOpen()
    {
        // Two reminders of the same event: they come due one and three days after the start of the mode.
        Add("lontano", TimeSpan.FromDays(4), TimeSpan.FromHours(1), Popup(3 * 24 * 60), Popup(24 * 60));
        var scheduler = NewScheduler();
        scheduler.Suspended = true;

        for (var hour = 0; hour < 73; hour++) Advance(TimeSpan.FromHours(1), scheduler);
        scheduler.Suspended = false;
        scheduler.Check();

        Assert.Equal(24 * 60, Assert.Single(_fired).Reminder.Minutes);
    }

    [Fact]
    [Trait("TestCase", "T575")]
    public void T575_WithTheNotificationsOffNothingIsHeld()
    {
        Add("a", TimeSpan.FromMinutes(20), TimeSpan.FromHours(2), Popup(10), Alarm(10));
        var scheduler = NewScheduler();
        scheduler.Suspended = true;
        scheduler.Enabled = false;
        Advance(TimeSpan.FromMinutes(15), scheduler);

        scheduler.Enabled = true;
        scheduler.Suspended = false;
        scheduler.Check();

        Assert.Empty(_fired);
    }

    [Fact]
    [Trait("TestCase", "T576")]
    public void T576_ASnoozedAlarmComesOutEvenAfterTheEndAndASnoozedNotificationDoesNot()
    {
        Add("sveglia", TimeSpan.FromMinutes(20), TimeSpan.FromMinutes(10), Alarm(10));
        Add("notifica", TimeSpan.FromMinutes(20), TimeSpan.FromMinutes(10), Popup(10));
        var scheduler = NewScheduler();
        Advance(TimeSpan.FromMinutes(11), scheduler);
        foreach (var due in _fired.ToList()) scheduler.Snooze(due, TimeSpan.FromMinutes(5));
        _fired.Clear();
        scheduler.Suspended = true;

        Advance(TimeSpan.FromMinutes(40), scheduler);
        Assert.Empty(_fired);
        Assert.Equal(PendingKind.Snoozed, Assert.Single(scheduler.Pending()).Kind); // still in the list of the alarms

        scheduler.Suspended = false;
        scheduler.Check();

        Assert.Equal(["sveglia"], Fired);
    }

    [Fact]
    [Trait("TestCase", "T576")]
    public void T576_SuspendedFromTheStartNothingShowsAndWhatWasMissedWaits()
    {
        Add("a", TimeSpan.FromMinutes(20), TimeSpan.FromHours(2), Popup(10));
        var first = NewScheduler(suspended: true);
        Advance(TimeSpan.FromMinutes(15), first);
        first.Dispose();

        _now += TimeSpan.FromMinutes(5);
        var second = NewScheduler(suspended: true);
        second.Check();
        Assert.Empty(_fired);

        second.Suspended = false;
        second.Check();
        Assert.Equal(["a"], Fired);
    }
}
