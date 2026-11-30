using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using GGCalendar.App.Controls;
using GGCalendar.App.ViewModels;
using GGCalendar.App.Views;
using GGCalendar.Core.Localization;
using GGCalendar.Core.Models;
using GGCalendar.Core.Tests.Support;
using GGCalendar.Data;
using static GGCalendar.Core.Tests.Support.AppDriver;

namespace GGCalendar.Core.Tests;

/// <summary>T570-T574 and T577 (issue #119): incognito mode on the real app, with no Google account and no network.</summary>
[Collection(CollectionName)]
public class IncognitoUiTests
{
    private const int DayView = 0, MonthView = 2, AgendaView = 4;

    private static readonly string Word = "incognito" + Guid.NewGuid().ToString("N")[..6];

    /// <summary>A day with nothing else, far from the reminders of today.</summary>
    private static readonly DateTime Day = new(2027, 3, 10);

    private static DateTime _clock;

    private static Task InIncognitoAppAsync(Func<MainWindow, Task> test) => HeadlessApp.RunAsync(async () =>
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
            Vm(window).IncognitoMode = false;
            var local = LocalCalendar(window);
            foreach (var c in Vm(window).Calendars.ToList())
            {
                visibility[c.Id] = c.IsVisible;
                c.IsVisible = c.Id == local;
            }

            Vm(window).Settings.DefaultReminderSound = null;
            Vm(window).Settings.HoverDetailsDelayMs = 50;
            Settle(window);
            await test(window);
        }
        finally
        {
            var last = CurrentWindow ?? window;
            foreach (var toast in Toasts().ToList()) toast.Close();
            foreach (var owned in last.OwnedWindows.ToList()) owned.Close();
            last.Ringer.RemoveAll();
            Vm(last).IncognitoMode = false;
            Clean(last);
            foreach (var c in Vm(last).Calendars.Where(c => visibility.TryGetValue(c.Id, out var v) && c.IsVisible != v).ToList()) c.IsVisible = visibility[c.Id];
            last.Close();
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

    private static CalendarEvent Add(MainWindow window, string title, DateTime start, TimeSpan lasts, params EventReminder[] reminders)
    {
        var ev = new CalendarEvent(Guid.NewGuid().ToString("N"), LocalCalendar(window), Word + " " + title, start, start + lasts) { Reminders = reminders };
        Vm(window).AddEvent(ev);
        Settle(window);
        return ev;
    }

    private static void Settle(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private static void Key(Window window, PhysicalKey key, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        window.KeyPressQwerty(key, modifiers);
        Settle(window);
    }

    private static void CtrlH(Window window) => Key(window, PhysicalKey.H, RawInputModifiers.Control);

    private static Point Middle(MainWindow window, Control control) =>
        control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;

    private static void MouseClick(MainWindow window, Point at)
    {
        window.MouseDown(at, MouseButton.Left);
        Settle(window);
        window.MouseUp(at, MouseButton.Left);
        Settle(window);
    }

    private static void Show(MainWindow window, int view)
    {
        Vm(window).ViewModeIndex = view;
        Vm(window).SelectedDate = Day;
        Settle(window);
    }

    private static Popup Card(MainWindow window) => window.FindControl<Popup>("DetailsPopup")!;

    private static ToggleButton Mask(MainWindow window) => window.FindControl<ToggleButton>("IncognitoButton")!;

    /// <summary>The middle of the block of an event in the view shown (the day view, or the month).</summary>
    private static Point BlockOf(MainWindow window, CalendarEvent ev)
    {
        Settle(window);
        window.CaptureRenderedFrame(); // the controls know where their blocks are once drawn
        var key = EventKey.Of(ev);
        var (control, rect) = Vm(window).IsMonth
            ? ((Control)window.FindControl<MonthGrid>("Month")!, window.FindControl<MonthGrid>("Month")!.RectOf(key))
            : ev.IsAllDay
                ? (window.FindControl<AllDayStrip>("AllDay")!, window.FindControl<AllDayStrip>("AllDay")!.RectOf(key))
                : (window.FindControl<WeekGrid>("Grid")!, window.FindControl<WeekGrid>("Grid")!.RectOf(key));
        return control.TranslatePoint(rect!.Value.Center, window)!.Value;
    }

    private static Border AgendaLine(MainWindow window) =>
        window.FindControl<ItemsControl>("AgendaList")!.GetVisualDescendants().OfType<Border>().First(b => b.Classes.Contains("agendarow"));

    private static IEnumerable<string> AgendaTitles(MainWindow window) => Vm(window).AgendaDays.SelectMany(d => d.Items).Select(i => i.Title);

    // ---- T570: the titles ----

    [Fact]
    [Trait("TestCase", "T570")]
    public Task T570_TheViewsHideTheTitlesAndShowThemAgainAndTheEventsDoNotChange() => InIncognitoAppAsync(async window =>
    {
        var ev = Add(window, "segreto", Day.AddHours(9), TimeSpan.FromHours(1));
        Add(window, "", Day.AddHours(14), TimeSpan.FromHours(1));
        var vm = Vm(window);
        Show(window, AgendaView);
        Assert.Contains(ev.Title, AgendaTitles(window));

        vm.IncognitoMode = true;
        Settle(window);

        Assert.All(AgendaTitles(window), t => Assert.Equal("", t));
        Assert.NotEmpty(AgendaTitles(window));
        Assert.True(window.FindControl<WeekGrid>("Grid")!.HideTitles);
        Assert.True(window.FindControl<AllDayStrip>("AllDay")!.HideTitles);
        Assert.True(window.FindControl<MonthGrid>("Month")!.HideTitles);
        Assert.Equal(ev.Title, vm.AllEvents.Single(e => e.Id == ev.Id).Title);

        vm.IncognitoMode = false;
        Settle(window);

        Assert.Contains(ev.Title, AgendaTitles(window));
        Assert.False(window.FindControl<WeekGrid>("Grid")!.HideTitles);
        Assert.False(window.FindControl<AllDayStrip>("AllDay")!.HideTitles);
        Assert.False(window.FindControl<MonthGrid>("Month")!.HideTitles);
        await Task.CompletedTask;
    });

    // ---- T571: the card ----

    [Fact]
    [Trait("TestCase", "T571")]
    public Task T571_TheViewsShowNoCardForTheMouseOrTheKeyboardAndTheEditorStillOpens() => InIncognitoAppAsync(async window =>
    {
        var timed = Add(window, "orario", Day.AddHours(9), TimeSpan.FromHours(1));
        var allDay = Add(window, "intero", Day, TimeSpan.FromDays(1));
        Vm(window).UpdateEvent(allDay with { IsAllDay = true });
        allDay = Vm(window).AllEvents.Single(e => e.Id == allDay.Id);
        Vm(window).IncognitoMode = true;

        foreach (var (view, ev) in new[] { (DayView, timed), (DayView, allDay), (MonthView, timed) })
        {
            Show(window, view);
            if (view == DayView)
            {
                window.FindControl<ScrollViewer>("GridScroll")!.Offset = new Vector(0, 7 * WeekGrid.HourHeight);
                Settle(window);
            }

            var at = BlockOf(window, ev);
            window.MouseMove(at);
            await PauseAsync(TimeSpan.FromMilliseconds(300));
            Assert.False(Card(window).IsOpen, $"vista {view}: la scheda si è aperta al passaggio del mouse");
            MouseClick(window, at);
            Assert.False(Card(window).IsOpen, $"vista {view}: la scheda si è aperta al clic");
            Assert.Equal(EventKey.Of(ev), window.Selection); // the click still selects
            Key(window, PhysicalKey.Space);
            Assert.False(Card(window).IsOpen, $"vista {view}: la scheda si è aperta con Spazio");
            window.MouseMove(new Point(2, 2));
        }

        Show(window, AgendaView);
        MouseClick(window, Middle(window, AgendaLine(window)));
        await PauseAsync(TimeSpan.FromMilliseconds(300));
        Assert.False(Card(window).IsOpen);
        Assert.NotNull(window.Selection);

        Key(window, PhysicalKey.Enter);
        var editor = await WaitForAsync(() => window.OwnedWindows.OfType<EventEditWindow>().FirstOrDefault(), "l'editor");
        editor.Close();
    });

    [Fact]
    [Trait("TestCase", "T571")]
    public Task T571_SwitchingTheModeClosesTheCardAndTheOneStillWaitingToOpen() => InIncognitoAppAsync(async window =>
    {
        var ev = Add(window, "scheda", Day.AddHours(9), TimeSpan.FromHours(1));
        Show(window, MonthView);
        MouseClick(window, BlockOf(window, ev));
        Assert.True(Card(window).IsOpen);

        CtrlH(window);
        Assert.False(Card(window).IsOpen);
        CtrlH(window);

        Vm(window).Settings.HoverDetailsDelayMs = 400;
        window.MouseMove(new Point(2, 2));
        window.MouseMove(BlockOf(window, ev));
        Vm(window).IncognitoMode = true;
        Vm(window).IncognitoMode = false; // even switched off again, the card that was waiting does not come
        await PauseAsync(TimeSpan.FromMilliseconds(700));
        Assert.False(Card(window).IsOpen);
    });

    [Fact]
    [Trait("TestCase", "T572")]
    public Task T572_TheSearchStillShowsTheTitlesAndItsCard() => InIncognitoAppAsync(async window =>
    {
        var ev = Add(window, "cercato", Day.AddHours(9), TimeSpan.FromHours(1));
        Show(window, MonthView);
        var vm = Vm(window);
        vm.IncognitoMode = true;

        Key(window, PhysicalKey.F, RawInputModifiers.Control);
        vm.Search.Text = Word + " cercato from:2027-01-01";
        vm.Search.Submit();
        var results = window.FindControl<ItemsControl>("SearchResults")!;
        var row = await WaitForAsync(() =>
        {
            Settle(window);
            return results.GetVisualDescendants().OfType<Border>().FirstOrDefault(b => b.Classes.Contains("searchrow"));
        }, "il risultato della ricerca");
        Assert.Contains(row.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == ev.Title);

        MouseClick(window, Middle(window, row));

        await WaitForAsync(() => Card(window).IsOpen ? window : null, "la scheda del risultato");
        Assert.Contains(((Visual)Card(window).Child!).GetVisualDescendants().OfType<TextBlock>(), t => t.Text == ev.Title);
    });

    // ---- T573: the button and the keys ----

    [Fact]
    [Trait("TestCase", "T573")]
    public Task T573_TheButtonBesideCreateAndCtrlHSwitchTheModeAlsoFromTheSearchBox() => InIncognitoAppAsync(async window =>
    {
        var vm = Vm(window);
        var create = window.FindControl<Button>("CreateButton")!;
        var mask = Mask(window);
        var after = mask.TranslatePoint(default, window)!.Value.X - (create.TranslatePoint(default, window)!.Value.X + create.Bounds.Width);
        Assert.InRange(after, 0, 16); // right beside "Crea"
        Assert.InRange(Math.Abs(Middle(window, mask).Y - Middle(window, create).Y), 0, 1);
        Assert.Equal($"{L.T("main.incognito")} ({L.T("key.ctrl")}+H)", ToolTip.GetTip(mask));
        Assert.Contains(ShortcutsWindow.Sections().SelectMany(s => s.Item2), r => r.Item2 == L.T("main.incognito") && r.Item1.EndsWith("+H"));

        MouseClick(window, Middle(window, mask));
        Assert.True(vm.IncognitoMode);
        Assert.True(mask.IsChecked);
        MouseClick(window, Middle(window, mask));
        Assert.False(vm.IncognitoMode);
        Assert.False(mask.IsChecked);

        window.FindControl<Panel>("ViewHost")!.Focus();
        CtrlH(window);
        Assert.True(vm.IncognitoMode);
        Assert.True(mask.IsChecked);

        Key(window, PhysicalKey.F, RawInputModifiers.Control);
        var box = window.FindControl<TextBox>("SearchBox")!;
        await WaitForAsync(() => box.IsFocused ? box : null, "la casella di ricerca");
        CtrlH(window);
        Assert.False(vm.IncognitoMode);
        Assert.True(vm.Search.IsOpen);
    });

    // ---- T574: kept ----

    [Fact]
    [Trait("TestCase", "T574")]
    public Task T574_TheModeIsKeptSavingTheSettingsAndAfterReopening() => InIncognitoAppAsync(async window =>
    {
        CtrlH(window);
        Assert.True(new SettingsStore().Load().Incognito);

        Click(FindButton(window, "Main.Settings"));
        var dialog = await WaitForAsync(() => window.OwnedWindows.OfType<SettingsWindow>().FirstOrDefault(), "le impostazioni");
        Click(FindButton(dialog, "Settings.Save"));
        await WaitForAsync(() => window.OwnedWindows.Count == 0 ? window : null, "la chiusura delle impostazioni");
        Assert.True(Vm(window).IncognitoMode);
        Assert.True(new SettingsStore().Load().Incognito);
        Assert.True(window.Scheduler!.Suspended);

        window = await ReopenAsync(window);
        Settle(window);
        Assert.True(Vm(window).IncognitoMode);
        Assert.True(Mask(window).IsChecked);
        Assert.True(window.Scheduler!.Suspended);
        Assert.True(window.FindControl<WeekGrid>("Grid")!.HideTitles);

        Vm(window).IncognitoMode = false;
        Assert.False(new SettingsStore().Load().Incognito);
    });

    // ---- T577: reminders and alarms ----

    [Fact]
    [Trait("TestCase", "T577")]
    public Task T577_TheModeClosesWhatIsOnScreenHoldsWhatComesAndShowsItAtTheEnd() => InIncognitoAppAsync(async window =>
    {
        var start = _clock + TimeSpan.FromMinutes(40);
        var hour = TimeSpan.FromHours(1);
        Add(window, "notifica aperta", start, hour, new EventReminder(ReminderMethod.Popup, 10));
        Add(window, "sveglia che suona", start, hour, new EventReminder(ReminderMethod.Alarm, 10));
        Add(window, "sveglia in coda", start, hour, new EventReminder(ReminderMethod.Alarm, 10));
        Add(window, "più tardi", start, hour, new EventReminder(ReminderMethod.Popup, 5), new EventReminder(ReminderMethod.Alarm, 1));
        void Pass(int minutes)
        {
            _clock += TimeSpan.FromMinutes(minutes);
            window.Scheduler!.Check();
            Settle(window);
        }

        Pass(31);
        Assert.Equal(2, window.Ringer.Items.Count);
        Assert.NotNull(ToastFor(Word + " notifica aperta"));
        var soundsAsked = 0;
        window.Ringer.SoundRequested += _ => soundsAsked++;

        CtrlH(window);

        Assert.Null(ToastFor(Word + " notifica aperta"));
        Assert.Null(ToastFor(Word + " sveglia che suona"));
        Assert.Null(ToastFor(Word + " sveglia in coda"));
        Assert.Empty(window.Ringer.Items);
        Assert.Null(window.AlarmLimit);
        Assert.Equal(0, soundsAsked); // the one in line never started
        Assert.True(window.FindControl<Button>("AlarmsButton")!.IsEnabled);

        Pass(9); // both reminders of the last event come due
        Assert.Null(ToastFor(Word + " più tardi"));
        Assert.Empty(window.Ringer.Items);

        CtrlH(window); // at once, without waiting for the next check

        Assert.Equal(2, Toasts().Count(t => ShowsTitle(t, Word + " più tardi")));
        Assert.Single(window.Ringer.Items);
        Assert.Null(ToastFor(Word + " notifica aperta")); // closed for good
        Assert.Null(ToastFor(Word + " sveglia che suona"));
        await Task.CompletedTask;
    });
}
