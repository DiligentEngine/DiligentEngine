using System;
using Diligent.Core;
using Diligent.VG;

namespace Diligent.GUI;

// CSS value parsers: turn declaration value strings into typed values (color / length / bool /
// thickness). Ported from eepp's css value parsing (common subset). Number parsing is a small
// local scanner. Colors: named, #hex (#rgb/#rrggbb/#rrggbbaa), rgb()/rgba(), hsl()/hsla() and
// color-mix().
//
// THE STRINGS ARE SPANS. Every parser took a Beef `StringView`, which is a pointer and a length
// over the caller's characters; `ReadOnlySpan<char>` is the same thing, so nothing here copies or
// allocates to read a declaration. It does mean the parsers cannot be async or store what they
// were given, neither of which they do.

/// A length's unit.
public enum LengthUnit
{
    Px,
    Em,
    Rem,
    Vw,
    Vh,
    Percent,

    /// calc(): a sum of the units above, in Terms.
    Calc,
}

public struct LengthValue : IEquatable<LengthValue>
{
    /// The units a calc() sums (all but Calc). On the type rather than at namespace scope, where
    /// the Beef put it in its `static { }` block: C# has no free constants either.
    public const int LengthUnitCount = 6;

    public float Value = 0.0f;
    public LengthUnit Unit = LengthUnit.Px;

    /// A calc()'s amount of each unit (Px to Percent): calc(100% - 2em + 4px) is 100 of Percent,
    /// -2 of Em and 4 of Px. Unused for a plain length.
    ///
    /// An inline array where the Beef had a sized value array, so a LengthValue is still one
    /// value with its terms inside it rather than a reference to an array somewhere.
    public TermArray Terms;

    public LengthValue()
    {
    }

    public LengthValue(float value, LengthUnit unit)
    {
        Value = value;
        Unit = unit;
    }

    /// Its percentage part (a plain percentage's value; a calc()'s percent term).
    public readonly float PercentPart => (Unit == LengthUnit.Calc)
        ? Terms[(int)LengthUnit.Percent]
        : ((Unit == LengthUnit.Percent) ? Value : 0.0f);

    public static LengthValue FromTerms(TermArray terms)
    {
        LengthValue v = new LengthValue
        {
            // Never "a zero", which converts to any unit.
            Value = 1.0f,
            Unit = LengthUnit.Calc,
        };

        for (int i = 0; i < LengthUnitCount; i++)
        {
            v.Terms[i] = terms[i];
        }

        return v;
    }

    public static bool operator ==(LengthValue a, LengthValue o)
    {
        if (a.Unit != o.Unit)
        {
            return false;
        }

        if (a.Unit != LengthUnit.Calc)
        {
            return a.Value == o.Value;
        }

        for (int i = 0; i < LengthUnitCount; i++)
        {
            if (a.Terms[i] != o.Terms[i])
            {
                return false;
            }
        }

        return true;
    }

    public static bool operator !=(LengthValue a, LengthValue o) => !(a == o);

    /// Any length as its terms (a plain one: its value in its unit).
    public readonly TermArray ToTerms()
    {
        TermArray terms = default;
        for (int i = 0; i < LengthUnitCount; i++)
        {
            terms[i] = (Unit == LengthUnit.Calc) ? Terms[i] : 0.0f;
        }

        if (Unit != LengthUnit.Calc)
        {
            terms[(int)Unit] = Value;
        }

        return terms;
    }

    public readonly bool Equals(LengthValue other) => this == other;

    public override readonly bool Equals(object? obj) =>
        (obj is LengthValue other) && Equals(other);

    public override readonly int GetHashCode()
    {
        if (Unit != LengthUnit.Calc)
        {
            return HashCode.Combine(Unit, Value);
        }

        HashCode hash = default;
        hash.Add(Unit);
        for (int i = 0; i < LengthUnitCount; i++)
        {
            hash.Add(Terms[i]);
        }

        return hash.ToHashCode();
    }
}

