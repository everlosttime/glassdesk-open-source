using System.Diagnostics;
using GlassDesk.Platform.Displays;
using GlassDesk.Platform.Interop;

namespace GlassDesk.Platform.Shell;

public static class WindowCoverage
{
    // Share one snapshot across panels and keep enumeration out of most animation frames.
    private static readonly TimeSpan SnapshotInterval = TimeSpan.FromMilliseconds(50);
    private static readonly object SnapshotLock = new();
    private static List<PixelRect> _windowBounds = [];
    private static long _lastSnapshot;

    public static bool IsCovered(PixelRect target)
    {
        if (target.Width <= 0 || target.Height <= 0) return false;

        foreach (var bounds in GetSnapshot())
        {
            if (bounds.X < (long)target.X + target.Width && bounds.Right > target.X
                && bounds.Y < (long)target.Y + target.Height && bounds.Bottom > target.Y)
                return true;
        }

        return false;
    }

    private static List<PixelRect> GetSnapshot()
    {
        lock (SnapshotLock)
        {
            if (_lastSnapshot != 0 && Stopwatch.GetElapsedTime(_lastSnapshot) < SnapshotInterval)
                return _windowBounds;

            var windows = new List<PixelRect>();
            User32.EnumWindows((hwnd, _) =>
            {
                if (GetWindowBounds(hwnd) is { } bounds) windows.Add(bounds);
                return 1;
            }, 0);
            _windowBounds = windows;
            _lastSnapshot = Stopwatch.GetTimestamp();
            return windows;
        }
    }

    private static PixelRect? GetWindowBounds(nint hwnd)
    {
        if (!User32.IsWindowVisible(hwnd) || User32.IsIconic(hwnd)
            || User32.GetWindowThreadProcessId(hwnd, out var processId) == 0 || processId == Environment.ProcessId)
            return null;

        Span<char> className = stackalloc char[64];
        var length = User32.GetClassName(hwnd, className);
        var name = className[..length];
        if (name.IsEmpty || name is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" || DwmApi.IsCloaked(hwnd))
            return null;

        var extendedStyle = User32.GetWindowLong(hwnd, User32.GwlExStyle);
        if (WindowVisibility.IsTransparentOverlay(hwnd, name, extendedStyle) || CaptureOverlayWindow.IsMatch(hwnd, name))
            return null;

        if (!DwmApi.TryGetExtendedFrameBounds(hwnd, out var rect) && !Display32.GetWindowRect(hwnd, out rect))
            return null;
        return rect.Width > 0 && rect.Height > 0 ? new(rect.Left, rect.Top, rect.Width, rect.Height) : null;
    }
}
