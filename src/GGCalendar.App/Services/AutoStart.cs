using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security;
using System.Threading.Tasks;
using GGCalendar.Data;
using Microsoft.Win32;
using Windows.ApplicationModel;
using Windows.ApplicationModel.Activation;

namespace GGCalendar.App.Services;

/// <summary>Whether Windows starts GGCalendar when the person signs in (issue #31), and whether the app can change it.</summary>
public enum AutoStartState
{
    Disabled,
    Enabled,
    /// <summary>On, decided by an administrator: the app cannot turn it off.</summary>
    EnabledByPolicy,
    /// <summary>Turned off in Windows (Task Manager or Settings, "startup apps"): only the person can turn it on again there.</summary>
    BlockedByUser,
    /// <summary>Off, decided by an administrator.</summary>
    BlockedByPolicy,
    /// <summary>Windows did not tell or did not let the app write it.</summary>
    Unavailable,
}

/// <summary>The start with Windows. The state is always read from Windows (it is not a setting of the app), so it cannot differ from what happens.</summary>
public interface IAutoStart
{
    Task<AutoStartState> GetStateAsync();

    /// <summary>Asks Windows to start the app at sign-in (or not to) and returns the state that results, which may not be the one asked.</summary>
    Task<AutoStartState> SetAsync(bool enabled);
}

public static class AutoStart
{
    /// <summary>The argument of the start made by Windows: the app starts hidden in the tray.</summary>
    public const string BackgroundArgument = "--background";

    private const int NoPackage = 15700; // APPMODEL_ERROR_NO_PACKAGE

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetCurrentPackageFullName(ref int length, char[]? name);

    /// <summary>True when the app runs from an MSIX package (the Store version), where the registry of the start with Windows has no effect.</summary>
    public static bool IsPackaged()
    {
        var length = 0;
        return GetCurrentPackageFullName(ref length, null) != NoPackage;
    }

    public static IAutoStart Create() => IsPackaged() ? new PackagedAutoStart() : new RegistryAutoStart();

    public static bool IsOn(this AutoStartState state) => state is AutoStartState.Enabled or AutoStartState.EnabledByPolicy;

    /// <summary>
    /// True when Windows started the app by itself: with <see cref="BackgroundArgument"/> (the Setup.exe version), or by the startup task of the
    /// package (the Store version, which cannot pass arguments). <paramref name="startupTask"/> replaces the question to Windows in the tests.
    /// </summary>
    public static bool IsBackgroundStart(string[] args, Func<bool>? startupTask = null) =>
        args.Contains(BackgroundArgument, StringComparer.OrdinalIgnoreCase) || (startupTask ?? IsStartupTaskActivation)();

    private static bool IsStartupTaskActivation()
    {
        // The version check is for the analyzer (CA1416): the app as a whole says only "windows", and the setup asks for Windows 11.
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 17134) || !IsPackaged()) return false;
        try
        {
            return AppInstance.GetActivatedEventArgs()?.Kind == ActivationKind.StartupTask;
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException)
        {
            return false; // a normal start: the window is shown
        }
    }
}

/// <summary>
/// The version installed by Setup.exe: a value in the "Run" key of the person. Windows keeps apart (StartupApproved) what the person turned off
/// in Task Manager: the app reads it and does not change it. The keys can be replaced, so that the tests never touch the real ones.
/// </summary>
public sealed class RegistryAutoStart(string? executable = null, string runKey = RegistryAutoStart.RunKey, string approvedKey = RegistryAutoStart.ApprovedKey) : IAutoStart
{
    public const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    public const string ValueName = "GGCalendar";

    private readonly string? _executable = executable ?? Environment.ProcessPath;

    /// <summary>What Windows runs at sign-in.</summary>
    public string Command => $"\"{_executable}\" {AutoStart.BackgroundArgument}";

    public Task<AutoStartState> GetStateAsync() => Task.FromResult(Read());

