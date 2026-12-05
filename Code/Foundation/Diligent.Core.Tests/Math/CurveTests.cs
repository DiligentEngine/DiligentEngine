using System;
using System.Runtime.InteropServices;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.Core.Tests;

/// The curve: keys, evaluation and clamping, Clear, mixed interpolation modes across a single
/// curve, and per-segment tangents.
public class CurveTests
{
    [Fact]
    public void EmptyAndSingleKey()
    {
        Curve empty = new Curve();
        Assert.True(empty.IsEmpty);
        Assert.Equal(0.0f, empty.Evaluate(0.0f));
        Assert.Equal(0.0f, empty.Duration);

        Curve one = new Curve();
        one.AddKey(new CurveKey(0.5f, 7.0f));
        Assert.Equal(1, one.KeyCount);
        Assert.Equal(7.0f, one.Evaluate(0.0f));    // clamped before
        Assert.Equal(7.0f, one.Evaluate(0.5f));    // at the key
        Assert.Equal(7.0f, one.Evaluate(10.0f));   // clamped after
        Assert.Equal(0.5f, one.Duration);
    }

    [Fact]
    public void LinearInterpolationExactHitsAndEndClamp()
    {
        Curve c = new Curve();
        c.AddKey(new CurveKey(0.0f, 0.0f));
        c.AddKey(new CurveKey(1.0f, 10.0f));
        c.AddKey(new CurveKey(2.0f, 20.0f));

        // Exact key hits.
        Assert.True(NearlyEqual(c.Evaluate(0.0f), 0.0f));
        Assert.True(NearlyEqual(c.Evaluate(1.0f), 10.0f));
        Assert.True(NearlyEqual(c.Evaluate(2.0f), 20.0f));

        // Between keys.
        Assert.True(NearlyEqual(c.Evaluate(0.5f), 5.0f));
        Assert.True(NearlyEqual(c.Evaluate(1.25f), 12.5f));

        // Clamped outside the range.
        Assert.True(NearlyEqual(c.Evaluate(-1.0f), 0.0f));
        Assert.True(NearlyEqual(c.Evaluate(5.0f), 20.0f));
        Assert.True(NearlyEqual(c.Duration, 2.0f));
    }

    [Fact]
    public void ConstantInterpolationHoldsTheLeftValue()
    {
        Curve c = new Curve();
        c.AddKey(new CurveKey(0.0f, 1.0f, CurveKeyInterpolation.Constant));
        c.AddKey(new CurveKey(1.0f, 9.0f, CurveKeyInterpolation.Constant));

        // The left key's mode drives the segment: hold 1.0 across [0,1), jump at the key.
        Assert.True(NearlyEqual(c.Evaluate(0.0f), 1.0f));
        Assert.True(NearlyEqual(c.Evaluate(0.5f), 1.0f));
        Assert.True(NearlyEqual(c.Evaluate(0.999f), 1.0f));
        Assert.True(NearlyEqual(c.Evaluate(1.0f), 9.0f));
    }

    [Fact]
    public void CubicHermiteWithFlatTangentsIsSmoothstep()
    {
        // Zero tangents at both ends over [0,1] with values 0..1 reduce Hermite to smoothstep,
        // 3t^2 - 2t^3.
        Curve c = new Curve();
        c.AddKey(new CurveKey(0.0f, 0.0f, CurveKeyInterpolation.Cubic, 0.0f, 0.0f));
        c.AddKey(new CurveKey(1.0f, 1.0f, CurveKeyInterpolation.Cubic, 0.0f, 0.0f));

        Assert.True(NearlyEqual(c.Evaluate(0.0f), 0.0f));
        Assert.True(NearlyEqual(c.Evaluate(1.0f), 1.0f));
        Assert.True(NearlyEqual(c.Evaluate(0.5f), 0.5f));
        Assert.True(NearlyEqual(c.Evaluate(0.25f), 0.15625f));   // 3*.0625 - 2*.015625

        // Smoothstep is symmetric: f(t) + f(1-t) == 1.
        Assert.True(NearlyEqual(c.Evaluate(0.25f) + c.Evaluate(0.75f), 1.0f));
    }

