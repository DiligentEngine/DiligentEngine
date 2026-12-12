using Diligent.Core;

namespace Diligent.Editor.Scene;

/// A rotate drag's result: the world axis being turned about and the angle so far.
public struct RotateDelta
{
    public Float3 Axis = Float3.Zero;
    public float Angle;

    public RotateDelta()
    {
    }

    public RotateDelta(Float3 axis, float angle)
    {
        Axis = axis;
        Angle = angle;
    }
}
