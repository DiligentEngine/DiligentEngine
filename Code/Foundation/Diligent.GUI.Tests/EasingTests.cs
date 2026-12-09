using System;
using System.Collections.Generic;
using System.Text;
using Xunit;

namespace Diligent.GUI.Tests;

/// Easing functions: curves sampled against their formulas. A cubic Bezier is checked on its own
/// parametric points (x(s), y(s)); steps() against CSS's definitions of each jump position; the
/// names against their CSS curves.
///
/// Ported from the Beef's EasingTests, all six of its cases and every check in them, the last
/// three lines of the named curves case included: those read a sheet's transition through
/// ParseTransitionList, which is Motion's, and Motion landed with this.
public class EasingTests
{
    /// Within a relative epsilon, scaled by one plus the larger magnitude, as the Beef's Near
    /// was.
    private static bool Near(float a, float b, float epsilon = 1.2e-5f) =>
        MathF.Abs(a - b) < epsilon * (1.0f + MathF.Max(MathF.Abs(a), MathF.Abs(b)));

    /// The curve from (0, 0) through (x1, y1), (x2, y2) to (1, 1) at parameter s.
    private static float BezierCoordinate(float s, float p1, float p2)
    {
        float u = 1.0f - s;
        return (3.0f * u * u * s * p1) + (3.0f * u * s * s * p2) + (s * s * s);
    }

    private static void CheckBezier(Easing e, float x1, float y1, float x2, float y2)
    {
        for (int i = 0; i <= 50; i++)
        {
            float s = i / 50.0f;
            float x = BezierCoordinate(s, x1, x2);
            float y = BezierCoordinate(s, y1, y2);
            Assert.True(Near(e.Evaluate(x), y, 1e-4f),
                $"s {s} x {x}: {e.Evaluate(x)}, expected {y}");
        }
    }

    [Fact]
    public void CubicBezierFollowsItsCurveOvershootIncluded()
    {
        Easing? custom = Easings.Parse("cubic-bezier(0.1, 0.7, 1.0, 0.1)");
        Assert.NotNull(custom);
        CheckBezier(custom.Value, 0.1f, 0.7f, 1.0f, 0.1f);

        // y may leave [0, 1], as a back out bounce does; x may not.
        Easing? back = Easings.Parse("cubic-bezier(0.34, 1.56, 0.64, 1)");
        Assert.NotNull(back);
        CheckBezier(back.Value, 0.34f, 1.56f, 0.64f, 1.0f);
        Assert.True(back.Value.Evaluate(0.6f) > 1.0f);
        Assert.Null(Easings.Parse("cubic-bezier(1.5, 0, 0.5, 1)"));

        Assert.True(Near(custom.Value.Evaluate(0.0f), 0.0f));
        Assert.True(Near(custom.Value.Evaluate(1.0f), 1.0f));
    }

    [Fact]
    public void TheNamedCurvesAreCss()
    {
        CheckBezier(Easings.Parse("ease")!.Value, 0.25f, 0.1f, 0.25f, 1.0f);
        CheckBezier(Easings.Parse("ease-in")!.Value, 0.42f, 0.0f, 1.0f, 1.0f);
        CheckBezier(Easings.Parse("ease-out")!.Value, 0.0f, 0.0f, 0.58f, 1.0f);
        CheckBezier(Easings.Parse("ease-in-out")!.Value, 0.42f, 0.0f, 0.58f, 1.0f);

        Easing linear = Easings.Parse("linear")!.Value;
        for (int i = 0; i <= 10; i++)
        {
            Assert.True(Near(linear.Evaluate(i / 10.0f), i / 10.0f));
        }
    }

