using System;
using System.Collections.Generic;
using Diligent.Core;
using Xunit;

namespace Diligent.GUI.Tests;

/// A widget in a GUI, styled by a sheet; Toggle toggles a class to change its style.
internal sealed class TransitionBed
{
    public TransitionBed(ReadOnlySpan<char> css)
    {
        Widget.Tag = "box";

        // The widget's own size, which the sheet animates.
        using (new Node.StyleWriteScope(Widget))
        {
            Widget.Size = new Float2(100.0f, 50.0f);
        }

        Root.AddChild(Widget);

        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse(css, sheet);
        Styles.StyleSheet = sheet;
        Styles.ApplyTree(Root);
    }

    public SceneRoot Root { get; } = SceneFixtures.NewScene();

    public UIWidget Widget { get; } = new UIWidget();

    public StyleManager Styles { get; } = new StyleManager();

    public void Toggle(ReadOnlySpan<char> cls)
    {
        Widget.ToggleClass(cls);
        Styles.ApplyTree(Root);
    }

    public void Advance(double seconds) => Root.Context.Update(SceneFixtures.Seconds(seconds));
}

/// Transitions: parsing, moving on the GUI's clock, easing, retargeting, interpolation.
///
/// ALL FOURTEEN CASES OF THE BEEF SUITE. The two that needed a node ENDED land with Node's
/// disposal, which frees its element slot, so Element&lt;T&gt; reports it gone and the manager's
/// sweep finds it. The second one's other half, a widget landing at a destroyed one's address, has
/// no meaning here, a reference not being reusable, so it asks what that half guarded: a later
/// widget's animation runs from its own start.
public class TransitionTests
{
    private static bool Near(float a, float b) => TextFixtures.Near(a, b);

    [Fact]
    public void TheListParsesPropertiesDurationsEasingsAndDelays()
    {
        List<TransitionSpec> one = [];
        Motion.ParseTransitionList("opacity 0.3s", one);
        Assert.Single(one);
        Assert.Equal("opacity", one[0].Property);
        Assert.True(Near(one[0].Duration, 0.3f));

        // `ease`, which is CSS's default.
        Assert.Equal(EasingKind.CubicBezier, one[0].Timing.Kind);

        List<TransitionSpec> many = [];
        Motion.ParseTransitionList(
            "opacity 300ms linear 0.1s, transform 1s steps(4, jump-start), all 2s", many);
        Assert.Equal(3, many.Count);
        Assert.True(Near(many[0].Duration, 0.3f));
        Assert.True(Near(many[0].Delay, 0.1f));
        Assert.Equal(EasingKind.Linear, many[0].Timing.Kind);
        Assert.Equal(EasingKind.Steps, many[1].Timing.Kind);
        Assert.Equal(4, many[1].Timing.Steps);
        Assert.Equal("all", many[2].Property);

        List<TransitionSpec> none = [];
        Motion.ParseTransitionList("none", none);
        Assert.Empty(none);
    }

    [Fact]
    public void OpacityMovesOnTheGUIsClockLinearlyWhenAsked()
    {
        TransitionBed bed = new TransitionBed(
            "box { opacity: 1; transition: opacity 0.5s linear; } box.gone { opacity: 0; }");
        Assert.True(Near(bed.Widget.Alpha, 1.0f));

        bed.Toggle("gone");

        // The widget's StyleAnimation.
        Assert.Equal(1, bed.Root.ActionManager!.Count);

        // It starts where it was, rather than snapping.
        Assert.True(Near(bed.Widget.Alpha, 1.0f));

        bed.Advance(0.25);
        Assert.True(Near(bed.Widget.Alpha, 0.5f));

        bed.Advance(0.25);
        Assert.True(Near(bed.Widget.Alpha, 0.0f));

        // Finished, so the action is gone.
        Assert.True(bed.Root.ActionManager.IsEmpty);
    }

