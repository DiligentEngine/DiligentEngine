namespace Diligent.Core.Tests;

using System;
using System.Runtime.CompilerServices;
using Xunit;
using static Diligent.Core.Math;
using Math = Diligent.Core.Math;

/// Float4x4. NearlyEqual is an absolute comparison, so the epsilons here are chosen for the
/// magnitudes involved.
public class Float4x4Tests
{
    /// Sixteen contiguous floats, in row-major order. Not in the Beef, which had no size assertion
    /// for this type, but AsSpan hands out sixteen floats starting at the first element and a GPU
    /// upload copies them straight through, so the layout is a contract either way.
    [Fact]
    public void LayoutIsSixteenPackedRowMajorFloats()
    {
        Assert.Equal(64, Unsafe.SizeOf<Float4x4>());

        Float4x4 m = Float4x4.Translation(new Float3(7.0f, 8.0f, 9.0f));
        ReadOnlySpan<float> flat = m.AsReadOnlySpan();
        Assert.Equal(16, flat.Length);
        Assert.Equal(1.0f, flat[0]);    // m00
        Assert.Equal(7.0f, flat[12]);   // m30, the first element of the translation row
        Assert.Equal(8.0f, flat[13]);
        Assert.Equal(9.0f, flat[14]);
        Assert.Equal(1.0f, flat[15]);

        // AsSpan writes through to the matrix, which is what a raw copy into one relies on.
        m.AsSpan()[12] = 70.0f;
        Assert.Equal(70.0f, m.M[3][0]);
    }

    [Fact]
    public void IdentityAndMultiply()
    {
        Float4x4 id = Float4x4.Identity();
        Float4x4 t = Float4x4.Translation(new Float3(1.0f, 2.0f, 3.0f));

        Assert.True(NearlyEqual(id * t, t));
        Assert.True(NearlyEqual(t * id, t));
    }

    [Fact]
    public void TranslationLivesInTheLastRow()
    {
        Float4x4 t = Float4x4.Translation(new Float3(10.0f, 20.0f, 30.0f));
        Assert.Equal(10.0f, t.M[3][0]);
        Assert.Equal(20.0f, t.M[3][1]);
        Assert.Equal(30.0f, t.M[3][2]);

        Float3 p = TransformPoint(new Float3(1.0f, 1.0f, 1.0f), t);
        Assert.True(NearlyEqual(p, new Float3(11.0f, 21.0f, 31.0f)));

        // Directions ignore translation.
        Assert.True(NearlyEqual(
            TransformDirection(new Float3(1.0f, 0.0f, 0.0f), t),
            new Float3(1.0f, 0.0f, 0.0f)));
    }

    [Fact]
    public void RotationMapsAxesUnderRowVectors()
    {
        Float4x4 rz = Float4x4.RotationZ(DegreesToRadians(90.0f));
        Assert.True(NearlyEqual(TransformDirection(Float3.UnitX, rz), Float3.UnitY));

        Float4x4 ry = Float4x4.RotationY(DegreesToRadians(90.0f));
        // RotationY(90) maps +Z to +X.
        Assert.True(NearlyEqual(TransformDirection(Float3.UnitZ, ry), Float3.UnitX));
    }

    /// RotationX on its own: a matrix with its sign convention flipped would pass the Y and Z
    /// cases and fail here.
    [Fact]
    public void RotationXMapsYToZ()
    {
        Float4x4 rx = Float4x4.RotationX(DegreesToRadians(90.0f));
        Assert.True(NearlyEqual(TransformDirection(Float3.UnitY, rx), Float3.UnitZ));
        Assert.True(NearlyEqual(TransformDirection(Float3.UnitZ, rx), -Float3.UnitY));
    }

    [Fact]
    public void CompositionReadsLeftToRight()
    {
        // v * (S * T): scale first, then translate.
        Float4x4 st = Float4x4.Scale(new Float3(2.0f, 2.0f, 2.0f))
            * Float4x4.Translation(new Float3(1.0f, 0.0f, 0.0f));
        Float3 p = TransformPoint(new Float3(1.0f, 1.0f, 1.0f), st);
        Assert.True(NearlyEqual(p, new Float3(3.0f, 2.0f, 2.0f)));   // (2,2,2) + (1,0,0)
    }

