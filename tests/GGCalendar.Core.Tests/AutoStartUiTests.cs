using Avalonia.Controls;
using Avalonia.Threading;
using GGCalendar.App.Services;
using GGCalendar.App.ViewModels;
using GGCalendar.App.Views;
using GGCalendar.Core.Localization;
using GGCalendar.Core.Models;
using GGCalendar.Core.Tests.Support;
using GGCalendar.Data;
using static GGCalendar.Core.Tests.Support.AppDriver;

namespace GGCalendar.Core.Tests;

/// <summary>T506-T514: the start hidden in the tray, the option in the settings and the question of the first start (issue #31).</summary>
[Collection(CollectionName)]
public class AutoStartUiTests
{
    private static readonly string Word = "avvio" + Guid.NewGuid().ToString("N")[..6];

    /// <summary>Runs <paramref name="test"/> and puts the settings file of the tests back as it was.</summary>
    private static Task KeepingSettingsAsync(Func<Task> test) => HeadlessApp.RunAsync(async () =>
    {
        var file = new SettingsStore().FilePath;
        var original = File.Exists(file) ? File.ReadAllBytes(file) : null;
        try
        {
            await test();
        }
        finally
        {
            if (original is not null) File.WriteAllBytes(file, original);
        }
    });

    /// <summary>The window as the app makes it, not shown, on a Google without accounts.</summary>
    private static MainWindow NewWindow()
    {
        MainWindow.GoogleFactory = () => new GoogleSyncService(new CalendarStore(),
            new GGCalendar.Providers.Google.GoogleAccountStore(Path.Combine(Path.GetTempPath(), "ggcal-no-google-accounts.json")), new HttpClient(new FakeGoogle()));
        try
        {
            return new MainWindow { DataContext = new MainViewModel(new CalendarStore()) };
        }
        finally
        {
            MainWindow.GoogleFactory = null;
        }
    }

    private static void Close(MainWindow window)
    {
        foreach (var toast in Toasts().ToList()) toast.Close();
        window.Ringer.RemoveAll();
        window.Release();
        window.Close();
        Dispatcher.UIThread.RunJobs();
    }

    // ---- T506, T507: the hidden start ----

    [Fact]
    [Trait("TestCase", "T506")]
    public Task T506_AHiddenStartSetsTheAppUpOnceWithoutShowingAnything() => KeepingSettingsAsync(async () =>
    {
        new SettingsStore().Save(new AppSettings { DayStartHour = 5, SyncSchema = 2 });
        var window = NewWindow();
        var shown = 0;
        var ready = 0;
        try
        {
            AppStartup.Begin(window, background: true, splash: false, _ => shown++, _ => ready++);
            await WaitForAsync(() => window.Scheduler, "la preparazione dell'app nascosta");

            Assert.False(window.IsVisible);
            Assert.Equal((0, 0), (shown, ready));
            Assert.Empty(window.OwnedWindows); // no splash screen, no question
            Assert.Equal(5, Vm(window).Settings.DayStartHour); // the settings are loaded
            Assert.NotNull(window.Alarms);
            var scheduler = window.Scheduler;
            var settings = Vm(window).Settings;

            window.Show(); // from the tray
            Dispatcher.UIThread.RunJobs();

            Assert.True(window.IsVisible);
            Assert.Same(scheduler, window.Scheduler); // a second one would ring every alarm twice
            Assert.Same(settings, Vm(window).Settings);
        }
        finally
        {
            Close(window);
        }
    });

    [Fact]
    [Trait("TestCase", "T507")]
    public Task T507_AnAlarmRingsAlsoWhenTheWindowWasNeverShown() => KeepingSettingsAsync(async () =>
    {
        var clock = DateTime.Now;
        MainWindow.ReminderClock = () => clock;
        var window = NewWindow();
        CalendarEvent? ev = null;
        try
        {
            window.StartHidden();
            var vm = Vm(window);
            vm.Settings.NotificationsEnabled = true;
            window.Scheduler!.Enabled = true;
            var calendar = vm.Calendars.First(c => c.IsLocal && c.IsVisible).Id;
            var title = Word + " sveglia";
            var start = clock.AddMinutes(30);
            ev = new CalendarEvent(Guid.NewGuid().ToString("N"), calendar, title, start, start.AddHours(1)) { Reminders = [new(ReminderMethod.Alarm, 10)] };
            vm.AddEvent(ev);
            Dispatcher.UIThread.RunJobs();

            clock = start.AddMinutes(-10).AddSeconds(1);
            window.Scheduler.Check();

            var toast = await WaitForAsync(() => ToastFor(title), "la notifica della sveglia");
            Assert.True(toast.IsVisible);
            Assert.True(window.Alarms!.IsRinging);
            Assert.False(window.IsVisible);
        }
        finally
        {
            if (ev is not null) Vm(window).DeleteEvent(ev);
            MainWindow.ReminderClock = null;
            Close(window);
        }
    });

