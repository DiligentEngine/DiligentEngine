using System;
using System.Collections.Generic;
using System.Diagnostics;
using Diligent.Core;

namespace Diligent.GUI;

// Interpolating typed style values, so every property a sheet sets can transition and be
// keyframed, not only opacity and colour: numbers, lengths of one unit, colours in straight RGBA,
// shadow lists (the shorter padded with transparent shadows, as CSS does), transform lists of the
// same functions, function by function, transform origins, and gradient layers of the same shape
// (angle, stop colours and positions). With a context, the length context and the box's size,
// lengths in different units move in pixels, and transform lists of different functions move
// through their matrices, decomposed into translation, rotation, skew and scale, the rotation
// taking the short way round. What cannot interpolate (keywords, a percentage against another
// unit) switches at the halfway point, which is CSS's discrete animation.
//
// A PROPERTY CANNOT BE AN `out` ARGUMENT, and this file is where that bites. The Beef passed
// struct fields straight into MixLength as `out outValue.Length` and `out mixed.OffsetX`; the
// ported values carry properties, so each of those reads into a local and assigns it back. It is
// the same code with a name for the intermediate, and there are eight of them.

/// What interpolating lengths of different units and different transform lists needs: the length
/// context (em, rem, vw, vh) and the size of the box the value is for.
public partial struct StyleInterpolationContext
{
    public StyleInterpolationContext()
    {
    }

    public StyleInterpolationContext(LengthContext lengths, Float2 boxSize)
    {
        Lengths = lengths;
        BoxSize = boxSize;
    }

    public LengthContext Lengths { get; set; } = new LengthContext();

    public Float2 BoxSize { get; set; }
}

/// Interpolating one style value toward another. The Beef's static block.
public static class StyleInterpolation
{
    /// `a` toward `b` at `t` (0 is a, 1 is b; t may leave the unit range for an overshooting
    /// easing), into `outValue`, which must be neither `a` nor `b`. Values that cannot
    /// interpolate switch at t = 0.5.
    public static void InterpolateStyleValue(StyleValue a, StyleValue b, float t,
        StyleValue outValue, StyleInterpolationContext? ctx = null)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        ArgumentNullException.ThrowIfNull(outValue);
        Debug.Assert(!ReferenceEquals(outValue, a) && !ReferenceEquals(outValue, b),
            "InterpolateStyleValue writes into outValue, so it may be neither input");

        StyleValue discrete = (t < 0.5f) ? a : b;
        if (a.Kind != b.Kind)
        {
            outValue.Set(discrete);
            return;
        }

        outValue.Set(a);
        bool mixed = false;
        switch (a.Kind)
        {
            case StyleValueKind.Number:
                outValue.Number = StyleInterpolationDetail.Mix(a.Number, b.Number, t);
                mixed = true;
                break;

            case StyleValueKind.Length:
            {
                mixed = StyleInterpolationDetail.MixLength(a.Length, b.Length, t,
                    out LengthValue length, ctx);
                outValue.Length = length;
                break;
            }

            case StyleValueKind.ColorValue:
                outValue.ColorValue = StyleInterpolationDetail.MixColor(a.ColorValue,
                    b.ColorValue, t);
                mixed = true;
                break;

            case StyleValueKind.Shadows:
                mixed = StyleInterpolationDetail.MixShadows(a.Shadows, b.Shadows, t,
                    outValue.Shadows, ctx);
                break;

            case StyleValueKind.Transforms:
                mixed = StyleInterpolationDetail.MixTransforms(a.Transforms, b.Transforms, t,
                    outValue.Transforms, ctx);
                break;

            case StyleValueKind.Origin:
            {
                // Both are mixed before the verdict. The Beef's `&&` short-circuited, so a
                // failing X left Y uncomputed, which C# will not allow for an `out` local; it
                // makes no difference, since a false verdict replaces the whole value with the
                // discrete one below.
                bool okX = StyleInterpolationDetail.MixLength(a.OriginX, b.OriginX, t,
                    out LengthValue x, ctx);
                bool okY = StyleInterpolationDetail.MixLength(a.OriginY, b.OriginY, t,
                    out LengthValue y, ctx);
                mixed = okX && okY;
                outValue.OriginX = x;
                outValue.OriginY = y;
                break;
            }

            case StyleValueKind.Layers:
                mixed = StyleInterpolationDetail.MixLayers(a.Layers, b.Layers, t,
                    outValue.Layers);
                break;

            case StyleValueKind.Filters:
                mixed = StyleInterpolationDetail.MixFilters(a.Filters, b.Filters, t,
                    outValue.Filters, ctx);
                break;

            default:
                // Keyword and None do not mix.
                mixed = false;
                break;
        }

