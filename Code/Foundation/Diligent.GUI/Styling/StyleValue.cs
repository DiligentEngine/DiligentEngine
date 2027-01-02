using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Core;

namespace Diligent.GUI;

// Typed CSS values: what a declaration becomes once parsed, so a sheet parses each declaration
// once and the cascade, the applier and transitions work on values, not text. Also the value
// grammars the box properties need: angles, box shadows, transform functions, gradients and their
// stops, and var() substitution anywhere in a value, nested, partial, with fallbacks.
//
// The parsers that make a list fill one the caller gives, ADDING to it, and add nothing when the
// value does not parse. The values that hold a list or text (GradientValue, BackgroundLayer) are
// classes, each owning what it holds, with a deep Set.
//
// THE TWO SPLITTERS ARE NOT HERE. SplitTopLevel and SplitFunction were lifted out of this file
// into ParseUtil when Easing needed them, which is recorded in the ledger; they are called from
// there and must not be ported again. The lifted pair fills a List<Range>, where the Beef's filled
// a List<StringView>, so every call site here indexes the value with the range.
//
// THREE OF THESE STRUCTS MUST BE MADE, NOT DEFAULTED: TransformFunction's M is the IDENTITY
// matrix, TransformOriginValue is 50% by 50%, and ShadowValue's colour is half-black. `default`
// would give a zero matrix, a top-left origin and a transparent shadow, none of which any sheet
// writes. The model layer is where this cost ten failing tests.

public partial struct ShadowValue : IEquatable<ShadowValue>
{
    public ShadowValue()
    {
    }

    public LengthValue OffsetX { get; set; } = new LengthValue();

    public LengthValue OffsetY { get; set; } = new LengthValue();

    public LengthValue Blur { get; set; } = new LengthValue();

    public LengthValue Spread { get; set; } = new LengthValue();

    public Color ShadowColor { get; set; } = new Color(0.0f, 0.0f, 0.0f, 0.5f);

    public bool Inset { get; set; }

    public static bool operator ==(ShadowValue a, ShadowValue o) =>
        (a.OffsetX == o.OffsetX) && (a.OffsetY == o.OffsetY) && (a.Blur == o.Blur)
        && (a.Spread == o.Spread) && (a.ShadowColor == o.ShadowColor) && (a.Inset == o.Inset);

    public static bool operator !=(ShadowValue a, ShadowValue o) => !(a == o);

    public readonly bool Equals(ShadowValue other) => this == other;

    public override readonly bool Equals(object? obj) =>
        (obj is ShadowValue other) && (this == other);

    public override readonly int GetHashCode() =>
        HashCode.Combine(OffsetX, OffsetY, Blur, Spread, ShadowColor, Inset);
}

/// The filter functions the GUI draws through VG's layers: a Gaussian blur, and CSS's colour
/// functions, which fold into one colour matrix (VGColorMatrix) and the layer's opacity.
public enum FilterKind : byte
{
    /// Amount: the Gaussian's standard deviation, a length.
    Blur,

    /// Number: a factor on the colour.
    Brightness,

    /// Number: 0 mid grey, 1 unchanged.
    Contrast,

    /// Number: 0 unchanged, 1 grey.
    Grayscale,

    /// Number: degrees.
    HueRotate,

    /// Number: 0 unchanged, 1 inverted.
    Invert,

    /// Number: a factor on the alpha.
    Opacity,

    /// Number: 0 grey, 1 unchanged.
    Saturate,

    /// Number: 0 unchanged, 1 sepia.
    Sepia,

    /// Shadow: its offset, its blur (a standard deviation, as blur()'s) and its colour.
    DropShadow,
}

public partial struct FilterFunction : IEquatable<FilterFunction>
{
    public FilterFunction()
    {
    }

    public FilterFunction(FilterKind kind, LengthValue amount)
    {
        Kind = kind;
        Amount = amount;
    }

    public FilterKind Kind { get; set; } = FilterKind.Blur;

    /// Blur's.
    public LengthValue Amount { get; set; } = new LengthValue();

    /// The colour functions'.
    public float Number { get; set; }

    /// drop-shadow's: no spread, never inset.
    public ShadowValue Shadow { get; set; } = new ShadowValue();

    /// The function that changes nothing, for a transition to or from a list without it.
    public static FilterFunction Identity(FilterKind kind)
    {
        bool factor = kind is FilterKind.Brightness or FilterKind.Contrast or FilterKind.Opacity
            or FilterKind.Saturate;
        // drop-shadow's: transparent, with no offset.
        return new FilterFunction(kind, new LengthValue())
        {
            Number = factor ? 1.0f : 0.0f,
            Shadow = new ShadowValue { ShadowColor = new Color(0.0f, 0.0f, 0.0f, 0.0f) },
        };
    }

    public static bool operator ==(FilterFunction a, FilterFunction o) =>
        (a.Kind == o.Kind) && (a.Amount == o.Amount) && (a.Number == o.Number)
        && (a.Shadow == o.Shadow);

    public static bool operator !=(FilterFunction a, FilterFunction o) => !(a == o);

    public readonly bool Equals(FilterFunction other) => this == other;

    public override readonly bool Equals(object? obj) =>
        (obj is FilterFunction other) && (this == other);

    public override readonly int GetHashCode() => HashCode.Combine(Kind, Amount, Number, Shadow);
}

public enum TransformKind : byte
{
    /// A, B: lengths, percentages being of the element's own size.
    Translate,

    /// Angle.
    Rotate,

    /// ScaleX, ScaleY.
    Scale,

    /// Angle (x), AngleY.
    Skew,

    /// M: a, b, c, d, e, f.
    Matrix,
}

public partial struct TransformFunction
{
    public TransformFunction()
    {
    }

    public TransformKind Kind { get; set; } = TransformKind.Translate;