    [Fact]
    public void APropertySetByNoRuleBeforeMovesFromItsInitialValueAndBackToItWhenNoRuleSetsItAnyMore()
    {
        // Only the class sets them. Put on, opacity moves from 1, its initial value, to 0, as
        // CSS's computed value did; taken off, it goes back to 1 and the transform to none.
        TransitionBed bed = new TransitionBed(
            "box { transition: opacity 0.5s linear, transform 0.5s linear; } "
            + "box.entering { opacity: 0; transform: translate(0, 8px); }");

        bed.Toggle("entering");
        Assert.True(Near(bed.Widget.Alpha, 1.0f));

        bed.Advance(0.25);
        Assert.True(Near(bed.Widget.Alpha, 0.5f));

        bed.Advance(0.75);
        Assert.True(Near(bed.Widget.Alpha, 0.0f));

        bed.Toggle("entering");

        // From where it was.
        Assert.True(Near(bed.Widget.Alpha, 0.0f));

        bed.Advance(0.25);
        Assert.True(Near(bed.Widget.Alpha, 0.5f));

        bed.Advance(0.25);
        Assert.True(Near(bed.Widget.Alpha, 1.0f));
        Assert.True(bed.Root.ActionManager!.IsEmpty);
    }

    [Fact]
    public void TheEasingShapesTheMoveEaseInStartsSlow()
    {
        TransitionBed bed = new TransitionBed(
            "box { opacity: 0; transition: opacity 1s ease-in; } box.on { opacity: 1; }");
        bed.Toggle("on");
        bed.Advance(0.5);

        float expected = Easing.Bezier(0.42f, 0.0f, 1.0f, 1.0f).Evaluate(0.5f);
        Assert.True(Near(bed.Widget.Alpha, expected));
        Assert.True(bed.Widget.Alpha < 0.5f);
    }

    [Fact]
    public void WithoutATransitionOrWithNoChangeNothingMoves()
    {
        TransitionBed snap = new TransitionBed(
            "box { opacity: 1; } box.gone { opacity: 0; }");
        snap.Toggle("gone");
        Assert.True(Near(snap.Widget.Alpha, 0.0f));
        Assert.True(snap.Root.ActionManager!.IsEmpty);

        TransitionBed same = new TransitionBed(
            "box { opacity: 1; transition: opacity 0.5s; } box.same { opacity: 1; }");
        same.Toggle("same");
        Assert.True(same.Root.ActionManager!.IsEmpty);
    }

    [Fact]
    public void AnyPropertyMovesALengthAColourBoxShadowsATransform()
    {
        TransitionBed bed = new TransitionBed(
            "box { width: 100; background-color: #000000; box-shadow: 0 0 0 transparent; "
            + "transform: rotate(0deg); transition: all 1s linear; } "
            + "box.on { width: 200; background-color: #ff0000; box-shadow: 0 4px 8px #000000; "
            + "transform: rotate(90deg); }");

        bed.Toggle("on");
        bed.Advance(0.5);

        Assert.True(Near(bed.Widget.Size.X, 150.0f));
        Assert.True(Near(bed.Widget.Box.BackgroundColor.R, 0.5f));
        Assert.Single(bed.Widget.Box.Shadows);
        Assert.True(Near(bed.Widget.Box.Shadows[0].Offset.Y, 2.0f));
        Assert.True(Near(bed.Widget.Box.Shadows[0].Blur, 4.0f));
        Assert.Single(bed.Widget.StyleTransforms);

        // 45 degrees, in radians.
        Assert.True(Near(bed.Widget.StyleTransforms[0].Angle, 0.7853982f));

        bed.Advance(0.5);
        Assert.True(Near(bed.Widget.Size.X, 200.0f));
        Assert.True(Near(bed.Widget.StyleTransforms[0].Angle, 1.5707963f));
    }