    [Fact]
    [Trait("TestCase", "T508")]
    public Task T508_TheEndOfAnAppNeverShownStopsItsTimersAndCanBeAskedTwice() => KeepingSettingsAsync(async () =>
    {
        var window = NewWindow();
        var shutdowns = 0;
        var tray = new TrayController(window, new SettingsStore(), () => shutdowns++, withIcon: false);
        window.StartHidden();
        Assert.True(tray.IsHidden);

        tray.Exit();
        window.Release(); // what the end of the application does
        window.Release();
        window.StartHidden(); // too late: nothing starts again
        window.Close();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(1, shutdowns);
        await Task.CompletedTask;
    });

    [Fact]
    [Trait("TestCase", "T508")]
    public Task T508_TheTrayShowsTheWindowThatWasNeverShownAndClosingHidesIt() => KeepingSettingsAsync(async () =>
    {
        var window = NewWindow();
        var tray = new TrayController(window, new SettingsStore(), () => { }, withIcon: false) { ShowNotice = _ => Task.CompletedTask };
        try
        {
            window.StartHidden();
            tray.Show();
            Assert.True(window.IsVisible);

            window.Close();
            await WaitForAsync(() => window.IsVisible ? null : window, "la finestra nascosta");
        }
        finally
        {
            tray.Exit();
            Close(window);
        }
    });

    [Fact]
    [Trait("TestCase", "T509")]
    public Task T509_ANormalStartShowsTheWindowAndIsReadyOnce() => KeepingSettingsAsync(async () =>
    {
        var window = NewWindow();
        var ready = 0;
        try
        {
            AppStartup.Begin(window, background: false, splash: false, w => w.Show(), _ => ready++);
            await WaitForAsync(() => ready > 0 ? window : null, "la finestra pronta");
            Assert.True(window.IsVisible);
            Assert.NotNull(window.Scheduler);

            window.Hide();
            window.Show();
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(1, ready);
        }
        finally
        {
            Close(window);
        }
    });

    [Fact]
    [Trait("TestCase", "T509")]
    public Task T509_WithTheSplashScreenTheAppIsReadyWhenItIsGone() => KeepingSettingsAsync(async () =>
    {
        var window = NewWindow();
        var ready = 0;
        try
        {
            AppStartup.Begin(window, background: false, splash: true, w => w.Show(), _ => ready++, TimeSpan.FromMinutes(5));
            var splash = await WaitForAsync(() => window.OwnedWindows.OfType<SplashWindow>().FirstOrDefault(), "la schermata iniziale");
            Assert.Equal(0, ready);

            splash.Close();
            await WaitForAsync(() => ready == 1 ? window : null, "la finestra pronta");
        }
        finally
        {
            Close(window);
        }
    });

    // ---- T510, T511: the settings ----

    [Theory]
    [Trait("TestCase", "T510")]
    [InlineData(AutoStartState.Disabled, false, true, "settings.autostart_hint")]
    [InlineData(AutoStartState.Enabled, true, true, "settings.autostart_hint")]
    [InlineData(AutoStartState.EnabledByPolicy, true, false, "autostart.enabled_policy")]
    [InlineData(AutoStartState.BlockedByUser, false, false, "autostart.blocked_user")]
    [InlineData(AutoStartState.BlockedByPolicy, false, false, "autostart.blocked_policy")]
    [InlineData(AutoStartState.Unavailable, false, false, "autostart.unavailable")]
    public Task T510_TheSettingsShowWhatWindowsSays(AutoStartState state, bool on, bool canChange, string hint) => HeadlessApp.RunAsync(async () =>
    {
        var model = new SettingsViewModel(new AppSettings(), autoStart: new FakeAutoStart(state));
        await model.LoadAutoStartAsync();

        Assert.True(model.ShowAutoStart);
        Assert.Equal((on, canChange, L.T(hint)), (model.StartWithWindows, model.CanChangeAutoStart, model.AutoStartHint));
        Assert.False(model.AutoStartChanged);
    });