    public LengthValue A { get; set; } = new LengthValue();

    public LengthValue B { get; set; } = new LengthValue();

    public float Angle { get; set; }

    public float AngleY { get; set; }

    public float ScaleX { get; set; } = 1.0f;

    public float ScaleY { get; set; } = 1.0f;

    /// a, b, c, d, e, f: the IDENTITY by default, which is why this struct is made rather than
    /// defaulted. The Beef wrote it as a `float[6]` value array; an inline array keeps it a value
    /// rather than putting a heap array in every transform.
    public TransformMatrixArray M { get; set; } = NewIdentityMatrix();

    private static TransformMatrixArray NewIdentityMatrix()
    {
        TransformMatrixArray m = default;
        m[0] = 1.0f;
        m[1] = 0.0f;
        m[2] = 0.0f;
        m[3] = 1.0f;
        m[4] = 0.0f;
        m[5] = 0.0f;
        return m;
    }
}

/// The six numbers of a matrix() transform, as a value rather than an array on the heap.
[System.Runtime.CompilerServices.InlineArray(6)]
public struct TransformMatrixArray
{
    private float m_element;
}

public partial struct TransformOriginValue
{
    public TransformOriginValue()
    {
    }

    public TransformOriginValue(LengthValue x, LengthValue y)
    {
        X = x;
        Y = y;
    }

    public LengthValue X { get; set; } = new LengthValue(50.0f, LengthUnit.Percent);

    public LengthValue Y { get; set; } = new LengthValue(50.0f, LengthUnit.Percent);
}

public enum GradientKind : byte
{
    Linear,
    Radial,
    Conic,
}

public partial struct GradientStopValue
{
    public GradientStopValue()
    {
    }

    public GradientStopValue(Color stopColor, float position)
    {
        StopColor = stopColor;
        Position = position;
    }

    public Color StopColor { get; set; }

    /// A fraction of the gradient line; negative means spaced evenly, as CSS has it.
    public float Position { get; set; } = -1.0f;
}

/// A class, not a struct: it owns its stop list. Set copies another one deeply.
/// A radial gradient's ending shape: an ellipse, CSS's default, or a circle.
public enum RadialShape : byte
{
    Ellipse,
    Circle,
}

/// How far a radial gradient's ending shape reaches: to the centre's closest or farthest side or
/// corner of the box. CSS's default is the farthest corner.
public enum RadialExtent : byte
{
    FarthestCorner,
    ClosestCorner,
    FarthestSide,
    ClosestSide,
}

public partial class GradientValue
{
    public GradientKind Kind { get; set; } = GradientKind.Linear;

    /// Radial only.
    public RadialShape Shape { get; set; } = RadialShape.Ellipse;

    /// Radial only.
    public RadialExtent Extent { get; set; } = RadialExtent.FarthestCorner;

    /// Radial only: the centre, `at` the position.
    public LengthValue CenterX { get; set; } = new LengthValue(50.0f, LengthUnit.Percent);

    public LengthValue CenterY { get; set; } = new LengthValue(50.0f, LengthUnit.Percent);

    /// Linear: the CSS angle, 0 up and clockwise, so 180deg is down. Conic: from.
    public float Angle { get; set; } = MathF.PI;

    public bool Repeating { get; set; }

    public List<GradientStopValue> Stops { get; } = [];

    public void Set(GradientValue other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(other, this))
        {
            return;
        }

        Kind = other.Kind;
        Angle = other.Angle;
        Repeating = other.Repeating;
        Shape = other.Shape;
        Extent = other.Extent;
        CenterX = other.CenterX;
        CenterY = other.CenterY;
        Stops.Clear();
        Stops.AddRange(other.Stops);
    }
}

public enum BackgroundKind : byte
{
    Color,
    Gradient,
    Image,
}

/// A class, not a struct: it owns its gradient and its image path. Set copies another one deeply.
public partial class BackgroundLayer
{
    public BackgroundKind Kind { get; set; } = BackgroundKind.Color;

    public Color LayerColor { get; set; }

    public GradientValue Gradient { get; } = new GradientValue();

    /// An image path, from url().
    public string Image { get; set; } = string.Empty;

    public void Set(BackgroundLayer other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(other, this))
        {
            return;
        }

        Kind = other.Kind;
        LayerColor = other.LayerColor;
        Gradient.Set(other.Gradient);
        Image = other.Image;
    }
}

/// Looks a custom property up: true with its value appended to `outValue`.
public delegate bool VariableLookup(ReadOnlySpan<char> name, StringBuilder outValue);

/// Parses one of a side list's tokens.
public delegate T? SideParser<T>(ReadOnlySpan<char> token)
    where T : struct;

/// The value grammars: var() substitution, angles, shadows, filters, transforms, gradients,
/// backgrounds and side lists. The Beef's static block.
public static class StyleValues
{
    /// The longest a substituted value may grow. Variables that each reference the one before
    /// twice double per level, so the depth limit alone let a short sheet expand to megabytes.
    public const int MaxSubstitutedLength = 64 * 1024;

