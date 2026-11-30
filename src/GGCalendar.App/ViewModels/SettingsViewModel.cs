using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GGCalendar.App.Services;
using GGCalendar.Core.Models;
using GGCalendar.Core.Zones;
using GGCalendar.Core.Ollama;
using GGCalendar.Providers.Google;
using GGCalendar.Core.Localization;

namespace GGCalendar.App.ViewModels;

public sealed record WeekdayOption(DayOfWeek Day, string Name);
public sealed record TimeZoneOption(string Id, string Name);
public sealed record LanguageOption(string Code, string Name);

public sealed partial class SettingsViewModel : ViewModelBase
{
    private static System.Globalization.CultureInfo Culture => L.Culture;

    public SettingsViewModel(AppSettings s, SoundService? sound = null, GoogleSyncService? google = null, SubscriptionService? subscriptions = null, IAutoStart? autoStart = null)
    {
        _autoStart = autoStart;
        _sound = sound;
        _google = google;
        _subscriptions = subscriptions;
        SubscriptionIntervalIndex = Math.Max(0, Array.IndexOf(SubscriptionIntervalOptions, s.SubscriptionIntervalMinutes));
        GoogleClientId = s.GoogleClientId ?? "";
        GoogleClientSecret = s.GoogleClientSecret ?? "";
        SyncIntervalIndex = Math.Max(0, Array.IndexOf(SyncIntervalOptions, s.SyncIntervalMinutes));
        if (google is not null) foreach (var a in google.AccountEmails) GoogleAccounts.Add(a);
        NotificationsEnabled = s.NotificationsEnabled;
        ReminderVolumePercent = s.ReminderVolumePercent;
        if (Directory.Exists(SoundService.MediaFolder))
        {
            foreach (var f in Directory.EnumerateFiles(SoundService.MediaFolder, "*.wav").OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
                Sounds.Add(new SoundOption(L.T("sound.windows", Path.GetFileNameWithoutExtension(f)), f));
        }

        DefaultSound = SoundFor(s.DefaultReminderSound);
        AlarmSound = SoundFor(s.DefaultAlarmSound);
        AlarmDurationMinutes = Math.Clamp(s.AlarmDurationMinutes, AppSettings.MinAlarmMinutes, AppSettings.MaxAlarmMinutes);
        SnoozeOption = SnoozeOptions.First(o => o.Value == s.SnoozeLength);
        DayStartHour = s.DayStartHour;
        DayEndHour = s.DayEndHour;
        HideOutsideHours = s.HideOutsideHours;
        ShowWeekNumbers = s.ShowWeekNumbers;
        Use24HourClock = s.Use24HourClock;
        LanguageOptions = [new("system", L.T("settings.language_system")), .. L.Languages.Select(l => new LanguageOption(l.Code, l.NativeName))];
        SelectedLanguage = LanguageOptions.FirstOrDefault(o => o.Code == s.Language) ?? LanguageOptions[0];
        DefaultEventMinutes = s.DefaultEventMinutes;
        SnapMinutes = s.SnapMinutes;
        OllamaUrl = s.OllamaUrl;
        ThemeIndex = Math.Clamp(s.Theme, 0, 2);
        var systemFonts = AppFonts.SystemFontNames();
        FontChoices = AppFonts.Choices(systemFonts);
        SelectedFont = AppFonts.Normalize(s.FontFamily, systemFonts);
        DimPastEvents = s.DimPastEvents;
        DefaultGuestsCanModify = s.DefaultGuestsCanModify;
        DefaultGuestsCanInvite = s.DefaultGuestsCanInvite;
        DefaultGuestsCanSeeList = s.DefaultGuestsCanSeeList;
        DefaultVisibility = VisibilityChoices.FirstOrDefault(o => o.Value == s.DefaultVisibility) ?? VisibilityChoices[1];
        DefaultAvailability = AvailabilityChoices.FirstOrDefault(o => o.Value == s.DefaultAvailability) ?? AvailabilityChoices[0];

        Weekdays = new[] { DayOfWeek.Monday, DayOfWeek.Sunday, DayOfWeek.Saturday }
            .Select(d => new WeekdayOption(d, Culture.TextInfo.ToTitleCase(Culture.DateTimeFormat.GetDayName(d)))).ToList();
        FirstDayOfWeek = Weekdays.First(w => w.Day == s.FirstDayOfWeek);

        TimeZones = TimeZoneInfo.GetSystemTimeZones().Select(z => new TimeZoneOption(z.Id, z.DisplayName)).ToList();
        SecondaryTimeZone = s.SecondaryTimeZoneId is null ? NoSecondaryZone : FindZone(s.SecondaryTimeZoneId) ?? NoSecondaryZone;
        SecondaryTimeZones = [NoSecondaryZone, .. TimeZones];
        SecondaryTimeZoneLabel = s.SecondaryTimeZoneLabel ?? "";

        foreach (var m in new[] { s.OllamaModel, s.OllamaFallbackModel }.Where(m => !string.IsNullOrEmpty(m)).Distinct())
            Models.Add(m!);
        OllamaModel = s.OllamaModel;
        OllamaFallbackModel = s.OllamaFallbackModel ?? NoFallback;
        Models.Add(NoFallback);
    }

    private readonly SoundService? _sound;
    private readonly GoogleSyncService? _google;
    private readonly SubscriptionService? _subscriptions;
    private CancellationTokenSource? _signIn;

    public ObservableCollection<string> GoogleAccounts { get; } = [];
    [ObservableProperty] public partial string GoogleClientId { get; set; }
    [ObservableProperty] public partial string GoogleClientSecret { get; set; }

    public static readonly int[] SyncIntervalOptions = [.. AppSettings.SyncIntervalChoices];
    public string[] SyncIntervalLabels { get; } = SyncIntervalOptions.Select(m => m switch
    {
        0 => L.T("settings.sync_never"),
        < 60 => L.N("settings.sync_every", m),
        _ => L.N("settings.sub_every_hour", m / 60),
    }).ToArray();
    [ObservableProperty] public partial int SyncIntervalIndex { get; set; }

    /// <summary>How often the public calendars are downloaded again (minutes; 0 = only by hand).</summary>
    public static readonly int[] SubscriptionIntervalOptions = [.. AppSettings.SubscriptionIntervalChoices];

    public string[] SubscriptionIntervalLabels { get; } = SubscriptionIntervalOptions.Select(m => m switch
    {
        0 => L.T("settings.sub_never"),
        < 60 => L.T("settings.sub_every_minutes", m),
        _ => L.N("settings.sub_every_hour", m / 60),
    }).ToArray();

    [ObservableProperty] public partial int SubscriptionIntervalIndex { get; set; }
    [ObservableProperty] public partial string SubscriptionStatus { get; set; } = "";
    [ObservableProperty] public partial bool IsRefreshingSubscriptions { get; set; }

    /// <summary>True when "Refresh now" changed something: the main window reads the calendars again when the dialog closes.</summary>
    public bool SubscriptionsChanged { get; private set; }

    [RelayCommand]
    private async Task RefreshSubscriptions()
    {
        if (_subscriptions is null || IsRefreshingSubscriptions) return;
        IsRefreshingSubscriptions = true;
        SubscriptionStatus = L.T("status.sub_refreshing");
        try
        {
            var results = await _subscriptions.RefreshAllAsync();
            SubscriptionsChanged = true;
            SubscriptionStatus = L.T("settings.sub_done", results.Count(r => r.Outcome != RefreshOutcome.Failed), results.Count(r => r.Outcome == RefreshOutcome.Failed));
        }
        finally
        {
            IsRefreshingSubscriptions = false;
        }
    }
    [ObservableProperty] public partial string GoogleStatus { get; set; } = "";
    [ObservableProperty] public partial bool IsSigningIn { get; set; }

    public bool AccountsChanged { get; private set; }

    [RelayCommand]
    private async Task AddGoogleAccountAsync()
    {
        if (_google is null) return;
        _google.Configure(GoogleClientConfig.Resolve(GoogleClientId, GoogleClientSecret));
        if (!_google.IsConfigured)
        {
            GoogleStatus = L.T("settings.credentials_missing");
            return;
        }

        IsSigningIn = true;
        GoogleStatus = L.T("settings.complete_sign_in");
        _signIn = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        try
        {
            var email = await _google.AddAccountAsync(_signIn.Token);
            if (!GoogleAccounts.Contains(email)) GoogleAccounts.Add(email);
            AccountsChanged = true;
            GoogleStatus = L.T("settings.account_connected", email);
        }
        catch (Exception ex) when (ex is GoogleAuthException or System.Net.Http.HttpRequestException or OperationCanceledException)
        {
            GoogleStatus = ex is OperationCanceledException ? L.T("settings.sign_in_cancelled") : ex.Message;
        }
        finally
        {
            IsSigningIn = false;
            _signIn.Dispose();
            _signIn = null;
        }
    }

    /// <summary>Clears the sync tokens; the main window runs a full sync when the dialog closes.</summary>
    public void ResyncAll()
    {
        if (_google is null) return;
        _google.ResetSync();
        AccountsChanged = true;
        GoogleStatus = L.T("settings.resync_scheduled");
    }

    [RelayCommand]
    private void CancelSignIn() => _signIn?.Cancel();

    /// <summary>What disconnecting the account takes away from this PC (shown before the person confirms).</summary>
    public GoogleSyncService.AccountDisconnectInfo DescribeAccount(string email) => _google?.DescribeAccount(email) ?? new(0, 0, 0);

    [RelayCommand]
    private async Task RemoveGoogleAccount(string? email)
    {
        if (_google is null || email is null) return;
        GoogleStatus = L.T("settings.disconnecting", email);
        var revoked = await _google.RemoveAccountAsync(email, CancellationToken.None);
        GoogleAccounts.Remove(email);
        AccountsChanged = true;
        GoogleStatus = revoked
            ? L.T("settings.disconnected_revoked", email)
            : L.T("settings.disconnected_not_revoked", email);
    }

    public ObservableCollection<SoundOption> Sounds { get; } = [];

    [ObservableProperty] public partial bool NotificationsEnabled { get; set; }
    [ObservableProperty] public partial int ReminderVolumePercent { get; set; }
    [ObservableProperty] public partial SoundOption DefaultSound { get; set; }

    /// <summary>The sound of the alarms (apart from the one of the popups).</summary>
    [ObservableProperty] public partial SoundOption AlarmSound { get; set; }

    /// <summary>How many minutes an alarm rings (1 to 10).</summary>
    [ObservableProperty] public partial int AlarmDurationMinutes { get; set; }

    public int MinAlarmMinutes => AppSettings.MinAlarmMinutes;
    public int MaxAlarmMinutes => AppSettings.MaxAlarmMinutes;

    /// <summary>"2 minutes", next to the slider.</summary>
    public string AlarmDurationLabel => L.N("settings.alarm_minutes", AlarmDurationMinutes);

    partial void OnAlarmDurationMinutesChanged(int value) => OnPropertyChanged(nameof(AlarmDurationLabel));

    /// <summary>The lengths a snooze can have ("10 min"): the default one is chosen here, the others in the window of the alarm.</summary>
    public IReadOnlyList<ChoiceOption<int>> SnoozeOptions { get; } = AppSettings.SnoozeChoices.Select(m => new ChoiceOption<int>(m, L.T("snooze.choice", m))).ToList();

    /// <summary>How long "Snooze" puts a reminder off by default.</summary>
    [ObservableProperty] public partial ChoiceOption<int> SnoozeOption { get; set; }

    /// <summary>The entry of the list for a sound of the settings; no sound (null, a hand-edited file) is shown as "(none)" and kept as it is until another is chosen.</summary>
    private SoundOption SoundFor(string? path)
    {
        if (path is not null) return Sounds.FirstOrDefault(o => o.Path == path) ?? AddCustomSound(path);
        if (Sounds.FirstOrDefault(o => o.Path is null) is { } none) return none;
        none = new SoundOption(L.T("settings.none"), null);
        Sounds.Insert(0, none);
        return none;
    }

    public SoundOption AddCustomSound(string path)
    {
        var existing = Sounds.FirstOrDefault(o => o.Path == path);
        if (existing is not null) return existing;
        var option = new SoundOption(L.T("sound.file", Path.GetFileName(path)), path);
        Sounds.Add(option);
        return option;
    }

    [RelayCommand]
    private void PreviewDefaultSound() => _sound?.Play(DefaultSound.Path, ReminderVolumePercent);

    [RelayCommand]
    private void PreviewAlarmSound() => _sound?.Play(AlarmSound.Path, ReminderVolumePercent);

    public void StopSound() => _sound?.Stop();

    public static string NoFallback => L.T("settings.none");
    public static TimeZoneOption NoSecondaryZone { get; } = new("", L.T("settings.no_secondary_zone"));

    public IReadOnlyList<LanguageOption> LanguageOptions { get; }
    [ObservableProperty] public partial LanguageOption SelectedLanguage { get; set; }

    public IReadOnlyList<WeekdayOption> Weekdays { get; }
    public IReadOnlyList<TimeZoneOption> TimeZones { get; }
    public IReadOnlyList<TimeZoneOption> SecondaryTimeZones { get; }
    public ObservableCollection<string> Models { get; } = [];
    public IReadOnlyList<int> Hours { get; } = Enumerable.Range(0, 25).ToList();
    public IReadOnlyList<int> SnapOptions { get; } = [5, 10, 15, 30, 60];

    [ObservableProperty] public partial int DayStartHour { get; set; }
    [ObservableProperty] public partial int DayEndHour { get; set; }
    [ObservableProperty] public partial bool HideOutsideHours { get; set; }
    [ObservableProperty] public partial bool ShowWeekNumbers { get; set; }
    [ObservableProperty] public partial bool Use24HourClock { get; set; }
    [ObservableProperty] public partial int ThemeIndex { get; set; }

    /// <summary>The fonts the text of the app can be set in: the ones that come with it, then those of the system.</summary>
    public IReadOnlyList<string> FontChoices { get; }

    [ObservableProperty] public partial string SelectedFont { get; set; } = AppFonts.DefaultName;
    [ObservableProperty] public partial bool DimPastEvents { get; set; }
    [ObservableProperty] public partial bool DefaultGuestsCanModify { get; set; }
    [ObservableProperty] public partial bool DefaultGuestsCanInvite { get; set; }
    [ObservableProperty] public partial bool DefaultGuestsCanSeeList { get; set; }
    public IReadOnlyList<ChoiceOption<EventVisibility>> VisibilityChoices { get; } =
        [new(EventVisibility.Public, L.T("visibility.public")), new(EventVisibility.Private, L.T("visibility.private"))];

    public IReadOnlyList<ChoiceOption<EventAvailability>> AvailabilityChoices { get; } =
        [new(EventAvailability.Busy, L.T("availability.busy")), new(EventAvailability.Free, L.T("availability.free"))];

    [ObservableProperty] public partial ChoiceOption<EventVisibility> DefaultVisibility { get; set; }
    [ObservableProperty] public partial ChoiceOption<EventAvailability> DefaultAvailability { get; set; }
    [ObservableProperty] public partial int DefaultEventMinutes { get; set; }
    [ObservableProperty] public partial int SnapMinutes { get; set; }
    [ObservableProperty] public partial WeekdayOption FirstDayOfWeek { get; set; }
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSecondaryZone), nameof(SecondaryLabelHint), nameof(SecondaryLabelPlaceholder))]
    public partial TimeZoneOption SecondaryTimeZone { get; set; }

    /// <summary>What the user typed as the name of the second column (up to <see cref="SecondZones.MaxLabel"/> characters).</summary>
    [ObservableProperty] public partial string SecondaryTimeZoneLabel { get; set; }

    public bool HasSecondaryZone => !string.IsNullOrEmpty(SecondaryTimeZone.Id);

    /// <summary>The name the column has when the box is left empty.</summary>
    public string SecondaryLabelPlaceholder => HasSecondaryZone ? SecondZones.DefaultLabel(SecondaryTimeZone.Id) : "";

    public string SecondaryLabelHint => L.T("settings.second_zone_label_hint", SecondZones.MaxLabel, SecondaryLabelPlaceholder);

    // Only the length is cut while typing: trimming would eat the space between two words.
    partial void OnSecondaryTimeZoneLabelChanged(string value)
    {
        var cut = string.Concat(value.EnumerateRunes().Take(SecondZones.MaxLabel).Select(r => r.ToString()));
        if (cut.Length < value.Length) SecondaryTimeZoneLabel = cut;
    }
    [ObservableProperty] public partial string OllamaUrl { get; set; }
    [ObservableProperty] public partial string? OllamaModel { get; set; }
    [ObservableProperty] public partial string OllamaFallbackModel { get; set; }
    [ObservableProperty] public partial string OllamaStatus { get; set; } = "";
    [ObservableProperty] public partial string Error { get; set; } = "";

    private TimeZoneOption? FindZone(string id) => TimeZones.FirstOrDefault(z => z.Id == id);

    [RelayCommand]
    private async Task RefreshModelsAsync()
    {
        OllamaStatus = L.T("settings.ollama_connecting");
        try
        {
            var found = await new OllamaClient(OllamaUrl).ListModelsAsync();
            var model = OllamaModel;
            var fallback = OllamaFallbackModel;
            Models.Clear();
            foreach (var m in found) Models.Add(m);
            Models.Add(NoFallback);
            OllamaModel = model is not null && Models.Contains(model) ? model : found.FirstOrDefault();
            OllamaFallbackModel = Models.Contains(fallback) ? fallback : NoFallback;
            OllamaStatus = L.N("settings.ollama_connected", found.Count);
        }
        catch (Exception ex) when (ex is System.Net.Http.HttpRequestException or TaskCanceledException or UriFormatException or System.Text.Json.JsonException)
        {
            OllamaStatus = L.T("settings.ollama_unreachable", ex.Message);
        }
    }

    // The start with Windows (issue #31) is not in the settings file: it is read from Windows and written there when the settings are saved.
    private readonly IAutoStart? _autoStart;
    private AutoStartState? _autoStartState;

    /// <summary>False when there is no start with Windows to speak of: the option is not shown.</summary>
    public bool ShowAutoStart => _autoStart is not null;

    [ObservableProperty] public partial bool StartWithWindows { get; set; }

    /// <summary>False until Windows has told the state, and when the app cannot change it.</summary>
    [ObservableProperty] public partial bool CanChangeAutoStart { get; set; }

    [ObservableProperty] public partial string AutoStartHint { get; set; } = "";

    /// <summary>True when the person asked for something different from what Windows does now.</summary>
    public bool AutoStartChanged => CanChangeAutoStart && _autoStartState is { } state && StartWithWindows != state.IsOn();

    public async Task LoadAutoStartAsync()
    {
        if (_autoStart is null) return;
        var state = await _autoStart.GetStateAsync();
        _autoStartState = state;
        StartWithWindows = state.IsOn();
        CanChangeAutoStart = state is AutoStartState.Disabled or AutoStartState.Enabled;
        AutoStartHint = L.T(state switch
        {
            AutoStartState.BlockedByUser => "autostart.blocked_user",
            AutoStartState.BlockedByPolicy => "autostart.blocked_policy",
            AutoStartState.EnabledByPolicy => "autostart.enabled_policy",
            AutoStartState.Unavailable => "autostart.unavailable",
            _ => "settings.autostart_hint",
        });
    }

    /// <summary>Tells Windows the choice, if it changed; false when Windows did not do what was asked.</summary>
    public async Task<bool> ApplyAutoStartAsync()
    {
        if (!AutoStartChanged) return true;
        var wanted = StartWithWindows;
        var result = await _autoStart!.SetAsync(wanted);
        _autoStartState = result;
        return result != AutoStartState.Unavailable && result.IsOn() == wanted;
    }

    public AppSettings? TryBuild()
    {
        Error = "";
        if (DayEndHour <= DayStartHour) { Error = L.T("settings.error_day_end"); return null; }
        // Ollama is optional: without a model (not installed, or no models) the other settings must still save.

        return new AppSettings
        {
            DayStartHour = DayStartHour,
            DayEndHour = DayEndHour,
            HideOutsideHours = HideOutsideHours,
            FirstDayOfWeek = FirstDayOfWeek.Day,
            ShowWeekNumbers = ShowWeekNumbers,
            Use24HourClock = Use24HourClock,
            Language = SelectedLanguage.Code,
            Theme = ThemeIndex,
            FontFamily = SelectedFont == AppFonts.DefaultName ? null : SelectedFont,
            DimPastEvents = DimPastEvents,
            DefaultGuestsCanModify = DefaultGuestsCanModify,
            DefaultGuestsCanInvite = DefaultGuestsCanInvite,
            DefaultGuestsCanSeeList = DefaultGuestsCanSeeList,
            DefaultVisibility = DefaultVisibility.Value,
            DefaultAvailability = DefaultAvailability.Value,
            SyncIntervalMinutes = SyncIntervalOptions[Math.Clamp(SyncIntervalIndex, 0, SyncIntervalOptions.Length - 1)],
            SubscriptionIntervalMinutes = SubscriptionIntervalOptions[Math.Clamp(SubscriptionIntervalIndex, 0, SubscriptionIntervalOptions.Length - 1)],
            GoogleClientId = string.IsNullOrWhiteSpace(GoogleClientId) ? null : GoogleClientId.Trim(),
            GoogleClientSecret = string.IsNullOrWhiteSpace(GoogleClientSecret) ? null : GoogleClientSecret.Trim(),
            DefaultEventMinutes = DefaultEventMinutes,
            NotificationsEnabled = NotificationsEnabled,
            ReminderVolumePercent = ReminderVolumePercent,
            DefaultReminderSound = DefaultSound.Path,
            DefaultAlarmSound = AlarmSound.Path,
            AlarmDurationMinutes = Math.Clamp(AlarmDurationMinutes, AppSettings.MinAlarmMinutes, AppSettings.MaxAlarmMinutes),
            SnoozeMinutes = SnoozeOption?.Value ?? AppSettings.DefaultSnoozeMinutes,
            SnapMinutes = SnapMinutes,
            SecondaryTimeZoneId = string.IsNullOrEmpty(SecondaryTimeZone.Id) || SecondaryTimeZone.Id == TimeZoneInfo.Local.Id ? null : SecondaryTimeZone.Id,
            SecondaryTimeZoneLabel = SecondZones.ClampLabel(SecondaryTimeZoneLabel) is { Length: > 0 } label ? label : null,
            OllamaUrl = OllamaUrl.Trim(),
            OllamaModel = OllamaModel ?? "",
            OllamaFallbackModel = OllamaFallbackModel == NoFallback ? null : OllamaFallbackModel,
        };
    }
}