        if (!mixed)
        {
            outValue.Set(discrete);
        }
    }
}

/// What StyleInterpolation keeps out of the public surface: the mixing of each kind of value.
internal static partial class StyleInterpolationDetail
{
    public static float Mix(float a, float b, float t) => a + ((b - a) * t);

    public static Color MixColor(Color a, Color b, float t) => new Color(
        Mix(a.R, b.R, t), Mix(a.G, b.G, t), Mix(a.B, b.B, t), Mix(a.A, b.A, t));

    public static bool MixLength(LengthValue a, LengthValue b, float t, out LengthValue outValue,
        StyleInterpolationContext? ctx = null)
    {
        outValue = default;

        // A calc() on either side: term by term, each unit as it is.
        if ((a.Unit == LengthUnit.Calc) || (b.Unit == LengthUnit.Calc))
        {
            TermArray x = a.ToTerms();
            TermArray y = b.ToTerms();
            TermArray mixed = default;
            for (int i = 0; i < LengthValue.LengthUnitCount; i++)
            {
                mixed[i] = Mix(x[i], y[i], t);
            }

            outValue = LengthValue.FromTerms(mixed);
            return true;
        }

        // A zero converts to any unit, CSS writing 0 unitless.
        if (a.Value == 0.0f)
        {
            a.Unit = b.Unit;
        }

        if (b.Value == 0.0f)
        {
            b.Unit = a.Unit;
        }

        if (a.Unit != b.Unit)
        {
            // Different units meet in pixels, when neither is a percentage, whose base the
            // property decides.
            if (!ctx.HasValue || (a.Unit == LengthUnit.Percent) || (b.Unit == LengthUnit.Percent))
            {
                return false;
            }

            LengthContext lengths = ctx.Value.Lengths;
            outValue = new LengthValue(
                Mix(CSSValues.ResolveLengthValue(a, lengths),
                    CSSValues.ResolveLengthValue(b, lengths), t),
                LengthUnit.Px);
            return true;
        }

        outValue = new LengthValue(Mix(a.Value, b.Value, t), a.Unit);
        return true;
    }

    public static bool MixShadows(List<ShadowValue> a, List<ShadowValue> b, float t,
        List<ShadowValue> outShadows, StyleInterpolationContext? ctx)
    {
        int n = System.Math.Max(a.Count, b.Count);
        outShadows.Clear();
        for (int i = 0; i < n; i++)
        {
            // The shorter list is padded with a transparent shadow of the other's insetness.
            ShadowValue from = (i < a.Count) ? a[i] : new ShadowValue();
            ShadowValue to = (i < b.Count) ? b[i] : new ShadowValue();

            if (i >= a.Count)
            {
                from.Inset = to.Inset;
                from.ShadowColor = new Color(to.ShadowColor.R, to.ShadowColor.G,
                    to.ShadowColor.B, 0.0f);
            }

            if (i >= b.Count)
            {
                to.Inset = from.Inset;
                to.ShadowColor = new Color(from.ShadowColor.R, from.ShadowColor.G,
                    from.ShadowColor.B, 0.0f);
            }

            if (from.Inset != to.Inset)
            {
                return false;
            }

            if (!MixLength(from.OffsetX, to.OffsetX, t, out LengthValue offsetX, ctx)
                || !MixLength(from.OffsetY, to.OffsetY, t, out LengthValue offsetY, ctx)
                || !MixLength(from.Blur, to.Blur, t, out LengthValue blur, ctx)
                || !MixLength(from.Spread, to.Spread, t, out LengthValue spread, ctx))
            {
                return false;
            }

            ShadowValue mixed = new ShadowValue
            {
                Inset = from.Inset,
                OffsetX = offsetX,
                OffsetY = offsetY,
                Blur = blur,
                Spread = spread,
                ShadowColor = MixColor(from.ShadowColor, to.ShadowColor, t),
            };

            outShadows.Add(mixed);
        }

        return true;
    }

    public static Decomposed Decompose(Transform2D m)
    {
        Decomposed d = new Decomposed
        {
            Tx = m.Tx,
            Ty = m.Ty,
            Sx = MathF.Sqrt((m.A * m.A) + (m.B * m.B)),
        };

        if (d.Sx <= 1.0e-12f)
        {
            d.Sx = 0.0f;
            d.Sy = MathF.Sqrt((m.C * m.C) + (m.D * m.D));
            return d;
        }

        d.Angle = MathF.Atan2(m.B, m.A);
        float cs = MathF.Cos(d.Angle);
        float sn = MathF.Sin(d.Angle);

        // The second column along the rotated x axis, then along the rotated y axis.
        float skewed = (m.C * cs) + (m.D * sn);
        d.Sy = (-m.C * sn) + (m.D * cs);
        d.Skew = (d.Sy != 0.0f) ? (skewed / d.Sy) : 0.0f;
        return d;
    }

