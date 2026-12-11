using System;
using Diligent.Core;
using Xunit;

namespace Diligent.GUI.Tests;

/// A widget of the class `a` in a GUI, its own size 100 by 50, styled by a sheet and laid out.
internal sealed class KeyframesBed
{
    public KeyframesBed(ReadOnlySpan<char> css)
    {
        W.AddClass("a");

        // The widget's own size, which the sheet animates.
        using (new Node.StyleWriteScope(W))
        {
            W.Size = new Float2(100.0f, 50.0f);
        }

        Root.AddChild(W);

        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse(css, sheet);
        Styles.StyleSheet = sheet;
        Styles.ApplyTree(Root);

        // Sizes are the layout's, from the style.
        Root.UpdateLayout();
    }

    public SceneRoot Root { get; } = SceneFixtures.NewScene();

    public UIWidget W { get; } = new UIWidget();

    public StyleManager Styles { get; } = new StyleManager();

    public void Advance(double seconds) => Root.Context.Update(SceneFixtures.Seconds(seconds));
}

/// The animation runtime: an `animation` property runs its stops through the widget's
/// StyleAnimation on the GUI's clock, over any property, eased per segment, with delays, iteration
/// counts, directions and fill modes.
///
/// NINE OF THE BEEF SUITE'S ELEVEN CASES. The two parser-level ones are in AtRuleTests, ported
/// with the other at-rules, and must not be ported again here.
public class KeyframesTests
{
    private static bool Near(float a, float b) => TextFixtures.Near(a, b);

    private static UIWidget Animated(SceneRoot root, ReadOnlySpan<char> cls,
        ReadOnlySpan<char> css, StyleManager styles)
    {
        UIWidget w = new UIWidget();
        w.AddClass(cls);
        root.AddChild(w);

        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse(css, sheet);
        styles.StyleSheet = sheet;
        return w;
    }

    [Fact]
    public void TheAnimationPropertyDrivesOpacityAcrossTheStops()
    {
        SceneRoot root = SceneFixtures.NewScene();
        StyleManager mgr = new StyleManager();
        UIWidget w = Animated(root, "anim",
            "@keyframes fade { 0% { opacity: 1; } 50% { opacity: 0; } 100% { opacity: 1; } }"
            + ".anim { animation: fade 2s linear; }",
            mgr);

        // Starting the animation applies t=0 at once.
        mgr.ApplyTree(root);
        Assert.True(Near(w.Alpha, 1.0f));

        // t=0.25: between 1 and 0, halfway.
        root.Context.Update(SceneFixtures.Seconds(0.5));
        Assert.True(Near(w.Alpha, 0.5f));

        // t=0.5.
        root.Context.Update(SceneFixtures.Seconds(0.5));
        Assert.True(Near(w.Alpha, 0.0f));

        // t=0.75: halfway back.
        root.Context.Update(SceneFixtures.Seconds(0.5));
        Assert.True(Near(w.Alpha, 0.5f));

        // t=1.0, where a non-looping animation ends.
        root.Context.Update(SceneFixtures.Seconds(0.5));
        Assert.True(Near(w.Alpha, 1.0f));
    }

    [Fact]
    public void InfiniteAnimationsLoop()
    {
        SceneRoot root = SceneFixtures.NewScene();
        StyleManager mgr = new StyleManager();
        UIWidget w = Animated(root, "loop",
            "@keyframes fade { 0% { opacity: 1; } 50% { opacity: 0; } 100% { opacity: 1; } }"
            + ".loop { animation: fade 2s linear infinite; }",
            mgr);
        mgr.ApplyTree(root);

        // t=0.5.
        root.Context.Update(SceneFixtures.Seconds(1.0));
        Assert.True(Near(w.Alpha, 0.0f));

        // Elapsed 2.0, which wraps to t=0 and keeps running.
        root.Context.Update(SceneFixtures.Seconds(1.0));
        Assert.True(Near(w.Alpha, 1.0f));

        // Elapsed 3.0, so t=0.5 again: it looped.
        root.Context.Update(SceneFixtures.Seconds(1.0));
        Assert.True(Near(w.Alpha, 0.0f));
    }

    [Fact]
    public void TheAnimationIsSpawnedOnceNotRespawnedEachApplyTree()
    {
        SceneRoot root = SceneFixtures.NewScene();
        StyleManager mgr = new StyleManager();
        UIWidget w = Animated(root, "anim",
            "@keyframes fade { 0% { opacity: 1; } 50% { opacity: 0; } 100% { opacity: 1; } }"
            + ".anim { animation: fade 2s linear; }",
            mgr);

        mgr.ApplyTree(root);

        // t=0.5.
        root.Context.Update(SceneFixtures.Seconds(1.0));

        // A re-apply must NOT restart the animation.
        mgr.ApplyTree(root);

        // Still mid-animation, not reset to t=0.
        Assert.True(Near(w.Alpha, 0.0f));
    }

    [Fact]
    public void AnimatesBackgroundColorAcrossTheStops()
    {
        SceneRoot root = SceneFixtures.NewScene();
        StyleManager mgr = new StyleManager();
        UIWidget w = Animated(root, "cycle",
            "@keyframes cyc { 0% { background-color: #000000; } "
            + "100% { background-color: #ffffff; } }"
            + ".cycle { animation: cyc 2s linear forwards; }",
            mgr);
        mgr.ApplyTree(root);

        // Black at t=0, mid-grey halfway, and white at the end, held by the forwards fill.
        Grey(0.0f);
        root.Context.Update(SceneFixtures.Seconds(1.0));
        Grey(0.5f);
        root.Context.Update(SceneFixtures.Seconds(1.0));
        Grey(1.0f);

        void Grey(float expect) => Assert.True(Near(w.Box.BackgroundColor.R, expect));
    }