/// One float per unit a calc() sums.
[System.Runtime.CompilerServices.InlineArray(LengthValue.LengthUnitCount)]
public struct TermArray
{
    private float m_element;
}

/// Resolution context: root/element font sizes (for rem/em) and the viewport (for vw/vh).
public struct LengthContext
{
    public float RootFontSize = 16.0f;
    public float ElementFontSize = 16.0f;
    public float ViewportWidth = 0.0f;
    public float ViewportHeight = 0.0f;

    public LengthContext()
    {
    }
}

/// The `border` shorthand's width and color (ParseBorder).
public struct BorderShorthand
{
    public float Width = 1.0f;
    public Color LineColor = new Color(0.0f, 0.0f, 0.0f, 1.0f);

    public BorderShorthand()
    {
    }
}

/// CSS value parsing: lengths, colors, thicknesses and the shorthands.
///
/// A static CLASS where the Beef used a bare `static { }` block, for the reason this port applies
/// everywhere: C# has no free functions.
public static class CSSValues
{
    /// Parse a decimal number (ignores a trailing unit like "px"/"%"). Empty if none.
    public static float? ParseLength(ReadOnlySpan<char> value)
    {
        ReadOnlySpan<char> s = ParseUtil.Trim(value);
        if (s.Length == 0)
        {
            return null;
        }

        int i = 0;
        float sign = 1.0f;
        if (s[i] == '+')
        {
            i++;
        }
        else if (s[i] == '-')
        {
            sign = -1.0f;
            i++;
        }

        double whole = 0.0;
        bool any = false;
        while ((i < s.Length) && ParseUtil.IsDigit(s[i]))
        {
            whole = (whole * 10.0) + (s[i] - '0');
            i++;
            any = true;
        }

        double frac = 0.0;
        double scale = 1.0;
        if ((i < s.Length) && (s[i] == '.'))
        {
            i++;
            while ((i < s.Length) && ParseUtil.IsDigit(s[i]))
            {
                frac = (frac * 10.0) + (s[i] - '0');
                scale *= 10.0;
                i++;
                any = true;
            }
        }

        if (!any)
        {
            return null;
        }

        return (float)(sign * (whole + (frac / scale)));
    }

    /// A calc() expression's length: `calc(100% - 2 * 8px)`. Empty when it does not parse or
    /// comes to a plain number (a length is wanted), save a zero.
    public static LengthValue? ParseCalcLength(ReadOnlySpan<char> value)
    {
        ReadOnlySpan<char> s = ParseUtil.Trim(value);
        if ((s.Length < 6) || !s.StartsWith("calc(", StringComparison.Ordinal)
            || (s[^1] != ')'))
        {
            return null;
        }

        CSSValuesDetail.CalcValue calc = default;

        // "(...)": the group.
        CSSValuesDetail.CalcParser parser = new CSSValuesDetail.CalcParser(s[4..]);
        if (!parser.Parse(ref calc))
        {
            return null;
        }

        if (calc.IsNumber)
        {
            return (calc.Number == 0.0f) ? new LengthValue() : null;
        }

        return LengthValue.FromTerms(calc.Terms);
    }

    /// Parse a number with an optional unit suffix: "12", "12px", "1.5rem", "2em", "50vw",
    /// "80vh", "50%", or a calc(). Unitless is treated as px. An unrecognized unit yields
    /// nothing.
    public static LengthValue? ParseLengthValue(ReadOnlySpan<char> value)
    {
        ReadOnlySpan<char> s = ParseUtil.Trim(value);
        if (s.Length == 0)
        {
            return null;
        }

        if ((s.Length > 5) && s.StartsWith("calc(", StringComparison.Ordinal))
        {
            return ParseCalcLength(s);
        }

        int i = 0;
        if ((s[i] == '+') || (s[i] == '-'))
        {
            i++;
        }

        while ((i < s.Length) && ParseUtil.IsDigit(s[i]))
        {
            i++;
        }

        if ((i < s.Length) && (s[i] == '.'))
        {
            i++;
            while ((i < s.Length) && ParseUtil.IsDigit(s[i]))
            {
                i++;
            }
        }

        float? num = ParseLength(s[..i]);
        if (!num.HasValue)
        {
            return null;
        }

        ReadOnlySpan<char> suffix = ParseUtil.Trim(s[i..]);
        LengthUnit unit;
        if ((suffix.Length == 0) || suffix.SequenceEqual("px"))
        {
            unit = LengthUnit.Px;
        }
        else if (suffix.SequenceEqual("rem"))
        {
            unit = LengthUnit.Rem;
        }
        else if (suffix.SequenceEqual("em"))
        {
            unit = LengthUnit.Em;
        }
        else if (suffix.SequenceEqual("vw"))
        {
            unit = LengthUnit.Vw;
        }
        else if (suffix.SequenceEqual("vh"))
        {
            unit = LengthUnit.Vh;
        }
        else if (suffix.SequenceEqual("%"))
        {
            unit = LengthUnit.Percent;
        }
        else
        {
            return null;
        }

        return new LengthValue(num.Value, unit);
    }

