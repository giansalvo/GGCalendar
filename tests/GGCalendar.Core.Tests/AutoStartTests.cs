using System.Xml.Linq;
using GGCalendar.App.Services;
using GGCalendar.Core.Models;
using GGCalendar.Core.Tests.Support;
using GGCalendar.Data;
using Microsoft.Win32;
using Windows.ApplicationModel;

namespace GGCalendar.Core.Tests;

/// <summary>A Windows of the tests for the start at sign-in: it keeps the state and what was asked.</summary>
internal sealed class FakeAutoStart(AutoStartState state = AutoStartState.Disabled) : IAutoStart
{
    public AutoStartState State { get; set; } = state;

    /// <summary>When set, what Windows answers to a request, whatever was asked.</summary>
    public AutoStartState? Answer { get; set; }

    public List<bool> Asked { get; } = [];

    public Task<AutoStartState> GetStateAsync() => Task.FromResult(State);

    public Task<AutoStartState> SetAsync(bool enabled)
    {
        Asked.Add(enabled);
        State = Answer ?? (enabled ? AutoStartState.Enabled : AutoStartState.Disabled);
        return Task.FromResult(State);
    }
}

/// <summary>T498-T505: the start with Windows (issue #31) without windows. The registry used is a key of the test: the real "Run" key is never touched.</summary>
public class AutoStartTests
{
    private const string Exe = @"C:\Programmi di prova\GG Calendar\GGCalendar.App.exe";

    private sealed class Keys : IDisposable
    {
        private readonly string _root = @"Software\GGCalendarTests\" + Guid.NewGuid().ToString("N");

        public string Run => _root + @"\Run";
        public string Approved => _root + @"\StartupApproved";

        public RegistryAutoStart AutoStart(string? exe = Exe) => new(exe, Run, Approved);

        public object? Value => Registry.CurrentUser.OpenSubKey(Run)?.GetValue(RegistryAutoStart.ValueName);

        public void Approve(byte first)
        {
            using var key = Registry.CurrentUser.CreateSubKey(Approved);
            key.SetValue(RegistryAutoStart.ValueName, new byte[] { first, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }, RegistryValueKind.Binary);
        }

        public void Dispose()
        {
            Registry.CurrentUser.DeleteSubKeyTree(_root, throwOnMissingSubKey: false);
            // The key above the one of the test goes too, when no other test has one in it: nothing is left on the PC.
            using (var parent = Registry.CurrentUser.OpenSubKey(@"Software\GGCalendarTests"))
                if (parent is null || parent.SubKeyCount > 0 || parent.ValueCount > 0) return;
            Registry.CurrentUser.DeleteSubKey(@"Software\GGCalendarTests", throwOnMissingSubKey: false);
        }
    }

    [Fact]
    [Trait("TestCase", "T498")]
    public async Task T498_TurningItOnWritesTheCommandOfTheHiddenStartAndTurningItOffRemovesIt()
    {
        using var keys = new Keys();
        var autoStart = keys.AutoStart();
        Assert.Equal(AutoStartState.Disabled, await autoStart.GetStateAsync()); // not even the key is there

        Assert.Equal(AutoStartState.Enabled, await autoStart.SetAsync(true));
        Assert.Equal($"\"{Exe}\" --background", keys.Value);
        Assert.Equal(AutoStartState.Enabled, await autoStart.SetAsync(true)); // twice is the same

        Assert.Equal(AutoStartState.Disabled, await autoStart.SetAsync(false));
        Assert.Null(keys.Value);
        Assert.Equal(AutoStartState.Disabled, await autoStart.SetAsync(false));
    }

    [Fact]
    [Trait("TestCase", "T498")]
    public async Task T498_WithoutThePathOfTheProgramNothingIsWritten()
    {
        using var keys = new Keys();
        Assert.Equal(AutoStartState.Unavailable, await keys.AutoStart("").SetAsync(true));
        Assert.Null(keys.Value);
    }

