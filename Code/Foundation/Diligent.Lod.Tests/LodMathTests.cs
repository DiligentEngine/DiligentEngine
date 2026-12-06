using System;
using Diligent.Core;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.Lod.Tests;

/// The shared LOD selection maths. Mesh chains and terrain chunks both delegate here, so a
/// mistake in any of these three functions is a mistake everywhere at once.
public class LodMathTests
{
    private static bool Near(float a, float b, float tolerance = 0.01f) => Abs(a - b) <= tolerance;

    /// The Beef built this through a `float[3]*` and a helper, because a Beef span needed storage
    /// that outlived the call. A C# collection expression into a ReadOnlySpan is compiled to
    /// readonly data in the assembly, so the helper has nothing left to do.
    private static ReadOnlySpan<float> Thresholds => [1.0f, 0.25f, 0.05f];

    [Fact]
    public void PerspectiveCoverageHalvesWithDistance()
    {
        Float4x4 view = Float4x4.Identity();
        Float4x4 projection = Float4x4.PerspectiveFovRH(HalfPi, 1.0f, 0.1f, 1000.0f);

        float at10 = LodMath.ProjectedSphereCoverage(view, projection,
            new Float3(0, 0, -10.0f), 1.0f);
        float at20 = LodMath.ProjectedSphereCoverage(view, projection,
            new Float3(0, 0, -20.0f), 1.0f);

        Assert.True(Near(at10, 0.1f), $"coverage at 10 units was {at10}");
        Assert.True(Near(at20, at10 * 0.5f), "twice the distance is half the coverage");
    }

    /// The bias is in LOD bias units: each one halves the coverage, which pushes selection one
    /// level coarser.
    [Fact]
    public void BiasHalvesCoveragePerUnit()
    {
        Float4x4 view = Float4x4.Identity();
        Float4x4 projection = Float4x4.PerspectiveFovRH(HalfPi, 1.0f, 0.1f, 1000.0f);
        Float3 at = new Float3(0, 0, -10.0f);

        float plain = LodMath.ProjectedSphereCoverage(view, projection, at, 1.0f);
        float biased = LodMath.ProjectedSphereCoverage(view, projection, at, 1.0f, 1.0f);
        float twice = LodMath.ProjectedSphereCoverage(view, projection, at, 1.0f, 2.0f);

        Assert.True(Near(biased, plain * 0.5f), $"one unit of bias gave {biased}");
        Assert.True(Near(twice, plain * 0.25f), "two units halve it twice");

        // A negative bias pulls the other way, holding a finer level for longer.
        float finer = LodMath.ProjectedSphereCoverage(view, projection, at, 1.0f, -1.0f);
        Assert.True(Near(finer, plain * 2.0f));
    }

    /// Something at or behind the eye must produce a large finite coverage rather than a division
    /// by zero. It is about to be culled anyway; what matters is that selection does not produce
    /// a NaN that then propagates into the level index.
    [Fact]
    public void SomethingBehindTheEyeIsClampedNotDividedByZero()
    {
        Float4x4 view = Float4x4.Identity();
        Float4x4 projection = Float4x4.PerspectiveFovRH(HalfPi, 1.0f, 0.1f, 1000.0f);

        float behind = LodMath.ProjectedSphereCoverage(view, projection,
            new Float3(0, 0, 5.0f), 1.0f);
        Assert.True(behind > 0.0f, "clamped to a positive coverage");
        Assert.False(float.IsNaN(behind), "and not a NaN");

        float atEye = LodMath.ProjectedSphereCoverage(view, projection, Float3.Zero, 1.0f);
        Assert.True(atEye > 0.0f);
        Assert.False(float.IsNaN(atEye));
    }

    /// An orthographic projection has no perspective divide, so screen size does not change with
    /// distance. Getting this wrong makes shadow cascades pop as the light moves.
    [Fact]
    public void OrthographicCoverageIsDepthFree()
    {
        Float4x4 view = Float4x4.Identity();
        Float4x4 ortho = Float4x4.OrthographicRH(10.0f, 10.0f, 0.1f, 100.0f);

        float near = LodMath.ProjectedSphereCoverage(view, ortho, new Float3(0, 0, -1.0f), 1.0f);
        float far = LodMath.ProjectedSphereCoverage(view, ortho, new Float3(0, 0, -90.0f), 1.0f);

        Assert.True(Near(near, far, 0.0001f), $"near {near}, far {far}");
        Assert.True(near > 0.0f);
    }