    /// Resolve a length to pixels. `percentBase` is the value 100% maps to (the caller supplies
    /// the relevant containing dimension); 0 if unknown.
    public static float ResolveLengthValue(LengthValue lv, LengthContext ctx,
        float percentBase = 0.0f)
    {
        switch (lv.Unit)
        {
            case LengthUnit.Px:
                return lv.Value;

            case LengthUnit.Em:
                return lv.Value * ctx.ElementFontSize;

            case LengthUnit.Rem:
                return lv.Value * ctx.RootFontSize;

            case LengthUnit.Vw:
                return lv.Value * ctx.ViewportWidth / 100.0f;

            case LengthUnit.Vh:
                return lv.Value * ctx.ViewportHeight / 100.0f;

            case LengthUnit.Percent:
                return lv.Value * percentBase / 100.0f;

            case LengthUnit.Calc:
            {
                float sum = 0.0f;
                for (int i = 0; i < LengthValue.LengthUnitCount; i++)
                {
                    if (lv.Terms[i] != 0.0f)
                    {
                        LengthValue term = new LengthValue
                        {
                            Value = lv.Terms[i],
                            Unit = (LengthUnit)i,
                        };

                        sum += ResolveLengthValue(term, ctx, percentBase);
                    }
                }

                return sum;
            }

            default:
                return lv.Value;
        }
    }

    /// Parse and resolve a length string to pixels.
    public static float? ResolveLength(ReadOnlySpan<char> value, LengthContext ctx,
        float percentBase = 0.0f)
    {
        LengthValue? lv = ParseLengthValue(value);
        if (!lv.HasValue)
        {
            return null;
        }

        return ResolveLengthValue(lv.Value, ctx, percentBase);
    }

    public static bool? ParseBool(ReadOnlySpan<char> value)
    {
        ReadOnlySpan<char> s = ParseUtil.Trim(value);
        if (s.SequenceEqual("true") || s.SequenceEqual("1") || s.SequenceEqual("yes"))
        {
            return true;
        }

        if (s.SequenceEqual("false") || s.SequenceEqual("0") || s.SequenceEqual("no"))
        {
            return false;
        }

        return null;
    }

    public static Color? ParseColor(ReadOnlySpan<char> value)
    {
        ReadOnlySpan<char> s = ParseUtil.Trim(value);
        if (s.Length == 0)
        {
            return null;
        }

        // hsl() / hsla(): hue in degrees (deg or none), saturation and lightness as percentages,
        // alpha a number or a percentage.
        if (CSSValuesDetail.ColorFunction(s, "hsl", out ReadOnlySpan<char> inside)
            || CSSValuesDetail.ColorFunction(s, "hsla", out inside))
        {
            return ParseHsl(inside);
        }

        // color-mix(in srgb, A [p%], B [q%]): premultiplied by alpha, the percentages made to
        // sum to 100 (one left out is the rest; a sum under 100 scales the alpha).
        if (CSSValuesDetail.ColorFunction(s, "color-mix", out inside))
        {
            return ParseColorMix(inside);
        }

        if (s[0] == '#')
        {
            return ParseHex(s[1..]);
        }

        bool rgba = (s.Length > 5) && s.StartsWith("rgba(", StringComparison.Ordinal);
        bool rgb = (s.Length > 4) && s.StartsWith("rgb(", StringComparison.Ordinal);
        if (rgb || rgba)
        {
            return ParseRgb(s, rgba ? 5 : 4);
        }

        return ParseNamedColor(s);
    }

