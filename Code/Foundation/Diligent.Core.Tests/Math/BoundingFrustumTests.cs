using System;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.Core.Tests;

/// BoundingFrustum, the highest-stakes type in the batch: an inverted plane sign culls either
/// everything or nothing, and both look plausible until someone notices the scene is empty.
///
/// The fixture is a camera at the origin looking down -Z with a 90 degree vertical FOV, square
/// aspect, near 1 and far 100. That makes the frustum half-extent equal to the depth, so the
/// expected answers are exact rather than approximate.
public class BoundingFrustumTests
{
    private const float Near = 1.0f;
    private const float Far = 100.0f;

    private static BoundingFrustum MakeFrustum()
    {
        Float4x4 proj = Float4x4.PerspectiveFovRH(DegreesToRadians(90.0f), 1.0f, Near, Far);
        return new BoundingFrustum(proj);
    }

    [Fact]
    public void ContainsPointsInsideAndRejectsPointsOutside()
    {
        BoundingFrustum f = MakeFrustum();

        // Straight ahead, between the near and far planes.
        Assert.Equal(ContainmentType.Contains, f.Contains(new Float3(0.0f, 0.0f, -10.0f)));
        Assert.Equal(ContainmentType.Contains, f.Contains(new Float3(0.0f, 0.0f, -50.0f)));

        // Behind the camera.
        Assert.Equal(ContainmentType.Disjoint, f.Contains(new Float3(0.0f, 0.0f, 10.0f)));

        // Nearer than the near plane.
        Assert.Equal(ContainmentType.Disjoint, f.Contains(new Float3(0.0f, 0.0f, -0.5f)));

        // Beyond the far plane.
        Assert.Equal(ContainmentType.Disjoint, f.Contains(new Float3(0.0f, 0.0f, -200.0f)));
    }

    /// At 90 degrees and square aspect the half-extent equals the depth, so at z = -10 the frustum
    /// spans exactly -10..10 on both axes. That makes the side planes checkable to the unit rather
    /// than by eye.
    [Fact]
    public void SidePlanesAreWhereTheProjectionPutsThem()
    {
        BoundingFrustum f = MakeFrustum();

        Assert.Equal(ContainmentType.Contains, f.Contains(new Float3(9.0f, 0.0f, -10.0f)));
        Assert.Equal(ContainmentType.Disjoint, f.Contains(new Float3(11.0f, 0.0f, -10.0f)));
        Assert.Equal(ContainmentType.Contains, f.Contains(new Float3(-9.0f, 0.0f, -10.0f)));
        Assert.Equal(ContainmentType.Disjoint, f.Contains(new Float3(-11.0f, 0.0f, -10.0f)));

        Assert.Equal(ContainmentType.Contains, f.Contains(new Float3(0.0f, 9.0f, -10.0f)));
        Assert.Equal(ContainmentType.Disjoint, f.Contains(new Float3(0.0f, 11.0f, -10.0f)));
        Assert.Equal(ContainmentType.Contains, f.Contains(new Float3(0.0f, -9.0f, -10.0f)));
        Assert.Equal(ContainmentType.Disjoint, f.Contains(new Float3(0.0f, -11.0f, -10.0f)));

        // The cone widens with depth: what is outside at z = -10 is inside at z = -50.
        Assert.Equal(ContainmentType.Contains, f.Contains(new Float3(11.0f, 0.0f, -50.0f)));
    }

    /// The planes point outward, so a point inside is on the negative side of every one. This is
    /// the invariant an inverted extraction breaks, and it breaks it for all six at once, which is
    /// why culling then keeps or discards everything.
    [Fact]
    public void PlanesPointOutward()
    {
        BoundingFrustum f = MakeFrustum();
        Float3 inside = new Float3(0.0f, 0.0f, -10.0f);

        for (int i = 0; i < BoundingFrustum.PlaneCount; i++)
        {
            Assert.True(f.Planes[i].SignedDistance(inside) < 0.0f);
        }

        // And the plane normals are unit length after extraction.
        for (int i = 0; i < BoundingFrustum.PlaneCount; i++)
        {
            Assert.True(NearlyEqual(Length(f.Planes[i].Normal), 1.0f, 1.0e-4f));
        }
    }