    [Fact]
    public void AnyPropertyAnimatesATransformABoxShadowALength()
    {
        KeyframesBed bed = new KeyframesBed(
            "@keyframes spin { from { transform: rotate(0deg); box-shadow: 0 0 0 #000000; "
            + "width: 100; } "
            + "to { transform: rotate(180deg); box-shadow: 0 0 10px #000000; width: 200; } } "
            + ".a { animation: spin 2s linear; }");

        bed.Advance(1.0);

        Assert.Single(bed.W.StyleTransforms);

        // 90 degrees, in radians.
        Assert.True(Near(bed.W.StyleTransforms[0].Angle, 1.5707963f));

        Assert.Single(bed.W.Box.Shadows);
        Assert.True(Near(bed.W.Box.Shadows[0].Blur, 5.0f));
        Assert.True(Near(bed.W.Size.X, 150.0f));
    }

    [Fact]
    public void DelayIterationCountAlternateDirectionAndFillForwards()
    {
        KeyframesBed bed = new KeyframesBed(
            "@keyframes grow { from { width: 100; } to { width: 200; } } "
            + ".a { width: 50; animation: grow 1s linear 0.5s 2 alternate forwards; }");

        // In the delay with no backwards fill, so the target shows.
        Assert.True(Near(bed.W.Size.X, 50.0f));

        // 0.25 into the first iteration, forwards.
        bed.Advance(0.75);
        Assert.True(Near(bed.W.Size.X, 125.0f));

        // 0.25 into the second, which alternate runs backwards.
        bed.Advance(1.0);
        Assert.True(Near(bed.W.Size.X, 175.0f));

        // Ended, showing the last iteration's end.
        bed.Advance(2.0);
        Assert.True(Near(bed.W.Size.X, 100.0f));

        // The forwards fill keeps showing it, so the action is still there.
        Assert.False(bed.Root.ActionManager!.IsEmpty);
    }

    [Fact]
    public void AStopsTimingFunctionEasesItsSegmentAMissingEndTakesTheTarget()
    {
        KeyframesBed bed = new KeyframesBed(
            "@keyframes half { 0% { opacity: 0; animation-timing-function: steps(2); } "
            + "50% { opacity: 1; } } "
            + ".a { opacity: 0.2; animation: half 2s linear; }");

        // 0.2 of the animation, so 0.4 of the first segment, which steps(2) holds at 0.
        bed.Advance(0.4);
        Assert.True(Near(bed.W.Alpha, 0.0f));

        // 0.3, so 0.6 of the segment: the second step, 0.5.
        bed.Advance(0.2);
        Assert.True(Near(bed.W.Alpha, 0.5f));

        // 0.8: between the 50% stop at 1 and the IMPLICIT 100%, which takes the target 0.2.
        bed.Advance(1.0);
        Assert.True(Near(bed.W.Alpha, 1.0f + ((0.2f - 1.0f) * 0.6f)));
    }

    [Fact]
    public void RemovingTheAnimationStopsItAndTheTargetShows()
    {
        KeyframesBed bed = new KeyframesBed(
            "@keyframes pulse { from { opacity: 0; } to { opacity: 1; } } "
            + ".a { animation: pulse 2s linear infinite; }");

        bed.Advance(0.5);
        Assert.True(Near(bed.W.Alpha, 0.25f));

        bed.W.RemoveClass("a");
        bed.Styles.ApplyTree(bed.Root);

        // No animation, so the node's own 1.
        Assert.True(Near(bed.W.Alpha, 1.0f));

        bed.Advance(0.5);
        Assert.True(Near(bed.W.Alpha, 1.0f));
    }

    /// A label's text scales with its node: a scale pulse beside an opacity one, started on the
    /// label from the first styling or later by a class, reaches the world transform it draws
    /// through.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ALabelsScalePulseReachesItsWorldTransformFromTheStartOrByAClass(bool byClass)
    {
        SceneRoot root = SceneFixtures.NewScene();
        Label label = new Label { Text = "3:55" };
        label.AddClass("a");
        if (!byClass)
        {
            label.AddClass("late");
        }

        root.AddChild(label);

        StyleManager styles = new StyleManager();
        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse(
            "@keyframes pulse { from { transform: scale(1); opacity: 1; } "
            + "to { transform: scale(1.5); opacity: 0.5; } } "
            + ".a { width: 100px; height: 40px; } "
            + ".a.late { animation: pulse 1s linear infinite alternate; }",
            sheet);
        styles.StyleSheet = sheet;
        styles.ApplyTree(root);
        root.UpdateLayout();

        if (byClass)
        {
            // No pulse yet.
            root.Context.Update(SceneFixtures.Seconds(0.5));
            Assert.True(Near(label.ScreenBounds.Width, 100.0f), "unscaled before its class");

            label.AddClass("late");
            styles.ApplyTree(root);
        }

        // Halfway up: scale 1.25 about the centre, opacity 0.75.
        root.Context.Update(SceneFixtures.Seconds(0.5));
        Assert.True(Near(label.Alpha, 0.75f), $"alpha, by class {byClass}");

        Rect drawn = label.ScreenBounds;
        Assert.True(Near(drawn.Width, 125.0f), $"width {drawn.Width}, by class {byClass}");
        Assert.True(Near(drawn.Height, 50.0f), $"height {drawn.Height}, by class {byClass}");
    }
}