    /// 1-4 whitespace-separated lengths in CSS shorthand order (top / right / bottom / left).
    public static Thickness? ParseThickness(ReadOnlySpan<char> value)
    {
        CSSValuesDetail.PartArray parts = default;
        int count = CSSValuesDetail.ReadFour(ParseUtil.Trim(value), ref parts, default,
            0.0f, false);
        if (count <= 0)
        {
            return null;
        }

        return CSSValuesDetail.SidesOf(parts, count);
    }

    /// border-radius: 1-4 lengths in CSS corner order (top-left, top-right, bottom-right,
    /// bottom-left; 1 = all, 2 = TL/BR + TR/BL, 3 = TL, TR/BL, BR).
    public static CornerRadii? ParseCornerRadii(ReadOnlySpan<char> value)
    {
        CSSValuesDetail.PartArray parts = default;
        int count = CSSValuesDetail.ReadFour(ParseUtil.Trim(value), ref parts, default,
            0.0f, false);
        if (count <= 0)
        {
            return null;
        }

        float tl;
        float tr;
        float br;
        float bl;
        if (count == 1)
        {
            tl = tr = br = bl = parts[0];
        }
        else if (count == 2)
        {
            tl = br = parts[0];
            tr = bl = parts[1];
        }
        else if (count == 3)
        {
            tl = parts[0];
            tr = bl = parts[1];
            br = parts[2];
        }
        else
        {
            tl = parts[0];
            tr = parts[1];
            br = parts[2];
            bl = parts[3];
        }

        return new CornerRadii(tl, tr, br, bl);
    }

    /// The `border` shorthand: any order of a width (a length), a style keyword (ignored, only
    /// solid is drawn), and a color. Missing width defaults to 1; missing color to black. A
    /// leading "none"/"0" yields width 0. Returns width + color.
    public static BorderShorthand? ParseBorder(ReadOnlySpan<char> value)
    {
        BorderShorthand result = new BorderShorthand();
        bool any = false;
        ReadOnlySpan<char> s = ParseUtil.Trim(value);
        int start = 0;
        for (int i = 0; i <= s.Length; i++)
        {
            bool boundary = (i == s.Length) || ParseUtil.IsWhiteSpace(s[i]);
            if (!boundary)
            {
                continue;
            }

            if (i > start)
            {
                ReadOnlySpan<char> tok = s[start..i];
                if (tok.SequenceEqual("none"))
                {
                    result.Width = 0.0f;
                    any = true;
                }
                else if (tok.SequenceEqual("solid") || tok.SequenceEqual("dashed")
                    || tok.SequenceEqual("dotted") || tok.SequenceEqual("hidden"))
                {
                    any = true;
                }
                else
                {
                    Color? c = ParseColor(tok);
                    if (c.HasValue)
                    {
                        result.LineColor = c.Value;
                        any = true;
                    }
                    else
                    {
                        float? w = ParseLength(tok);
                        if (w.HasValue)
                        {
                            result.Width = w.Value;
                            any = true;
                        }
                    }
                }
            }

            start = i + 1;
        }

        return any ? result : null;
    }

    /// Like ParseThickness, but each component is unit-resolved against `ctx` (no % support,
    /// padding/margin percentages are a follow-up needing the containing block).
    public static Thickness? ResolveThickness(ReadOnlySpan<char> value, LengthContext ctx)
    {
        CSSValuesDetail.PartArray parts = default;
        int count = CSSValuesDetail.ReadFour(ParseUtil.Trim(value), ref parts, ctx, 0.0f, true);
        if (count <= 0)
        {
            return null;
        }

        return CSSValuesDetail.SidesOf(parts, count);
    }

