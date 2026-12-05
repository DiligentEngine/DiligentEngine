using System;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.Core.Tests;

/// The endpoint sweep and known values, plus the properties that actually distinguish one easing
/// from another: the in/out duality, monotonicity, and the overshoot that defines the back and
/// elastic families.
public class EasingsTests
{
    private static readonly EasingFunction[] All =
    [
        EaseInLinear, EaseOutLinear, EaseInQuadratic, EaseOutQuadratic,
        EaseInOutQuadratic, EaseInCubic, EaseOutCubic, EaseInOutCubic,
        EaseInQuartic, EaseOutQuartic, EaseInOutQuartic, EaseInQuintic,
        EaseOutQuintic, EaseInOutQuintic, EaseInSin, EaseOutSin,
        EaseInOutSin, EaseInExponential, EaseOutExponential, EaseInOutExponential,
        EaseInCircular, EaseOutCircular, EaseInOutCircular, EaseInBack,
        EaseOutBack, EaseInOutBack, EaseInElastic, EaseOutElastic,
        EaseInOutElastic, EaseInBounce, EaseOutBounce, EaseInOutBounce,
    ];

    [Fact]
    public void EveryEasingMapsTheEndpoints()
    {
        foreach (EasingFunction f in All)
        {
            Assert.True(NearlyEqual(f(0.0f), 0.0f));
            Assert.True(NearlyEqual(f(1.0f), 1.0f));
        }
    }

    [Fact]
    public void KnownPolynomialValues()
    {
        Assert.True(NearlyEqual(EaseInQuadratic(0.5f), 0.25f));
        Assert.True(NearlyEqual(EaseOutQuadratic(0.5f), 0.75f));
        Assert.True(NearlyEqual(EaseInOutQuadratic(0.5f), 0.5f));
        Assert.True(NearlyEqual(EaseInCubic(0.5f), 0.125f));
        Assert.True(NearlyEqual(EaseInOutCubic(0.5f), 0.5f));
        Assert.True(NearlyEqual(EaseInOutSin(0.5f), 0.5f));
        Assert.True(NearlyEqual(EaseInOutQuartic(0.5f), 0.5f));
        Assert.True(NearlyEqual(EaseInOutQuintic(0.5f), 0.5f));
        Assert.True(NearlyEqual(EaseInOutCircular(0.5f), 0.5f));

        Assert.True(NearlyEqual(EaseInQuartic(0.5f), 0.0625f));
        Assert.True(NearlyEqual(EaseInQuintic(0.5f), 0.03125f));
        Assert.True(NearlyEqual(EaseInSin(1.0f), 1.0f));
        Assert.True(NearlyEqual(EaseOutSin(0.5f), Sin(HalfPi * 0.5f)));
    }

    /// The defining relationship of an ease-out: it is the ease-in run backwards,
    /// out(t) == 1 - in(1 - t). Endpoints and a couple of midpoints would not tell, since an out
    /// function derived from the wrong family also passes those.
    [Fact]
    public void EaseOutIsEaseInReversed()
    {
        (EasingFunction EaseIn, EasingFunction EaseOut, string Name)[] pairs =
        [
            (EaseInQuadratic, EaseOutQuadratic, "quadratic"),
            (EaseInCubic, EaseOutCubic, "cubic"),
            (EaseInQuartic, EaseOutQuartic, "quartic"),
            (EaseInQuintic, EaseOutQuintic, "quintic"),
            (EaseInSin, EaseOutSin, "sin"),
            (EaseInCircular, EaseOutCircular, "circular"),
            (EaseInBack, EaseOutBack, "back"),
            (EaseInExponential, EaseOutExponential, "exponential"),
            (EaseInBounce, EaseOutBounce, "bounce"),
        ];

        foreach ((EasingFunction easeIn, EasingFunction easeOut, string name) in pairs)
        {
            for (int i = 0; i <= 10; i++)
            {
                float t = (float)i / 10.0f;
                float expected = 1.0f - easeIn(1.0f - t);
                Assert.True(
                    NearlyEqual(easeOut(t), expected, 1.0e-4f), $"{name} at t={t}");
            }
        }
    }

    /// The in-out variants are continuous at the halfway seam where their two branches meet. An
    /// off-by-one in the branch arithmetic shows up as a visible jump.
    ///
    /// Sampled very close to the seam because circular easing has an unbounded derivative there:
    /// its value moves like sqrt(h), so at h = 1e-4 the two sides sit 0.02 apart while still being
    /// perfectly continuous. h = 1e-6 puts that gap at 0.002, well inside the tolerance, while a
    /// genuine branch error stays large.
    [Fact]
    public void InOutVariantsAreContinuousAtTheSeam()
    {
        EasingFunction[] inOut =
        [
            EaseInOutQuadratic, EaseInOutCubic, EaseInOutQuartic,
            EaseInOutQuintic, EaseInOutSin, EaseInOutExponential,
            EaseInOutCircular, EaseInOutBack, EaseInOutBounce,
        ];

        for (int idx = 0; idx < inOut.Length; idx++)
        {
            float justBefore = inOut[idx](0.5f - 1.0e-6f);
            float justAfter = inOut[idx](0.5f + 1.0e-6f);
            Assert.True(
                NearlyEqual(justBefore, justAfter, 1.0e-2f),
                $"inOut[{idx}] before={justBefore} after={justAfter}");
        }
    }

