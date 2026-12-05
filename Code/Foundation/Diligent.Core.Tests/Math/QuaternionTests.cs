using System;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.Core.Tests;

public class QuaternionTests
{
    /// The parameterless constructor gives Identity, as the Beef's field initialisers did. A
    /// `default(Quaternion)` is all zeros, which is not a rotation; Inverse and Normalized both
    /// answer Identity for it rather than dividing by zero, which the cases below check.
    [Fact]
    public void ConstructedIsIdentityAndDefaultIsNot()
    {
        Assert.True(NearlyEqual(new Quaternion(), Quaternion.Identity));
        Assert.Equal(0.0f, default(Quaternion).W);
        Assert.False(NearlyEqual(default(Quaternion), Quaternion.Identity));
    }

    [Fact]
    public void RotatesVectorsAndAgreesWithItsMatrix()
    {
        Quaternion q = Quaternion.FromAxisAngle(Float3.UnitZ, DegreesToRadians(90.0f));

        // 90 degrees about Z maps +X to +Y.
        Assert.True(NearlyEqual(RotateVector(q, Float3.UnitX), Float3.UnitY));

        // The quaternion and its matrix agree.
        Float4x4 r = RotationMatrix(q);
        Assert.True(NearlyEqual(
            RotateVector(q, Float3.UnitX), TransformDirection(Float3.UnitX, r)));
        Assert.True(NearlyEqual(
            RotateVector(q, new Float3(0.3f, -0.5f, 0.8f)),
            TransformDirection(new Float3(0.3f, -0.5f, 0.8f), r)));

        // Identity does nothing.
        Assert.True(NearlyEqual(
            RotateVector(Quaternion.Identity, new Float3(1.0f, 2.0f, 3.0f)),
            new Float3(1.0f, 2.0f, 3.0f)));

        // Two 45 degree rotations compose to one of 90.
        Quaternion half = Quaternion.FromAxisAngle(Float3.UnitZ, DegreesToRadians(45.0f));
        Assert.True(NearlyEqual(RotateVector(half * half, Float3.UnitX), Float3.UnitY));
    }

    /// The Hamilton product applies its right operand first. Composing two rotations about
    /// different axes is the case where getting that backwards shows up.
    [Fact]
    public void ProductAppliesTheRightOperandFirst()
    {
        Quaternion rz = Quaternion.FromAxisAngle(Float3.UnitZ, DegreesToRadians(90.0f));
        Quaternion rx = Quaternion.FromAxisAngle(Float3.UnitX, DegreesToRadians(90.0f));

        // rz * rx applies rx first: +Y -> +Z (by rx), then +Z is unmoved by rz.
        Assert.True(NearlyEqual(RotateVector(rz * rx, Float3.UnitY), Float3.UnitZ, 1.0e-5f));

        // The other order is different, which is the whole point.
        Assert.False(NearlyEqual(
            RotateVector(rx * rz, Float3.UnitY), RotateVector(rz * rx, Float3.UnitY)));
    }

    [Fact]
    public void ConjugateAndInverseUndoARotation()
    {
        Quaternion q = Quaternion.FromAxisAngle(
            Normalized(new Float3(1.0f, 2.0f, 3.0f)), 0.7f);
        Float3 v = new Float3(0.3f, -0.5f, 0.8f);

        // For a unit quaternion the conjugate is the inverse.
        Assert.True(NearlyEqual(RotateVector(Conjugate(q), RotateVector(q, v)), v, 1.0e-5f));
        Assert.True(NearlyEqual(Inverse(q), Conjugate(q), 1.0e-5f));
        Assert.True(NearlyEqual(q * Inverse(q), Quaternion.Identity, 1.0e-5f));

        // A degenerate quaternion inverts to identity rather than dividing by zero.
        Assert.True(NearlyEqual(
            Inverse(new Quaternion(0.0f, 0.0f, 0.0f, 0.0f)), Quaternion.Identity));
        Assert.True(NearlyEqual(
            Normalized(new Quaternion(0.0f, 0.0f, 0.0f, 0.0f)), Quaternion.Identity));
    }

    [Fact]
    public void SlerpEndpointsAndMidpoint()
    {
        Quaternion a = Quaternion.Identity;
        Quaternion b = Quaternion.FromAxisAngle(Float3.UnitZ, DegreesToRadians(90.0f));

        Assert.True(NearlyEqual(Slerp(a, b, 0.0f), a));
        Assert.True(NearlyEqual(Slerp(a, b, 1.0f), b));

        // Halfway between 0 and 90 degrees about Z is 45: +X maps to (cos45, sin45, 0).
        Quaternion mid = Slerp(a, b, 0.5f);
        Float3 rotated = RotateVector(mid, Float3.UnitX);
        float c = Cos(DegreesToRadians(45.0f));
        Assert.True(NearlyEqual(rotated, new Float3(c, c, 0.0f), 1.0e-4f));
    }