    public static Transform2D Recompose(Decomposed d)
    {
        Transform2D m = new Transform2D();
        m.Translate(d.Tx, d.Ty);
        m.Rotate(d.Angle);
        m.Combine(new Transform2D(1.0f, 0.0f, d.Skew, 1.0f, 0.0f, 0.0f));
        m.Scale(d.Sx, d.Sy);
        return m;
    }

    /// Two transform lists of different functions, through their matrices.
    public static TransformFunction MixMatrices(List<TransformFunction> a,
        List<TransformFunction> b, float t, Float2 size)
    {
        Decomposed x = Decompose(StyleValues.ComposeTransforms(a, size));
        Decomposed y = Decompose(StyleValues.ComposeTransforms(b, size));

        // The short way round.
        float turn = y.Angle - x.Angle;
        while (turn > MathF.PI)
        {
            turn -= 2.0f * MathF.PI;
        }

        while (turn < -MathF.PI)
        {
            turn += 2.0f * MathF.PI;
        }

        Decomposed mixed = new Decomposed
        {
            Tx = Mix(x.Tx, y.Tx, t),
            Ty = Mix(x.Ty, y.Ty, t),
            Angle = x.Angle + (turn * t),
            Skew = Mix(x.Skew, y.Skew, t),
            Sx = Mix(x.Sx, y.Sx, t),
            Sy = Mix(x.Sy, y.Sy, t),
        };

        Transform2D m = Recompose(mixed);
        TransformFunction f = new TransformFunction
        {
            Kind = TransformKind.Matrix,
        };

        TransformMatrixArray terms = f.M;
        terms[0] = m.A;
        terms[1] = m.B;
        terms[2] = m.C;
        terms[3] = m.D;
        terms[4] = m.Tx;
        terms[5] = m.Ty;
        f.M = terms;
        return f;
    }

    public static bool MixTransforms(List<TransformFunction> a, List<TransformFunction> b, float t,
        List<TransformFunction> outFunctions, StyleInterpolationContext? ctx)
    {
        List<TransformFunction> from = a;
        List<TransformFunction> to = b;
        List<TransformFunction> padded = [];

        if ((a.Count == 0) && (b.Count != 0))
        {
            foreach (TransformFunction f in b)
            {
                padded.Add(IdentityLike(f));
            }

            from = padded;
        }
        else if ((b.Count == 0) && (a.Count != 0))
        {
            foreach (TransformFunction f in a)
            {
                padded.Add(IdentityLike(f));
            }

            to = padded;
        }

        // Lists of different functions, or lengths that cannot meet, go through their matrices.
        bool same = from.Count == to.Count;
        for (int i = 0; same && (i < from.Count); i++)
        {
            same = from[i].Kind == to[i].Kind;
        }

        if (!same)
        {
            return ThroughMatrices(a, b, t, outFunctions, ctx);
        }

        outFunctions.Clear();
        for (int i = 0; i < from.Count; i++)
        {
            TransformFunction x = from[i];
            TransformFunction y = to[i];
            TransformFunction m = x;

            if (!MixLength(x.A, y.A, t, out LengthValue mixedA, ctx)
                || !MixLength(x.B, y.B, t, out LengthValue mixedB, ctx))
            {
                return ThroughMatrices(a, b, t, outFunctions, ctx);
            }

            m.A = mixedA;
            m.B = mixedB;
            m.Angle = Mix(x.Angle, y.Angle, t);
            m.AngleY = Mix(x.AngleY, y.AngleY, t);
            m.ScaleX = Mix(x.ScaleX, y.ScaleX, t);
            m.ScaleY = Mix(x.ScaleY, y.ScaleY, t);

            TransformMatrixArray terms = m.M;
            for (int k = 0; k < 6; k++)
            {
                terms[k] = Mix(x.M[k], y.M[k], t);
            }

            m.M = terms;
            outFunctions.Add(m);
        }

        return true;
    }