    [Theory]
    [Trait("TestCase", "T499")]
    [InlineData(0x02, AutoStartState.Enabled)]
    [InlineData(0x06, AutoStartState.Enabled)]
    [InlineData(0x03, AutoStartState.BlockedByUser)]
    [InlineData(0x07, AutoStartState.BlockedByUser)]
    public async Task T499_WhatThePersonTurnedOffInTaskManagerIsSeenAndNotChanged(int first, AutoStartState expected)
    {
        using var keys = new Keys();
        keys.Approve((byte)first);
        var autoStart = keys.AutoStart();
        Assert.Equal(AutoStartState.Disabled, await autoStart.GetStateAsync()); // without the value there is nothing to block

        Assert.Equal(expected, await autoStart.SetAsync(true));
        Assert.Equal(expected, await autoStart.GetStateAsync());
        var kept = (byte[])Registry.CurrentUser.OpenSubKey(keys.Approved)!.GetValue(RegistryAutoStart.ValueName)!;
        Assert.Equal((byte)first, kept[0]);
    }

    [Theory]
    [Trait("TestCase", "T500")]
    [InlineData(StartupTaskState.Disabled, AutoStartState.Disabled, false)]
    [InlineData(StartupTaskState.Enabled, AutoStartState.Enabled, true)]
    [InlineData(StartupTaskState.EnabledByPolicy, AutoStartState.EnabledByPolicy, true)]
    [InlineData(StartupTaskState.DisabledByUser, AutoStartState.BlockedByUser, false)]
    [InlineData(StartupTaskState.DisabledByPolicy, AutoStartState.BlockedByPolicy, false)]
    public void T500_TheStatesOfTheStartupTaskOfTheStoreVersion(StartupTaskState windows, AutoStartState expected, bool on)
    {
        Assert.Equal(expected, PackagedAutoStart.Map(windows));
        Assert.Equal(on, expected.IsOn());
    }

    [Fact]
    [Trait("TestCase", "T500")]
    public void T500_TheTestsRunOutsideAPackageSoTheRegistryIsUsed()
    {
        Assert.False(AutoStart.IsPackaged());
        Assert.IsType<RegistryAutoStart>(AutoStart.Create());
    }

    [Fact]
    [Trait("TestCase", "T501")]
    public void T501_AStartByWindowsIsToldByTheArgumentOrByTheStartupTask()
    {
        Assert.False(AutoStart.IsBackgroundStart([], () => false));
        Assert.False(AutoStart.IsBackgroundStart(["--other"], () => false));
        Assert.True(AutoStart.IsBackgroundStart(["--background"], () => false));
        Assert.True(AutoStart.IsBackgroundStart(["--BACKGROUND"], () => false));
        Assert.True(AutoStart.IsBackgroundStart([], () => true));
        Assert.False(AutoStart.IsBackgroundStart([])); // the real question, outside a package
    }

    [Fact]
    [Trait("TestCase", "T502")]
    public void T502_AStartByWindowsDoesNotAskTheRunningCopyToShowItsWindow()
    {
        var name = "GGCalendar.Test." + Guid.NewGuid().ToString("N");
        using var first = SingleInstance.TryAcquire(name);
        using var asked = new ManualResetEventSlim();
        first!.Activated += asked.Set;
        first.StartListening();

        Assert.Null(SingleInstance.TryAcquire(name, askToShow: false));
        Assert.False(asked.Wait(TimeSpan.FromMilliseconds(500)));

        Assert.Null(SingleInstance.TryAcquire(name)); // a start by the person still does
        Assert.True(asked.Wait(TimeSpan.FromSeconds(5)));
    }