    public Task<AutoStartState> SetAsync(bool enabled)
    {
        try
        {
            if (enabled)
            {
                if (string.IsNullOrEmpty(_executable)) return Task.FromResult(AutoStartState.Unavailable);
                using var key = Registry.CurrentUser.CreateSubKey(runKey);
                key.SetValue(ValueName, Command, RegistryValueKind.String);
            }
            else
            {
                using var key = Registry.CurrentUser.OpenSubKey(runKey, writable: true);
                key?.DeleteValue(ValueName, throwOnMissingValue: false);
            }
        }
        catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException or IOException)
        {
            return Task.FromResult(AutoStartState.Unavailable);
        }

        return Task.FromResult(Read());
    }

    private AutoStartState Read()
    {
        try
        {
            using var run = Registry.CurrentUser.OpenSubKey(runKey);
            if (run?.GetValue(ValueName) is not string { Length: > 0 }) return AutoStartState.Disabled;
            using var approved = Registry.CurrentUser.OpenSubKey(approvedKey);
            // The first byte is odd when the person turned the entry off.
            return approved?.GetValue(ValueName) is byte[] { Length: > 0 } data && (data[0] & 1) == 1 ? AutoStartState.BlockedByUser : AutoStartState.Enabled;
        }
        catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException or IOException)
        {
            return AutoStartState.Unavailable;
        }
    }
}

/// <summary>The Store version: the startup task declared in the manifest of the package (off until the person asks for it).</summary>
public sealed class PackagedAutoStart : IAutoStart
{
    /// <summary>The TaskId of windows.startupTask in Package.appxmanifest.</summary>
    public const string TaskId = "GGCalendarStartup";

    public static AutoStartState Map(StartupTaskState state)
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 17134)) return AutoStartState.Unavailable; // for CA1416, as above
        return state switch
        {
            StartupTaskState.Disabled => AutoStartState.Disabled,
            StartupTaskState.Enabled => AutoStartState.Enabled,
            StartupTaskState.EnabledByPolicy => AutoStartState.EnabledByPolicy,
            StartupTaskState.DisabledByUser => AutoStartState.BlockedByUser,
            StartupTaskState.DisabledByPolicy => AutoStartState.BlockedByPolicy,
            _ => AutoStartState.Unavailable,
        };
    }

    public async Task<AutoStartState> GetStateAsync()
    {
        try
        {
            return Map((await StartupTask.GetAsync(TaskId)).State);
        }
        catch (Exception ex) when (ex is COMException or ArgumentException or InvalidOperationException)
        {
            return AutoStartState.Unavailable;
        }
    }

    public async Task<AutoStartState> SetAsync(bool enabled)
    {
        try
        {
            var task = await StartupTask.GetAsync(TaskId);
            if (enabled) return Map(await task.RequestEnableAsync());
            task.Disable();
            return Map(task.State);
        }
        catch (Exception ex) when (ex is COMException or ArgumentException or InvalidOperationException)
        {
            return AutoStartState.Unavailable;
        }
    }
}

/// <summary>
/// What Setup.exe asks the app to do at the first installation: it runs it as the person who started the setup (also when the setup runs as
/// administrator), so the value goes in their registry. The choice made there is the answer: the app does not ask again.
/// </summary>
public static class AutoStartSetup
{
    public const string EnableArgument = "--enable-autostart";
    public const string DisableArgument = "--disable-autostart";

    /// <summary>True when the arguments were for the setup: the app has done it and must end without opening anything.</summary>
    public static bool TryRun(string[] args, Func<IAutoStart> autoStart, Func<SettingsStore> store)
    {
        var enable = args.Contains(EnableArgument, StringComparer.OrdinalIgnoreCase);
        if (!enable && !args.Contains(DisableArgument, StringComparer.OrdinalIgnoreCase)) return false;
        autoStart().SetAsync(enable).GetAwaiter().GetResult();
        try
        {
            var file = store();
            var settings = file.Load();
            settings.AutoStartAsked = true;
            file.Save(settings);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // At worst the app asks at its first start.
        }

        return true;
    }
}
