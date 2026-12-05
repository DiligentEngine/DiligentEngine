using System;
using System.Runtime.CompilerServices;

namespace Diligent.Core;

/// How the colours between two gradient stops are blended.
public enum GradientInterpolation : byte
{
    /// The sRGB values blended: what a CSS gradient and an image editor do.
    Srgb,

    /// Blended as light: decoded to linear, blended, encoded back.
    LinearLight,

    /// Blended in OKLab: even in lightness and hue.
    OkLab,

    /// A stop's colour held until the next.
    Constant,
}

/// A colour at a time. Its alpha is the alpha stops', not its own.
public struct GradientColorStop
{
    public float Time;

    /// sRGB, as an authored colour is.
    public Color Color;

    /// White, which is what the Beef's field initialisers gave a default constructed stop. A
    /// `default(GradientColorStop)` is transparent black instead.
    ///
    /// The type name has to be qualified inside this struct: the field is called Color too, and it
    /// is the field that an unqualified Color finds. The Beef named it the same way.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public GradientColorStop()
    {
        Time = 0.0f;
        Color = Diligent.Core.Color.White;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public GradientColorStop(float time, Color color)
    {
        Time = time;
        Color = color;
    }
}

/// An alpha at a time, apart from the colours, so a fade is edited without touching them.
public struct GradientAlphaStop
{
    public float Time;
    public float Alpha;

    /// Opaque, as the Beef's field initialisers gave. A `default(GradientAlphaStop)` is
    /// transparent.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public GradientAlphaStop()
    {
        Time = 0.0f;
        Alpha = 1.0f;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public GradientAlphaStop(float time, float alpha)
    {
        Time = time;
        Alpha = alpha;
    }
}

/// The gradient evaluation, which the Beef wrote as a namespace-scope static block.
///
/// EvaluateGradient is the engine's ONE gradient: the particles' colour over life samples with it,
/// and an editor draws with it, so what is edited is what plays.
public static partial class Math
{
    /// The two stop readers the bracket search uses. The Beef passed a `function float(TStop)`,
    /// its stateless function pointer; these are `static` lambdas, which the compiler caches in a
    /// static field, so the indirect call is the same shape and nothing allocates per sample.
    private static readonly Func<GradientColorStop, float> ColorStopTime = static s => s.Time;

    private static readonly Func<GradientAlphaStop, float> AlphaStopTime = static s => s.Time;

    /// The sRGB colour of the gradient at time: its colour stops blended by interpolation, its
    /// alpha from the alpha stops (held under Constant, else straight between them). No colour
    /// stops is white; no alpha stops is opaque. Stops sorted by time.
    public static Color EvaluateGradient(
        ReadOnlySpan<GradientColorStop> colors,
        ReadOnlySpan<GradientAlphaStop> alphas,
        GradientInterpolation interpolation,
        float time)
    {
        Color result = new Color(1.0f, 1.0f, 1.0f, 1.0f);
        if (GradientBracket(colors, ColorStopTime, time, out int a, out int b, out float t))
        {
            Color from = colors[a].Color;
            Color to = colors[b].Color;
            switch (interpolation)
            {
                case GradientInterpolation.Constant:
                    result = from;
                    break;
                case GradientInterpolation.Srgb:
                    result = new Color(
                        Lerp(from.R, to.R, t), Lerp(from.G, to.G, t), Lerp(from.B, to.B, t));
                    break;
                case GradientInterpolation.LinearLight:
                    {
                        Color x = ToLinear(from);
                        Color y = ToLinear(to);
                        result = ToSrgb(new Color(
                            Lerp(x.R, y.R, t), Lerp(x.G, y.G, t), Lerp(x.B, y.B, t)));
                        break;
                    }
                default:
                    {
                        LinearToOkLab(ToLinear(from), out float l0, out float a0, out float b0);
                        LinearToOkLab(ToLinear(to), out float l1, out float a1, out float b1);
                        Color mixed = OkLabToLinear(
                            Lerp(l0, l1, t), Lerp(a0, a1, t), Lerp(b0, b1, t));
                        result = ToSrgb(new Color(
                            Clamp(mixed.R, 0.0f, 1.0f),
                            Clamp(mixed.G, 0.0f, 1.0f),
                            Clamp(mixed.B, 0.0f, 1.0f)));
                        break;
                    }
            }
        }

        result.A = 1.0f;
        if (GradientBracket(alphas, AlphaStopTime, time, out int below, out int above, out float along))
        {
            result.A = (interpolation == GradientInterpolation.Constant)
                ? alphas[below].Alpha
                : Lerp(alphas[below].Alpha, alphas[above].Alpha, along);
        }

        return result;
    }

    /// The two stops either side of time and how far between them (stops sorted by time); false
    /// for none. Outside the stops, the nearest end both sides.
    private static bool GradientBracket<TStop>(
        ReadOnlySpan<TStop> stops,
        Func<TStop, float> timeOf,
        float time,
        out int a,
        out int b,
        out float t)
    {
        a = 0;
        b = 0;
        t = 0.0f;
        int count = stops.Length;
        if (count == 0)
        {
            return false;
        }

        if ((count == 1) || (time <= timeOf(stops[0])))
        {
            return true;
        }

        if (time >= timeOf(stops[count - 1]))
        {
            a = count - 1;
            b = count - 1;
            return true;
        }

        int i = 0;
        while ((i + 1 < count) && (timeOf(stops[i + 1]) <= time))
        {
            i++;
        }

        a = i;
        b = i + 1;
        float span = timeOf(stops[b]) - timeOf(stops[a]);
        t = (span > 1e-6f) ? (time - timeOf(stops[a])) / span : 1.0f;
        return true;
    }

    private static float SignedCubeRoot(float x) =>
        (x < 0.0f) ? -Pow(-x, 1.0f / 3.0f) : Pow(x, 1.0f / 3.0f);

    /// Linear sRGB to OKLab and back, with Ottosson's matrices.
    private static void LinearToOkLab(Color c, out float l, out float a, out float b)
    {
        float lms0 = SignedCubeRoot(
            (0.4122214708f * c.R) + (0.5363325363f * c.G) + (0.0514459929f * c.B));
        float lms1 = SignedCubeRoot(
            (0.2119034982f * c.R) + (0.6806995451f * c.G) + (0.1073969566f * c.B));
        float lms2 = SignedCubeRoot(
            (0.0883024619f * c.R) + (0.2817188376f * c.G) + (0.6299787005f * c.B));
        l = (0.2104542553f * lms0) + (0.7936177850f * lms1) - (0.0040720468f * lms2);
        a = (1.9779984951f * lms0) - (2.4285922050f * lms1) + (0.4505937099f * lms2);
        b = (0.0259040371f * lms0) + (0.7827717662f * lms1) - (0.8086757660f * lms2);
    }

    private static Color OkLabToLinear(float l, float a, float b)
    {
        float lms0 = l + (0.3963377774f * a) + (0.2158037573f * b);
        float lms1 = l - (0.1055613458f * a) - (0.0638541728f * b);
        float lms2 = l - (0.0894841775f * a) - (1.2914855480f * b);
        float l3 = lms0 * lms0 * lms0;
        float m3 = lms1 * lms1 * lms1;
        float s3 = lms2 * lms2 * lms2;
        return new Color(
            (4.0767416621f * l3) - (3.3077115913f * m3) + (0.2309699292f * s3),
            (-1.2684380046f * l3) + (2.6097574011f * m3) - (0.3413193965f * s3),
            (-0.0041960863f * l3) - (0.7034186147f * m3) + (1.7076147010f * s3));
    }
}
