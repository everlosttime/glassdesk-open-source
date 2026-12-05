using GlassDesk.DesktopNotes;

namespace GlassDesk.DesktopNotes.Tests;

public sealed class ButtonMotionTests
{
    [Fact]
    public void PressCompressesToNinetySixPercent()
    {
        Assert.Equal(0.96, ButtonMotion.PressedScale);
    }

    [Fact]
    public void ReleasePassesRestScaleAndSettlesAtRest()
    {
        var release = Enumerable.Range(0, 101).Select(step =>
            ButtonMotion.PressedScale + (1 - ButtonMotion.PressedScale) * ButtonMotion.SpringProgress(step / 100d)).ToArray();
        Assert.Equal(0.96, release[0], 6);
        Assert.InRange(release.Max(), 1.005, 1.02);
        Assert.InRange(release[95], 0.999, 1.001);
        Assert.Equal(1d, release[^1], 6);
    }
}