    [Fact]
    public void ADelayHoldsTheOldValueAChangeMidWayRetargetsFromWhereItIs()
    {
        TransitionBed bed = new TransitionBed(
            "box { width: 100; transition: width 1s linear 0.5s; } box.wide { width: 300; }");

        bed.Toggle("wide");

        bed.Advance(0.25);

        // Still in the delay.
        Assert.True(Near(bed.Widget.Size.X, 100.0f));

        // Half a second into the move.
        bed.Advance(0.75);
        Assert.True(Near(bed.Widget.Size.X, 200.0f));

        // Back, from 200, after its own delay.
        bed.Toggle("wide");
        bed.Advance(0.5);
        Assert.True(Near(bed.Widget.Size.X, 200.0f));

        bed.Advance(0.5);
        Assert.True(Near(bed.Widget.Size.X, 150.0f));
    }

    [Fact]
    public void AGradientsStopsAndAngleMoveDifferentShapesSwitchHalfway()
    {
        TransitionBed bed = new TransitionBed(
            "box { background-image: linear-gradient(0deg, #000000, #000000); "
            + "transition: background-image 1s linear; } "
            + "box.on { background-image: linear-gradient(90deg, #ff0000, #0000ff); }");

        bed.Toggle("on");
        bed.Advance(0.5);

        Assert.Single(bed.Widget.Box.Layers);
        Assert.True(Near(bed.Widget.Box.Layers[0].Gradient.Angle, 0.7853982f));
        Assert.True(Near(bed.Widget.Box.Layers[0].Gradient.Stops[0].Color.R, 0.5f));

        // A KEYWORD CANNOT INTERPOLATE, so it switches at the halfway point.
        StyleValue left = new StyleValue { Kind = StyleValueKind.Keyword };
        StyleValue right = new StyleValue { Kind = StyleValueKind.Keyword };
        left.Keyword = "left";
        right.Keyword = "right";

        StyleValue mid = new StyleValue();
        StyleInterpolation.InterpolateStyleValue(left, right, 0.4f, mid);
        Assert.Equal("left", mid.Keyword);
        StyleInterpolation.InterpolateStyleValue(left, right, 0.6f, mid);
        Assert.Equal("right", mid.Keyword);
    }

    [Fact]
    public void TransformListsOfDifferentFunctionsMoveThroughTheirMatrices()
    {
        StyleValue a = new StyleValue { Kind = StyleValueKind.Transforms };
        StyleValue b = new StyleValue { Kind = StyleValueKind.Transforms };
        Assert.True(StyleValues.ParseTransforms("translate(100px, 0)", a.Transforms));
        Assert.True(StyleValues.ParseTransforms("rotate(90deg)", b.Transforms));

        StyleInterpolationContext ctx = new StyleInterpolationContext
        {
            BoxSize = new Float2(100.0f, 50.0f),
        };

        // Halfway: half the translation and half the turn, as ONE matrix, since the lists hold
        // different functions and cannot be interpolated item by item.
        StyleValue half = new StyleValue();
        StyleInterpolation.InterpolateStyleValue(a, b, 0.5f, half, ctx);
        Assert.Single(half.Transforms);
        Assert.Equal(TransformKind.Matrix, half.Transforms[0].Kind);

        Transform2D m = StyleValues.ComposeTransforms(half.Transforms, ctx.BoxSize);
        Assert.True(Near(m.Tx, 50.0f));
        Assert.True(Near((float)System.Math.Atan2(m.B, m.A), 0.7853982f));

        // The ends are the lists themselves.
        StyleValue end = new StyleValue();
        StyleInterpolation.InterpolateStyleValue(a, b, 1.0f, end, ctx);
        Transform2D atEnd = StyleValues.ComposeTransforms(end.Transforms, ctx.BoxSize);
        Assert.True(TextFixtures.Near(atEnd.A, 0.0f, 1e-5f));
        Assert.True(Near(atEnd.B, 1.0f));
        Assert.True(TextFixtures.Near(atEnd.Tx, 0.0f, 1e-4f));

        // THROUGH MATRICES THE ROTATION GOES THE SHORT WAY ROUND: 170 to -170 passes 180, not 0.
        a.Transforms.Clear();
        Assert.True(StyleValues.ParseTransforms("rotate(170deg) scale(1)", a.Transforms));
        b.Transforms.Clear();
        Assert.True(StyleValues.ParseTransforms("rotate(-170deg)", b.Transforms));

        StyleValue turnedValue = new StyleValue();
        StyleInterpolation.InterpolateStyleValue(a, b, 0.5f, turnedValue, ctx);
        Transform2D turned = StyleValues.ComposeTransforms(turnedValue.Transforms, ctx.BoxSize);

        // 180 degrees.
        Assert.True(Near(turned.A, -1.0f));
        Assert.True(TextFixtures.Near(turned.B, 0.0f, 1e-4f));

        // A skew and a scale survive the decomposition: a matrix's own ends are reproduced.
        a.Transforms.Clear();
        Assert.True(StyleValues.ParseTransforms("skewX(30deg) scale(2, 3)", a.Transforms));
        b.Transforms.Clear();
        Assert.True(StyleValues.ParseTransforms("rotate(10deg)", b.Transforms));

        StyleValue startValue = new StyleValue();
        StyleInterpolation.InterpolateStyleValue(a, b, 0.0f, startValue, ctx);
        Transform2D start = StyleValues.ComposeTransforms(startValue.Transforms, ctx.BoxSize);
        Transform2D original = StyleValues.ComposeTransforms(a.Transforms, ctx.BoxSize);
        Assert.True(Near(start.A, original.A));
        Assert.True(TextFixtures.Near(start.B, original.B, 1e-4f));
        Assert.True(Near(start.C, original.C));
        Assert.True(Near(start.D, original.D));
    }