    /// A small named-color set.
    public static Color? ParseNamedColor(ReadOnlySpan<char> s)
    {
        if (s.SequenceEqual("white"))
        {
            return Color.White;
        }

        if (s.SequenceEqual("black"))
        {
            return Color.Black;
        }

        if (s.SequenceEqual("red"))
        {
            return Color.Red;
        }

        if (s.SequenceEqual("green"))
        {
            return Color.Green;
        }

        if (s.SequenceEqual("blue"))
        {
            return Color.Blue;
        }

        if (s.SequenceEqual("transparent"))
        {
            return Color.Transparent;
        }

        if (s.SequenceEqual("yellow"))
        {
            return new Color(1.0f, 1.0f, 0.0f, 1.0f);
        }

        if (s.SequenceEqual("cyan"))
        {
            return new Color(0.0f, 1.0f, 1.0f, 1.0f);
        }

        if (s.SequenceEqual("magenta"))
        {
            return new Color(1.0f, 0.0f, 1.0f, 1.0f);
        }

        if (s.SequenceEqual("gray") || s.SequenceEqual("grey"))
        {
            return new Color(0.5f, 0.5f, 0.5f, 1.0f);
        }

        if (s.SequenceEqual("orange"))
        {
            return new Color(1.0f, 0.647f, 0.0f, 1.0f);
        }

        return null;
    }

    private static Color? ParseHsl(ReadOnlySpan<char> inside)
    {
        CSSValuesDetail.ArgumentRanges args = default;
        int n = CSSValuesDetail.ColorArguments(inside, ref args);
        if (n < 3)
        {
            return null;
        }

        ReadOnlySpan<char> hue = args.Slice(inside, 0);
        if ((hue.Length > 3) && hue.EndsWith("deg", StringComparison.Ordinal))
        {
            hue = hue[..^3];
        }

        float? h = ParseLength(hue);
        float? sat = CSSValuesDetail.NumberOrPercent(args.Slice(inside, 1), 100.0f);
        float? light = CSSValuesDetail.NumberOrPercent(args.Slice(inside, 2), 100.0f);
        float? alpha = (n > 3)
            ? CSSValuesDetail.NumberOrPercent(args.Slice(inside, 3), 1.0f)
            : 1.0f;

        if (!h.HasValue || !sat.HasValue || !light.HasValue || !alpha.HasValue)
        {
            return null;
        }

        return CSSValuesDetail.HslToRgb(h.Value,
            Diligent.Core.Math.Clamp(sat.Value / 100.0f, 0.0f, 1.0f),
            Diligent.Core.Math.Clamp(light.Value / 100.0f, 0.0f, 1.0f),
            Diligent.Core.Math.Clamp(alpha.Value, 0.0f, 1.0f));
    }