    /// Slerp takes the shortest arc, so it has to negate one input when they point into opposite
    /// hemispheres. That branch, and the near-parallel lerp fallback, are easy to leave
    /// unexercised.
    [Fact]
    public void SlerpTakesTheShortestArc()
    {
        Quaternion a = Quaternion.FromAxisAngle(Float3.UnitZ, DegreesToRadians(10.0f));

        // The same rotation, negated: q and -q are the same orientation.
        Quaternion negated = new Quaternion(-a.X, -a.Y, -a.Z, -a.W);

        // Interpolating between a rotation and its own double cover must not move.
        Quaternion mid = Slerp(a, negated, 0.5f);
        Assert.True(NearlyEqual(
            RotateVector(mid, Float3.UnitX), RotateVector(a, Float3.UnitX), 1.0e-4f));

        // Nearly parallel inputs take the lerp-and-normalize path and stay unit.
        Quaternion b = Quaternion.FromAxisAngle(Float3.UnitZ, DegreesToRadians(10.001f));
        Quaternion near = Slerp(a, b, 0.5f);
        Assert.True(NearlyEqual(Dot(near, near), 1.0f, 1.0e-4f));
    }

    /// Slerp takes its second operand by value, so negating it for the shortest arc must not reach
    /// the caller. The Beef needed `var b` to shadow the parameter before it could assign it; C#
    /// assigns a by-value parameter freely, which is the same thing with no ceremony.
    [Fact]
    public void SlerpLeavesItsArgumentsAlone()
    {
        Quaternion a = Quaternion.FromAxisAngle(Float3.UnitZ, DegreesToRadians(10.0f));
        Quaternion b = new Quaternion(-a.X, -a.Y, -a.Z, -a.W);
        Quaternion before = b;

        _ = Slerp(a, b, 0.5f);

        Assert.Equal(before, b);
    }

    [Fact]
    public void YawPitchRollRoundTrips()
    {
        float yaw = 0.8f;
        float pitch = 0.4f;    // within (-pi/2, pi/2)
        float roll = -0.3f;

        Quaternion q = FromYawPitchRoll(yaw, pitch, roll);
        ToYawPitchRoll(q, out float y, out float p, out float r);
        Assert.True(NearlyEqual(y, yaw, 1.0e-3f));
        Assert.True(NearlyEqual(p, pitch, 1.0e-3f));
        Assert.True(NearlyEqual(r, roll, 1.0e-3f));

        // Pure yaw about Y matches FromAxisAngle, up to the q/-q double cover.
        Quaternion qy = FromYawPitchRoll(0.6f, 0.0f, 0.0f);
        Quaternion qa = Quaternion.FromAxisAngle(new Float3(0.0f, 1.0f, 0.0f), 0.6f);
        Assert.True(NearlyEqual(Abs(Dot(qy, qa)), 1.0f, 1.0e-3f));
    }

    /// QuaternionFromRotationMatrix switches on which diagonal element dominates, so a single
    /// rotation only exercises one of its four branches. These reach all four.
    [Fact]
    public void FromRotationMatrixCoversEveryBranch()
    {
        ReadOnlySpan<Float3> axes =
        [
            Float3.UnitX,
            Float3.UnitY,
            Float3.UnitZ,
            Normalized(new Float3(1.0f, 1.0f, 1.0f)),
            Normalized(new Float3(-1.0f, 2.0f, -3.0f)),
        ];
        ReadOnlySpan<float> angles = [0.0f, 30.0f, 90.0f, 179.0f, 180.0f, 270.0f];

        foreach (Float3 axis in axes)
        {
            foreach (float deg in angles)
            {
                Quaternion q = Quaternion.FromAxisAngle(axis, DegreesToRadians(deg));
                Quaternion back = QuaternionFromRotationMatrix(RotationMatrix(q));

                // Up to sign: q and -q are the same orientation.
                Assert.True(NearlyEqual(Abs(Dot(q, back)), 1.0f, 1.0e-3f));

                // And the recovered rotation acts the same on a vector.
                Float3 v = new Float3(0.3f, -0.5f, 0.8f);
                Assert.True(NearlyEqual(RotateVector(back, v), RotateVector(q, v), 1.0e-3f));
            }
        }
    }
}
