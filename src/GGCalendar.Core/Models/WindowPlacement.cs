namespace GGCalendar.Core.Models;

/// <summary>
/// Where the main window was (issue #115): the size of its content in scaled units, the position of its top left corner in screen pixels,
/// and whether it was maximized (the size and the position are then the ones it goes back to).
/// </summary>
public sealed record WindowPlacement(double Width, double Height, int X, int Y, bool Maximized = false);

/// <summary>The part of a screen the windows can use (without the taskbar), in screen pixels, and the scale of that screen.</summary>
public readonly record struct ScreenArea(int X, int Y, int Width, int Height, double Scaling = 1, bool IsPrimary = false)
{
    public int Right => X + Width;
    public int Bottom => Y + Height;
}