    [Fact]
    public void TheThresholdWalkDescends()
    {
        Assert.Equal(0u, LodMath.SelectLevelByCoverage(Thresholds, 0.5f));
        Assert.Equal(1u, LodMath.SelectLevelByCoverage(Thresholds, 0.2f));
        Assert.Equal(2u, LodMath.SelectLevelByCoverage(Thresholds, 0.01f));
        Assert.Equal(2u, LodMath.SelectLevelByCoverage(Thresholds, 0.0f));
    }

    /// Exactly on a threshold stays on the FINER level. The comparison is strictly less than, so
    /// a value sitting on the boundary does not tip over.
    [Fact]
    public void ExactlyOnAThresholdStaysFiner()
    {
        Assert.Equal(0u, LodMath.SelectLevelByCoverage(Thresholds, 0.25f));
        Assert.Equal(1u, LodMath.SelectLevelByCoverage(Thresholds, 0.05f));
    }

    /// Degenerate tables answer level 0 rather than reading past themselves.
    [Fact]
    public void DegenerateThresholdsSelectLevelZero()
    {
        Assert.Equal(0u, LodMath.SelectLevelByCoverage(ReadOnlySpan<float>.Empty, 0.0f));
        Assert.Equal(0u, LodMath.SelectLevelByCoverage([1.0f], 0.0f));
    }

    /// A table that is not descending stops the walk where it breaks. Malformed data then renders
    /// too FINE, which costs performance, rather than too coarse, which is visible.
    [Fact]
    public void ANonDescendingTableStopsTheWalk()
    {
        ReadOnlySpan<float> rising = [1.0f, 0.25f, 0.9f];

        Assert.Equal(0u, LodMath.SelectLevelByCoverage(rising, 0.5f));
        Assert.Equal(2u, LodMath.SelectLevelByCoverage(rising, 0.2f));
    }

    [Fact]
    public void HysteresisHoldsThePreviousLevelNearABoundary()
    {
        // Just under the 0.25 boundary: the raw pick is level 1, but a viewer that was on level 0
        // stays there rather than flickering.
        Assert.Equal(0u, LodMath.ApplyCoverageHysteresis(Thresholds, 0.246f, 1, 0));

        // And just over it, a viewer already on level 1 stays on 1.
        Assert.Equal(1u, LodMath.ApplyCoverageHysteresis(Thresholds, 0.253f, 0, 1));
    }

    /// Away from any boundary the raw selection wins, so a level cannot be pinned by a value that
    /// has long since stopped applying.
    [Fact]
    public void HysteresisDoesNotPinAStaleLevel()
    {
        Assert.Equal(0u, LodMath.ApplyCoverageHysteresis(Thresholds, 0.8f, 0, 2));
        Assert.Equal(2u, LodMath.ApplyCoverageHysteresis(Thresholds, 0.01f, 2, 0));
        Assert.Equal(1u, LodMath.ApplyCoverageHysteresis(Thresholds, 0.246f, 1, 1));
    }

    /// A wider band holds a level across a larger coverage swing, and a zero band is the same as
    /// no hysteresis at all.
    [Fact]
    public void TheBandWidthDecidesHowFarALevelHolds()
    {
        // 0.30 is well clear of 0.25 for the default band, so level 1 cannot hold.
        Assert.Equal(0u, LodMath.ApplyCoverageHysteresis(Thresholds, 0.30f, 0, 1));

        // A band wide enough to reach the boundary holds it.
        Assert.Equal(1u, LodMath.ApplyCoverageHysteresis(Thresholds, 0.30f, 0, 1, 0.25f));

        // And with no band, the raw pick always wins.
        Assert.Equal(1u, LodMath.ApplyCoverageHysteresis(Thresholds, 0.246f, 1, 0, 0.0f));
    }
}