    /// Composition is not commutative; the other order translates first and then scales the
    /// translation, which is the mistake this pins.
    [Fact]
    public void CompositionIsNotCommutative()
    {
        Float4x4 s = Float4x4.Scale(new Float3(2.0f, 2.0f, 2.0f));
        Float4x4 t = Float4x4.Translation(new Float3(1.0f, 0.0f, 0.0f));
        Assert.True(NearlyEqual(
            TransformPoint(new Float3(1.0f, 1.0f, 1.0f), t * s),
            new Float3(4.0f, 2.0f, 2.0f)));   // (1,1,1)+(1,0,0) then *2
        Assert.False(NearlyEqual(s * t, t * s));
    }

    [Fact]
    public void AffineHelpersIn2D()
    {
        Assert.True(Float4x4.Identity() == Float4x4.Identity());
        Assert.False(Float4x4.Translation(new Float3(1.0f, 0.0f, 0.0f)) == Float4x4.Identity());

        Float4x4 t = Float4x4.Translation(new Float3(5.0f, 7.0f, 0.0f));
        Assert.True(NearlyEqual(
            TransformPoint2D(new Float2(1.0f, 2.0f), t), new Float2(6.0f, 9.0f)));

        Float4x4 st = Float4x4.Scale(new Float3(2.0f, 3.0f, 1.0f))
            * Float4x4.Translation(new Float3(1.0f, 1.0f, 0.0f));
        Assert.True(NearlyEqual(
            TransformPoint2D(new Float2(1.0f, 1.0f), st), new Float2(3.0f, 4.0f)));

        Float4x4 rz = Float4x4.RotationZ(DegreesToRadians(90.0f));
        Assert.True(NearlyEqual(
            TransformPoint2D(new Float2(1.0f, 0.0f), rz), new Float2(0.0f, 1.0f)));
    }

    [Fact]
    public void PerspectiveHasTheExpectedProjectiveStructure()
    {
        Float4x4 proj = Float4x4.PerspectiveFovRH(DegreesToRadians(90.0f), 1.0f, 1.0f, 100.0f);
        Assert.Equal(-1.0f, proj.M[2][3]);                   // w' = -z, right-handed
        Assert.True(NearlyEqual(proj.M[0][0], 1.0f));        // xScale = 1/tan(45) at aspect 1
    }

    /// NDC depth of a point `distance` in front of a camera at the origin looking down -Z.
    private static float NdcDepthAt(in Float4x4 proj, float distance)
    {
        Float4 clip = new Float4(0.0f, 0.0f, -distance, 1.0f) * proj;
        return clip.Z / clip.W;
    }

    /// The depth convention is REVERSE-Z: near maps to 1, far to 0, nearer is larger. The
    /// builders, the closed form and its inverse agree, and the reason for the switch is
    /// measurable: two surfaces 0.02 apart at 900 units are hundreds of ulps apart.
    [Fact]
    public void TheDepthConventionIsReverseZ()
    {
        Assert.True(Projection.ReverseZ);
        Assert.Equal(1.0f, Projection.NdcDepthNear);
        Assert.Equal(0.0f, Projection.NdcDepthFar);
        Assert.True(Projection.IsNearer(0.7f, 0.2f));
        Assert.True(Projection.IsBackground(Projection.NdcDepthFar));
        Assert.False(Projection.IsBackground(1.0e-7f));

        float n = 0.1f;
        float f = 1000.0f;
        Float4x4 proj = Float4x4.PerspectiveFovRH(1.0f, 16.0f / 9.0f, n, f);
        Assert.True(NearlyEqual(NdcDepthAt(proj, n), Projection.NdcDepthNear, 1.0e-5f));
        Assert.True(NearlyEqual(NdcDepthAt(proj, f), Projection.NdcDepthFar, 1.0e-5f));

        // Monotonic: farther is smaller, and the matrix agrees with the closed form.
        float previous = 2.0f;
        ReadOnlySpan<float> distances = [n, 0.5f, 1.0f, 10.0f, 100.0f, 500.0f, f];
        foreach (float d in distances)
        {
            float depth = NdcDepthAt(proj, d);
            Assert.True(depth < previous);
            Assert.True(NearlyEqual(depth, Projection.DepthAtDistance(d, n, f), 1.0e-5f));

            // Linearize inverts it, with a relative tolerance since the far end is large.
            Assert.True(Abs(Projection.LinearizeDepth(depth, n, f) - d) <= d * 1.0e-4f);
            previous = depth;
        }

        // Reverse-Z spends the float where a perspective divide starves it: two surfaces 0.02
        // apart at 900 units are far apart in ulps, where under standard-Z the gap is a fraction
        // of one at depth ~1 and they z-fight.
        float wall = NdcDepthAt(proj, 900.0f);
        float face = NdcDepthAt(proj, 900.0f - 0.02f);
        Assert.True(face > wall);
        Assert.True(
            (face - wall) > 100.0f * 1.2e-7f * wall,
            "more than 100 ulps of the smaller value");

        // Orthographic: the same reading.
        Float4x4 ortho = Float4x4.OrthographicRH(10.0f, 10.0f, 2.0f, 50.0f);
        Assert.True(NearlyEqual(NdcDepthAt(ortho, 2.0f), Projection.NdcDepthNear, 1.0e-6f));
        Assert.True(NearlyEqual(NdcDepthAt(ortho, 50.0f), Projection.NdcDepthFar, 1.0e-6f));
        Assert.True(NearlyEqual(NdcDepthAt(ortho, 26.0f), 0.5f, 1.0e-6f));
    }