    [Fact]
    public void LengthsInDifferentUnitsMoveInPixelsAPercentageAgainstAnotherUnitSwitches()
    {
        TransitionBed bed = new TransitionBed(
            "box { width: 100px; transition: width 1s linear; } box.on { width: 10rem; }");
        bed.Toggle("on");
        bed.Advance(0.5);

        // (100 + 160) / 2, rem being 16.
        Assert.True(Near(bed.Widget.Size.X, 130.0f));

        // A PERCENTAGE AGAINST ANOTHER UNIT CANNOT BE ADDED, so it switches at the halfway point.
        StyleValue px = new StyleValue { Kind = StyleValueKind.Length };
        StyleValue pct = new StyleValue { Kind = StyleValueKind.Length };
        px.Length = new LengthValue(100.0f, LengthUnit.Px);
        pct.Length = new LengthValue(50.0f, LengthUnit.Percent);

        StyleInterpolationContext ctx = new StyleInterpolationContext();
        StyleValue mid = new StyleValue();
        StyleInterpolation.InterpolateStyleValue(px, pct, 0.4f, mid, ctx);
        Assert.Equal(LengthUnit.Px, mid.Length.Unit);
        StyleInterpolation.InterpolateStyleValue(px, pct, 0.6f, mid, ctx);
        Assert.Equal(LengthUnit.Percent, mid.Length.Unit);
    }

    [Fact]
    public void TheLonghandsCascadeOnTheirOwnShorterListsRepeating()
    {
        // The shorthand sets all four; a later longhand overrides one; a one-item list repeats.
        TransitionBed bed = new TransitionBed(
            "box { opacity: 1; width: 100; transition: opacity 4s ease; } "
            + "box.fast { transition-property: opacity, width; transition-duration: 1s; "
            + "transition-timing-function: linear; } "
            + "box.fast.on { opacity: 0; width: 200; }");

        bed.Toggle("fast");
        bed.Toggle("on");
        bed.Advance(0.5);
        Assert.True(Near(bed.Widget.Alpha, 0.5f));
        Assert.True(Near(bed.Widget.Size.X, 150.0f));

        List<TransitionSpec> composed = [];
        Motion.ComposeTransitions("a, b, c", "1s, 2s", "linear", "0s", composed);
        Assert.Equal(3, composed.Count);

        // 1s, 2s, then 1s again: the shorter list repeats.
        Assert.True(Near(composed[2].Duration, 1.0f));
        Assert.Equal(EasingKind.Linear, composed[1].Timing.Kind);
    }

