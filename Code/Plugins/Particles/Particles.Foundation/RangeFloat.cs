using System;
using Diligent.Core.Serialization;
using static Diligent.Core.Serialization.Serializing;

namespace Particles;

/// A minimum and a maximum, sampled by ONE shared factor.
///
/// One factor rather than one per component, so the pair is a diagonal of the range rather
/// than a box: a spawn between two colours passes through the colours between them, not
/// through every mixture of their channels.
public struct RangeFloat
{
    public float Min;
    public float Max;

    public RangeFloat()
    {
    }

    public RangeFloat(float value)
    {
        Min = value;
        Max = value;
    }

    public RangeFloat(float min, float max)
    {
        Min = min;
        Max = max;
    }

    public bool IsConstant => Min == Max;

    public static RangeFloat Constant(float value) => new RangeFloat(value);

    public static RangeFloat Of(float min, float max) => new RangeFloat(min, max);

    public float Evaluate(float t) => Min + ((Max - Min) * t);

    /// Describes itself, so a module holding a range picks this up through the generated
    /// body's self serializing escape hatch.
    public void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        SerializeValue(ar, "min", ref Min);
        SerializeValue(ar, "max", ref Max);
    }
}