    /// LookAt. The camera looks down -Z, so a camera at +Z looking at the origin leaves the world
    /// axes alone.
    [Fact]
    public void LookAtPlacesTheCamera()
    {
        Float4x4 view = Float4x4.LookAtRH(
            new Float3(0.0f, 0.0f, 5.0f), Float3.Zero, Float3.UnitY);

        // The eye maps to the origin in view space.
        Assert.True(NearlyEqual(
            TransformPoint(new Float3(0.0f, 0.0f, 5.0f), view), Float3.Zero, 1.0e-4f));

        // A point in front of the camera has negative view-space z.
        Assert.True(TransformPoint(Float3.Zero, view).Z < 0.0f);
    }

    [Fact]
    public void Transposition()
    {
        Float4x4 t = Float4x4.Translation(new Float3(1.0f, 2.0f, 3.0f));
        Float4x4 tt = Transpose(t);
        Assert.Equal(1.0f, tt.M[0][3]);
        Assert.Equal(2.0f, tt.M[1][3]);
        Assert.Equal(3.0f, tt.M[2][3]);
        Assert.True(NearlyEqual(Transpose(tt), t));
        Assert.True(NearlyEqual(Transpose(Float4x4.Identity()), Float4x4.Identity()));
    }

    [Fact]
    public void Determinant()
    {
        Assert.True(NearlyEqual(Math.Determinant(Float4x4.Identity()), 1.0f));
        Assert.True(NearlyEqual(
            Math.Determinant(Float4x4.Scale(new Float3(2.0f, 3.0f, 4.0f))), 24.0f));

        // A singular matrix has zero determinant, which is what Inverse guards on.
        Assert.True(NearlyZero(Math.Determinant(Float4x4.Scale(Float3.Zero))));
    }

    [Fact]
    public void InverseUndoesTheTransform()
    {
        Transform xform = new Transform();
        xform.Scale = new Float3(2.0f, 0.5f, 3.0f);
        xform.Rotation = Quaternion.FromAxisAngle(
            Normalized(new Float3(1.0f, 2.0f, 3.0f)), DegreesToRadians(50.0f));
        xform.Position = new Float3(5.0f, -2.0f, 1.0f);

        Float4x4 m = xform.ToMatrix();
        Float4x4 inv = Inverse(m);

        Assert.True(NearlyEqual(m * inv, Float4x4.Identity(), 1.0e-3f));
        Assert.True(NearlyEqual(inv * m, Float4x4.Identity(), 1.0e-3f));

        Float3 p = new Float3(3.0f, 4.0f, 5.0f);
        Float3 roundTrip = TransformPoint(TransformPoint(p, m), inv);
        Assert.True(NearlyEqual(roundTrip, p, 1.0e-3f));

        // A singular matrix returns Identity rather than dividing by zero.
        Assert.True(NearlyEqual(Inverse(Float4x4.Scale(Float3.Zero)), Float4x4.Identity()));
    }