    [Theory]
    [Trait("TestCase", "T503")]
    [InlineData("--enable-autostart", true)]
    [InlineData("--disable-autostart", false)]
    public void T503_TheChoiceOfTheSetupIsWrittenAndTheAppDoesNotAskAgain(string argument, bool enabled)
    {
        var file = Path.Combine(Path.GetTempPath(), $"ggcal-autostart-{Guid.NewGuid():N}.json");
        try
        {
            var store = new SettingsStore(file);
            store.Save(new AppSettings { DayStartHour = 6 });
            var fake = new FakeAutoStart();

            Assert.True(AutoStartSetup.TryRun([argument], () => fake, () => store));

            Assert.Equal([enabled], fake.Asked);
            Assert.True(store.Load().AutoStartAsked);
            Assert.Equal(6, store.Load().DayStartHour); // the rest stays
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    [Trait("TestCase", "T503")]
    public void T503_AnyOtherStartIsNotForTheSetup()
    {
        Assert.False(AutoStartSetup.TryRun([], () => throw new InvalidOperationException(), () => throw new InvalidOperationException()));
        Assert.False(AutoStartSetup.TryRun(["--background"], () => throw new InvalidOperationException(), () => throw new InvalidOperationException()));
    }

    [Fact]
    [Trait("TestCase", "T504")]
    public void T504_NewAndOldSettingsHaveNotAnsweredAndTheAnswerIsKept()
    {
        var file = Path.Combine(Path.GetTempPath(), $"ggcal-autostart-{Guid.NewGuid():N}.json");
        try
        {
            Assert.False(new AppSettings().AutoStartAsked);
            File.WriteAllText(file, "{\"TrayNoticeShown\": true}"); // a file of 1.0.5
            var store = new SettingsStore(file);
            var settings = store.Load();
            Assert.False(settings.AutoStartAsked);
            settings.AutoStartAsked = true;
            store.Save(settings);
            Assert.True(new SettingsStore(file).Load().AutoStartAsked);
        }
        finally
        {
            File.Delete(file);
        }
    }

    private static string RepositoryFile(string relative)
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "GGCalendar.sln"))) folder = folder.Parent;
        Assert.NotNull(folder);
        return Path.Combine(folder!.FullName, relative);
    }

    [Fact]
    [Trait("TestCase", "T505")]
    public void T505_ThePackageDeclaresTheStartupTaskTurnedOff()
    {
        var manifest = XDocument.Load(RepositoryFile(@"src\GGCalendar.App\Package.appxmanifest"));
        XNamespace desktop = "http://schemas.microsoft.com/appx/manifest/desktop/windows10";

        var extension = Assert.Single(manifest.Descendants(desktop + "Extension"));
        Assert.Equal("windows.startupTask", (string?)extension.Attribute("Category"));
        Assert.Equal("GGCalendar.App.exe", (string?)extension.Attribute("Executable"));
        var task = Assert.Single(extension.Elements(desktop + "StartupTask"));
        Assert.Equal(PackagedAutoStart.TaskId, (string?)task.Attribute("TaskId"));
        Assert.Equal("false", (string?)task.Attribute("Enabled"));
    }

    [Fact]
    [Trait("TestCase", "T505")]
    public void T505_TheSetupAsksOnlyAtTheFirstInstallationAndCleansAtTheEnd()
    {
        var script = File.ReadAllText(RepositoryFile(@"installer\GGCalendar.iss"));

        Assert.Contains("Name: \"autostart\"; Description: \"{cm:AutoStartTask}\"; Check: IsFirstInstall", script);
        Assert.Contains(AutoStartSetup.EnableArgument + "\"; Flags: runasoriginaluser", script);
        Assert.Contains(AutoStartSetup.DisableArgument + "\"; Flags: runasoriginaluser", script);
        Assert.Contains($"RegDeleteValue(HKCU, '{RegistryAutoStart.RunKey}', '{RegistryAutoStart.ValueName}')", script);
        foreach (var language in new[] { "english", "italian", "german", "spanish", "french" }) Assert.Contains(language + ".AutoStartTask=", script);
    }
}
