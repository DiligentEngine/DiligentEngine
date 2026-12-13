using System;
using Diligent.Core;
using Diligent.Core.Reflection;
using Diligent.Core.Serialization;
using static Diligent.Core.Serialization.Serializing;

namespace Particles;

/// A pair of colours, sampled by ONE shared factor. See RangeFloat.
[Reflect]
public struct RangeColor
{
    [AsColor]
    public Float4 Min = new Float4(1, 1, 1, 1);

    [AsColor]
    public Float4 Max = new Float4(1, 1, 1, 1);

    public RangeColor()
    {
    }

    public RangeColor(Float4 value)
    {
        Min = value;
        Max = value;
    }

    public RangeColor(Float4 min, Float4 max)
    {
        Min = min;
        Max = max;
    }

    public static RangeColor Constant(Float4 value) => new RangeColor(value);

    public Float4 Evaluate(float t) => Min + ((Max - Min) * t);

    public void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        SerializeValue(ar, "min", ref Min);
        SerializeValue(ar, "max", ref Max);
    }
}
