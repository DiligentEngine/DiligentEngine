using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Diligent.Core;

/// An Origin and a Direction.
[StructLayout(LayoutKind.Sequential)]
[NoAlloc]
public struct Ray
{
    public Float3 Origin;
    public Float3 Direction;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Ray(Float3 origin, Float3 direction)
    {
        Origin = origin;
        Direction = direction;
    }

    public readonly Ray Interpolate(Ray target, float t) => new Ray(
        Math.Lerp(Origin, target.Origin, t),
        Math.Lerp(Direction, target.Direction, t));

    /// The point `distance` along the ray (a world distance when Direction is unit length).
    public readonly Float3 PointAt(float distance) => Origin + (Direction * distance);
}
