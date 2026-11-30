using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Styling;
using GGCalendar.Core.Models;
using GGCalendar.Core.Localization;
using GGCalendar.App.Services;

namespace GGCalendar.App.Controls;

/// <summary>Strip above the hour grid showing all-day events of the week.</summary>
public sealed class AllDayStrip : Control
{
    private const double RowHeight = 22;
    private const double RowGap = 2;

    public static readonly StyledProperty<DateTime> WeekStartProperty =
        AvaloniaProperty.Register<AllDayStrip, DateTime>(nameof(WeekStart), DateTime.Today);

    public static readonly StyledProperty<IReadOnlyList<CalendarEvent>?> EventsProperty =
        AvaloniaProperty.Register<AllDayStrip, IReadOnlyList<CalendarEvent>?>(nameof(Events));

    public static readonly StyledProperty<IReadOnlyDictionary<string, string>?> CalendarColorsProperty =
        AvaloniaProperty.Register<AllDayStrip, IReadOnlyDictionary<string, string>?>(nameof(CalendarColors));

    public static readonly StyledProperty<int> DayCountProperty =
        AvaloniaProperty.Register<AllDayStrip, int>(nameof(DayCount), 7);

    /// <summary>Width of the area of the hours of the grid below (see <see cref="GutterProperty"/>).</summary>
    public static readonly StyledProperty<double> GutterProperty =
        AvaloniaProperty.Register<AllDayStrip, double>(nameof(Gutter), WeekGrid.BaseGutter);

    /// <summary>The titles of the events are not written (incognito mode, issue #119).</summary>
    public static readonly StyledProperty<bool> HideTitlesProperty =
        AvaloniaProperty.Register<AllDayStrip, bool>(nameof(HideTitles));

    public static readonly StyledProperty<bool> DimPastProperty =
        AvaloniaProperty.Register<AllDayStrip, bool>(nameof(DimPast), true);

    private readonly List<(Rect Rect, CalendarEvent Event)> _hits = [];
    private List<(CalendarEvent Ev, int FirstDay, int LastDay, int Row)> _layout = [];

    static AllDayStrip()
    {
        AffectsRender<AllDayStrip>(HideTitlesProperty, WeekStartProperty, EventsProperty, CalendarColorsProperty, DayCountProperty, DimPastProperty, GutterProperty);
    }

    public bool HideTitles { get => GetValue(HideTitlesProperty); set => SetValue(HideTitlesProperty, value); }
    public bool DimPast { get => GetValue(DimPastProperty); set => SetValue(DimPastProperty, value); }
    public double Gutter { get => GetValue(GutterProperty); set => SetValue(GutterProperty, value); }

    public DateTime WeekStart { get => GetValue(WeekStartProperty); set => SetValue(WeekStartProperty, value); }
    public IReadOnlyList<CalendarEvent>? Events { get => GetValue(EventsProperty); set => SetValue(EventsProperty, value); }
    public IReadOnlyDictionary<string, string>? CalendarColors { get => GetValue(CalendarColorsProperty); set => SetValue(CalendarColorsProperty, value); }
    public int DayCount { get => GetValue(DayCountProperty); set => SetValue(DayCountProperty, value); }

    private EventKey? _selection;

    /// <summary>The event drawn as selected.</summary>
    public EventKey? Selection
    {
        get => _selection;
        set
        {
            if (_selection == value) return;
            _selection = value;
            InvalidateVisual();
        }
    }

    /// <summary>The events the strip draws.</summary>
    public IEnumerable<CalendarEvent> DrawnEvents() => _layout.Select(l => l.Ev);

    /// <summary>The block of an event as drawn last, or null.</summary>
    public Rect? RectOf(EventKey key)
    {
        foreach (var (rect, ev) in _hits)
            if (EventKey.Of(ev) == key) return rect;
        return null;
    }

    public event Action<CalendarEvent>? EventOpened;

    /// <summary>Raised on a single click on an event, with its block (shows its details beside it).</summary>
    public event Action<CalendarEvent, Rect>? EventClicked;

    /// <summary>The mouse rests on an event (or leaves it: null); the window opens the card of the event after a short delay (issue #91).</summary>
    public event Action<CalendarEvent?, Rect>? EventHovered;

    private (string Id, DateTime Start)? _hovered;

    private void Hover(CalendarEvent? ev, Rect rect)
    {
        (string, DateTime)? key = ev is null ? null : (ev.Id, ev.Start);
        if (key == _hovered) return;
        _hovered = key;
        EventHovered?.Invoke(ev, rect);
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        Hover(null, default);
    }
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var p = e.GetPosition(this);
        for (var i = _hits.Count - 1; i >= 0; i--)
        {
            if (!_hits[i].Rect.Contains(p)) continue;
            Hover(_hits[i].Event, _hits[i].Rect);
            return;
        }

