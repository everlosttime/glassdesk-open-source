using GlassDesk.DesktopNotes;

namespace GlassDesk.DesktopNotes.Tests;

public sealed class AppearanceMorphTests
{
    [Fact]
    public void ExpansionMovesQuicklyThenSettlesWithoutOvershoot()
    {
        var frames = Enumerable.Range(0, 101).Select(frame => AppearanceMorph.Progress(frame / 100d)).ToArray();

        Assert.Equal(0, frames[0]);
        Assert.Equal(1, frames[^1]);
        Assert.InRange(frames[25], 0.5, 0.7);
        Assert.InRange(frames[75], 0.97, 1);
        for (var index = 1; index < frames.Length; index++)
            Assert.InRange(frames[index], frames[index - 1], 1);
    }

    [Fact]
    public void ExpansionFitsOnTheAnchorsMonitorWithoutChangingThePanelSize()
    {
        var target = AppearanceMorph.Place(
            new MorphBounds(1860, -182, 55, 30),
            new MorphBounds(1000, -200, 920, 1200),
            414, 430, 8);

        Assert.Equal(new MorphBounds(1498, -182, 414, 430), target);
    }

    [Fact]
    public void ExpansionAdaptsToAWorkAreaSmallerThanThePanel()
    {
        var target = AppearanceMorph.Place(
            new MorphBounds(3090, 620, 55, 30),
            new MorphBounds(2560, 250, 540, 420),
            414, 430, 8);

        Assert.Equal(new MorphBounds(2678, 258, 414, 404), target);
    }
}