    /// Substitutes every var(--name[, fallback]) in `value`, anywhere and nested, through
    /// `lookup`, whose result is itself substituted. `outText` is cleared and receives the result.
    /// False when a reference has no value and no fallback, or the references run deeper than a
    /// cycle could, or the result grows past MaxSubstitutedLength, the declaration then being
    /// invalid as CSS has it.
    public static bool SubstituteVariables(ReadOnlySpan<char> value, VariableLookup lookup,
        StringBuilder outText, int depth = 0)
    {
        ArgumentNullException.ThrowIfNull(lookup);
        ArgumentNullException.ThrowIfNull(outText);

        if (depth > 16)
        {
            return false;
        }

        outText.Clear();
        int i = 0;
        while (i < value.Length)
        {
            bool atVar = ((i + 4) <= value.Length)
                && value.Slice(i, 4).Equals("var(", StringComparison.Ordinal)
                && ((i == 0) || !ParseUtil.IsIdentChar(value[i - 1]));
            if (!atVar)
            {
                if (outText.Length >= MaxSubstitutedLength)
                {
                    return false;
                }

                outText.Append(value[i]);
                i++;
                continue;
            }

            // The reference's extent: its matching parenthesis, and its first top-level comma.
            int close = i + 4;
            int comma = 0;
            int nesting = 1;
            while ((close < value.Length) && (nesting > 0))
            {
                if (value[close] == '(')
                {
                    nesting++;
                }
                else if (value[close] == ')')
                {
                    nesting--;
                }
                else if ((value[close] == ',') && (nesting == 1) && (comma == 0))
                {
                    comma = close;
                }

                if (nesting > 0)
                {
                    close++;
                }
            }

            if (close >= value.Length)
            {
                // Unbalanced.
                return false;
            }

            int nameEnd = (comma != 0) ? comma : close;
            ReadOnlySpan<char> name = ParseUtil.Trim(value[(i + 4)..nameEnd]);

            StringBuilder resolved = new StringBuilder();
            StringBuilder found = new StringBuilder();
            if (lookup(name, found))
            {
                if (!SubstituteVariables(found.ToString(), lookup, resolved, depth + 1))
                {
                    return false;
                }
            }
            else if (comma != 0)
            {
                if (!SubstituteVariables(ParseUtil.Trim(value[(comma + 1)..close]), lookup,
                    resolved, depth + 1))
                {
                    return false;
                }
            }
            else
            {
                return false;
            }

            if ((outText.Length + resolved.Length) > MaxSubstitutedLength)
            {
                // The declaration is invalid, as for a cycle.
                return false;
            }

            outText.Append(resolved);
            i = close + 1;
        }

        return true;
    }

    /// `90deg`, `1.5rad`, `0.25turn`, `100grad`, or a bare 0, in radians.
    public static float? ParseAngle(ReadOnlySpan<char> value)
    {
        ReadOnlySpan<char> v = ParseUtil.Trim(value);
        if (StyleValueDetail.EndsWithUnit(v, "deg"))
        {
            float? n = CSSValues.ParseLength(v[..^3]);
            if (n.HasValue)
            {
                return n.Value * MathF.PI / 180.0f;
            }
        }

        if (StyleValueDetail.EndsWithUnit(v, "grad"))
        {
            float? n = CSSValues.ParseLength(v[..^4]);
            if (n.HasValue)
            {
                return n.Value * MathF.PI / 200.0f;
            }
        }

        if (StyleValueDetail.EndsWithUnit(v, "rad"))
        {
            float? n = CSSValues.ParseLength(v[..^3]);
            if (n.HasValue)
            {
                return n.Value;
            }
        }

        if (StyleValueDetail.EndsWithUnit(v, "turn"))
        {
            float? n = CSSValues.ParseLength(v[..^4]);
            if (n.HasValue)
            {
                return n.Value * 2.0f * MathF.PI;
            }
        }

        if (v.Equals("0", StringComparison.Ordinal))
        {
            return 0.0f;
        }

        return null;
    }

    /// `box-shadow`: `none`, or a comma list of `[inset] x y [blur [spread]] [color]`, the keyword
    /// and the colour in either place, added to `outShadows`. Nothing for none.
    public static bool ParseShadows(ReadOnlySpan<char> value, List<ShadowValue> outShadows)
    {
        ArgumentNullException.ThrowIfNull(outShadows);

        if (ParseUtil.Trim(value).Equals("none", StringComparison.Ordinal))
        {
            return true;
        }

        List<ShadowValue> shadows = [];
        List<Range> layers = [];
        ParseUtil.SplitTopLevel(value, ',', layers);
        foreach (Range layerAt in layers)
        {
            ReadOnlySpan<char> layer = value[layerAt];
            ShadowValue shadow = new ShadowValue();
            LengthValue[] lengths = [new LengthValue(), new LengthValue(), new LengthValue(),
                new LengthValue()];
            int count = 0;
            bool colored = false;

            List<Range> tokens = [];
            ParseUtil.SplitTopLevel(layer, ' ', tokens);
            foreach (Range tokenAt in tokens)
            {
                ReadOnlySpan<char> token = layer[tokenAt];
                if (token.Equals("inset", StringComparison.Ordinal))
                {
                    shadow.Inset = true;
                    continue;
                }

                LengthValue? length = CSSValues.ParseLengthValue(token);
                if (length.HasValue)
                {
                    if (count == 4)
                    {
                        return false;
                    }

                    lengths[count++] = length.Value;
                    continue;
                }

                Color? color = CSSValues.ParseColor(token);
                if (!color.HasValue || colored)
                {
                    return false;
                }

                shadow.ShadowColor = color.Value;
                colored = true;
            }

            if (count < 2)
            {
                return false;
            }

            shadow.OffsetX = lengths[0];
            shadow.OffsetY = lengths[1];
            if (count > 2)
            {
                shadow.Blur = lengths[2];
            }

            if (count > 3)
            {
                shadow.Spread = lengths[3];
            }

            if (shadow.Blur.Value < 0.0f)
            {
                return false;
            }

            shadows.Add(shadow);
        }

        outShadows.AddRange(shadows);
        return true;
    }

