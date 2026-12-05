using System;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.Core.Tests;

public class TransformTests
{
    [Fact]
    public void ComposesScaleRotationTranslation()
    {
        Transform xform = new Transform();
        xform.Scale = new Float3(2.0f, 2.0f, 2.0f);
        xform.Rotation = Quaternion.FromAxisAngle(Float3.UnitZ, DegreesToRadians(90.0f));
        xform.Position = new Float3(5.0f, 0.0f, 0.0f);

        Float4x4 m = xform.ToMatrix();

        // (1,0,0) -> scale 2 -> (2,0,0) -> rotate 90 about Z -> (0,2,0) -> translate -> (5,2,0)
        Assert.True(NearlyEqual(TransformPoint(Float3.UnitX, m), new Float3(5.0f, 2.0f, 0.0f)));

        // The identity transform is a no-op.
        Transform identity = new Transform();
        Assert.True(NearlyEqual(
            TransformPoint(new Float3(7.0f, 8.0f, 9.0f), identity.ToMatrix()),
            new Float3(7.0f, 8.0f, 9.0f)));
    }

    /// IdentityTransform and the constructed default have to agree. In the Beef they did not: a
    /// const is folded without running the field initialisers, so IdentityTransform was all zeros,
    /// including a zero scale, while `Transform t = .()` was correct. Nothing else there would
    /// have noticed, because every other case sets all three fields. C# cannot make a struct const
    /// at all, so IdentityTransform is built through the constructor and the two cannot disagree.
    /// What is left of the trap is `default(Transform)`, which skips the constructor, so that is
    /// pinned here too.
    [Fact]
    public void IdentityMatchesDefaultConstructionAndNotTheZeroedValue()
    {
        Transform constructed = new Transform();
        Assert.True(NearlyEqual(IdentityTransform.Position, constructed.Position));
        Assert.True(NearlyEqual(IdentityTransform.Scale, constructed.Scale));
        Assert.True(NearlyEqual(IdentityTransform.Rotation, constructed.Rotation));
        Assert.True(NearlyEqual(IdentityTransform.ToMatrix(), Float4x4.Identity()));

        // A zeroed Transform is NOT the identity: its scale collapses everything.
        Transform zeroed = default;
        Assert.Equal(Float3.Zero, zeroed.Scale);
        Assert.False(NearlyEqual(zeroed.ToMatrix(), Float4x4.Identity()));
    }

    [Fact]
    public void LerpAndIdentity()
    {
        Assert.True(NearlyEqual(IdentityTransform.Position, Float3.Zero));
        Assert.True(NearlyEqual(IdentityTransform.Scale, Float3.One));

        Transform a = new Transform(
            new Float3(0.0f, 0.0f, 0.0f), Quaternion.Identity, new Float3(1.0f, 1.0f, 1.0f));
        Transform b = new Transform(
            new Float3(2.0f, 4.0f, 6.0f), Quaternion.Identity, new Float3(3.0f, 3.0f, 3.0f));

        Transform m = Transform.Lerp(a, b, 0.5f);
        Assert.True(NearlyEqual(m.Position, new Float3(1.0f, 2.0f, 3.0f)));
        Assert.True(NearlyEqual(m.Scale, new Float3(2.0f, 2.0f, 2.0f)));

        Transform at0 = Transform.Lerp(a, b, 0.0f);
        Transform at1 = Transform.Lerp(a, b, 1.0f);
        Assert.True(NearlyEqual(at0.Position, a.Position));
        Assert.True(NearlyEqual(at1.Position, b.Position));
    }

    /// A Lerp with identity rotations at both ends would never exercise the slerp inside it; these
    /// rotate.
    [Fact]
    public void LerpSlerpsTheRotation()
    {
        Transform a = new Transform(Float3.Zero, Quaternion.Identity, Float3.One);
        Transform b = new Transform(
            Float3.Zero,
            Quaternion.FromAxisAngle(Float3.UnitZ, DegreesToRadians(90.0f)),
            Float3.One);

        Transform mid = Transform.Lerp(a, b, 0.5f);
        float c = Cos(DegreesToRadians(45.0f));
        Assert.True(NearlyEqual(
            RotateVector(mid.Rotation, Float3.UnitX), new Float3(c, c, 0.0f), 1.0e-4f));
    }

