using System;
using Diligent.Core;
using Diligent.Core.Reflection;
using Diligent.Core.Serialization;
using static Diligent.Core.Math;
using static Diligent.Core.Serialization.Serializing;

namespace Particles;

/// A colour curve over normalised lifetime: a gradient of Core's, sampled by EvaluateGradient,
/// its colour stops and its alpha stops apart, blended in a chosen space.
///
/// Its colours are authored sRGB, decoded to linear only when the particle is drawn. The
/// default blend is the sRGB values straight, which is what the curve always did.
///
/// THE STOPS ARE INLINE ARRAYS, as ParticleCurveFloat's keys are.
[Reflect]
public struct ParticleCurveColor
{
    public Buffer8<GradientColorStop> Colors;
    public int ColorCount;
    public Buffer8<GradientAlphaStop> Alphas;
    public int AlphaCount;
    public GradientInterpolation Interpolation = GradientInterpolation.Srgb;

    public ParticleCurveColor()
    {
    }

    public bool IsActive => (ColorCount > 0) || (AlphaCount > 0);

    public static ParticleCurveColor Constant(Float4 color)
    {
        ParticleCurveColor curve = new ParticleCurveColor();
        _ = curve.AddKey(0.0f, color);
        return curve;
    }

    public static ParticleCurveColor Linear(Float4 from, Float4 to)
    {
        ParticleCurveColor curve = new ParticleCurveColor();
        _ = curve.AddKey(0.0f, from);
        _ = curve.AddKey(1.0f, to);
        return curve;
    }

    /// The colour held, with only its ALPHA taken to nothing over the tail: a fade that keeps
    /// its hue rather than washing toward black.
    public static ParticleCurveColor FadeAlpha(Float4 color, float fadeStart = 0.75f)
    {
        ParticleCurveColor curve = new ParticleCurveColor();
        _ = curve.AddColor(0.0f, new Color(color.X, color.Y, color.Z));
        _ = curve.AddAlpha(0.0f, color.W);
        _ = curve.AddAlpha(fadeStart, color.W);
        _ = curve.AddAlpha(1.0f, 0.0f);
        return curve;
    }

    /// The sRGB colour and alpha at t: white and opaque where it has no stops, so an unset
    /// gradient leaves a particle its own colour.
    public Float4 Evaluate(float t)
    {
        Buffer8<GradientColorStop> colors = Colors;
        Buffer8<GradientAlphaStop> alphas = Alphas;
        Color c = EvaluateGradient(
            ((ReadOnlySpan<GradientColorStop>)colors)[..Clamp(ColorCount, 0,
                ParticleCurve.MaxKeys)],
            ((ReadOnlySpan<GradientAlphaStop>)alphas)[..Clamp(AlphaCount, 0,
                ParticleCurve.MaxKeys)],
            Interpolation, t);
        return new Float4(c.R, c.G, c.B, c.A);
    }

    /// Sorted inserts, refused once full.
    public bool AddColor(float time, Color color)
    {
        if (ColorCount >= ParticleCurve.MaxKeys)
        {
            return false;
        }

        int index = ColorCount;
        while ((index > 0) && (Colors[index - 1].Time > time))
        {
            Colors[index] = Colors[index - 1];
            index--;
        }

        Colors[index] = new GradientColorStop(time, color);
        ColorCount++;
        return true;
    }

    public bool AddAlpha(float time, float alpha)
    {
        if (AlphaCount >= ParticleCurve.MaxKeys)
        {
            return false;
        }

        int index = AlphaCount;
        while ((index > 0) && (Alphas[index - 1].Time > time))
        {
            Alphas[index] = Alphas[index - 1];
            index--;
        }

        Alphas[index] = new GradientAlphaStop(time, alpha);
        AlphaCount++;
        return true;
    }

    /// A colour stop and an alpha stop at one time, from an sRGB rgba.
    public bool AddKey(float time, Float4 color)
    {
        bool added = AddColor(time, new Color(color.X, color.Y, color.Z));
        return AddAlpha(time, color.W) && added;
    }

    /// In an object of its own and COUNT BOUND, see ParticleCurveFloat.
    public void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        ar.BeginObject();
        SerializeValue(ar, "interpolation", ref Interpolation);
        SerializeValue(ar, "colorCount", ref ColorCount);
        ColorCount = Clamp(ColorCount, 0, ParticleCurve.MaxKeys);
        for (int i = 0; i < ColorCount; i++)
        {
            ar.Key("color");
            ar.BeginObject();
            SerializeValue(ar, "time", ref Colors[i].Time);
            SerializeValue(ar, "color", ref Colors[i].Color);
            ar.EndObject();
        }

        SerializeValue(ar, "alphaCount", ref AlphaCount);
        AlphaCount = Clamp(AlphaCount, 0, ParticleCurve.MaxKeys);
        for (int i = 0; i < AlphaCount; i++)
        {
            ar.Key("alpha");
            ar.BeginObject();
            SerializeValue(ar, "time", ref Alphas[i].Time);
            SerializeValue(ar, "alpha", ref Alphas[i].Alpha);
            ar.EndObject();
        }

        ar.EndObject();
    }
}