    /// `filter` (and with `colour` false, `backdrop-filter`, which blurs only): `none`, adding
    /// nothing, or functions separated by spaces, added to `outFilters`. `blur(length)`, where no
    /// length is 0 and a negative one or a percentage is invalid; `hue-rotate(angle)`, 0 when
    /// missing; the other colour functions take a number or percentage (see ParseFilterAmount);
    /// `drop-shadow(x y [blur] [color])`, the colour first or last, read as box-shadow reads
    /// one shadow but with no spread or inset. An unknown function makes the whole list invalid.
    public static bool ParseFilters(ReadOnlySpan<char> value, List<FilterFunction> outFilters,
        bool colour = true)
    {
        ArgumentNullException.ThrowIfNull(outFilters);

        if (ParseUtil.Trim(value).Equals("none", StringComparison.Ordinal))
        {
            return true;
        }

        List<Range> tokens = [];
        ParseUtil.SplitTopLevel(value, ' ', tokens);
        if (tokens.Count == 0)
        {
            return false;
        }

        List<FilterFunction> filters = [];
        foreach (Range tokenAt in tokens)
        {
            ReadOnlySpan<char> token = value[tokenAt];
            if (!ParseUtil.SplitFunction(token, out Range nameAt, out Range argumentsAt))
            {
                return false;
            }

            ReadOnlySpan<char> name = token[nameAt];
            ReadOnlySpan<char> arguments = token[argumentsAt];

            FilterFunction f = new FilterFunction();
            if (name.Equals("drop-shadow", StringComparison.Ordinal))
            {
                List<ShadowValue> shadows = [];
                if (!colour || !ParseShadows(arguments, shadows) || (shadows.Count != 1)
                    || shadows[0].Inset || (shadows[0].Spread.Value != 0.0f))
                {
                    return false;
                }

                f.Kind = FilterKind.DropShadow;
                f.Shadow = shadows[0];
            }
            else if (name.Equals("blur", StringComparison.Ordinal))
            {
                f.Kind = FilterKind.Blur;
                if (ParseUtil.Trim(arguments).Length != 0)
                {
                    LengthValue? amount = CSSValues.ParseLengthValue(arguments);
                    if (!amount.HasValue || (amount.Value.Value < 0.0f)
                        || (amount.Value.Unit == LengthUnit.Percent))
                    {
                        return false;
                    }

                    f.Amount = amount.Value;
                }
            }
            else
            {
                FilterKind? kind = ColourFilterNamed(name);
                if (!kind.HasValue || !colour)
                {
                    return false;
                }

                f.Kind = kind.Value;
                if (f.Kind == FilterKind.HueRotate)
                {
                    if (ParseUtil.Trim(arguments).Length != 0)
                    {
                        float? radians = ParseAngle(arguments);
                        if (!radians.HasValue)
                        {
                            return false;
                        }

                        f.Number = radians.Value * (180.0f / MathF.PI);
                    }
                }
                else
                {
                    float? amount = ParseFilterAmount(arguments, f.Kind);
                    if (!amount.HasValue)
                    {
                        return false;
                    }

                    f.Number = amount.Value;
                }
            }

            filters.Add(f);
        }

        outFilters.AddRange(filters);
        return true;
    }

    private static FilterKind? ColourFilterNamed(ReadOnlySpan<char> name) => name switch
    {
        "brightness" => FilterKind.Brightness,
        "contrast" => FilterKind.Contrast,
        "grayscale" => FilterKind.Grayscale,
        "hue-rotate" => FilterKind.HueRotate,
        "invert" => FilterKind.Invert,
        "opacity" => FilterKind.Opacity,
        "saturate" => FilterKind.Saturate,
        "sepia" => FilterKind.Sepia,
        _ => null,
    };

    /// A colour function's argument: a number or a percentage, never negative; nothing gives 1.
    /// Those whose amount is a share of an effect stop at 100%, as CSS clamps them.
    private static float? ParseFilterAmount(ReadOnlySpan<char> arguments, FilterKind kind)
    {
        ReadOnlySpan<char> v = ParseUtil.Trim(arguments);
        if (v.Length == 0)
        {
            return 1.0f;
        }

        float scale = 1.0f;
        if (v[^1] == '%')
        {
            v = v[..^1];
            scale = 0.01f;
        }

        // A plain number only: ParseLength would read past a unit.
        if ((v.Length == 0) || !(ParseUtil.IsDigit(v[^1]) || (v[^1] == '.')))
        {
            return null;
        }

        float? n = CSSValues.ParseLength(v);
        if (!n.HasValue || (n.Value < 0.0f))
        {
            return null;
        }

        float amount = n.Value * scale;
        bool share = kind is FilterKind.Grayscale or FilterKind.Invert or FilterKind.Opacity
            or FilterKind.Sepia;
        return share ? MathF.Min(amount, 1.0f) : amount;
    }

    /// `text-outline: width [color]` and `text-glow: radius [color]`, in either order, as a
    /// one-shadow list so they interpolate as shadows do: the outline's width rides as the spread,
    /// the glow's radius as the blur. `none` adds nothing.
    public static bool ParseTextEffectShadow(ReadOnlySpan<char> value, bool outline,
        List<ShadowValue> outShadows)
    {
        ArgumentNullException.ThrowIfNull(outShadows);

        if (ParseUtil.Trim(value).Equals("none", StringComparison.Ordinal))
        {
            return true;
        }

        ShadowValue shadow = new ShadowValue
        {
            ShadowColor = outline
                ? new Color(0.0f, 0.0f, 0.0f, 1.0f)
                : new Color(1.0f, 1.0f, 1.0f, 1.0f),
        };

        bool sized = false;
        bool colored = false;
        List<Range> tokens = [];
        ParseUtil.SplitTopLevel(value, ' ', tokens);
        foreach (Range tokenAt in tokens)
        {
            ReadOnlySpan<char> token = value[tokenAt];
            LengthValue? length = CSSValues.ParseLengthValue(token);
            if (length.HasValue && !sized)
            {
                if (length.Value.Value < 0.0f)
                {
                    return false;
                }

                if (outline)
                {
                    shadow.Spread = length.Value;
                }
                else
                {
                    shadow.Blur = length.Value;
                }

                sized = true;
                continue;
            }

            Color? color = CSSValues.ParseColor(token);
            if (!color.HasValue || colored)
            {
                return false;
            }

            shadow.ShadowColor = color.Value;
            colored = true;
        }

        if (!sized)
        {
            return false;
        }

        outShadows.Add(shadow);
        return true;
    }

