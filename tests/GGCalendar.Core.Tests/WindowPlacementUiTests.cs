using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using GGCalendar.App.Services;
using GGCalendar.App.ViewModels;
using GGCalendar.App.Views;
using GGCalendar.Core.Models;
using GGCalendar.Core.Tests.Support;
using GGCalendar.Data;
using static GGCalendar.Core.Tests.Support.AppDriver;

namespace GGCalendar.Core.Tests;

/// <summary>T531-T536, T551, T552: the main window takes and saves its size and position (issue #115).</summary>
[Collection(CollectionName)]
public class WindowPlacementUiTests
{
    private static readonly ScreenArea Screen = new(0, 0, 1920, 1032, 1, true);

    private sealed record Rig(MainWindow Window, WindowPlacementKeeper Keeper, TrayController Tray, SettingsStore Store, ScreenArea[] Screens)
    {
        public WindowPlacement? Saved => Store.Load().MainWindowPlacement;
    }

    /// <summary>The window as the app starts it, not shown yet, with the settings of the tests holding <paramref name="saved"/>.</summary>
    private static Task WithWindowAsync(WindowPlacement? saved, Func<Rig, Task> test) => HeadlessApp.RunAsync(async () =>
    {
        var store = new SettingsStore();
        var original = File.Exists(store.FilePath) ? File.ReadAllBytes(store.FilePath) : null;
        var settings = store.Load();
        settings.MainWindowPlacement = saved;
        settings.TrayNoticeShown = true;
        store.Save(settings);
        MainWindow.GoogleFactory = () => new GoogleSyncService(new CalendarStore(),
            new GGCalendar.Providers.Google.GoogleAccountStore(Path.Combine(Path.GetTempPath(), "ggcal-no-google-accounts.json")), new HttpClient(new FakeGoogle()));
        MainWindow window;
        try { window = new MainWindow { DataContext = new MainViewModel(new CalendarStore()) }; }
        finally { MainWindow.GoogleFactory = null; }
        ScreenArea[] screens = [Screen];
        var keeper = new WindowPlacementKeeper(window, store, () => screens);
        var tray = new TrayController(window, store, () => { }, withIcon: false) { BeforeShow = keeper.BeforeShow };
        try
        {
            await test(new Rig(window, keeper, tray, store, screens));
        }
        finally
        {
            tray.Exit();
            window.Release();
            window.Close();
            Dispatcher.UIThread.RunJobs();
            if (original is not null) File.WriteAllBytes(store.FilePath, original);
            else File.Delete(store.FilePath);
        }
    });

    private static void Open(Rig rig)
    {
        rig.Tray.Show();
        Dispatcher.UIThread.RunJobs();
    }

    private static void Hide(Rig rig)
    {
        rig.Window.Close(); // the close button: the tray hides the window
        Dispatcher.UIThread.RunJobs();
        Assert.False(rig.Window.IsVisible);
    }

    private static void MoveAndResize(Window window, int x, int y, double width, double height)
    {
        window.Position = new PixelPoint(x, y);
        window.Width = width;
        window.Height = height;
        Dispatcher.UIThread.RunJobs();
    }

    [Fact]
    [Trait("TestCase", "T531")]
    public Task T531_TheFirstStartTakesTheInitialSizeAndHidingSavesIt() => WithWindowAsync(null, async rig =>
    {
        Open(rig);

        Assert.Equal(new Size(900, 720), rig.Window.ClientSize);
        Assert.Equal(new PixelPoint(510, 140), rig.Window.Position);
        Hide(rig);
        Assert.Equal(new WindowPlacement(900, 720, 510, 140), rig.Saved);
        await Task.CompletedTask;
    });

    [Fact]
    [Trait("TestCase", "T532")]
    public Task T532_MovedAndResizedIsSavedWhenHiddenAndWhenClosedForReal() => WithWindowAsync(new WindowPlacement(1000, 600, 40, 50), async rig =>
    {
        Open(rig);
        Assert.Equal(new Size(1000, 600), rig.Window.ClientSize);
        Assert.Equal(new PixelPoint(40, 50), rig.Window.Position);

        MoveAndResize(rig.Window, 200, 100, 1100, 650);
        Hide(rig);
        Assert.Equal(new WindowPlacement(1100, 650, 200, 100), rig.Saved);

        Open(rig);
        MoveAndResize(rig.Window, 300, 120, 950, 700);
        rig.Tray.Exit(); // "Esci": the window closes for real
        rig.Window.Close();
        Assert.Equal(new WindowPlacement(950, 700, 300, 120), rig.Saved);
        await Task.CompletedTask;
    });

    [Fact]
    [Trait("TestCase", "T533")]
    public Task T533_AMaximizedWindowOpensMaximizedAndKeepsItsNormalSize() => WithWindowAsync(new WindowPlacement(1000, 600, 40, 50, true), async rig =>
    {
        Open(rig);
        Assert.Equal(WindowState.Maximized, rig.Window.WindowState);
        Hide(rig);
        Assert.Equal(new WindowPlacement(1000, 600, 40, 50, true), rig.Saved);

        Open(rig);
        rig.Window.WindowState = WindowState.Normal;
        Dispatcher.UIThread.RunJobs();
        MoveAndResize(rig.Window, 60, 70, 1010, 610);
        rig.Window.WindowState = WindowState.Maximized;
        Dispatcher.UIThread.RunJobs();
        Hide(rig);
        Assert.Equal(new WindowPlacement(1010, 610, 60, 70, true), rig.Saved);
    });