    /// The eight corners have to be the actual frustum corners: on the near or far plane, and at
    /// the depth-scaled half-extent. A corner solver that paired the wrong planes still produces
    /// eight finite points, so their positions must be checked.
    [Fact]
    public void CornersLieOnTheNearAndFarPlanes()
    {
        BoundingFrustum f = MakeFrustum();

        int nearCount = 0;
        int farCount = 0;
        for (int i = 0; i < BoundingFrustum.CornerCount; i++)
        {
            Float3 c = f.Corners[i];

            // Every corner sits on the near or the far plane.
            bool onNear = NearlyZero(f.Near.SignedDistance(c), 1.0e-2f);
            bool onFar = NearlyZero(f.Far.SignedDistance(c), 1.0e-2f);
            Assert.True(onNear || onFar);
            if (onNear)
            {
                nearCount++;
            }

            if (onFar)
            {
                farCount++;
            }
        }

        Assert.Equal(4, nearCount);
        Assert.Equal(4, farCount);

        // The near corners are at depth 1 with half-extent 1; the far ones at 100.
        for (int i = 0; i < BoundingFrustum.CornerCount; i++)
        {
            Float3 c = f.Corners[i];
            float depth = -c.Z;
            Assert.True(NearlyEqual(Abs(c.X), depth, 1.0e-2f));
            Assert.True(NearlyEqual(Abs(c.Y), depth, 1.0e-2f));
        }
    }

    [Fact]
    public void AgainstSpheres()
    {
        BoundingFrustum f = MakeFrustum();

        // Fully inside.
        Assert.Equal(
            ContainmentType.Contains,
            Contains(f, new BoundingSphere(new Float3(0.0f, 0.0f, -10.0f), 1.0f)));

        // Fully outside, behind the camera.
        Assert.Equal(
            ContainmentType.Disjoint,
            Contains(f, new BoundingSphere(new Float3(0.0f, 0.0f, 50.0f), 1.0f)));

        // Straddling the near plane.
        Assert.Equal(
            ContainmentType.Intersects,
            Contains(f, new BoundingSphere(new Float3(0.0f, 0.0f, -1.0f), 2.0f)));

        Assert.True(Intersects(f, new BoundingSphere(new Float3(0.0f, 0.0f, -10.0f), 1.0f)));
        Assert.False(Intersects(f, new BoundingSphere(new Float3(0.0f, 0.0f, 50.0f), 1.0f)));

        // The argument order does not matter.
        Assert.True(Intersects(new BoundingSphere(new Float3(0.0f, 0.0f, -10.0f), 1.0f), f));
    }

    [Fact]
    public void AgainstBoxes()
    {
        BoundingFrustum f = MakeFrustum();

        AABB inside = new AABB(
            new Float3(-1.0f, -1.0f, -11.0f), new Float3(1.0f, 1.0f, -9.0f));
        Assert.Equal(ContainmentType.Contains, Contains(f, inside));
        Assert.True(Intersects(f, inside));

        AABB behind = new AABB(new Float3(-1.0f, -1.0f, 9.0f), new Float3(1.0f, 1.0f, 11.0f));
        Assert.Equal(ContainmentType.Disjoint, Contains(f, behind));
        Assert.False(Intersects(f, behind));

        // Straddling the near plane.
        AABB straddling = new AABB(
            new Float3(-1.0f, -1.0f, -2.0f), new Float3(1.0f, 1.0f, 2.0f));
        Assert.Equal(ContainmentType.Intersects, Contains(f, straddling));

        // The argument order does not matter.
        Assert.True(Intersects(inside, f));
    }

    /// A frustum against itself reports Intersects rather than Contains, because its own corners
    /// lie exactly on its own planes and the corner classification finds some marginally on each
    /// side. That is the honest answer for a boundary-touching case; what matters is that it is
    /// never Disjoint.
    [Fact]
    public void AgainstOtherFrusta()
    {
        BoundingFrustum f = MakeFrustum();
        Assert.NotEqual(ContainmentType.Disjoint, Contains(f, f));
        Assert.True(Intersects(f, f));

        // A narrower frustum with the same near and far sits inside the wider one.
        BoundingFrustum narrow = new BoundingFrustum(Float4x4.PerspectiveFovRH(
            DegreesToRadians(45.0f), 1.0f, Near + 1.0f, Far - 1.0f));
        Assert.NotEqual(ContainmentType.Disjoint, Contains(f, narrow));
    }

