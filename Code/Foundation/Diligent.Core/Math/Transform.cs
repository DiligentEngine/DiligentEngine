using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Diligent.Core;

/// Position, Rotation and Scale, composed as S * R * T.
///
/// The Beef marked this REFLECTED, because a property animation track names the transform as a
/// target and resolves its path against this type. Beef's reflection is opt in, so a track over an
/// an unreflected transform would simply not resolve. The C# side's descriptor generation arrives
/// with Serialization and Reflection; nothing is needed on the type here.
[StructLayout(LayoutKind.Sequential)]
public struct Transform
{
    public Float3 Position;
    public Quaternion Rotation;
    public Float3 Scale;

    /// The identity transform, which is what the Beef's field initialisers gave a default
    /// constructed one. A `default(Transform)` is NOT that: its rotation is all zeros and its
    /// scale is zero, so it collapses whatever it is applied to. Use IdentityTransform, or
    /// `new Transform()`.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Transform()
    {
        Position = Float3.Zero;
        Rotation = Quaternion.Identity;
        Scale = Float3.One;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Transform(Float3 position, Quaternion rotation, Float3 scale)
    {
        Position = position;
        Rotation = rotation;
        Scale = scale;
    }

    public readonly Float4x4 ToMatrix()
    {
        Float4x4 result = Float4x4.Scale(Scale) * Math.RotationMatrix(Rotation);
        result.M[3][0] = Position.X;
        result.M[3][1] = Position.Y;
        result.M[3][2] = Position.Z;
        return result;
    }

    /// ToMatrix's inverse: decompose a TRS matrix, with identity components on a degenerate one.
    /// This is the editor's world-preserving reparent seam.
    public static Transform FromMatrix(in Float4x4 m)
    {
        Transform t = new Transform();
        Math.Decompose(m, out t.Position, out t.Rotation, out t.Scale);
        return t;
    }

    /// Component-wise: Position and Scale lerp, Rotation slerps.
    public static Transform Lerp(Transform a, Transform b, float t) => new Transform(
        Math.Lerp(a.Position, b.Position, t),
        Math.Slerp(a.Rotation, b.Rotation, t),
        Math.Lerp(a.Scale, b.Scale, t));
}

/// Transform's additions to the overload set, which the Beef wrote as a namespace-scope static
/// block beside the type.
public static partial class Math
{
    /// The identity transform, which is also what `new Transform()` gives.
    ///
    /// The Beef spelled its components out rather than writing `.()`, because a Beef const is
    /// folded without running the field initialisers, so the const form came out all zeros,
    /// including a zero scale, while the runtime `Transform t = .()` was right. C# cannot make a
    /// struct `const` at all, so this is a static readonly field built through the constructor and
    /// the discrepancy cannot arise. What survives from it is `default(Transform)`, which skips
    /// the constructor and is the same trap under a different name.
    public static readonly Transform IdentityTransform =
        new Transform(Float3.Zero, Quaternion.Identity, Float3.One);

    /// The affine transform with scale removed, leaving translation and rotation.
    ///
    /// Used where a matrix must PLACE something whose dimensions are absolute in world units and
    /// so must not be warped by the placing entity's scale. A baked navmesh is the case that
    /// forced it: its agent radius and cell size are world-unit quantities, so both the bake frame
    /// and the runtime placement have to be rigid. A zone sharing a scaled entity with its
    /// geometry would otherwise un-scale the geometry the bake sees and erode the navmesh to
    /// nothing.
    public static Float4x4 RigidPart(in Float4x4 m)
    {
        Transform t = Transform.FromMatrix(m);
        t.Scale = Float3.One;
        return t.ToMatrix();
    }
}