    /// The families that are supposed to stay inside [0,1] do, and the ones that overshoot
    /// actually overshoot. Back and elastic exist precisely for that overshoot, so a version
    /// clamped into range would be silently wrong.
    [Fact]
    public void OvershootIsPresentOnlyWhereIntended()
    {
        EasingFunction[] bounded =
        [
            EaseInQuadratic, EaseOutQuadratic, EaseInCubic, EaseOutCubic,
            EaseInSin, EaseOutSin, EaseInCircular, EaseOutCircular,
            EaseInBounce, EaseOutBounce,
        ];

        foreach (EasingFunction f in bounded)
        {
            for (int i = 0; i <= 20; i++)
            {
                float t = (float)i / 20.0f;
                float v = f(t);
                Assert.True((v >= -1.0e-4f) && (v <= 1.0f + 1.0e-4f));
            }
        }

        // EaseInBack dips below zero on its way out of the gate.
        bool sawNegative = false;
        for (int i = 0; i <= 20; i++)
        {
            if (EaseInBack((float)i / 20.0f) < -1.0e-3f)
            {
                sawNegative = true;
            }
        }

        Assert.True(sawNegative);

        // EaseOutBack rises above one before settling.
        bool sawOvershoot = false;
        for (int i = 0; i <= 20; i++)
        {
            if (EaseOutBack((float)i / 20.0f) > 1.0f + 1.0e-3f)
            {
                sawOvershoot = true;
            }
        }

        Assert.True(sawOvershoot);

        // Elastic oscillates on both sides.
        bool elasticSwings = false;
        for (int i = 0; i <= 20; i++)
        {
            if (EaseOutElastic((float)i / 20.0f) > 1.0f + 1.0e-3f)
            {
                elasticSwings = true;
            }
        }

        Assert.True(elasticSwings);
    }

    /// The polynomial and trigonometric families rise monotonically. Bounce and the overshooting
    /// families are excluded because they are not supposed to.
    [Fact]
    public void MonotonicFamiliesNeverGoBackwards()
    {
        EasingFunction[] monotonic =
        [
            EaseInLinear, EaseInQuadratic, EaseOutQuadratic, EaseInOutQuadratic,
            EaseInCubic, EaseOutCubic, EaseInOutCubic,
            EaseInQuartic, EaseOutQuartic, EaseInQuintic, EaseOutQuintic,
            EaseInSin, EaseOutSin, EaseInOutSin,
            EaseInCircular, EaseOutCircular,
        ];

        foreach (EasingFunction f in monotonic)
        {
            float previous = f(0.0f);
            for (int i = 1; i <= 50; i++)
            {
                float v = f((float)i / 50.0f);
                Assert.True(v >= previous - 1.0e-5f);
                previous = v;
            }
        }
    }

    /// Bounce is piecewise over four segments, so a single midpoint sample cannot tell whether the
    /// later ones are wired up. These land one inside each.
    [Fact]
    public void BounceCoversAllFourSegments()
    {
        // The segment boundaries are at 1/2.75, 2/2.75 and 2.5/2.75.
        ReadOnlySpan<float> insideEach = [0.15f, 0.5f, 0.8f, 0.95f];
        bool previousWasFinite = true;
        foreach (float t in insideEach)
        {
            float v = EaseOutBounce(t);
            Assert.True((v >= 0.0f) && (v <= 1.0f));
            previousWasFinite = previousWasFinite && !float.IsNaN(v);
        }

        Assert.True(previousWasFinite);

        // Each segment peaks below 1 and the curve reaches 1 only at the end.
        Assert.Equal(1.0f, EaseOutBounce(1.0f));
        Assert.True(EaseOutBounce(0.99f) < 1.0f);

        // The first segment is the plain parabola.
        Assert.True(NearlyEqual(EaseOutBounce(0.2f), 7.5625f * 0.2f * 0.2f, 1.0e-5f));
    }

    /// The exponential and elastic families special-case their endpoints, so those branches need
    /// reaching separately from the general formula.
    [Fact]
    public void ExponentialAndElasticEndpointBranches()
    {
        Assert.Equal(0.0f, EaseInExponential(0.0f));
        Assert.Equal(1.0f, EaseOutExponential(1.0f));
        Assert.Equal(0.0f, EaseInOutExponential(0.0f));
        Assert.Equal(1.0f, EaseInOutExponential(1.0f));
        Assert.Equal(0.0f, EaseInElastic(0.0f));
        Assert.Equal(1.0f, EaseInElastic(1.0f));
        Assert.Equal(0.0f, EaseOutElastic(0.0f));
        Assert.Equal(1.0f, EaseOutElastic(1.0f));
        Assert.Equal(0.0f, EaseInOutElastic(0.0f));
        Assert.Equal(1.0f, EaseInOutElastic(1.0f));

        // Just inside the endpoint takes the general path and stays close.
        Assert.True(NearlyEqual(EaseInExponential(0.0001f), 0.0f, 1.0e-2f));
        Assert.True(NearlyEqual(EaseOutExponential(0.9999f), 1.0f, 1.0e-2f));
    }

    [Fact]
    public void LinearIsTheIdentity()
    {
        for (int i = 0; i <= 10; i++)
        {
            float t = (float)i / 10.0f;
            Assert.Equal(t, EaseInLinear(t));
            Assert.Equal(t, EaseOutLinear(t));
        }
    }
}
