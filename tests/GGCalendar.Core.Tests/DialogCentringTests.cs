using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using GGCalendar.App.Services;
using GGCalendar.App.Views;
using GGCalendar.Core.Models;
using GGCalendar.Core.Tests.Support;
using static GGCalendar.Core.Tests.Support.AppDriver;

namespace GGCalendar.Core.Tests;

/// <summary>T543-T548: the dialogs fit the screen and open in its middle (issue #115).</summary>
[Collection(CollectionName)]
public class DialogCentringTests
{
    /// <summary>1024 x 768 at 100%: 689 units of height for the content.</summary>
    private static readonly ScreenArea Small = new(0, 0, 1024, 720, 1, true);

    /// <summary>1920 x 1080 at 150%, at the right of another screen: 1280 x 641 units.</summary>
    private static readonly ScreenArea Scaled = new(1920, 0, 1920, 1008, 1.5);

    [Theory]
    [Trait("TestCase", "T543")]
    [InlineData(1024, 720, 1.0, 1024, 689)]
    [InlineData(1920, 1008, 1.5, 1280, 641)]
    [InlineData(1920, 1032, 1.0, 1920, 1001)]
    public void T543_TheLimitOfADialogIsTheScreenWithoutTheTitleBar(int width, int height, double scale, double maxWidth, double maxHeight)
    {
        var screen = new ScreenArea(0, 0, width, height, scale);

        Assert.Equal((maxWidth, maxHeight), WindowPlacementRules.DialogLimit(screen));
        Assert.Equal((3000d, 2000d), WindowPlacementRules.DialogLimit(screen, 3000, 2000)); // never under the minimum
    }

    [Fact]
    [Trait("TestCase", "T544")]
    public void T544_ADialogGoesInTheMiddleOfItsScreen()
    {
        Assert.Equal((282, 144), WindowPlacementRules.CentreDialog(460, 401, Small));
        Assert.Equal((2535, 180), WindowPlacementRules.CentreDialog(460, 401, Scaled));
        Assert.Equal((0, 0), WindowPlacementRules.CentreDialog(1200, 900, Small)); // too big: the title bar stays on the screen
        // With the frame: as wide as the screen, only the invisible borders go beyond it.
        Assert.Equal(-7, WindowPlacementRules.CentreDialog(1022, 688, Small, 1038).X);
        Assert.Equal(274, WindowPlacementRules.CentreDialog(460, 401, Small, 476).X);
        Assert.Equal(0, WindowPlacementRules.CentreDialog(1200, 900, Small, 1216).X);
    }

    /// <summary>The app with every dialog on <paramref name="screen"/>.</summary>
    private static Task OnScreenAsync(ScreenArea screen, Func<MainWindow, Task> test) => HeadlessApp.RunAsync(async () =>
    {
        var real = ScreenCentering.ScreenOf;
        ScreenCentering.ScreenOf = _ => screen;
        var window = OpenApp();
        try
        {
            await test(window);
        }
        finally
        {
            ScreenCentering.ScreenOf = real;
            foreach (var dialog in window.OwnedWindows.OfType<Window>().ToList()) dialog.Close();
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    });

    private static async Task SettleAsync()
    {
        for (var i = 0; i < 4; i++)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(20);
        }

        Dispatcher.UIThread.RunJobs();
    }

    private static void AssertFitsAndCentred(Window dialog, ScreenArea screen)
    {
        var (maxWidth, maxHeight) = WindowPlacementRules.DialogLimit(screen, dialog.MinWidth, dialog.MinHeight);
        var size = dialog.ClientSize;
        Assert.True(size.Width <= maxWidth + 0.5 && size.Height <= maxHeight + 0.5, $"{dialog.GetType().Name}: {size} oltre {maxWidth} x {maxHeight}");
        var (x, y) = WindowPlacementRules.CentreDialog(size.Width, size.Height, screen);
        Assert.True(new PixelPoint(x, y) == dialog.Position, $"{dialog.GetType().Name} {size}: in {dialog.Position}, il centro è {x}, {y}");
    }