    /// `transform`: `none`, or a space list of translate(x[, y]), translateX and Y, rotate(a),
    /// scale(s[, s]), scaleX and Y, skew(ax[, ay]), skewX and Y, and matrix(a, b, c, d, e, f),
    /// applied left to right, added to `outFunctions`. Nothing for none.
    public static bool ParseTransforms(ReadOnlySpan<char> value,
        List<TransformFunction> outFunctions)
    {
        ArgumentNullException.ThrowIfNull(outFunctions);

        if (ParseUtil.Trim(value).Equals("none", StringComparison.Ordinal))
        {
            return true;
        }

        List<TransformFunction> functions = [];
        List<Range> tokens = [];
        ParseUtil.SplitTopLevel(value, ' ', tokens);
        foreach (Range tokenAt in tokens)
        {
            ReadOnlySpan<char> token = value[tokenAt];
            if (!ParseUtil.SplitFunction(token, out Range nameAt, out Range argumentsAt))
            {
                return false;
            }

            ReadOnlySpan<char> name = token[nameAt];
            ReadOnlySpan<char> arguments = token[argumentsAt];

            List<Range> args = [];
            ParseUtil.SplitTopLevel(arguments, ',', args);

            TransformFunction fn = new TransformFunction();
            bool ok = false;

            if (name.Equals("translate", StringComparison.Ordinal))
            {
                fn.Kind = TransformKind.Translate;
                LengthValue a = fn.A;
                LengthValue b = fn.B;
                ok = StyleValueDetail.LengthArg(arguments, args, 0, ref a)
                    && ((args.Count == 1) || StyleValueDetail.LengthArg(arguments, args, 1, ref b))
                    && (args.Count <= 2);
                fn.A = a;
                fn.B = b;
            }
            else if (name.Equals("translateX", StringComparison.Ordinal))
            {
                fn.Kind = TransformKind.Translate;
                LengthValue a = fn.A;
                ok = (args.Count == 1) && StyleValueDetail.LengthArg(arguments, args, 0, ref a);
                fn.A = a;
            }
            else if (name.Equals("translateY", StringComparison.Ordinal))
            {
                fn.Kind = TransformKind.Translate;
                LengthValue b = fn.B;
                ok = (args.Count == 1) && StyleValueDetail.LengthArg(arguments, args, 0, ref b);
                fn.B = b;
            }
            else if (name.Equals("rotate", StringComparison.Ordinal))
            {
                fn.Kind = TransformKind.Rotate;
                float angle = fn.Angle;
                ok = (args.Count == 1) && StyleValueDetail.AngleArg(arguments, args, 0, ref angle);
                fn.Angle = angle;
            }
            else if (name.Equals("scale", StringComparison.Ordinal))
            {
                fn.Kind = TransformKind.Scale;
                float sx = fn.ScaleX;
                ok = StyleValueDetail.NumberArg(arguments, args, 0, ref sx) && (args.Count <= 2);
                fn.ScaleX = sx;

                float sy = sx;
                ok = ok && ((args.Count == 1)
                    || StyleValueDetail.NumberArg(arguments, args, 1, ref sy));
                fn.ScaleY = sy;
            }
            else if (name.Equals("scaleX", StringComparison.Ordinal))
            {
                fn.Kind = TransformKind.Scale;
                float sx = fn.ScaleX;
                ok = (args.Count == 1) && StyleValueDetail.NumberArg(arguments, args, 0, ref sx);
                fn.ScaleX = sx;
            }
            else if (name.Equals("scaleY", StringComparison.Ordinal))
            {
                fn.Kind = TransformKind.Scale;
                float sy = fn.ScaleY;
                ok = (args.Count == 1) && StyleValueDetail.NumberArg(arguments, args, 0, ref sy);
                fn.ScaleY = sy;
            }
            else if (name.Equals("skew", StringComparison.Ordinal))
            {
                fn.Kind = TransformKind.Skew;
                float angle = fn.Angle;
                float angleY = fn.AngleY;
                ok = StyleValueDetail.AngleArg(arguments, args, 0, ref angle) && (args.Count <= 2)
                    && ((args.Count == 1)
                        || StyleValueDetail.AngleArg(arguments, args, 1, ref angleY));
                fn.Angle = angle;
                fn.AngleY = angleY;
            }
            else if (name.Equals("skewX", StringComparison.Ordinal))
            {
                fn.Kind = TransformKind.Skew;
                float angle = fn.Angle;
                ok = (args.Count == 1) && StyleValueDetail.AngleArg(arguments, args, 0, ref angle);
                fn.Angle = angle;
            }
            else if (name.Equals("skewY", StringComparison.Ordinal))
            {
                fn.Kind = TransformKind.Skew;
                float angleY = fn.AngleY;
                ok = (args.Count == 1)
                    && StyleValueDetail.AngleArg(arguments, args, 0, ref angleY);
                fn.AngleY = angleY;
            }
            else if (name.Equals("matrix", StringComparison.Ordinal))
            {
                fn.Kind = TransformKind.Matrix;
                ok = args.Count == 6;

                TransformMatrixArray m = fn.M;
                for (int k = 0; ok && (k < 6); k++)
                {
                    float term = m[k];
                    ok = StyleValueDetail.NumberArg(arguments, args, k, ref term);
                    m[k] = term;
                }

                fn.M = m;
            }

            if (!ok)
            {
                return false;
            }

            functions.Add(fn);
        }

        outFunctions.AddRange(functions);
        return true;
    }

