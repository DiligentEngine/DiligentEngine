using Diligent.Core;

namespace Diligent.Spline;

/// A position on the curve and the parameter it was found at.
public struct SplineSample
{
    public Float3 Position;

    /// The GLOBAL parameter: segment index plus the local fraction within it.
    public float T;

    /// The Beef's parameterless constructor set Zero and 0, which is what `default` already is
    /// here, so it is gone rather than written out.
    public SplineSample(Float3 position, float t)
    {
        Position = position;
        T = t;
    }
}