        Hover(null, default);
    }
    public event Action<DateTime>? DayDoubleClicked;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == WeekStartProperty || change.Property == EventsProperty || change.Property == DayCountProperty)
        {
            BuildLayout();
            var rows = _layout.Count == 0 ? 0 : _layout.Max(l => l.Row) + 1;
            Height = rows == 0 ? 6 : rows * (RowHeight + RowGap) + 6;
        }
    }

    private void BuildLayout()
    {
        var days = Math.Max(1, DayCount);
        var weekEnd = WeekStart.Date.AddDays(days);
        var rowEnds = new List<int>();
        _layout = [];

        foreach (var ev in (Events ?? []).Where(e => e.IsAllDay && e.Start < weekEnd && e.End > WeekStart.Date)
                     .OrderBy(e => e.Start).ThenByDescending(e => e.End))
        {
            var first = Math.Max(0, (int)(ev.Start.Date - WeekStart.Date).TotalDays);
            var last = Math.Min(days - 1, (int)(ev.End.Date - WeekStart.Date).TotalDays - 1);
            if (last < first) last = first;
            var row = rowEnds.FindIndex(end => end < first);
            if (row < 0) { rowEnds.Add(last); row = rowEnds.Count - 1; }
            else rowEnds[row] = last;
            _layout.Add((ev, first, last, row));
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (e.ClickCount != 1 || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        var p = e.GetPosition(this);
        for (var i = _hits.Count - 1; i >= 0; i--)
        {
            if (!_hits[i].Rect.Contains(p)) continue;
            Hover(null, default);
            EventClicked?.Invoke(_hits[i].Event, _hits[i].Rect);
            return;
        }
    }

    protected override void OnDoubleTapped(TappedEventArgs e)
    {
        base.OnDoubleTapped(e);
        var p = e.GetPosition(this);
        if (p.X < Gutter) return;

        for (var i = _hits.Count - 1; i >= 0; i--)
        {
            if (_hits[i].Rect.Contains(p))
            {
                EventOpened?.Invoke(_hits[i].Event);
                return;
            }
        }

        var colW = (Bounds.Width - Gutter) / Math.Max(1, DayCount);
        var day = (int)Math.Clamp(Math.Floor((p.X - Gutter) / colW), 0, DayCount - 1);
        DayDoubleClicked?.Invoke(WeekStart.Date.AddDays(day));
    }

    public override void Render(DrawingContext context)
    {
        var dark = ActualThemeVariant == ThemeVariant.Dark;
        var line = dark ? Color.Parse("#3C4043") : Color.Parse("#DADCE0");
        var linePen = new Pen(new SolidColorBrush(line), 1);
        var days = Math.Max(1, DayCount);
        var colW = (Bounds.Width - Gutter) / days;

        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
        for (var d = 0; d <= days; d++)
        {
            var x = Math.Round(Gutter + d * colW) + 0.5;
            context.DrawLine(linePen, new Point(x, 0), new Point(x, Bounds.Height));
        }

        context.DrawLine(linePen, new Point(0, Bounds.Height - 0.5), new Point(Bounds.Width, Bounds.Height - 0.5));

        _hits.Clear();
        foreach (var (ev, first, last, row) in _layout)
        {
            var rect = new Rect(Gutter + first * colW + 2, 2 + row * (RowHeight + RowGap),
                (last - first + 1) * colW - 5, RowHeight);
            _hits.Add((rect, ev));
            var hex = ev.ColorHex ?? (CalendarColors is not null && CalendarColors.TryGetValue(ev.CalendarId, out var c) ? c : "#1A73E8");
            using var fade = context.PushOpacity(DimPast && ev.End <= DateTime.Now ? 0.5 : 1.0);
            var pen = EventKey.Of(ev) == _selection ? new Pen(dark ? Brushes.White : Brushes.Black, 2.5) : null;
            context.DrawRectangle(new SolidColorBrush(Color.Parse(hex)), pen, rect, 5, 5);
            if (HideTitles) continue;
            using (context.PushClip(rect.Deflate(new Thickness(6, 0))))
            {
                var text = new FormattedText(string.IsNullOrEmpty(ev.Title) ? L.T("common.untitled") : ev.Title,
                    L.Culture, FlowDirection.LeftToRight,
                    new Typeface(AppFonts.Current, FontStyle.Normal, FontWeight.SemiBold), 12, Brushes.White);
                context.DrawText(text, new Point(rect.X + 6, rect.Y + (RowHeight - text.Height) / 2));
            }
        }
    }
}