    /// A translation's or an origin's length in the box's units: a percentage of `size`, anything
    /// else as written, in pixels.
    public static float ResolveAgainst(LengthValue v, float size)
    {
        if (v.Unit == LengthUnit.Calc)
        {
            // Its pixels and its percentage.
            return v.Terms[(int)LengthUnit.Px]
                + (v.Terms[(int)LengthUnit.Percent] * size / 100.0f);
        }

        return (v.Unit == LengthUnit.Percent) ? (v.Value * size / 100.0f) : v.Value;
    }

    /// The matrix a transform list makes for a box of `size`: its functions applied left to
    /// right.
    public static Transform2D ComposeTransforms(List<TransformFunction> functions, Float2 size)
    {
        ArgumentNullException.ThrowIfNull(functions);

        Transform2D m = new Transform2D();
        foreach (TransformFunction f in functions)
        {
            switch (f.Kind)
            {
                case TransformKind.Translate:
                    m.Translate(ResolveAgainst(f.A, size.X), ResolveAgainst(f.B, size.Y));
                    break;

                case TransformKind.Rotate:
                    m.Rotate(f.Angle);
                    break;

                case TransformKind.Scale:
                    m.Scale(f.ScaleX, f.ScaleY);
                    break;

                case TransformKind.Skew:
                    m.Combine(new Transform2D(1.0f, MathF.Tan(f.AngleY), MathF.Tan(f.Angle), 1.0f,
                        0.0f, 0.0f));
                    break;

                case TransformKind.Matrix:
                    m.Combine(new Transform2D(f.M[0], f.M[1], f.M[2], f.M[3], f.M[4], f.M[5]));
                    break;

                default:
                    break;
            }
        }

        return m;
    }

    /// `transform-origin`: one or two of a length, a percentage, or left, center and right across
    /// and top, center and bottom down; 50% 50% where unsaid.
    public static TransformOriginValue? ParseTransformOrigin(ReadOnlySpan<char> value)
    {
        LengthValue x = new LengthValue(50.0f, LengthUnit.Percent);
        LengthValue y = new LengthValue(50.0f, LengthUnit.Percent);

        List<Range> tokens = [];
        ParseUtil.SplitTopLevel(value, ' ', tokens);
        if ((tokens.Count == 0) || (tokens.Count > 2))
        {
            return null;
        }

        bool xSet = false;
        bool ySet = false;
        for (int k = 0; k < tokens.Count; k++)
        {
            ReadOnlySpan<char> t = value[tokens[k]];
            if (t.Equals("left", StringComparison.Ordinal)
                || t.Equals("right", StringComparison.Ordinal))
            {
                x = new LengthValue(t.Equals("left", StringComparison.Ordinal) ? 0.0f : 100.0f,
                    LengthUnit.Percent);
                xSet = true;
            }
            else if (t.Equals("top", StringComparison.Ordinal)
                || t.Equals("bottom", StringComparison.Ordinal))
            {
                y = new LengthValue(t.Equals("top", StringComparison.Ordinal) ? 0.0f : 100.0f,
                    LengthUnit.Percent);
                ySet = true;
            }
            else if (t.Equals("center", StringComparison.Ordinal))
            {
                // Centre is what it already is.
            }
            else
            {
                LengthValue? length = CSSValues.ParseLengthValue(t);
                if (!length.HasValue)
                {
                    return null;
                }

                if ((k == 0) && !xSet)
                {
                    x = length.Value;
                    xSet = true;
                }
                else if (!ySet)
                {
                    y = length.Value;
                    ySet = true;
                }
                else
                {
                    return null;
                }
            }
        }

        return new TransformOriginValue(x, y);
    }

    /// The stops with every position settled, as CSS does: the first at 0 and the last at 1 when
    /// unsaid, the ones between spaced evenly, and none before the one ahead of it. Added to
    /// `outStops`.
    public static void SettleStops(List<GradientStopValue> stops,
        List<GradientStopValue> outStops)
    {
        ArgumentNullException.ThrowIfNull(stops);
        ArgumentNullException.ThrowIfNull(outStops);

        List<GradientStopValue> settled = [.. stops];
        if (settled.Count == 0)
        {
            return;
        }

        // A struct in a List cannot be changed through the indexer in C#, where the Beef changed
        // it in place, so each write reads the element, sets the field and puts it back.
        if (settled[0].Position < 0.0f)
        {
            GradientStopValue first = settled[0];
            first.Position = 0.0f;
            settled[0] = first;
        }

        if ((settled.Count > 1) && (settled[^1].Position < 0.0f))
        {
            GradientStopValue last = settled[^1];
            last.Position = 1.0f;
            settled[^1] = last;
        }

        for (int i = 1; i < settled.Count; i++)
        {
            if ((settled[i].Position >= 0.0f) && (settled[i].Position < settled[i - 1].Position))
            {
                GradientStopValue stop = settled[i];
                stop.Position = settled[i - 1].Position;
                settled[i] = stop;
            }
        }

        for (int i = 1; i < settled.Count; i++)
        {
            if (settled[i].Position >= 0.0f)
            {
                continue;
            }

            int next = i;
            while (settled[next].Position < 0.0f)
            {
                next++;
            }

            float from = settled[i - 1].Position;
            float to = settled[next].Position;
            for (int k = i; k < next; k++)
            {
                GradientStopValue stop = settled[k];
                stop.Position = from + ((to - from) * (k - i + 1) / (next - i + 1));
                settled[k] = stop;
            }
        }

        outStops.AddRange(settled);
    }

