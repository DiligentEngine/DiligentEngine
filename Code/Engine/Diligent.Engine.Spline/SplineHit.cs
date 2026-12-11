using Diligent.Core;

namespace Diligent.Engine.Spline;

/// One sample of a spline, in WORLD space.
///
/// Invalid with everything zeroed when the entity carries no spline, which is the same shape a ray
/// cast result uses: a miss is a value, not an error.
public struct SplineHit
{
    public bool Valid;

    /// The curve parameter the sample answers for: the segment index plus the way along it.
    public float T;

    /// How far along the curve that is, in the curve's own metres as Length measures them: how far
    /// down a course a closest point is, which T does not say.
    public float Distance;

    public Float3 Position = Float3.Zero;

    /// Unit length.
    public Float3 Tangent = Float3.Zero;

    public SplineHit()
    {
    }
}
