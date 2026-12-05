using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Diligent.Core;

/// Axis-aligned bounding box.
[StructLayout(LayoutKind.Sequential)]
public struct AABB
{
    public Float3 Min;
    public Float3 Max;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public AABB(Float3 min, Float3 max)
    {
        Min = min;
        Max = max;
    }

    /// An inverted box, Min above Max, so the first Expand sets real bounds.
    public static AABB Empty() => new AABB(
        new Float3(Math.FloatMax, Math.FloatMax, Math.FloatMax),
        new Float3(-Math.FloatMax, -Math.FloatMax, -Math.FloatMax));

    public static AABB FromCenterExtents(Float3 center, Float3 extents) =>
        new AABB(center - extents, center + extents);

    public readonly Float3 Center() => (Min + Max) * 0.5f;

    public readonly Float3 Size() => Max - Min;

    public readonly Float3 Extents() => (Max - Min) * 0.5f;

    public readonly bool IsValid() => (Min.X <= Max.X) && (Min.Y <= Max.Y) && (Min.Z <= Max.Z);

    public readonly bool Contains(Float3 p) =>
        (p.X >= Min.X) && (p.X <= Max.X) &&
        (p.Y >= Min.Y) && (p.Y <= Max.Y) &&
        (p.Z >= Min.Z) && (p.Z <= Max.Z);

    public readonly bool Intersects(in AABB other) =>
        (Min.X <= other.Max.X) && (Max.X >= other.Min.X) &&
        (Min.Y <= other.Max.Y) && (Max.Y >= other.Min.Y) &&
        (Min.Z <= other.Max.Z) && (Max.Z >= other.Min.Z);

    /// Grows the box to include a point.
    ///
    /// Math.Min and Math.Max are qualified because the fields of the same name shadow them here:
    /// unqualified, `Min(Min, p)` finds the field and tries to invoke a Float3. The Beef had to
    /// qualify for exactly the same reason.
    public void Expand(Float3 p)
    {
        Min = Math.Min(Min, p);
        Max = Math.Max(Max, p);
    }
}

/// AABB's additions to the overload set, which the Beef wrote as a namespace-scope static block
/// beside the type.
public static partial class Math
{
    public static AABB Merge(in AABB a, in AABB b) =>
        new AABB(Min(a.Min, b.Min), Max(a.Max, b.Max));
}
