using System;

namespace GlassDesk.DesktopNotes;

public static class ButtonMotion
{
    public const double PressedScale = 0.96;

    internal static double SpringProgress(double time)
    {
        if (time <= 0) return 0;
        if (time >= 1) return 1;
        return DampedResponse(time) / DampedResponse(1);
    }

    private static double DampedResponse(double time)
    {
        const double damping = 4.7;
        const double frequency = 10.8;
        var phase = frequency * time;
        return 1 - Math.Exp(-damping * time) * (Math.Cos(phase) + damping / frequency * Math.Sin(phase));
    }
}