    [Fact]
    public void StepsJumpWhereTheirPositionSays()
    {
        // jump-end, the default: 0, 0.25, 0.5, 0.75 across the intervals, and 1 at the end.
        Easing end = Easings.Parse("steps(4)")!.Value;
        Assert.True(Near(end.Evaluate(0.0f), 0.0f));
        Assert.True(Near(end.Evaluate(0.24f), 0.0f));
        Assert.True(Near(end.Evaluate(0.25f), 0.25f));
        Assert.True(Near(end.Evaluate(0.99f), 0.75f));
        Assert.True(Near(end.Evaluate(1.0f), 1.0f));

        // jump-start: each interval starts on its jump.
        Easing start = Easings.Parse("steps(4, jump-start)")!.Value;
        Assert.True(Near(start.Evaluate(0.0f), 0.25f));
        Assert.True(Near(start.Evaluate(0.74f), 0.75f));
        Assert.True(Near(start.Evaluate(0.75f), 1.0f));

        // jump-none: 5 steps hold 0, 0.25, 0.5, 0.75, 1.
        Easing none = Easings.Parse("steps(5, jump-none)")!.Value;
        Assert.True(Near(none.Evaluate(0.0f), 0.0f));
        Assert.True(Near(none.Evaluate(0.2f), 0.25f));
        Assert.True(Near(none.Evaluate(0.99f), 1.0f));

        // jump-both: 3 steps hold a quarter, a half, three quarters, and 1 at the end.
        Easing both = Easings.Parse("steps(3, jump-both)")!.Value;
        Assert.True(Near(both.Evaluate(0.0f), 0.25f));
        Assert.True(Near(both.Evaluate(0.5f), 0.5f));
        Assert.True(Near(both.Evaluate(0.99f), 0.75f));
        Assert.True(Near(both.Evaluate(1.0f), 1.0f));

        // step-start and step-end are steps(1, start) and steps(1, end).
        Assert.True(Near(Easings.Parse("step-start")!.Value.Evaluate(0.1f), 1.0f));
        Assert.True(Near(Easings.Parse("step-end")!.Value.Evaluate(0.9f), 0.0f));

        // Malformed.
        Assert.Null(Easings.Parse("steps(0)"));
        Assert.Null(Easings.Parse("steps(1, jump-none)"));
        Assert.Null(Easings.Parse("wobble"));
    }

    [Fact]
    public void TimesParseInSecondsAndMilliseconds()
    {
        Assert.True(Near(Easings.ParseTime("0.25s")!.Value, 0.25f));
        Assert.True(Near(Easings.ParseTime("250ms")!.Value, 0.25f));
        Assert.Null(Easings.ParseTime("250"));
    }

    [Fact]
    public void TheNamedCurvesPastCssTenFamiliesEasedInOutAndInOut()
    {
        string[] families =
            ["sine", "quad", "cubic", "quart", "quint", "expo", "circ", "back", "elastic",
             "bounce"];
        string[] modes = ["ease-in-", "ease-out-", "ease-in-out-"];

        foreach (string family in families)
        {
            foreach (string mode in modes)
            {
                string name = mode + family;
                Easing? e = Easings.Parse(name);
                Assert.True(e.HasValue, name);
                Assert.Equal(EasingKind.Named, e!.Value.Kind);
                Assert.True(Near(e.Value.Evaluate(0.0f), 0.0f, 1e-3f), name);
                Assert.True(Near(e.Value.Evaluate(1.0f), 1.0f, 1e-3f), name);
            }
        }

        Easing outQuad = Easings.Parse("ease-out-quad")!.Value;
        Assert.True(Near(outQuad.Evaluate(0.5f), 0.75f));
        Assert.True(Near(Easings.Parse("ease-in-quad")!.Value.Evaluate(0.5f), 0.25f));

        Easing inOutCubic = Easings.Parse("ease-in-out-cubic")!.Value;
        Assert.True(Near(inOutCubic.Evaluate(0.5f), 0.5f));

        // Symmetric about the middle.
        Assert.True(Near(inOutCubic.Evaluate(0.25f), 1.0f - inOutCubic.Evaluate(0.75f)));

        // Back pulls back before it goes, and overshoots at the other end.
        Assert.True(Easings.Parse("ease-in-back")!.Value.Evaluate(0.2f) < 0.0f);
        Assert.True(Easings.Parse("ease-out-back")!.Value.Evaluate(0.8f) > 1.0f);
        Assert.True(Easings.Parse("ease-out-bounce")!.Value.Evaluate(0.5f) > 0.5f);

        // Not curves: an unknown family, a missing one, and CSS's own names, which stay beziers.
        Assert.Null(Easings.Parse("ease-out-wobble"));
        Assert.Null(Easings.Parse("ease-out-"));
        Assert.Equal(EasingKind.CubicBezier, Easings.Parse("ease-out")!.Value.Kind);

        // A sheet's transition takes them too.
        List<TransitionSpec> list = [];
        Motion.ParseTransitionList("opacity 0.3s ease-out-elastic", list);
        TransitionSpec spec = Assert.Single(list);
        Assert.Equal(EasingKind.Named, spec.Timing.Kind);
        Assert.Equal(EaseFamily.Elastic, spec.Timing.Family);
    }

    [Fact]
    public void ANamedCurvesNameReadsBackAsTheSameCurve()
    {
        Easing e = Easing.Named(EaseFamily.Back, EaseMode.InOut);

        StringBuilder text = new StringBuilder();
        Easings.AppendNamed(e, text);
        Assert.Equal("ease-in-out-back", text.ToString());

        Easing again = Easings.Parse(text.ToString())!.Value;
        Assert.Equal(EaseFamily.Back, again.Family);
        Assert.Equal(EaseMode.InOut, again.Mode);
    }
}
