using System;
using System.Runtime.InteropServices;
using Avalonia.Controls;
using GGCalendar.Core.Models;

namespace GGCalendar.App.Services;

/// <summary>
/// Tells Windows, while the main window is hidden, the size and position it has when it is not maximized (issue #115): it then appears right at
/// once, instead of appearing as Windows remembers it and changing before the eyes.
/// </summary>
internal static class NativePlacement
{
    /// <param name="scale">The scale of the screen the window goes on.</param>
    /// <returns>False without a window of Windows (the tests without a screen) or if Windows refuses.</returns>
    public static bool TrySetNormalBounds(Window window, WindowPlacement placement, double scale)
    {
        if (!OperatingSystem.IsWindows() || window.TryGetPlatformHandle() is not { HandleDescriptor: "HWND" } platform) return false;
        var handle = platform.Handle;

        // From the size of the content to the one of the window with its frame, at the scale of that screen.
        var frame = new Rect { Right = (int)Math.Round(placement.Width * scale), Bottom = (int)Math.Round(placement.Height * scale) };
        if (!AdjustWindowRectExForDpi(ref frame, GetWindowLong(handle, Style), false, GetWindowLong(handle, ExtendedStyle), (uint)Math.Round(scale * 96)))
            return false;
        var bounds = new Rect
        {
            Left = placement.X,
            Top = placement.Y,
            Right = placement.X + frame.Right - frame.Left,
            Bottom = placement.Y + frame.Bottom - frame.Top,
        };

        // Windows wants it from the corner of the working area, not of the screen: they differ with the taskbar at the top or at the left.
        var monitor = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(MonitorFromRect(ref bounds, NearestMonitor), ref monitor)) return false;
        var dx = monitor.Work.Left - monitor.Monitor.Left;
        var dy = monitor.Work.Top - monitor.Monitor.Top;

        var current = new Placement { Length = Marshal.SizeOf<Placement>() };
        if (!GetWindowPlacement(handle, ref current)) return false;
        current.Flags = 0;
        current.ShowCommand = Hide; // it stays hidden: the app shows it just after
        current.Normal = new Rect { Left = bounds.Left - dx, Top = bounds.Top - dy, Right = bounds.Right - dx, Bottom = bounds.Bottom - dy };
        return SetWindowPlacement(handle, ref current);
    }

    private const int Style = -16;
    private const int ExtendedStyle = -20;
    private const int Hide = 0;
    private const uint NearestMonitor = 2;

    [StructLayout(LayoutKind.Sequential)]
    private struct Point
    {
        public int X, Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Placement
    {
        public int Length, Flags, ShowCommand;
        public Point Minimized, Maximized;
        public Rect Normal;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size;
        public Rect Monitor, Work;
        public int Flags;
    }

    [DllImport("user32.dll")]
    private static extern bool GetWindowPlacement(IntPtr window, ref Placement placement);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPlacement(IntPtr window, ref Placement placement);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern uint GetWindowLong(IntPtr window, int index);

    [DllImport("user32.dll")]
    private static extern bool AdjustWindowRectExForDpi(ref Rect rect, uint style, bool menu, uint extendedStyle, uint dpi);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromRect(ref Rect rect, uint flags);

    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
}
