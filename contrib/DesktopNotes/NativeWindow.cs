using System;
using System.Runtime.InteropServices;

namespace GlassDesk.DesktopNotes;

internal static class NativeWindow
{
    private const uint NoSizeNoZOrderNoActivate = 0x0015;

    private const uint NoSizeNoMoveNoActivate = 0x0013;
    private static readonly IntPtr Topmost = new(-1);
    private static readonly IntPtr NotTopmost = new(-2);

    internal static void RaiseIfInactive(IntPtr window, bool keepOnTop)
    {
        if (GetForegroundWindow() == window) return;

        // Raising through the topmost group leaves the note at the front of the normal window stack.
        if (SetWindowPos(window, Topmost, 0, 0, 0, 0, NoSizeNoMoveNoActivate) && !keepOnTop)
            SetWindowPos(window, NotTopmost, 0, 0, 0, 0, NoSizeNoMoveNoActivate);
    }

    internal static void Place(IntPtr window, int left, int top)
    {
        if (!GetWindowRect(window, out var bounds)) return;
        if (!TryGetWorkArea(left, top, out var work)) return;
        var maximumLeft = Math.Max(work.Left, work.Right - (bounds.Right - bounds.Left));
        var maximumTop = Math.Max(work.Top, work.Bottom - (bounds.Bottom - bounds.Top));
        SetWindowPos(window, IntPtr.Zero, Math.Max(work.Left, Math.Min(left, maximumLeft)),
            Math.Max(work.Top, Math.Min(top, maximumTop)), 0, 0, NoSizeNoZOrderNoActivate);
    }

    internal static bool TryGetWorkArea(int x, int y, out Rectangle work)
    {
        var monitor = MonitorFromPoint(new Point(x, y), 2);
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        var found = monitor != IntPtr.Zero && GetMonitorInfo(monitor, ref info);
        work = info.Work;
        return found;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct Rectangle
    {
        internal int Left;
        internal int Top;
        internal int Right;
        internal int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Point(int x, int y)
    {
        internal int X = x;
        internal int Y = y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        internal int Size;
        internal Rectangle Bounds;
        internal Rectangle Work;
        internal uint Flags;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(Point point, uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetWindowRect(IntPtr window, out Rectangle bounds);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
}