    [Fact]
    [Trait("TestCase", "T510")]
    public Task T510_WindowsIsToldOnlyWhenTheChoiceChangedAndARefusalIsReported() => HeadlessApp.RunAsync(async () =>
    {
        var fake = new FakeAutoStart();
        var model = new SettingsViewModel(new AppSettings(), autoStart: fake);
        await model.LoadAutoStartAsync();
        Assert.True(await model.ApplyAutoStartAsync());
        Assert.Empty(fake.Asked);

        model.StartWithWindows = true;
        Assert.True(model.AutoStartChanged);
        Assert.True(await model.ApplyAutoStartAsync());
        Assert.Equal([true], fake.Asked);

        model.StartWithWindows = false;
        Assert.True(await model.ApplyAutoStartAsync());
        Assert.Equal([true, false], fake.Asked);

        fake.Answer = AutoStartState.BlockedByUser;
        model.StartWithWindows = true;
        Assert.False(await model.ApplyAutoStartAsync());

        var none = new SettingsViewModel(new AppSettings());
        await none.LoadAutoStartAsync();
        Assert.False(none.ShowAutoStart);
        Assert.True(await none.ApplyAutoStartAsync());
    });

    private static async Task<SettingsWindow> OpenSettingsAsync(MainWindow window)
    {
        Click(FindButton(window, "Main.Settings"));
        return await WaitForAsync(() => window.OwnedWindows.OfType<SettingsWindow>().FirstOrDefault(), "la finestra delle impostazioni");
    }

    private static Task ClosedAsync(MainWindow window) => WaitForAsync(() => window.OwnedWindows.Count == 0 ? window : null, "la chiusura delle impostazioni");

    private static CheckBox Box(SettingsWindow dialog) => (CheckBox)FindById(dialog, "Settings.StartWithWindows");