    [Fact]
    public void IsOrthographicTellsAnOrthographicProjectionFromAPerspectiveOne()
    {
        Assert.True(Float4x4.OrthographicRH(40.0f, 22.5f, 0.1f, 100.0f).IsOrthographic);
        Assert.False(
            Float4x4.PerspectiveFovRH(1.0f, 16.0f / 9.0f, 0.1f, 100.0f).IsOrthographic);
    }

    /// A projection's near and far planes read back from it, jittered or not.
    [Fact]
    public void AProjectionsPlanesReadBackJitteredOrNot()
    {
        Float4x4 perspective = Float4x4.PerspectiveFovRH(1.0f, 16.0f / 9.0f, 0.3f, 250.0f);
        Assert.True(NearlyEqual(perspective.ProjectionNearPlane, 0.3f, 1.0e-4f));
        Assert.True(NearlyEqual(perspective.ProjectionFarPlane, 250.0f, 1.0e-2f));
        Float4x4 ortho = Float4x4.OrthographicRH(40.0f, 22.5f, -50.0f, 120.0f);
        Assert.True(NearlyEqual(ortho.ProjectionNearPlane, -50.0f, 1.0e-3f));
        Assert.True(NearlyEqual(ortho.ProjectionFarPlane, 120.0f, 1.0e-3f));

        // The TAA jitter sits in row 2 (perspective) or row 3 (orthographic), x and y: not the
        // planes.
        perspective.M[2][0] += 0.0007f;
        perspective.M[2][1] -= 0.0004f;
        ortho.M[3][0] += 0.0007f;
        ortho.M[3][1] -= 0.0004f;
        Assert.True(NearlyEqual(perspective.ProjectionNearPlane, 0.3f, 1.0e-4f));
        Assert.True(NearlyEqual(ortho.ProjectionNearPlane, -50.0f, 1.0e-3f));
    }

    /// An orthographic depth linearizes back to its distance.
    [Fact]
    public void AnOrthographicDepthLinearizesBackToItsDistance()
    {
        float n = -20.0f;
        float f = 80.0f;
        Float4x4 ortho = Float4x4.OrthographicRH(10.0f, 10.0f, n, f);
        ReadOnlySpan<float> distances = [-20.0f, -3.5f, 0.0f, 12.0f, 79.0f];
        foreach (float d in distances)
        {
            Float4 clip = new Float4(0.0f, 0.0f, -d, 1.0f) * ortho;
            Assert.True(NearlyEqual(
                Projection.LinearizeDepthOrthographic(clip.Z / clip.W, n, f), d, 1.0e-3f));
        }
    }

    /// The TAA jitter shifts NDC by the same amount at every depth, in either projection.
    [Fact]
    public void TheTaaJitterShiftsNdcByTheSameAmountAtEveryDepthEitherProjection()
    {
        static Float2 NdcXY(in Float4x4 projection, float x, float y, float distance)
        {
            Float4 clip = new Float4(x, y, -distance, 1.0f) * projection;
            return new Float2(clip.X / clip.W, clip.Y / clip.W);
        }

        float jx = 0.0031f;
        float jy = -0.0017f;
        ReadOnlySpan<Float4x4> projections =
        [
            Float4x4.PerspectiveFovRH(1.0f, 1.5f, 0.1f, 500.0f),
            Float4x4.OrthographicRH(20.0f, 12.0f, 0.1f, 500.0f),
        ];
        ReadOnlySpan<float> distances = [1.0f, 40.0f, 300.0f];

        foreach (Float4x4 plain in projections)
        {
            Float4x4 jittered = plain;
            Projection.ApplyJitter(ref jittered, jx, jy);
            Assert.True(NearlyEqual(Projection.JitterOf(jittered).X, jx, 1.0e-7f));
            Assert.True(NearlyEqual(Projection.JitterOf(jittered).Y, jy, 1.0e-7f));
            Assert.True(NearlyEqual(
                jittered.ProjectionNearPlane, plain.ProjectionNearPlane, 1.0e-4f));

            foreach (float distance in distances)
            {
                Float2 a = NdcXY(plain, 0.7f, -0.4f, distance);
                Float2 b = NdcXY(jittered, 0.7f, -0.4f, distance);
                Assert.True(NearlyEqual(b.X - a.X, -jx, 1.0e-5f));
                Assert.True(NearlyEqual(b.Y - a.Y, -jy, 1.0e-5f));
            }
        }
    }
}