    [Fact]
    public void CubicWithMatchedLinearTangentsIsTheStraightLine()
    {
        // Tangent equal to the slope at both ends collapses the cubic onto the line through the
        // endpoints, which also pins that tangents are scaled by the segment length rather than
        // used raw.
        Curve c = new Curve();
        float slope = 5.0f;   // (10 - 0) / (2 - 0)
        c.AddKey(new CurveKey(0.0f, 0.0f, CurveKeyInterpolation.Cubic, slope, slope));
        c.AddKey(new CurveKey(2.0f, 10.0f, CurveKeyInterpolation.Cubic, slope, slope));

        Assert.True(NearlyEqual(c.Evaluate(0.5f), 2.5f, 1.0e-5f));
        Assert.True(NearlyEqual(c.Evaluate(1.0f), 5.0f, 1.0e-5f));
        Assert.True(NearlyEqual(c.Evaluate(1.5f), 7.5f, 1.0e-5f));
    }

    [Fact]
    public void AddKeyKeepsKeysSorted()
    {
        Curve c = new Curve();
        c.AddKey(new CurveKey(2.0f, 20.0f));
        c.AddKey(new CurveKey(0.0f, 0.0f));
        c.AddKey(new CurveKey(1.0f, 10.0f));

        Assert.Equal(3, c.KeyCount);
        Assert.True(NearlyEqual(c.Keys[0].Time, 0.0f));
        Assert.True(NearlyEqual(c.Keys[1].Time, 1.0f));
        Assert.True(NearlyEqual(c.Keys[2].Time, 2.0f));

        // Sampling still works after out-of-order inserts.
        Assert.True(NearlyEqual(c.Evaluate(0.5f), 5.0f));
        Assert.True(NearlyEqual(c.Evaluate(1.5f), 15.0f));
    }

    [Fact]
    public void CoincidentKeysJumpToTheLaterValue()
    {
        Curve c = new Curve();
        c.AddKey(new CurveKey(0.0f, 0.0f));
        c.AddKey(new CurveKey(1.0f, 5.0f));
        c.AddKey(new CurveKey(1.0f, 50.0f));   // the same time: a hard step

        Assert.True(NearlyEqual(c.Evaluate(0.5f), 2.5f));

        // At the coincident pair the segment is degenerate, so the later value wins.
        Assert.True(NearlyEqual(c.Evaluate(1.0f), 50.0f));
    }

    /// The degenerate-segment guard is only reachable for keys that are near-coincident rather
    /// than exactly so: with equal times the segment scan advances past both, and a sample at that
    /// time is answered by the end clamp or the following segment. Without the guard, dividing by
    /// a segment of 5e-7 makes localT enormous and the interpolation explodes.
    [Fact]
    public void NearCoincidentKeysDoNotDivideByAlmostZero()
    {
        Curve c = new Curve();
        c.AddKey(new CurveKey(0.0f, 0.0f));
        c.AddKey(new CurveKey(1.0f, 5.0f));
        c.AddKey(new CurveKey(1.0000005f, 50.0f));   // 5e-7 later, under the 1e-6 guard
        c.AddKey(new CurveKey(2.0f, 60.0f));

        // Sampling inside the degenerate segment yields the later value, not a number scaled by
        // 1/5e-7.
        float v = c.Evaluate(1.0000002f);
        Assert.True(NearlyEqual(v, 50.0f), $"expected 50, got {v}");

        // The keys on either side are unaffected.
        Assert.True(NearlyEqual(c.Evaluate(0.5f), 2.5f));
        Assert.True(NearlyEqual(c.Evaluate(2.0f), 60.0f));
    }

