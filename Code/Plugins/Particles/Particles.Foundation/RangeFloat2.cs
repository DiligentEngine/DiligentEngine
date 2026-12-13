using System;
using Diligent.Core;
using Diligent.Core.Serialization;
using static Diligent.Core.Serialization.Serializing;

namespace Particles;

/// A pair of vectors, sampled by ONE shared factor. See RangeFloat.
public struct RangeFloat2
{
    public Float2 Min = new Float2(0, 0);
    public Float2 Max = new Float2(0, 0);

    public RangeFloat2()
    {
    }

    public RangeFloat2(Float2 value)
    {
        Min = value;
        Max = value;
    }

    public RangeFloat2(Float2 min, Float2 max)
    {
        Min = min;
        Max = max;
    }

    public static RangeFloat2 Constant(Float2 value) => new RangeFloat2(value);

    public Float2 Evaluate(float t) => Min + ((Max - Min) * t);

    public void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        SerializeValue(ar, "min", ref Min);
        SerializeValue(ar, "max", ref Max);
    }
}
