using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Diligent.Core;

/// A plane, Normal dot p + D = 0.
[StructLayout(LayoutKind.Sequential)]
public struct Plane
{
    public Float3 Normal;
    public float D;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Plane(Float3 normal, float d)
    {
        Normal = normal;
        D = d;
    }

    public static Plane FromPointNormal(Float3 point, Float3 unitNormal) =>
        new Plane(unitNormal, -Math.Dot(unitNormal, point));

    /// Positive in front, on the Normal's side; negative behind; near zero on the plane.
    public readonly float SignedDistance(Float3 p) => Math.Dot(Normal, p) + D;

    /// Scales BOTH the normal and D, so the plane described stays where it was. A degenerate
    /// normal is returned unchanged rather than producing infinities.
    public readonly Plane Normalized()
    {
        float length = Math.Length(Normal);
        if (length <= Math.Epsilon)
        {
            return this;
        }

        float inv = 1.0f / length;
        return new Plane(Normal * inv, D * inv);
    }
}