    [Fact]
    public void DecomposeRoundTripsCompose()
    {
        Transform t = new Transform();
        t.Position = new Float3(3.0f, -2.0f, 7.5f);
        t.Rotation = Quaternion.FromAxisAngle(
            Normalized(new Float3(0.3f, 1.0f, -0.2f)), 1.1f);
        t.Scale = new Float3(2.0f, 0.5f, 3.0f);   // non-uniform

        Assert.True(Decompose(
            t.ToMatrix(), out Float3 pos, out Quaternion rot, out Float3 scale));

        Assert.True(NearlyEqual(pos, t.Position, 1.0e-3f));
        Assert.True(NearlyEqual(scale, t.Scale, 1.0e-3f));

        // Quaternions are sign-ambiguous, so compare the magnitude of the dot.
        Assert.True(NearlyEqual(Abs(Dot(t.Rotation, rot)), 1.0f, 1.0e-3f));

        // FromMatrix reproduces the same matrix.
        Transform back = Transform.FromMatrix(t.ToMatrix());
        Assert.True(NearlyEqual(back.ToMatrix(), t.ToMatrix(), 1.0e-3f));

        // A degenerate matrix fails with identity outputs.
        Transform flat = t;
        flat.Scale.Y = 0.0f;
        Assert.False(Decompose(flat.ToMatrix(), out pos, out rot, out scale));
        Assert.Equal(1.0f, scale.Y);

        // Identity decomposes to identity.
        Assert.True(Decompose(Float4x4.Identity(), out pos, out rot, out scale));
        Assert.Equal(0.0f, pos.X);
        Assert.Equal(1.0f, scale.X);
        Assert.True(NearlyEqual(rot.W, 1.0f));
    }

    [Fact]
    public void RigidPartStripsScaleKeepsTranslationAndRotation()
    {
        // The nav-zone placement frame: a matrix must place world-unit-sized data without warping
        // it.
        Transform t = new Transform();
        t.Position = new Float3(3.0f, -2.0f, 7.5f);
        t.Rotation = Quaternion.FromAxisAngle(Normalized(new Float3(0.3f, 1.0f, 0.2f)), 0.9f);
        t.Scale = new Float3(2.0f, 0.5f, 4.0f);

        Float4x4 rigid = RigidPart(t.ToMatrix());
        Assert.True(Decompose(rigid, out Float3 pos, out Quaternion rot, out Float3 scale));
        Assert.True(NearlyEqual(pos, new Float3(3.0f, -2.0f, 7.5f), 1.0e-3f));
        Assert.True(NearlyEqual(scale, Float3.One, 1.0e-3f));

        // The same rotation, allowing the q/-q double cover.
        Assert.True(NearlyEqual(Abs(Dot(rot, t.Rotation)), 1.0f, 1.0e-3f));

        // A unit-scale matrix passes through unchanged, within rounding.
        Transform u = t;
        u.Scale = Float3.One;
        Assert.True(NearlyEqual(RigidPart(u.ToMatrix()), u.ToMatrix(), 1.0e-3f));

        // Documented failure behaviour: a degenerate frame cannot decompose, so RigidPart falls
        // back to translation with an IDENTITY rotation, never garbage.
        Transform degenerate = t;
        degenerate.Scale.Y = 0.0f;
        Float4x4 fallback = RigidPart(degenerate.ToMatrix());
        Assert.True(Decompose(fallback, out pos, out rot, out scale));
        Assert.True(NearlyEqual(pos.X, 3.0f, 1.0e-3f));
        Assert.True(NearlyEqual(rot.W, 1.0f, 1.0e-3f));
    }
}
