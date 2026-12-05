using System.Windows;
using System.Windows.Media.Animation;
using GlassDesk.UI.Theming;

namespace GlassDesk.UI.Controls;

public sealed class DampedSpringEase : EasingFunctionBase
{
    private readonly double _frequency;
    private readonly double _damping;
    private readonly double _endpoint;

    public static DampedSpringEase Fluid { get; } = new(8.2, 1);
    public static DampedSpringEase Rebound { get; } = new(12.4, .46);
    public static bool IsMotionEnabled => SystemParameters.ClientAreaAnimation
        && ThemeService.Current?.AnimationsEnabled != false;

    private DampedSpringEase(double frequency, double damping)
    {
        _frequency = frequency;
        _damping = damping;
        _endpoint = Response(1);
        EasingMode = EasingMode.EaseIn;
    }

    static DampedSpringEase()
    {
        Fluid.Freeze();
        Rebound.Freeze();
    }

    protected override double EaseInCore(double normalizedTime) => Response(normalizedTime) / _endpoint;

    private double Response(double time)
    {
        var spring = new DampedSpring(0);
        spring.Advance(time, 1, _frequency, _damping);
        return spring.Value;
    }

    protected override Freezable CreateInstanceCore() => new DampedSpringEase(_frequency, _damping);
}
