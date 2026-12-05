using System;

namespace GlassDesk.DesktopNotes;

internal readonly struct MorphBounds(double left, double top, double width, double height)
{
    internal double Left { get; } = left;
    internal double Top { get; } = top;
    internal double Width { get; } = width;
    internal double Height { get; } = height;
    internal double Right => Left + Width;
    internal double Bottom => Top + Height;
}

internal static class AppearanceMorph
{
    internal static MorphBounds Place(MorphBounds anchor, MorphBounds work, double width, double height, double margin)
    {
        width = Math.Min(width, Math.Max(1, work.Width - 2 * margin));
        height = Math.Min(height, Math.Max(1, work.Height - 2 * margin));
        var left = Math.Max(work.Left + margin, Math.Min(anchor.Right - width, work.Right - margin - width));
        var top = Math.Max(work.Top + margin, Math.Min(anchor.Top, work.Bottom - margin - height));
        return new MorphBounds(left, top, width, height);
    }

    internal static double Progress(double time)
    {
        if (time <= 0) return 0;
        if (time >= 1) return 1;
        return CriticalResponse(time) / CriticalResponse(1);
    }

    internal static double Mix(double start, double target, double progress) => start + (target - start) * progress;

    private static double CriticalResponse(double time)
    {
        var impulseTime = 8.2 * time;
        return 1 - (1 + impulseTime) * Math.Exp(-impulseTime);
    }
}