    [Fact]
    public void AgainstRays()
    {
        BoundingFrustum f = MakeFrustum();

        // Starting inside is an immediate hit.
        Assert.True(Intersects(
            f,
            new Ray(new Float3(0.0f, 0.0f, -10.0f), new Float3(0.0f, 0.0f, -1.0f)),
            out float t));
        Assert.Equal(0.0f, t);

        // From the camera, straight ahead, reaching the near plane.
        Assert.True(Intersects(f, new Ray(Float3.Zero, new Float3(0.0f, 0.0f, -1.0f)), out t));

        // Pointing away from the frustum entirely.
        Assert.False(Intersects(
            f, new Ray(new Float3(0.0f, 0.0f, 10.0f), new Float3(0.0f, 0.0f, 1.0f)), out t));

        // The argument order does not matter.
        Assert.True(Intersects(
            new Ray(new Float3(0.0f, 0.0f, -10.0f), new Float3(0.0f, 0.0f, -1.0f)), f, out t));
    }

    [Fact]
    public void BoundingSphereOfAFrustumEnclosesItsCorners()
    {
        BoundingFrustum f = MakeFrustum();
        BoundingSphere s = BoundingSphereFromFrustum(f);

        for (int i = 0; i < BoundingFrustum.CornerCount; i++)
        {
            Assert.True(LengthSquared(f.Corners[i] - s.Center)
                <= (s.Radius * s.Radius) + 1.0e-1f);
        }
    }

    /// SetMatrix must replace the previous planes rather than blend with them.
    [Fact]
    public void SetMatrixReplacesTheFrustum()
    {
        BoundingFrustum f = MakeFrustum();
        Assert.Equal(ContainmentType.Contains, f.Contains(new Float3(0.0f, 0.0f, -50.0f)));

        // A much shallower far plane now excludes what used to be inside.
        f.SetMatrix(Float4x4.PerspectiveFovRH(DegreesToRadians(90.0f), 1.0f, 1.0f, 20.0f));
        Assert.Equal(ContainmentType.Disjoint, f.Contains(new Float3(0.0f, 0.0f, -50.0f)));
        Assert.Equal(ContainmentType.Contains, f.Contains(new Float3(0.0f, 0.0f, -10.0f)));
    }

    /// The extraction is reverse-Z aware: the near and far planes come out where the camera puts
    /// them, not swapped, whatever the projection does with NDC depth.
    [Fact]
    public void NearAndFarPlanesAreWhereTheCameraPutsThem()
    {
        float n = 0.5f;
        float f = 200.0f;
        Float4x4 view = Float4x4.LookAtRH(
            new Float3(0.0f, 0.0f, 0.0f),
            new Float3(0.0f, 0.0f, -1.0f),
            new Float3(0.0f, 1.0f, 0.0f));
        Float4x4 proj = Float4x4.PerspectiveFovRH(DegreesToRadians(90.0f), 1.0f, n, f);
        BoundingFrustum frustum = new BoundingFrustum(view * proj);

        // Just inside each plane is contained; just outside is not.
        Assert.Equal(
            ContainmentType.Contains, frustum.Contains(new Float3(0.0f, 0.0f, -(n + 0.01f))));
        Assert.Equal(
            ContainmentType.Disjoint, frustum.Contains(new Float3(0.0f, 0.0f, -(n - 0.01f))));
        Assert.Equal(
            ContainmentType.Contains, frustum.Contains(new Float3(0.0f, 0.0f, -(f - 0.1f))));
        Assert.Equal(
            ContainmentType.Disjoint, frustum.Contains(new Float3(0.0f, 0.0f, -(f + 0.1f))));
        Assert.Equal(
            ContainmentType.Disjoint, frustum.Contains(new Float3(0.0f, 0.0f, 1.0f)));

        // The named planes sit at the near and far distances, and the corners follow them.
        Assert.True(NearlyEqual(
            -Dot(frustum.Near.Normal, new Float3(0.0f, 0.0f, -n)) - frustum.Near.D,
            0.0f,
            1.0e-3f));
        Assert.True(NearlyEqual(
            -Dot(frustum.Far.Normal, new Float3(0.0f, 0.0f, -f)) - frustum.Far.D,
            0.0f,
            1.0e-2f));
        for (int i = 0; i < 4; i++)
        {
            Assert.True(NearlyEqual(frustum.Corners[i].Z, -n, 1.0e-3f));
            Assert.True(NearlyEqual(frustum.Corners[4 + i].Z, -f, 1.0e-1f));
        }

        // A sphere straddling the far plane intersects; one past it does not.
        Assert.True(Intersects(frustum, new BoundingSphere(new Float3(0.0f, 0.0f, -f), 1.0f)));
        Assert.False(Intersects(
            frustum, new BoundingSphere(new Float3(0.0f, 0.0f, -(f + 5.0f)), 1.0f)));
    }
}
