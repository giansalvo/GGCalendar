using GGCalendar.Core.Models;
using GGCalendar.Data;

namespace GGCalendar.Core.Tests;

/// <summary>T523-T530: how big the main window opens and where (issue #115), without a window.</summary>
public class WindowPlacementRulesTests
{
    /// <summary>A screen at the origin with the taskbar of Windows (48 units) at the bottom.</summary>
    private static ScreenArea Screen(int width, int height, double scale = 1, int x = 0, int y = 0, bool primary = true) =>
        new(x, y, width, height - (int)(48 * scale), scale, primary);

    private static readonly ScreenArea Full = Screen(1920, 1080);
    private static readonly ScreenArea Left = Screen(1920, 1080, x: -1920, primary: false);

    private static WindowPlacement Resolve(WindowPlacement? saved, params ScreenArea[] screens) => WindowPlacementRules.Resolve(saved, screens)!;

    [Theory]
    [Trait("TestCase", "T523")]
    [InlineData(1024, 768, 1.0, 689)]
    [InlineData(1366, 768, 1.0, 689)]
    [InlineData(1920, 1080, 1.5, 641)]
    [InlineData(1600, 900, 1.0, 720)]
    [InlineData(1920, 1080, 1.0, 720)]
    [InlineData(3840, 2160, 1.5, 720)]
    public void T523_TheFirstStartFitsTheScreen(int width, int height, double scale, double expected)
    {
        var screen = Screen(width, height, scale);

        var window = Resolve(null, screen);

        Assert.Equal((900d, expected, false), (window.Width, window.Height, window.Maximized));
        // In the middle, title bar included, and all inside the working area.
        var right = screen.Width - window.X - (int)Math.Round(window.Width * scale);
        var below = screen.Height - window.Y - (int)Math.Round((window.Height + WindowPlacementRules.TitleBarHeight) * scale);
        Assert.InRange(window.X - right, -1, 1);
        Assert.InRange(below - window.Y, -1, 1);
        Assert.True(window.X >= 0 && window.Y >= 0);
    }

    [Fact]
    [Trait("TestCase", "T524")]
    public void T524_TheFirstStartIsOnThePrimaryScreenAndNeverUnderTheMinimum()
    {
        var second = Screen(1920, 1080, x: -1920, primary: false);
        var window = Resolve(null, second, Screen(1600, 900));
        Assert.Equal((350, 50), (window.X, window.Y));

        // 1280 x 720 at 150%: 853 x 417 units, less than the minimum. The title bar stays on the screen.
        var small = Resolve(null, Screen(1280, 720, 1.5));
        Assert.Equal((900d, 500d, 0, 0), (small.Width, small.Height, small.X, small.Y));
    }

    [Theory]
    [Trait("TestCase", "T525")]
    [InlineData(100, 50, 1200, 700)]
    [InlineData(-1800, 100, 1000, 600)] // on the screen at the left
    [InlineData(-7, 0, 960, 1001)] // against the left edge, as Windows puts it (invisible border)
    public void T525_ASavedPlacementThatFitsIsKept(int x, int y, double width, double height)
    {
        var saved = new WindowPlacement(width, height, x, y);

        Assert.Equal(saved, Resolve(saved, Full, x < -100 ? Left : Full));
    }

    [Fact]
    [Trait("TestCase", "T526")]
    public void T526_AfterALowerResolutionTheWindowIsMadeSmallerAndBroughtInside()
    {
        var screen = Screen(1024, 768);

        var window = Resolve(new WindowPlacement(1600, 950, 200, 40), screen);

        Assert.Equal(1024, window.Width);
        Assert.Equal(689, window.Height);
        Assert.InRange(window.Y, 0, 8);
        Assert.InRange(window.X, -8, 8);
    }

    [Fact]
    [Trait("TestCase", "T527")]
    public void T527_WithTheMonitorGoneTheWindowComesToThePrimaryOneWithItsSize()
    {
        var saved = new WindowPlacement(1000, 600, -1700, 100, Maximized: true);

        var window = Resolve(saved, Full);

        Assert.Equal(new WindowPlacement(1000, 600, 460, 200, true), window);
    }

    [Theory]
    [Trait("TestCase", "T528")]
    [InlineData(100, -200)] // the title bar above the screen
    [InlineData(1880, 100)] // 40 pixels at the right: too little to take it
    [InlineData(-1150, 100)] // 50 pixels at the left
    public void T528_ATitleBarThatCannotBeTakenGoesBackToTheFirstStart(int x, int y)
    {
        var window = Resolve(new WindowPlacement(1200, 700, x, y), Full);

        Assert.Equal(Resolve(null, Full), window);
    }

    [Fact]
    [Trait("TestCase", "T529")]
    public void T529_ValuesThatMakeNoSenseAndNoScreens()
    {
        var first = Resolve(null, Full);
        Assert.Equal(first, Resolve(new WindowPlacement(0, 600, 10, 10), Full));
        Assert.Equal(first, Resolve(new WindowPlacement(1000, -1, 10, 10), Full));
        Assert.Equal(first, Resolve(new WindowPlacement(double.NaN, 600, 10, 10), Full));
        Assert.Equal((900d, 500d), Size(Resolve(new WindowPlacement(10, 10, 10, 10), Full)));
        var huge = Resolve(new WindowPlacement(1e12, 1e12, int.MaxValue, int.MaxValue), Full);
        Assert.True(huge.Width <= 1920 && huge.X < 1920);
        Assert.Null(WindowPlacementRules.Resolve(null, []));
        Assert.Null(WindowPlacementRules.Resolve(null, [new ScreenArea(0, 0, 0, 0)]));

        static (double, double) Size(WindowPlacement w) => (w.Width, w.Height);
    }

    [Fact]
    [Trait("TestCase", "T530")]
    public void T530_TheSettingsKeepThePlacementAndAnOldFileHasNone()
    {
        var path = Path.Combine(Path.GetTempPath(), "ggcal-placement-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            var store = new SettingsStore(path);
            File.WriteAllText(path, "{ \"DayStartHour\": 5 }");
            Assert.Null(store.Load().MainWindowPlacement);

            var saved = new WindowPlacement(1100.5, 640, -1500, 30, true);
            store.Save(new AppSettings { MainWindowPlacement = saved });

            Assert.Equal(saved, store.Load().MainWindowPlacement);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
