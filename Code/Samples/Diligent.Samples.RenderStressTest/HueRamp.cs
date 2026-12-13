using Diligent.Core;

namespace Diligent.Samples.RenderStressTest;

/// A hue to a colour, for the unique material mode.
///
/// Distinct colours are not decoration here: they are how a glance tells a batched grid from
/// an unbatched one.
public static class HueRamp
{
    public static Float3 HsvToRgb(float hue, float saturation, float value)
    {
        int sector = (int)(hue * 6.0f);
        float fraction = (hue * 6.0f) - sector;
        float p = value * (1.0f - saturation);
        float q = value * (1.0f - (fraction * saturation));
        float t = value * (1.0f - ((1.0f - fraction) * saturation));

        return (sector % 6) switch
        {
            0 => new Float3(value, t, p),
            1 => new Float3(q, value, p),
            2 => new Float3(p, value, t),
            3 => new Float3(p, q, value),
            4 => new Float3(t, p, value),
            _ => new Float3(value, p, q),
        };
    }
}
