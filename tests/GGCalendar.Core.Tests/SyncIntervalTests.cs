using GGCalendar.Core.Models;
using GGCalendar.Data;

namespace GGCalendar.Core.Tests;

/// <summary>T553-T556: the intervals of the sync and of the public calendars, and the values saved by older versions (issue #113).</summary>
public class SyncIntervalTests
{
    private static void WithSettingsFile(string json, Action<SettingsStore> test)
    {
        var path = Path.Combine(Path.GetTempPath(), "ggcal-set-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            File.WriteAllText(path, json);
            test(new SettingsStore(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    [Trait("TestCase", "T553")]
    public void T553_NewSettingsSyncEvery15MinutesAndRefreshThePublicCalendarsEveryHour()
    {
        Assert.Equal((15, 60), (new AppSettings().SyncIntervalMinutes, new AppSettings().SubscriptionIntervalMinutes));
        WithSettingsFile("{ \"Language\": \"it\" }", store =>
        {
            var loaded = store.Load();
            Assert.Equal((15, 60), (loaded.SyncIntervalMinutes, loaded.SubscriptionIntervalMinutes));
        });
    }

    [Theory]
    [Trait("TestCase", "T554")]
    [InlineData(-5, 0)]
    [InlineData(0, 0)]
    [InlineData(1, 15)]
    [InlineData(5, 15)]
    [InlineData(10, 15)]
    [InlineData(15, 15)]
    [InlineData(16, 30)]
    [InlineData(30, 30)]
    [InlineData(45, 60)]
    [InlineData(60, 60)]
    [InlineData(61, 120)]
    [InlineData(120, 120)]
    [InlineData(2000, 120)]
    [InlineData(int.MaxValue, 120)]
    public void T554_TheSyncIntervalIsBroughtToAChoice(int saved, int expected) =>
        Assert.Equal(expected, new AppSettings { SyncIntervalMinutes = saved }.SyncIntervalMinutes);

    [Theory]
    [Trait("TestCase", "T555")]
    [InlineData(-1, 0)]
    [InlineData(0, 0)]
    [InlineData(1, 30)]
    [InlineData(15, 30)]
    [InlineData(30, 30)]
    [InlineData(31, 60)]
    [InlineData(90, 120)]
    [InlineData(121, 360)]
    [InlineData(720, 720)]
    [InlineData(1440, 1440)]
    [InlineData(2000, 1440)]
    [InlineData(int.MaxValue, 1440)]
    public void T555_TheIntervalOfThePublicCalendarsIsBroughtToAChoice(int saved, int expected) =>
        Assert.Equal(expected, new AppSettings { SubscriptionIntervalMinutes = saved }.SubscriptionIntervalMinutes);

    [Fact]
    [Trait("TestCase", "T556")]
    public void T556_AFileOfTheOlderVersionIsConvertedAndSavedConverted() =>
        WithSettingsFile("{ \"SyncIntervalMinutes\": 5, \"SubscriptionIntervalMinutes\": 15 }", store =>
        {
            var loaded = store.Load();
            Assert.Equal((15, 30), (loaded.SyncIntervalMinutes, loaded.SubscriptionIntervalMinutes));

            store.Save(loaded);

            var text = File.ReadAllText(store.FilePath);
            Assert.Contains("\"SyncIntervalMinutes\": 15", text);
            Assert.Contains("\"SubscriptionIntervalMinutes\": 30", text);
        });
}