    private static IEnumerable<Window> SimpleDialogs() =>
    [
        new ShortcutsWindow(),
        new AboutWindow(),
        new ConfirmWindow("Titolo", "Testo", "Va bene"),
        new WarningWindow("Titolo", "Testo"),
        new PromptWindow("Titolo", "Nome"),
        new GoToDateWindow(new DateTime(2026, 11, 29)),
        new SeriesScopeWindow("Titolo"),
        new SubscriptionUrlWindow("https://example.org/calendario.ics"),
    ];

    [Theory]
    [Trait("TestCase", "T545")]
    [InlineData(false)]
    [InlineData(true)]
    public Task T545_TheDialogsFitTheScreenAndOpenInItsMiddle(bool scaled) => OnScreenAsync(scaled ? Scaled : Small, async window =>
    {
        foreach (var dialog in SimpleDialogs())
        {
            _ = dialog.ShowDialog(window);
            await SettleAsync();

            AssertFitsAndCentred(dialog, scaled ? Scaled : Small);
            dialog.Close();
        }
    });

    [Theory]
    [Trait("TestCase", "T546")]
    [InlineData(false)]
    [InlineData(true)]
    public Task T546_SettingsAndEventEditorAreMadeSmallerToFit(bool scaled) => OnScreenAsync(scaled ? Scaled : Small, async window =>
    {
        var screen = scaled ? Scaled : Small;
        FindButton(window, "Main.Settings").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var settings = await WaitForAsync(() => window.OwnedWindows.OfType<SettingsWindow>().FirstOrDefault(), "le impostazioni");
        await SettleAsync();
        AssertFitsAndCentred(settings, screen);
        Assert.Equal(scaled ? 641 : 689, settings.ClientSize.Height);
        settings.Close();

        var editor = new EventEditWindow();
        _ = editor.ShowDialog(window);
        await SettleAsync();
        AssertFitsAndCentred(editor, screen);
        Assert.Equal(new Size(scaled ? 1280 : 1024, scaled ? 641 : 689), editor.ClientSize);
    });

    [Fact]
    [Trait("TestCase", "T547")]
    public Task T547_ADialogTallerThanTheScreenScrolls() => OnScreenAsync(Small, async window =>
    {
        var warnings = Enumerable.Range(1, 80).Select(i => "Avviso numero " + i).ToList();
        var dialog = new ImportSummaryWindow("Calendario", 10, 2, warnings);
        _ = dialog.ShowDialog<object?>(window);
        await SettleAsync();

        AssertFitsAndCentred(dialog, Small);
        var scroll = Assert.IsType<ScrollViewer>(dialog.Content);
        Assert.True(scroll.Extent.Height > scroll.Viewport.Height, "Il contenuto non scorre.");
    });

    [Fact]
    [Trait("TestCase", "T548")]
    public Task T548_TheAlarmsAndTheSyncQueueAreWindowsInTheMiddleOfTheScreen() => OnScreenAsync(Scaled, async window =>
    {
        var panel = await WaitForAsync(() => window.AlarmsList, "l'elenco delle sveglie");
        var alarms = new AlarmsWindow(panel);
        _ = alarms.ShowDialog(window);
        await SettleAsync();
        AssertFitsAndCentred(alarms, Scaled);
        Assert.Contains(panel, alarms.GetLogicalDescendants());

        alarms.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        await SettleAsync();
        Assert.False(alarms.IsVisible);

        FindButton(window, "Main.SyncQueue").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var queue = await WaitForAsync(() => window.OwnedWindows.OfType<SyncQueueWindow>().FirstOrDefault(), "la coda di sincronizzazione");
        await SettleAsync();
        AssertFitsAndCentred(queue, Scaled);

        queue.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        await SettleAsync();
        Assert.False(queue.IsVisible);
    });
}