    /// linear-gradient([angle | to side-or-corner,] stops), radial-gradient([shape || extent]
    /// [at position],] stops) and conic-gradient([from angle,] stops), and their repeating forms;
    /// a stop is `color [percentage]`. A radial shape is circle or ellipse, an extent
    /// closest-side, farthest-side, closest-corner or farthest-corner; an explicit size is not
    /// read, and refuses the value. `outGradient` takes the gradient, and is left as it was when the
    /// value does not parse.
    /// A radial extent keyword, or none.
    public static RadialExtent? ParseRadialExtent(ReadOnlySpan<char> word) => word switch
    {
        "closest-side" => RadialExtent.ClosestSide,
        "farthest-side" => RadialExtent.FarthestSide,
        "closest-corner" => RadialExtent.ClosestCorner,
        "farthest-corner" => RadialExtent.FarthestCorner,
        _ => null,
    };

    /// A radial gradient's lead: a shape and an extent, each at most once and in either order,
    /// then `at` and the centre's position, read as transform-origin reads one.
    private static bool ParseRadialLead(ReadOnlySpan<char> lead, GradientValue gradient)
    {
        List<Range> words = [];
        ParseUtil.SplitTopLevel(lead, ' ', words);
        bool shapeSet = false;
        bool extentSet = false;
        for (int k = 0; k < words.Count; k++)
        {
            ReadOnlySpan<char> w = lead[words[k]];
            if (w.Equals("at", StringComparison.Ordinal))
            {
                if (k + 1 >= words.Count)
                {
                    return false;
                }

                TransformOriginValue? at = ParseTransformOrigin(lead[words[k + 1].Start..]);
                if (!at.HasValue)
                {
                    return false;
                }

                gradient.CenterX = at.Value.X;
                gradient.CenterY = at.Value.Y;
                return true;
            }

            RadialExtent? extent = ParseRadialExtent(w);
            if (!shapeSet && (w.Equals("circle", StringComparison.Ordinal)
                || w.Equals("ellipse", StringComparison.Ordinal)))
            {
                gradient.Shape = w.Equals("circle", StringComparison.Ordinal)
                    ? RadialShape.Circle
                    : RadialShape.Ellipse;
                shapeSet = true;
            }
            else if (!extentSet && extent.HasValue)
            {
                gradient.Extent = extent.Value;
                extentSet = true;
            }
            else
            {
                return false;
            }
        }

        return true;
    }

    public static bool ParseGradient(ReadOnlySpan<char> value, GradientValue outGradient)
    {
        ArgumentNullException.ThrowIfNull(outGradient);

        if (!ParseUtil.SplitFunction(value, out Range nameAt, out Range argumentsAt))
        {
            return false;
        }

        ReadOnlySpan<char> name = value[nameAt];
        ReadOnlySpan<char> arguments = value[argumentsAt];

        GradientValue gradient = new GradientValue();
        ReadOnlySpan<char> kind = name;
        if ((kind.Length > 10) && kind[..10].Equals("repeating-", StringComparison.Ordinal))
        {
            gradient.Repeating = true;
            kind = kind[10..];
        }

        if (kind.Equals("linear-gradient", StringComparison.Ordinal))
        {
            gradient.Kind = GradientKind.Linear;
        }
        else if (kind.Equals("radial-gradient", StringComparison.Ordinal))
        {
            gradient.Kind = GradientKind.Radial;
        }
        else if (kind.Equals("conic-gradient", StringComparison.Ordinal))
        {
            gradient.Kind = GradientKind.Conic;
        }
        else
        {
            return false;
        }

        if (gradient.Kind == GradientKind.Conic)
        {
            gradient.Angle = 0.0f;
        }

        List<Range> parts = [];
        ParseUtil.SplitTopLevel(arguments, ',', parts);
        int first = 0;
        if (parts.Count != 0)
        {
            ReadOnlySpan<char> lead = arguments[parts[0]];
            List<Range> leadWords = [];
            ParseUtil.SplitTopLevel(lead, ' ', leadWords);
            if (!CSSValues.ParseColor(lead[leadWords[0]]).HasValue)
            {
                // A leading direction (linear), shape, extent and position (radial) or start
                // angle (conic).
                if (gradient.Kind == GradientKind.Linear)
                {
                    float? a = ParseAngle(lead);
                    if (a.HasValue)
                    {
                        gradient.Angle = a.Value;
                    }
                    else
                    {
                        List<Range> words = [];
                        ParseUtil.SplitTopLevel(lead, ' ', words);
                        if ((words.Count == 0)
                            || !lead[words[0]].Equals("to", StringComparison.Ordinal))
                        {
                            return false;
                        }

                        float dx = 0.0f;
                        float dy = 0.0f;
                        for (int k = 1; k < words.Count; k++)
                        {
                            ReadOnlySpan<char> w = lead[words[k]];
                            if (w.Equals("top", StringComparison.Ordinal))
                            {
                                dy = -1.0f;
                            }
                            else if (w.Equals("bottom", StringComparison.Ordinal))
                            {
                                dy = 1.0f;
                            }
                            else if (w.Equals("left", StringComparison.Ordinal))
                            {
                                dx = -1.0f;
                            }
                            else if (w.Equals("right", StringComparison.Ordinal))
                            {
                                dx = 1.0f;
                            }
                            else
                            {
                                return false;
                            }
                        }

                        if ((dx == 0.0f) && (dy == 0.0f))
                        {
                            return false;
                        }

                        // The CSS angle: 0 points up, clockwise.
                        gradient.Angle = MathF.Atan2(dx, -dy);
                    }
                }
                else if (gradient.Kind == GradientKind.Conic)
                {
                    List<Range> words = [];
                    ParseUtil.SplitTopLevel(lead, ' ', words);
                    if ((words.Count != 2)
                        || !lead[words[0]].Equals("from", StringComparison.Ordinal))
                    {
                        return false;
                    }

                    float? a = ParseAngle(lead[words[1]]);
                    if (!a.HasValue)
                    {
                        return false;
                    }

                    gradient.Angle = a.Value;
                }
                else if (!ParseRadialLead(lead, gradient))
                {
                    return false;
                }

                first = 1;
            }
        }

        for (int k = first; k < parts.Count; k++)
        {
            ReadOnlySpan<char> part = arguments[parts[k]];
            List<Range> words = [];
            ParseUtil.SplitTopLevel(part, ' ', words);
            if ((words.Count == 0) || (words.Count > 2))
            {
                return false;
            }

            Color? color = CSSValues.ParseColor(part[words[0]]);
            if (!color.HasValue)
            {
                return false;
            }

            GradientStopValue stop = new GradientStopValue
            {
                StopColor = color.Value,
            };

            if (words.Count == 2)
            {
                LengthValue? at = CSSValues.ParseLengthValue(part[words[1]]);
                if (!at.HasValue || (at.Value.Unit != LengthUnit.Percent))
                {
                    return false;
                }

                stop.Position = at.Value.Value / 100.0f;
            }

            gradient.Stops.Add(stop);
        }

        if (gradient.Stops.Count < 2)
        {
            return false;
        }

        outGradient.Set(gradient);
        return true;
    }