    [Fact]
    public void AnimationPlayStatePausesAnAnimationsClockAndRunningResumesIt()
    {
        TransitionBed bed = new TransitionBed(
            "@keyframes grow { from { width: 100; } to { width: 200; } } "
            + "box { animation: grow 1s linear infinite; } "
            + "box.held { animation-play-state: paused; }");

        bed.Advance(0.25);
        Assert.True(Near(bed.Widget.Size.X, 125.0f));

        bed.Toggle("held");
        bed.Advance(0.5);

        // Paused, so its clock did not move.
        Assert.True(Near(bed.Widget.Size.X, 125.0f));

        bed.Toggle("held");
        bed.Advance(0.25);

        // Resumed where it stood.
        Assert.True(Near(bed.Widget.Size.X, 150.0f));
    }
    [Fact]
    public void AWidgetDisposedMidMoveEndsItsAnimationWhichNeverTouchesItAgain()
    {
        TransitionBed bed = new TransitionBed(
            "box { opacity: 1; transition: opacity 1s linear; } box.gone { opacity: 0; }");

        bed.Toggle("gone");
        Assert.Equal(1, bed.Root.ActionManager!.Count);
        bed.Styles.Forget(bed.Widget);

        // WHERE THE BEEF REMOVED IT AND DROPPED ITS LAST REFERENCE, the port disposes it: the
        // animation held it weakly either way, so the manager has nothing left to run.
        bed.Widget.Dispose();
        bed.Advance(0.25);
        Assert.True(bed.Root.ActionManager!.IsEmpty);
    }

    [Fact]
    public void DisposedWidgetsEntriesDoNotPileUpAndNoLaterWidgetInheritsThem()
    {
        SceneRoot root = SceneFixtures.NewScene();
        StyleManager styles = new StyleManager();
        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse(
            "box { opacity: 0.3; } box.glow { animation: glow 1s linear; } "
            + "@keyframes glow { from { opacity: 0; } to { opacity: 1; } }", sheet);

        styles.StyleSheet = sheet;

        // Churn: rows made, styled and ended, as a list rebuilding them does, nobody calling
        // Forget. The sweep finds them because a disposed node's handle reads gone.
        for (int i = 0; i < 2000; i++)
        {
            UIWidget row = new UIWidget
            {
                Tag = "box",
            };

            root.AddChild(row);
            styles.ApplyTree(root);
            row.Dispose();
        }

        styles.ApplyTree(root);

        // Swept as they grew, not one per row ever made.
        Assert.True(
            styles.CachedWidgetCount < 600, $"{styles.CachedWidgetCount} cached");

        // THE BEEF'S OTHER HALF WAS A WIDGET AT A DISPOSED ONE'S ADDRESS taking its animation
        // half-run. A reference cannot be reused, so what is checked is the behaviour that half
        // was guarding: a later widget's animation runs from its own start.
        UIWidget first = new UIWidget
        {
            Tag = "box",
        };

        first.AddClass("glow");
        root.AddChild(first);
        styles.ApplyTree(root);

        // Its animation ran out.
        root.Context.Update(SceneFixtures.Seconds(2.0));
        first.Dispose();

        UIWidget next = new UIWidget
        {
            Tag = "box",
        };

        next.AddClass("glow");
        root.AddChild(next);
        styles.ApplyTree(root);
        root.Context.Update(SceneFixtures.Seconds(0.5));

        // Half way through its own run, not the 0.3 at rest.
        Assert.True(Near(next.Alpha, 0.5f));
    }
}
