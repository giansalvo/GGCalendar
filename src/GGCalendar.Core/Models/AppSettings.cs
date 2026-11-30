namespace GGCalendar.Core.Models;

public sealed class AppSettings
{
    /// <summary>
    /// Version of what the sync stores. 1: alarms come from Google (<see cref="EventReminder.AlarmProperty"/>), so the
    /// first start after the update downloads everything again once.
    /// 2: the attachments of the events come from Google, same.
    /// </summary>
    public int SyncSchema { get; set; }

    /// <summary>The version of the app that showed the splash screen last; another version (or none) shows it again.</summary>
    public string? SplashVersion { get; set; }

    /// <summary>True once the person has been told that closing the window keeps GGCalendar running in the tray (issue #30); the message is shown only the first time.</summary>
    public bool TrayNoticeShown { get; set; }

    /// <summary>True once the person has chosen whether GGCalendar starts with Windows (issue #31), in the setup, in the app or in the settings. The choice itself is in Windows, not here.</summary>
    public bool AutoStartAsked { get; set; }

    /// <summary>The size and position of the main window the last time (issue #115); null: first start, or settings of an older version.</summary>
    public WindowPlacement? MainWindowPlacement { get; set; }

    /// <summary>
    /// Incognito mode (issue #119): the views hide the titles and the card of the events, and no reminder or alarm shows. Not in the
    /// window of the settings: only its button and Ctrl+H change it.
    /// </summary>
    public bool Incognito { get; set; }

    /// <summary>
    /// The accounts whose calendars are folded away in the list at the left, by the name of the account. It is the choice made with the
    /// incognito mode off: while that is on every group shows folded and this does not change.
    /// </summary>
    public List<string> FoldedAccounts { get; set; } = [];

    public int DayStartHour { get; set; } = 7;
    public int DayEndHour { get; set; } = 22;
    public bool HideOutsideHours { get; set; }
    public DayOfWeek FirstDayOfWeek { get; set; } = DayOfWeek.Monday;
    public bool ShowWeekNumbers { get; set; } = true;
    public bool ShowWeekends { get; set; } = true;

    /// <summary>0 sistema, 1 chiaro, 2 scuro.</summary>
    public int Theme { get; set; }

    /// <summary>
    /// Name of the font of the text of the app: one of the fonts that come with it (Inter, Roboto, Plus Jakarta Sans) or a font of the
    /// system. Null or empty: the default one (Inter). A name that is not found falls back to the default.
    /// </summary>
    public string? FontFamily { get; set; }

    public const int DefaultHoverDetailsDelayMs = 100;
    public const int DefaultHoverDetailsCloseDelayMs = 100;
    private const int MaxHoverDelayMs = 5000;

    /// <summary>
    /// Milliseconds the mouse rests on an event before the card with its details opens (issue #91). Only in the settings file: a missing
    /// key means the default (100); 0 or less switches the hover off, so the card opens only with a click.
    /// </summary>
    public int HoverDetailsDelayMs { get; set; } = DefaultHoverDetailsDelayMs;

    /// <summary>Milliseconds the card stays after the mouse left both the event and the card. Only in the settings file; the default is 100.</summary>
    public int HoverDetailsCloseDelayMs { get; set; } = DefaultHoverDetailsCloseDelayMs;

    /// <summary><see cref="HoverDetailsDelayMs"/> as a time, kept below 5 seconds; zero when the hover is off.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public TimeSpan HoverDetailsDelay => TimeSpan.FromMilliseconds(Math.Clamp(HoverDetailsDelayMs, 0, MaxHoverDelayMs));

    /// <summary><see cref="HoverDetailsCloseDelayMs"/> as a time, between 0 and 5 seconds.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public TimeSpan HoverDetailsCloseDelay => TimeSpan.FromMilliseconds(Math.Clamp(HoverDetailsCloseDelayMs, 0, MaxHoverDelayMs));

    public bool DimPastEvents { get; set; } = true;
    public bool DefaultGuestsCanModify { get; set; }
    public bool DefaultGuestsCanInvite { get; set; }
    public bool DefaultGuestsCanSeeList { get; set; } = true;

    /// <summary>Visibility of the events created in the app (issue #89). A missing key (old settings file) means private; "Default" is not a choice.</summary>
    public EventVisibility DefaultVisibility { get; set; } = EventVisibility.Private;

    /// <summary>Status (busy/free) of the events created in the app (issue #89). A missing key means busy.</summary>
    public EventAvailability DefaultAvailability { get; set; } = EventAvailability.Busy;

    /// <summary>Optional override of the embedded Google OAuth client (advanced).</summary>
    public string? GoogleClientId { get; set; }
    public string? GoogleClientSecret { get; set; }
    /// <summary>The intervals of the automatic sync the person can choose, in minutes, from the shortest; 0 = never (issue #113).</summary>
    public static readonly IReadOnlyList<int> SyncIntervalChoices = [0, 15, 30, 60, 120];