    [Fact]
    [Trait("TestCase", "T534")]
    public Task T534_MinimizingKeepsTheNormalSizeAndTheMaximizedState() => WithWindowAsync(new WindowPlacement(1000, 600, 40, 50), async rig =>
    {
        Open(rig);
        rig.Window.WindowState = WindowState.Minimized;
        Dispatcher.UIThread.RunJobs();
        Assert.False(rig.Window.IsVisible);
        Assert.Equal(new WindowPlacement(1000, 600, 40, 50), rig.Saved);

        Open(rig);
        rig.Window.WindowState = WindowState.Maximized;
        Dispatcher.UIThread.RunJobs();
        rig.Window.WindowState = WindowState.Minimized;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(new WindowPlacement(1000, 600, 40, 50, true), rig.Saved);
        Open(rig);
        Assert.Equal(WindowState.Maximized, rig.Window.WindowState);
        await Task.CompletedTask;
    });

    [Fact]
    [Trait("TestCase", "T535")]
    public Task T535_AHiddenStartSavesNothingAndTheFirstShowingAppliesThePlacement() => WithWindowAsync(new WindowPlacement(1000, 600, 40, 50), async rig =>
    {
        rig.Window.StartHidden();
        Dispatcher.UIThread.RunJobs();
        var before = File.ReadAllText(rig.Store.FilePath);
        rig.Window.Close(); // the end of the app, window never shown
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(before, File.ReadAllText(rig.Store.FilePath));
        await Task.CompletedTask;
    });

    [Fact]
    [Trait("TestCase", "T535")]
    public Task T535_AfterAHiddenStartTheFirstShowingAppliesThePlacement() => WithWindowAsync(new WindowPlacement(1000, 600, 40, 50), async rig =>
    {
        rig.Window.StartHidden();
        Dispatcher.UIThread.RunJobs();

        Open(rig);

        Assert.Equal(new Size(1000, 600), rig.Window.ClientSize);
        Assert.Equal(new PixelPoint(40, 50), rig.Window.Position);
        // Only the first time: what the person does afterwards stays.
        MoveAndResize(rig.Window, 80, 90, 1200, 700);
        Hide(rig);
        Open(rig);
        Assert.Equal(new Size(1200, 700), rig.Window.ClientSize);
        await Task.CompletedTask;
    });

    [Fact]
    [Trait("TestCase", "T551")]
    public Task T551_ShownAgainTheWindowTakesWhatItHadWhenHidden() => WithWindowAsync(new WindowPlacement(1000, 600, 40, 50), async rig =>
    {
        Open(rig);
        MoveAndResize(rig.Window, 0, 0, 950, 1000); // as put against the left side
        rig.Window.WindowState = WindowState.Minimized;
        Dispatcher.UIThread.RunJobs();
        // What Windows does when it shows it again: the size and position from before.
        MoveAndResize(rig.Window, 40, 50, 1000, 600);

        Open(rig);

        Assert.Equal(new Size(950, 1000), rig.Window.ClientSize);
        Assert.Equal(new PixelPoint(0, 0), rig.Window.Position);
        Hide(rig);
        Assert.Equal(new WindowPlacement(950, 1000, 0, 0), rig.Saved);
        await Task.CompletedTask;
    });

    [Fact]
    [Trait("TestCase", "T552")]
    public Task T552_ShownAgainAfterTheScreensChangedTheWindowFitsThem() => WithWindowAsync(new WindowPlacement(1500, 900, 200, 60), async rig =>
        {
            Open(rig);
            Hide(rig);
            rig.Screens[0] = new ScreenArea(0, 0, 1024, 720, 1, true);

            Open(rig);

            Assert.Equal(new Size(1024, 689), rig.Window.ClientSize);
            Assert.InRange(rig.Window.Position.X, -8, 8);
            Assert.InRange(rig.Window.Position.Y, 0, 8);
            await Task.CompletedTask;
        });

    [Fact]
    [Trait("TestCase", "T536")]
    public Task T536_SavingTheSettingsKeepsThePlacement() => WithWindowAsync(new WindowPlacement(1000, 600, 40, 50), async rig =>
    {
        Open(rig);
        FindButton(rig.Window, "Main.Settings").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        var dialog = await WaitForAsync(() => rig.Window.OwnedWindows.OfType<SettingsWindow>().FirstOrDefault(), "le impostazioni");
        var model = (SettingsViewModel)dialog.DataContext!;
        var result = model.TryBuild()!;
        Assert.Null(result.MainWindowPlacement); // the settings window makes a new object
        var old = Vm(rig.Window).Settings;

        dialog.Close(result);
        await WaitForAsync(() => ReferenceEquals(Vm(rig.Window).Settings, old) ? null : result, "il salvataggio");

        Assert.Equal(new WindowPlacement(1000, 600, 40, 50), Vm(rig.Window).Settings.MainWindowPlacement);
        Assert.Equal(new WindowPlacement(1000, 600, 40, 50), rig.Saved);
    });
}