    /// Insertion is stable for equal times: a key added later lands after existing keys at the
    /// same time. That ordering is what makes the coincident-key step deterministic rather than
    /// dependent on insertion order.
    [Fact]
    public void EqualTimeInsertionIsStable()
    {
        Curve c = new Curve();
        c.AddKey(new CurveKey(1.0f, 1.0f));
        c.AddKey(new CurveKey(1.0f, 2.0f));
        c.AddKey(new CurveKey(1.0f, 3.0f));

        Assert.Equal(3, c.KeyCount);
        Assert.True(NearlyEqual(c.Keys[0].Value, 1.0f));
        Assert.True(NearlyEqual(c.Keys[1].Value, 2.0f));
        Assert.True(NearlyEqual(c.Keys[2].Value, 3.0f));
    }

    /// Each segment reads its own left key's mode, so a curve can mix them; a curve whose keys all
    /// share one mode would not tell.
    [Fact]
    public void InterpolationIsPerSegment()
    {
        Curve c = new Curve();
        c.AddKey(new CurveKey(0.0f, 0.0f, CurveKeyInterpolation.Linear));
        c.AddKey(new CurveKey(1.0f, 10.0f, CurveKeyInterpolation.Constant));
        c.AddKey(new CurveKey(2.0f, 20.0f, CurveKeyInterpolation.Linear));

        // First segment lerps.
        Assert.True(NearlyEqual(c.Evaluate(0.5f), 5.0f));

        // Second holds, because its left key is Constant.
        Assert.True(NearlyEqual(c.Evaluate(1.5f), 10.0f));
        Assert.True(NearlyEqual(c.Evaluate(1.99f), 10.0f));

        // And the final key is still reached exactly.
        Assert.True(NearlyEqual(c.Evaluate(2.0f), 20.0f));
    }

    /// tangentOut belongs to the left key and tangentIn to the right one. A version that read both
    /// from the same key would still pass the matched-tangent cases above, where every tangent is
    /// equal.
    [Fact]
    public void CubicUsesOutOfTheLeftKeyAndInOfTheRight()
    {
        // Leaving flat and arriving steep is not the same curve as the reverse.
        Curve flatThenSteep = new Curve();
        flatThenSteep.AddKey(new CurveKey(0.0f, 0.0f, CurveKeyInterpolation.Cubic, 0.0f, 0.0f));
        flatThenSteep.AddKey(new CurveKey(1.0f, 1.0f, CurveKeyInterpolation.Cubic, 3.0f, 0.0f));

        Curve steepThenFlat = new Curve();
        steepThenFlat.AddKey(new CurveKey(0.0f, 0.0f, CurveKeyInterpolation.Cubic, 0.0f, 3.0f));
        steepThenFlat.AddKey(new CurveKey(1.0f, 1.0f, CurveKeyInterpolation.Cubic, 0.0f, 0.0f));

        Assert.False(NearlyEqual(
            flatThenSteep.Evaluate(0.5f), steepThenFlat.Evaluate(0.5f), 0.01f));

        // Both still hit their endpoints exactly.
        Assert.True(NearlyEqual(flatThenSteep.Evaluate(0.0f), 0.0f));
        Assert.True(NearlyEqual(flatThenSteep.Evaluate(1.0f), 1.0f));
    }

    [Fact]
    public void ClearEmptiesTheCurve()
    {
        Curve c = new Curve();
        c.AddKey(new CurveKey(0.0f, 1.0f));
        c.AddKey(new CurveKey(1.0f, 2.0f));
        Assert.False(c.IsEmpty);

        c.Clear();
        Assert.True(c.IsEmpty);
        Assert.Equal(0, c.KeyCount);
        Assert.Equal(0.0f, c.Duration);
        Assert.Equal(0.0f, c.Evaluate(0.5f));
    }

