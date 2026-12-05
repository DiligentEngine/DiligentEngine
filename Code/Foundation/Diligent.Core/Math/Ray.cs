using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Diligent.Core;

/// A Position and a Direction.
[StructLayout(LayoutKind.Sequential)]
public struct Ray
{
    public Float3 Position;
    public Float3 Direction;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Ray(Float3 position, Float3 direction)
    {
        Position = position;
        Direction = direction;
    }

    public readonly Ray Interpolate(Ray target, float t) => new Ray(
        Math.Lerp(Position, target.Position, t),
        Math.Lerp(Direction, target.Direction, t));
}