    private static Color? ParseColorMix(ReadOnlySpan<char> inside)
    {
        // Three comma separated parts at depth zero: the space, then two colors each with an
        // optional percentage.
        Range[] found = new Range[3];
        int n = 0;
        int start = 0;
        int depth = 0;
        for (int i = 0; (i <= inside.Length) && (n < 3); i++)
        {
            if ((i < inside.Length) && (inside[i] == '('))
            {
                depth++;
            }
            else if ((i < inside.Length) && (inside[i] == ')') && (depth > 0))
            {
                depth--;
            }
            else if ((i == inside.Length) || ((inside[i] == ',') && (depth == 0)))
            {
                found[n++] = start..i;
                start = i + 1;
            }
        }

        if (n != 3)
        {
            return null;
        }

        ReadOnlySpan<char> space = ParseUtil.Trim(inside[found[0]]);
        if (!space.SequenceEqual("in srgb") && !space.SequenceEqual("in srgb-linear"))
        {
            return null;
        }

        Color c0 = default;
        Color c1 = default;
        float? amount0 = null;
        float? amount1 = null;

        for (int k = 0; k < 2; k++)
        {
            ReadOnlySpan<char> part = ParseUtil.Trim(inside[found[k + 1]]);
            int lastSpace = part.Length;
            for (int i = part.Length - 1; i >= 0; i--)
            {
                if (part[i] == ' ')
                {
                    lastSpace = i;
                    break;
                }
            }

            float? amount = null;
            if ((lastSpace < part.Length) && (part[^1] == '%'))
            {
                amount = CSSValuesDetail.NumberOrPercent(part[(lastSpace + 1)..], 100.0f);
                part = ParseUtil.Trim(part[..lastSpace]);
            }

            Color? c = ParseColor(part);
            if (!c.HasValue)
            {
                return null;
            }

            if (k == 0)
            {
                c0 = c.Value;
                amount0 = amount;
            }
            else
            {
                c1 = c.Value;
                amount1 = amount;
            }
        }

        float p1 = amount0 ?? (amount1.HasValue ? 100.0f - amount1.Value : 50.0f);
        float p2 = amount1 ?? (100.0f - p1);
        float sum = p1 + p2;
        if (sum <= 0.0f)
        {
            return null;
        }

        float scaleAlpha = System.Math.Min(sum, 100.0f) / 100.0f;
        p1 /= sum;
        p2 /= sum;

        float a = (c0.A * p1) + (c1.A * p2);
        if (a <= 0.0f)
        {
            return new Color(0.0f, 0.0f, 0.0f, 0.0f);
        }

        return new Color(
            ((c0.R * c0.A * p1) + (c1.R * c1.A * p2)) / a,
            ((c0.G * c0.A * p1) + (c1.G * c1.A * p2)) / a,
            ((c0.B * c0.A * p1) + (c1.B * c1.A * p2)) / a,
            a * scaleAlpha);
    }

    private static Color? ParseHex(ReadOnlySpan<char> hex)
    {
        int len = hex.Length;
        float r;
        float g;
        float b;
        float a = 1.0f;

        if (len == 3)
        {
            int hr = ParseUtil.HexValue(hex[0]);
            int hg = ParseUtil.HexValue(hex[1]);
            int hb = ParseUtil.HexValue(hex[2]);
            if ((hr < 0) || (hg < 0) || (hb < 0))
            {
                return null;
            }

            r = hr * 17 / 255.0f;
            g = hg * 17 / 255.0f;
            b = hb * 17 / 255.0f;
        }
        else if ((len == 6) || (len == 8))
        {
            for (int k = 0; k < len; k++)
            {
                if (ParseUtil.HexValue(hex[k]) < 0)
                {
                    return null;
                }
            }

            r = ((ParseUtil.HexValue(hex[0]) * 16) + ParseUtil.HexValue(hex[1])) / 255.0f;
            g = ((ParseUtil.HexValue(hex[2]) * 16) + ParseUtil.HexValue(hex[3])) / 255.0f;
            b = ((ParseUtil.HexValue(hex[4]) * 16) + ParseUtil.HexValue(hex[5])) / 255.0f;
            a = (len == 8)
                ? (((ParseUtil.HexValue(hex[6]) * 16) + ParseUtil.HexValue(hex[7])) / 255.0f)
                : 1.0f;
        }
        else
        {
            return null;
        }

        return new Color(r, g, b, a);
    }

    private static Color? ParseRgb(ReadOnlySpan<char> s, int open)
    {
        int close = open;
        while ((close < s.Length) && (s[close] != ')'))
        {
            close++;
        }

        ReadOnlySpan<char> args = s[open..close];
        Span<float> comps = [0.0f, 0.0f, 0.0f, 1.0f];
        int ci = 0;
        int start = 0;
        for (int i = 0; (i <= args.Length) && (ci < 4); i++)
        {
            if ((i == args.Length) || (args[i] == ','))
            {
                float? v = ParseLength(args[start..i]);
                if (!v.HasValue)
                {
                    return null;
                }

                // Alpha is 0..1.
                comps[ci] = (ci < 3) ? (v.Value / 255.0f) : v.Value;
                ci++;
                start = i + 1;
            }
        }

        return new Color(comps[0], comps[1], comps[2], comps[3]);
    }
}
