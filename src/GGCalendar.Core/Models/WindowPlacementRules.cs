namespace GGCalendar.Core.Models;

/// <summary>How big the main window opens and where (issue #115). Pure rules, without a window.</summary>
public static class WindowPlacementRules
{
    public const double InitialWidth = 900;
    public const double InitialHeight = 720;
    public const double MinWidth = 900;
    public const double MinHeight = 500;

    /// <summary>The height of the title bar of Windows, in scaled units.</summary>
    public const double TitleBarHeight = 31;

    /// <summary>The length of title bar that must be on a screen to take the window with the mouse.</summary>
    private const double GrabWidth = 100;

    /// <summary>The invisible border of a window of Windows: a window against an edge of the screen goes this much beyond it.</summary>
    private const double Border = 8;

    /// <param name="saved">What was saved last, or null at the first start.</param>
    /// <returns>Null when no screen is known: the window then stays as it is made.</returns>
    public static WindowPlacement? Resolve(WindowPlacement? saved, IReadOnlyList<ScreenArea> screens)
    {
        var usable = screens.Where(s => s.Width > 0 && s.Height > 0 && s.Scaling > 0).ToList();
        if (usable.Count == 0) return null;
        var primary = usable.FirstOrDefault(s => s.IsPrimary);
        if (primary.Width == 0) primary = usable[0];
        if (saved is null || !double.IsFinite(saved.Width) || !double.IsFinite(saved.Height) || saved.Width <= 0 || saved.Height <= 0)
            return Initial(primary);
        saved = saved with { Width = Math.Max(MinWidth, saved.Width), Height = Math.Max(MinHeight, saved.Height) };

        // The screen that shows the most of the title bar.
        var holder = usable.Select(s => (Screen: s, Shown: TitleBarShown(saved, s))).MaxBy(x => x.Shown);
        if (holder.Shown > 0) return Fit(saved, holder.Screen);

        // On no screen at all: its monitor is gone. The size is kept (made smaller if needed), in the middle of the primary one.
        var touched = usable.Where(s => Overlaps(saved, s)).ToList();
        if (touched.Count == 0) return Centre(Fit(saved, primary), primary);

        // Partly visible but it cannot be taken with the mouse: as at the first start.
        return Initial(touched[0]) with { Maximized = saved.Maximized };
    }

    /// <summary>
    /// The biggest content a dialog can have on the screen, in scaled units: all the working area but the title bar, never under the minimum of
    /// the dialog.
    /// </summary>
    public static (double Width, double Height) DialogLimit(ScreenArea screen, double minWidth = 0, double minHeight = 0) => (
        Math.Max(minWidth, Math.Floor(screen.Width / screen.Scaling)),
        Math.Max(minHeight, Math.Floor(screen.Height / screen.Scaling - TitleBarHeight)));

    /// <summary>Where a dialog of this size goes: the middle of the screen; one bigger than the screen starts at its top left corner.</summary>
    /// <param name="frameWidth">
    /// The width of the window with the frame of Windows, when known: the borders at the sides are invisible and may go beyond the screen.
    /// </param>
    public static (int X, int Y) CentreDialog(double width, double height, ScreenArea screen, double? frameWidth = null)
    {
        var centred = Centre(new WindowPlacement(width, height, 0, 0), screen);
        var x = frameWidth is { } frame && Pixels(width, screen) <= screen.Width ? screen.X + (screen.Width - Pixels(frame, screen)) / 2 : centred.X;
        return (x, centred.Y);
    }

    private static WindowPlacement Initial(ScreenArea screen)
    {
        var height = Math.Clamp(Math.Floor(screen.Height / screen.Scaling - TitleBarHeight), MinHeight, InitialHeight);
        return Centre(new WindowPlacement(InitialWidth, height, 0, 0), screen);
    }

    /// <summary>In the middle of the screen, title bar included; a window bigger than the screen starts at its top left corner.</summary>
    private static WindowPlacement Centre(WindowPlacement window, ScreenArea screen) => window with
    {
        X = screen.X + Math.Max(0, (screen.Width - Pixels(window.Width, screen)) / 2),
        Y = screen.Y + Math.Max(0, (screen.Height - Pixels(window.Height + TitleBarHeight, screen)) / 2),
    };

    /// <summary>Makes the window no bigger than the screen (never under the minimum) and moves it inside.</summary>
    private static WindowPlacement Fit(WindowPlacement saved, ScreenArea screen)
    {
        var width = Math.Max(MinWidth, Math.Min(saved.Width, Math.Floor(screen.Width / screen.Scaling)));
        var height = Math.Max(MinHeight, Math.Min(saved.Height, Math.Floor(screen.Height / screen.Scaling - TitleBarHeight)));
        var border = Pixels(Border, screen);
        return saved with
        {
            Width = width,
            Height = height,
            X = Inside(saved.X, screen.X - border, screen.Right + border - Pixels(width, screen), screen.X),
            Y = Inside(saved.Y, screen.Y, screen.Bottom + border - Pixels(height + TitleBarHeight, screen), screen.Y),
        };
    }

    /// <summary><paramref name="value"/> kept between the two limits; <paramref name="start"/> when the window is longer than the screen.</summary>
    private static int Inside(int value, int min, int max, int start) => max < min ? start : Math.Clamp(value, min, max);

    /// <summary>The length of the title bar that the screen shows, in pixels; 0 when it is too little to take the window.</summary>
    private static long TitleBarShown(WindowPlacement w, ScreenArea s)
    {
        var width = Math.Min((long)w.X + Pixels(w.Width, s), s.Right) - Math.Max(w.X, s.X);
        var height = Math.Min((long)w.Y + Pixels(TitleBarHeight, s), s.Bottom) - Math.Max(w.Y, s.Y);
        return width >= Pixels(GrabWidth, s) && height >= Pixels(TitleBarHeight, s) / 2 ? width : 0;
    }

    private static bool Overlaps(WindowPlacement w, ScreenArea s) =>
        w.X < s.Right && (long)w.X + Pixels(w.Width, s) > s.X && w.Y < s.Bottom && (long)w.Y + Pixels(w.Height + TitleBarHeight, s) > s.Y;

    private static int Pixels(double units, ScreenArea screen) => (int)Math.Round(Math.Min(units, 100_000) * screen.Scaling);
}