    /// <summary>The intervals of the refresh of the public calendars the person can choose, in minutes, from the shortest; 0 = only by hand.</summary>
    public static readonly IReadOnlyList<int> SubscriptionIntervalChoices = [0, 30, 60, 120, 360, 720, 1440];

    public const int DefaultSyncIntervalMinutes = 15;
    public const int DefaultSubscriptionIntervalMinutes = 60;

    private int _syncIntervalMinutes = DefaultSyncIntervalMinutes;
    private int _subscriptionIntervalMinutes = DefaultSubscriptionIntervalMinutes;

    /// <summary>
    /// Intervallo di sincronizzazione automatica in minuti; 0 = mai. A value that is not a choice (saved by an older version, or written
    /// by hand) becomes the next longer choice, or the longest one.
    /// </summary>
    public int SyncIntervalMinutes
    {
        get => _syncIntervalMinutes;
        set => _syncIntervalMinutes = ToChoice(value, SyncIntervalChoices);
    }

    /// <summary>How often the public calendars (by address) are downloaded again, in minutes; 0 = only by hand. Kept to a choice like <see cref="SyncIntervalMinutes"/>.</summary>
    public int SubscriptionIntervalMinutes
    {
        get => _subscriptionIntervalMinutes;
        set => _subscriptionIntervalMinutes = ToChoice(value, SubscriptionIntervalChoices);
    }

    private static int ToChoice(int minutes, IReadOnlyList<int> choices) =>
        minutes <= 0 ? 0 : choices.FirstOrDefault(c => c >= minutes, choices[^1]);

    /// <summary>Calendars the search looks in: 0 = the ones shown, 1 = all, 2 = the ones in <see cref="SearchCalendarIds"/>.</summary>
    public int SearchScope { get; set; }

    public List<string> SearchCalendarIds { get; set; } = [];

    /// <summary>0 giorno, 1 settimana, 2 mese, 3 anno, 4 programma, 5 sei giorni.</summary>
    public int DefaultView { get; set; } = 1;
    public bool Use24HourClock { get; set; } = true;

    /// <summary>"system" (the language of Windows, read when the app starts) or a language code ("it", "en", "de", "es", "fr").</summary>
    public string Language { get; set; } = "system";
    public int DefaultEventMinutes { get; set; } = 60;
    public int SnapMinutes { get; set; } = 15;
    /// <summary>Second time zone of the time grids (a system zone id), or null for none.</summary>
    public string? SecondaryTimeZoneId { get; set; }

    /// <summary>Name of the column of the second time zone (up to 6 characters); null or empty: the name of its city.</summary>
    public string? SecondaryTimeZoneLabel { get; set; }
    public bool NotificationsEnabled { get; set; } = true;
    public string? DefaultReminderSound { get; set; } = @"C:\Windows\Media\Windows Notify Calendar.wav";

    /// <summary>The sound of the alarms, apart from the one of the popups (issue #32): an alarm rings in a loop for minutes.</summary>
    public string? DefaultAlarmSound { get; set; } = @"C:\Windows\Media\Alarm01.wav";

    public const int MinAlarmMinutes = 1;
    public const int MaxAlarmMinutes = 10;

    /// <summary>How long an alarm rings, if nobody turns it off or puts it off (1 to 10 minutes).</summary>
    public int AlarmDurationMinutes { get; set; } = 2;

    /// <summary><see cref="AlarmDurationMinutes"/> kept in its limits, as a time.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public TimeSpan AlarmDuration => TimeSpan.FromMinutes(Math.Clamp(AlarmDurationMinutes, MinAlarmMinutes, MaxAlarmMinutes));

    /// <summary>The lengths of a snooze the person can choose (as on Android), in minutes.</summary>
    public static readonly IReadOnlyList<int> SnoozeChoices = [5, 10, 15, 30, 60];

    public const int DefaultSnoozeMinutes = 10;

    /// <summary>How long "Snooze" puts a reminder off when the person does not choose another length (issue #48).</summary>
    public int SnoozeMinutes { get; set; } = DefaultSnoozeMinutes;

    /// <summary><see cref="SnoozeMinutes"/> if it is one of the choices, else the default (a hand-edited file).</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public int SnoozeLength => SnoozeChoices.Contains(SnoozeMinutes) ? SnoozeMinutes : DefaultSnoozeMinutes;

    public int ReminderVolumePercent { get; set; } = 80;
    public string OllamaUrl { get; set; } = "http://localhost:11434";
    public string OllamaModel { get; set; } = "qwen3.6:latest";
    public string? OllamaFallbackModel { get; set; } = "gemma4:latest";
}