    /// EvaluateCurve over a span of keys is the curve's own sampling, so a caller holding keys of
    /// its own (a particle curve, an editor's canvas) plays what a Curve plays.
    [Fact]
    public void EvaluateCurveOverASpanOfKeysIsTheCurvesOwnSampling()
    {
        ReadOnlySpan<CurveKey> keys =
        [
            new CurveKey(0.0f, 0.0f, CurveKeyInterpolation.Cubic, 1.0f, 1.0f),
            new CurveKey(1.0f, 2.0f, CurveKeyInterpolation.Constant),
            new CurveKey(2.0f, 4.0f),
        ];

        Curve curve = new Curve();
        foreach (CurveKey key in keys)
        {
            curve.AddKey(key);
        }

        for (float t = -0.5f; t <= 2.5f; t += 0.25f)
        {
            Assert.True(NearlyEqual(EvaluateCurve(keys, t), curve.Evaluate(t)));
        }

        Assert.Equal(0.0f, EvaluateCurve(ReadOnlySpan<CurveKey>.Empty, 1.0f));
        Assert.True(NearlyEqual(HermiteBasis(1.0f, 0.0f, 3.0f, 0.0f, 0.5f), 2.0f));
    }

    /// Auto takes the slope between its neighbours (to its one neighbour at an end), Smooth sets in
    /// from out, Flat zeroes both, and Broken keeps what was set, which is also what a key read
    /// from older data is.
    [Fact]
    public void TangentModesSetTheTangentsByKind()
    {
        Span<CurveKey> keys =
        [
            new CurveKey(0.0f, 0.0f, CurveKeyInterpolation.Cubic),
            new CurveKey(1.0f, 1.0f, CurveKeyInterpolation.Cubic),
            new CurveKey(3.0f, 5.0f, CurveKeyInterpolation.Cubic),
            new CurveKey(4.0f, 5.0f, CurveKeyInterpolation.Cubic),
        ];

        for (int i = 0; i < keys.Length; i++)
        {
            keys[i].TangentMode = CurveTangentMode.Auto;
        }

        keys[2].TangentMode = CurveTangentMode.Smooth;
        keys[2].TangentIn = 9.0f;
        keys[2].TangentOut = 0.5f;
        keys[3].TangentMode = CurveTangentMode.Broken;
        keys[3].TangentIn = 7.0f;
        keys[3].TangentOut = -7.0f;
        ApplyCurveTangentModes(keys);

        // An end: the slope to its one neighbour.
        Assert.True(NearlyEqual(keys[0].TangentOut, 1.0f));
        Assert.True(NearlyEqual(keys[1].TangentIn, 5.0f / 3.0f));    // (5 - 0) / (3 - 0)
        Assert.True(NearlyEqual(keys[1].TangentOut, 5.0f / 3.0f));
        Assert.True(NearlyEqual(keys[2].TangentIn, 0.5f));           // smooth: in follows out
        Assert.True(NearlyEqual(keys[2].TangentOut, 0.5f));
        Assert.True(NearlyEqual(keys[3].TangentIn, 7.0f));           // broken: as set
        Assert.True(NearlyEqual(keys[3].TangentOut, -7.0f));

        Curve curve = new Curve();
        curve.AddKey(new CurveKey(0.0f, 0.0f, CurveKeyInterpolation.Cubic, 3.0f, 3.0f));

        // Beef's List indexer hands back a reference, so the Beef wrote
        // `curve.Keys[0].TangentMode = .Flat`. A C# List indexer hands back a copy, which the
        // compiler will not let a field assignment go through, so the mutation goes through a span
        // over the list instead.
        CollectionsMarshal.AsSpan(curve.Keys)[0].TangentMode = CurveTangentMode.Flat;
        curve.ApplyTangentModes();
        Assert.Equal(0.0f, curve.Keys[0].TangentIn);
        Assert.Equal(0.0f, curve.Keys[0].TangentOut);
        Assert.Equal(CurveTangentMode.Broken, new CurveKey().TangentMode);
    }
}