    [Fact]
    [Trait("TestCase", "T511")]
    public Task T511_TheSettingsWindowTurnsItOnOnlyWithSaveAndRemembersTheAnswer() => KeepingSettingsAsync(async () =>
    {
        var window = OpenApp();
        var fake = new FakeAutoStart();
        try
        {
            window.AutoStart = fake;
            Vm(window).Settings.AutoStartAsked = false;

            var dialog = await OpenSettingsAsync(window);
            Assert.True(Box(dialog).IsEffectivelyVisible);
            Assert.False(Box(dialog).IsChecked);
            Box(dialog).IsChecked = true;
            Click(FindButton(dialog, "Settings.Cancel"));
            await ClosedAsync(window);
            Assert.Empty(fake.Asked);
            Assert.False(Vm(window).Settings.AutoStartAsked);

            dialog = await OpenSettingsAsync(window);
            Box(dialog).IsChecked = true;
            Click(FindButton(dialog, "Settings.Save"));
            await ClosedAsync(window);
            Assert.Equal([true], fake.Asked);
            Assert.True(new SettingsStore().Load().AutoStartAsked);

            // Saving again without touching it keeps the answer and asks nothing to Windows.
            dialog = await OpenSettingsAsync(window);
            Assert.True(Box(dialog).IsChecked);
            Click(FindButton(dialog, "Settings.Save"));
            await ClosedAsync(window);
            Assert.Equal([true], fake.Asked);
            Assert.True(new SettingsStore().Load().AutoStartAsked);
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    [Trait("TestCase", "T511")]
    public Task T511_WithoutAStartWithWindowsTheOptionIsNotShown() => KeepingSettingsAsync(async () =>
    {
        var window = OpenApp();
        try
        {
            var dialog = await OpenSettingsAsync(window);
            Assert.False(Box(dialog).IsEffectivelyVisible);
            Click(FindButton(dialog, "Settings.Cancel"));
            await ClosedAsync(window);
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    [Trait("TestCase", "T512")]
    public Task T512_WhenWindowsDoesNotDoWhatWasAskedAMessageSaysIt() => KeepingSettingsAsync(async () =>
    {
        var window = OpenApp();
        try
        {
            window.AutoStart = new FakeAutoStart { Answer = AutoStartState.BlockedByUser };
            var dialog = await OpenSettingsAsync(window);
            Box(dialog).IsChecked = true;
            Click(FindButton(dialog, "Settings.Save"));

            var warning = await WaitForAsync(() => window.OwnedWindows.OfType<WarningWindow>().FirstOrDefault(), "il messaggio");
            Assert.Equal(L.T("autostart.title"), warning.Title);
            warning.Close();
        }
        finally
        {
            window.Close();
        }
    });

    // ---- T513, T514: the question of the first start ----

    private static Task InPromptAsync(FakeAutoStart fake, bool? answer, Action<AppSettings, int> check, bool asked = false) => KeepingSettingsAsync(async () =>
    {
        var window = OpenApp();
        var file = Path.Combine(Path.GetTempPath(), $"ggcal-prompt-{Guid.NewGuid():N}.json");
        try
        {
            Vm(window).Settings.AutoStartAsked = asked;
            var questions = 0;
            var prompt = new AutoStartPrompt(fake, new SettingsStore(file))
            {
                Ask = _ =>
                {
                    questions++;
                    return Task.FromResult(answer);
                },
            };

            await prompt.RunAsync(window);
            await prompt.RunAsync(window);

            check(Vm(window).Settings, questions);
            if (Vm(window).Settings.AutoStartAsked && !asked) Assert.True(new SettingsStore(file).Load().AutoStartAsked);
        }
        finally
        {
            window.Close();
            File.Delete(file);
        }
    });

    [Fact]
    [Trait("TestCase", "T513")]
    public Task T513_YesTurnsItOnAndIsAskedOnlyOnce()
    {
        var fake = new FakeAutoStart();
        return InPromptAsync(fake, true, (settings, questions) => Assert.Equal((true, 1, "True"), (settings.AutoStartAsked, questions, string.Join(",", fake.Asked))));
    }

    [Fact]
    [Trait("TestCase", "T513")]
    public Task T513_NoChangesNothingAndIsNotAskedAgain()
    {
        var fake = new FakeAutoStart();
        return InPromptAsync(fake, false, (settings, questions) => Assert.Equal((true, 1, 0), (settings.AutoStartAsked, questions, fake.Asked.Count)));
    }

    [Fact]
    [Trait("TestCase", "T513")]
    public Task T513_ClosedWithoutAnAnswerIsAskedAgain()
    {
        var fake = new FakeAutoStart();
        return InPromptAsync(fake, null, (settings, questions) => Assert.Equal((false, 2, 0), (settings.AutoStartAsked, questions, fake.Asked.Count)));
    }

    [Theory]
    [Trait("TestCase", "T514")]
    [InlineData(AutoStartState.Enabled, false, true)]
    [InlineData(AutoStartState.BlockedByUser, false, true)]
    [InlineData(AutoStartState.Unavailable, false, false)] // asked another time
    [InlineData(AutoStartState.Disabled, true, true)] // already answered
    public Task T514_NoQuestionWhenThereIsNothingToAsk(AutoStartState state, bool answered, bool remembered)
    {
        var fake = new FakeAutoStart(state);
        return InPromptAsync(fake, true, (settings, questions) => Assert.Equal((remembered, 0, 0), (settings.AutoStartAsked, questions, fake.Asked.Count)), answered);
    }

    [Fact]
    [Trait("TestCase", "T514")]
    public Task T514_NoQuestionOverAHiddenWindow() => KeepingSettingsAsync(async () =>
    {
        var window = NewWindow();
        try
        {
            window.StartHidden();
            Vm(window).Settings.AutoStartAsked = false;
            var prompt = new AutoStartPrompt(new FakeAutoStart(), new SettingsStore()) { Ask = _ => throw new InvalidOperationException("no question here") };

            await prompt.RunAsync(window);

            Assert.False(Vm(window).Settings.AutoStartAsked);
        }
        finally
        {
            Close(window);
        }
    });

    [Theory]
    [Trait("TestCase", "T514")]
    [InlineData("Dialog.Ok", true)]
    [InlineData("Dialog.Cancel", false)]
    public Task T514_TheRealQuestionHasItsTwoAnswers(string button, bool expected) => HeadlessApp.RunAsync(async () =>
    {
        var owner = new Window();
        owner.Show();
        try
        {
            var question = AutoStartPrompt.CreateQuestion();
            var answer = question.ShowDialog<bool?>(owner);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(L.T("autostart.ask_yes"), FindButton(question, "Dialog.Ok").Content);
            Assert.Equal(L.T("autostart.ask_no"), FindButton(question, "Dialog.Cancel").Content);

            Click(FindButton(question, button));

            Assert.Equal(expected, await answer);
        }
        finally
        {
            owner.Close();
        }
    });
}
