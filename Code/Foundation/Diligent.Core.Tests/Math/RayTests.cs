using Xunit;
using static Diligent.Core.Math;

namespace Diligent.Core.Tests;

/// Ray and its intersections.
public class RayTests
{
    [Fact]
    public void Interpolate()
    {
        Ray a = new Ray(Float3.Zero, Float3.UnitX);
        Ray b = new Ray(new Float3(10.0f, 0.0f, 0.0f), Float3.UnitY);

        Ray mid = a.Interpolate(b, 0.5f);
        Assert.True(NearlyEqual(mid.Origin, new Float3(5.0f, 0.0f, 0.0f)));
        Assert.True(NearlyEqual(mid.Direction, new Float3(0.5f, 0.5f, 0.0f)));

        Assert.True(NearlyEqual(a.Interpolate(b, 0.0f).Origin, a.Origin));
        Assert.True(NearlyEqual(a.Interpolate(b, 1.0f).Origin, b.Origin));
    }

    [Fact]
    public void APointAlongTheRayIsItsDistanceFromTheOrigin()
    {
        Ray ray = new Ray(new Float3(1.0f, 2.0f, 3.0f), new Float3(0.0f, 0.0f, -1.0f));
        Assert.True(NearlyEqual(ray.PointAt(4.0f), new Float3(1.0f, 2.0f, -1.0f)));
        Assert.True(NearlyEqual(ray.PointAt(0.0f), ray.Origin));
    }

    [Fact]
    public void AgainstAPlane()
    {
        // The plane y = 0 with normal +Y, and a ray dropping onto it from above.
        Plane plane = Plane.FromPointNormal(Float3.Zero, Float3.UnitY);
        Ray down = new Ray(new Float3(0.0f, 5.0f, 0.0f), new Float3(0.0f, -1.0f, 0.0f));

        Assert.True(Intersects(down, plane, out float t));
        Assert.True(NearlyEqual(t, 5.0f));

        // Pointing away never hits.
        Ray up = new Ray(new Float3(0.0f, 5.0f, 0.0f), Float3.UnitY);
        Assert.False(Intersects(up, plane, out t));

        // Parallel to the plane never hits, even when it lies in it.
        Ray parallel = new Ray(new Float3(0.0f, 5.0f, 0.0f), Float3.UnitX);
        Assert.False(Intersects(parallel, plane, out t));

        // Starting on the plane is a hit at zero.
        Ray onIt = new Ray(Float3.Zero, new Float3(0.0f, -1.0f, 0.0f));
        Assert.True(Intersects(onIt, plane, out t));
        Assert.Equal(0.0f, t);
    }

    [Fact]
    public void AgainstASphere()
    {
        BoundingSphere sphere = new BoundingSphere(new Float3(0.0f, 0.0f, -10.0f), 2.0f);
        Ray forward = new Ray(Float3.Zero, new Float3(0.0f, 0.0f, -1.0f));

        Assert.True(Intersects(forward, sphere, out float t));
        Assert.True(NearlyEqual(t, 8.0f, 1.0e-3f));   // reaches the near surface

        // Pointing away misses even though the sphere is on the line.
        Ray backward = new Ray(Float3.Zero, new Float3(0.0f, 0.0f, 1.0f));
        Assert.False(Intersects(backward, sphere, out t));

        // Passing to one side misses.
        Ray beside = new Ray(new Float3(5.0f, 0.0f, 0.0f), new Float3(0.0f, 0.0f, -1.0f));
        Assert.False(Intersects(beside, sphere, out t));

        // Starting inside is a hit at zero.
        Ray inside = new Ray(new Float3(0.0f, 0.0f, -10.0f), Float3.UnitX);
        Assert.True(Intersects(inside, sphere, out t));
        Assert.Equal(0.0f, t);
    }

    [Fact]
    public void AgainstAnAABB()
    {
        AABB bounds = new AABB(
            new Float3(-1.0f, -1.0f, -1.0f), new Float3(1.0f, 1.0f, 1.0f));

        // Straight at a face.
        Assert.True(Intersects(
            new Ray(new Float3(0.0f, 0.0f, 5.0f), new Float3(0.0f, 0.0f, -1.0f)),
            bounds,
            out float t));
        Assert.True(NearlyEqual(t, 4.0f, 1.0e-3f));

        // Away from it.
        Assert.False(Intersects(
            new Ray(new Float3(0.0f, 0.0f, 5.0f), new Float3(0.0f, 0.0f, 1.0f)), bounds, out t));

        // Past the side.
        Assert.False(Intersects(
            new Ray(new Float3(5.0f, 5.0f, 5.0f), new Float3(0.0f, 0.0f, -1.0f)), bounds, out t));

        // Starting inside gives zero.
        Assert.True(Intersects(new Ray(Float3.Zero, Float3.UnitX), bounds, out t));
        Assert.Equal(0.0f, t);

        // A ray parallel to an axis but outside the slab on that axis misses, which is the branch
        // the zero-direction guard exists for.
        Assert.False(Intersects(
            new Ray(new Float3(0.0f, 5.0f, 0.0f), Float3.UnitX), bounds, out t));

        // The same direction, inside the slab, hits.
        Assert.True(Intersects(
            new Ray(new Float3(-5.0f, 0.0f, 0.0f), Float3.UnitX), bounds, out t));
        Assert.True(NearlyEqual(t, 4.0f, 1.0e-3f));
    }
}
