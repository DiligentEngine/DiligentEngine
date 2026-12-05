using System;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.Core.Tests;

/// Planes: signed distance, normalization, construction.
public class PlaneTests
{
    [Fact]
    public void PlaneSignedDistance()
    {
        // The XZ plane at y = 0, normal +Y.
        Plane plane = Plane.FromPointNormal(Float3.Zero, Float3.UnitY);
        Assert.True(NearlyEqual(plane.SignedDistance(new Float3(5.0f, 0.0f, -3.0f)), 0.0f));
        Assert.True(NearlyEqual(plane.SignedDistance(new Float3(0.0f, 2.0f, 0.0f)), 2.0f));
        Assert.True(NearlyEqual(plane.SignedDistance(new Float3(0.0f, -4.0f, 0.0f)), -4.0f));

        Plane unnormalized = new Plane(new Float3(0.0f, 3.0f, 0.0f), 0.0f);
        Assert.True(NearlyEqual(Length(unnormalized.Normalized().Normal), 1.0f));
    }

    /// A plane through the origin would not tell: d is zero there and an implementation that
    /// dropped the point term entirely would pass. This one is offset.
    [Fact]
    public void PlaneThroughAnOffsetPoint()
    {
        Plane plane = Plane.FromPointNormal(new Float3(0.0f, 5.0f, 0.0f), Float3.UnitY);
        Assert.True(NearlyEqual(plane.D, -5.0f));
        Assert.True(NearlyEqual(plane.SignedDistance(new Float3(0.0f, 5.0f, 0.0f)), 0.0f));
        Assert.True(NearlyEqual(plane.SignedDistance(new Float3(0.0f, 7.0f, 0.0f)), 2.0f));
        Assert.True(NearlyEqual(plane.SignedDistance(new Float3(0.0f, 1.0f, 0.0f)), -4.0f));

        // Normalizing an already-unit plane changes nothing.
        Plane n = plane.Normalized();
        Assert.True(NearlyEqual(n.Normal, plane.Normal));
        Assert.True(NearlyEqual(n.D, plane.D));

        // A degenerate normal is returned unchanged rather than producing infinities.
        Plane degenerate = new Plane(Float3.Zero, 3.0f);
        Assert.True(NearlyEqual(degenerate.Normalized().Normal, Float3.Zero));
        Assert.True(NearlyEqual(degenerate.Normalized().D, 3.0f));
    }

    /// Normalizing has to scale d as well as the normal. A plane with d = 0, or the offset case
    /// above with its unit normal, would not tell: scaling d is a no-op in both, so an
    /// implementation that left d alone passes. This one has a non-unit normal and a non-zero d,
    /// so the plane it describes only stays put if both scale.
    [Fact]
    public void PlaneNormalizedScalesDistanceToo()
    {
        // 3y + 6 = 0, which is the plane y = -2 with a normal of length 3.
        Plane unnormalized = new Plane(new Float3(0.0f, 3.0f, 0.0f), 6.0f);
        Plane n = unnormalized.Normalized();

        Assert.True(NearlyEqual(Length(n.Normal), 1.0f));
        Assert.True(NearlyEqual(n.D, 2.0f));

        // Same plane: the point y = -2 is still on it.
        Assert.True(NearlyEqual(n.SignedDistance(new Float3(0.0f, -2.0f, 0.0f)), 0.0f));

        // And distances are now in world units rather than scaled by the normal length.
        Assert.True(NearlyEqual(n.SignedDistance(Float3.Zero), 2.0f));
        Assert.True(NearlyEqual(n.SignedDistance(new Float3(0.0f, -5.0f, 0.0f)), -3.0f));
    }
}