    /// `background` and `background-image`: `none`, or a comma list of layers, the first on top,
    /// each a colour (the bottom one only, in CSS), a gradient, or url(path). The layers are added
    /// to `outLayers`; nothing for none.
    public static bool ParseBackgroundLayers(ReadOnlySpan<char> value,
        List<BackgroundLayer> outLayers)
    {
        ArgumentNullException.ThrowIfNull(outLayers);

        if (ParseUtil.Trim(value).Equals("none", StringComparison.Ordinal))
        {
            return true;
        }

        List<BackgroundLayer> layers = [];
        List<Range> parts = [];
        ParseUtil.SplitTopLevel(value, ',', parts);
        foreach (Range partAt in parts)
        {
            ReadOnlySpan<char> part = value[partAt];
            BackgroundLayer layer = new BackgroundLayer();
            layers.Add(layer);

            GradientValue gradient = new GradientValue();
            if (ParseUtil.SplitFunction(part, out Range nameAt, out Range argumentsAt)
                && part[nameAt].Equals("url", StringComparison.Ordinal))
            {
                ReadOnlySpan<char> path = part[argumentsAt];
                if ((path.Length >= 2) && ((path[0] == '"') || (path[0] == '\''))
                    && (path[^1] == path[0]))
                {
                    path = path[1..^1];
                }

                layer.Kind = BackgroundKind.Image;
                layer.Image = new string(path);
            }
            else if (ParseGradient(part, gradient))
            {
                layer.Kind = BackgroundKind.Gradient;
                layer.Gradient.Set(gradient);
            }
            else
            {
                Color? color = CSSValues.ParseColor(part);
                if (!color.HasValue)
                {
                    return false;
                }

                layer.Kind = BackgroundKind.Color;
                layer.LayerColor = color.Value;
            }
        }

        outLayers.AddRange(layers);
        return true;
    }

    /// One to four values for top, right, bottom and left, in CSS's side order and fill-in,
    /// parsed by `parse`, added to `outSides`, four of them.
    public static bool ParseSides<T>(ReadOnlySpan<char> value, SideParser<T> parse,
        List<T> outSides)
        where T : struct
    {
        ArgumentNullException.ThrowIfNull(parse);
        ArgumentNullException.ThrowIfNull(outSides);

        List<Range> tokens = [];
        ParseUtil.SplitTopLevel(value, ' ', tokens);
        if ((tokens.Count == 0) || (tokens.Count > 4))
        {
            return false;
        }

        List<T> parsed = [];
        foreach (Range tokenAt in tokens)
        {
            T? v = parse(value[tokenAt]);
            if (!v.HasValue)
            {
                return false;
            }

            parsed.Add(v.Value);
        }

        int n = parsed.Count;
        outSides.Add(parsed[0]);
        outSides.Add(parsed[(n > 1) ? 1 : 0]);
        outSides.Add(parsed[(n > 2) ? 2 : 0]);
        outSides.Add(parsed[(n > 3) ? 3 : ((n > 1) ? 1 : 0)]);
        return true;
    }
}

/// What StyleValues keeps out of the public surface: the transform functions' argument readers
/// and the angle units' test.
internal static partial class StyleValueDetail
{
    /// `v` ends with `unit` and has something before it.
    public static bool EndsWithUnit(ReadOnlySpan<char> v, string unit) =>
        (v.Length > unit.Length) && v[^unit.Length..].Equals(unit, StringComparison.Ordinal);

    /// The Beef's readers took a List of StringViews; these take the text the ranges cut, since
    /// that is what the lifted splitters give.
    public static bool LengthArg(ReadOnlySpan<char> text, List<Range> args, int k,
        ref LengthValue outValue)
    {
        if (k >= args.Count)
        {
            return false;
        }

        LengthValue? v = CSSValues.ParseLengthValue(text[args[k]]);
        if (!v.HasValue)
        {
            return false;
        }

        outValue = v.Value;
        return true;
    }

    public static bool NumberArg(ReadOnlySpan<char> text, List<Range> args, int k,
        ref float outValue)
    {
        if (k >= args.Count)
        {
            return false;
        }

        float? v = CSSValues.ParseLength(text[args[k]]);
        if (!v.HasValue)
        {
            return false;
        }

        outValue = v.Value;
        return true;
    }

    public static bool AngleArg(ReadOnlySpan<char> text, List<Range> args, int k,
        ref float outValue)
    {
        if (k >= args.Count)
        {
            return false;
        }

        float? v = StyleValues.ParseAngle(text[args[k]]);
        if (!v.HasValue)
        {
            return false;
        }

        outValue = v.Value;
        return true;
    }
}
