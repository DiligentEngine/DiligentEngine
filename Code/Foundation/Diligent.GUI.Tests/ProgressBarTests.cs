using Diligent.Core;
using Diligent.VG;
using Xunit;

namespace Diligent.GUI.Tests;

/// ProgressBar tests: clamping and draw, and the indeterminate sweep.
///
/// BOTH CASES OF THE BEEF SUITE.
public class ProgressBarTests
{
    private static bool Near(double a, double b) =>
        System.Math.Abs(a - b)
            < 1.2e-5 * (1.0 + System.Math.Max(System.Math.Abs(a), System.Math.Abs(b)));

    [Fact]
    public void ARangesValueClampedItsFillTheValuesShareDrawsTrackAndFill()
    {
        ProgressBar p = new ProgressBar
        {
            Value = 0.5,
        };

        Assert.True(Near(p.Value, 0.5));
        p.Value = 2.0;
        Assert.True(Near(p.Value, 1.0));
        p.Value = -1.0;
        Assert.True(Near(p.Value, 0.0));

        // Fills: 50 of 200.
        p.Max = 200.0;
        p.Value = 50.0;
        Assert.True(Near(p.Ratio, 0.25));

        p.Size = new Float2(120.0f, 10.0f);
        Assert.True(WidgetFixtures.DrawnVertices(p) > 0);
    }

    [Fact]
    public void AnIndeterminateOneSweepsOnTheGUIsClock()
    {
        SceneRoot root = SceneFixtures.NewScene(200.0f, 100.0f);
        ProgressBar p = new ProgressBar
        {
            Size = new Float2(120.0f, 10.0f),
        };

        root.AddChild(p);
        p.Indeterminate = true;

        VGContext canvas = new VGContext();

        // Shown: the sweep starts.
        root.Draw(new DrawContext(canvas));

        float start = p.SweepPhase;
        root.Context.Update(SceneFixtures.Seconds(0.35));
        Assert.True(p.SweepPhase > start);
        Assert.True(root.NeedsFrame());

        p.Indeterminate = false;
        root.Context.Update(SceneFixtures.Seconds(0.1));
        root.Context.Update(SceneFixtures.Seconds(0.1));
        Assert.False(root.Context.ActionManager.AnyAction((action, target) =>
            ReferenceEquals(target, p)));
    }
}