    /// `outLayers` takes the mixed layers in place of the ones it held.
    public static bool MixLayers(List<BackgroundLayer> a, List<BackgroundLayer> b, float t,
        List<BackgroundLayer> outLayers)
    {
        if (a.Count != b.Count)
        {
            return false;
        }

        outLayers.Clear();
        for (int i = 0; i < a.Count; i++)
        {
            BackgroundLayer x = a[i];
            BackgroundLayer y = b[i];
            if (x.Kind != y.Kind)
            {
                return false;
            }

            BackgroundLayer m = new BackgroundLayer();
            m.Set(x);

            if (x.Kind == BackgroundKind.Gradient)
            {
                List<GradientStopValue> sx = [];
                List<GradientStopValue> sy = [];
                StyleValues.SettleStops(x.Gradient.Stops, sx);
                StyleValues.SettleStops(y.Gradient.Stops, sy);

                if ((x.Gradient.Kind != y.Gradient.Kind)
                    || (x.Gradient.Repeating != y.Gradient.Repeating) || (sx.Count != sy.Count))
                {
                    return false;
                }

                m.Gradient.Angle = Mix(x.Gradient.Angle, y.Gradient.Angle, t);
                m.Gradient.Stops.Clear();
                for (int k = 0; k < sx.Count; k++)
                {
                    m.Gradient.Stops.Add(new GradientStopValue(
                        MixColor(sx[k].StopColor, sy[k].StopColor, t),
                        Mix(sx[k].Position, sy[k].Position, t)));
                }
            }
            else if (x.Kind == BackgroundKind.Color)
            {
                m.LayerColor = MixColor(x.LayerColor, y.LayerColor, t);
            }
            else if (!string.Equals(x.Image, y.Image, StringComparison.Ordinal))
            {
                // Two images do not blend.
                return false;
            }

            outLayers.Add(m);
        }

        return true;
    }

    /// Filter lists: the shorter padded with the other's functions at their identity (blur(0),
    /// grayscale(0), brightness(1) and so on), then function by function; lists of different
    /// functions switch.
    public static bool MixFilters(List<FilterFunction> a, List<FilterFunction> b, float t,
        List<FilterFunction> outFilters, StyleInterpolationContext? ctx)
    {
        int n = System.Math.Max(a.Count, b.Count);
        outFilters.Clear();
        for (int i = 0; i < n; i++)
        {
            FilterFunction from = (i < a.Count) ? a[i] : FilterFunction.Identity(b[i].Kind);
            FilterFunction to = (i < b.Count) ? b[i] : FilterFunction.Identity(a[i].Kind);

            if (from.Kind != to.Kind)
            {
                return false;
            }

            if (!MixLength(from.Amount, to.Amount, t, out LengthValue amount, ctx))
            {
                return false;
            }

            // An overshooting easing can take it below zero.
            LengthValue clamped = amount;
            clamped.Value = MathF.Max(0.0f, clamped.Value);
            float number = from.Number + ((to.Number - from.Number) * t);
            if (from.Kind != FilterKind.HueRotate) // the one that may turn either way
            {
                number = MathF.Max(0.0f, number);
            }

            FilterFunction mixed = new FilterFunction(from.Kind, clamped) { Number = number };
            if (from.Kind == FilterKind.DropShadow)
            {
                if (!MixLength(from.Shadow.OffsetX, to.Shadow.OffsetX, t, out LengthValue x, ctx)
                    || !MixLength(from.Shadow.OffsetY, to.Shadow.OffsetY, t, out LengthValue y, ctx)
                    || !MixLength(from.Shadow.Blur, to.Shadow.Blur, t, out LengthValue blur, ctx))
                {
                    return false;
                }

                blur.Value = MathF.Max(0.0f, blur.Value);
                mixed.Shadow = new ShadowValue
                {
                    OffsetX = x,
                    OffsetY = y,
                    Blur = blur,
                    ShadowColor = MixColor(from.Shadow.ShadowColor, to.Shadow.ShadowColor, t),
                };
            }

            outFilters.Add(mixed);
        }

        return true;
    }

    /// none against a list: the list's identity functions, as CSS has it, so a turn from none to
    /// rotate(90deg) starts at 0.
    private static TransformFunction IdentityLike(TransformFunction like) =>

        // Angle 0, scale 1 and the identity matrix come from the constructor.
        new TransformFunction
        {
            Kind = like.Kind,
            A = new LengthValue(0.0f, like.A.Unit),
            B = new LengthValue(0.0f, like.B.Unit),
        };

    private static bool ThroughMatrices(List<TransformFunction> a, List<TransformFunction> b,
        float t, List<TransformFunction> outFunctions, StyleInterpolationContext? ctx)
    {
        outFunctions.Clear();
        outFunctions.Add(MixMatrices(a, b, t, ctx.HasValue ? ctx.Value.BoxSize : default));
        return true;
    }

    /// A 2D matrix as translation, rotation, skew and scale: M is T times R(angle) times K(skew)
    /// times S, K being the x-shear, so x becomes x plus skew times y; the scale's y takes a
    /// reflection's sign.
    public partial struct Decomposed
    {
        public Decomposed()
        {
        }

        public float Tx { get; set; }

        public float Ty { get; set; }

        public float Angle { get; set; }

        public float Skew { get; set; }

        public float Sx { get; set; } = 1.0f;

        public float Sy { get; set; } = 1.0f;
    }
}
