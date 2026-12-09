using System;
using System.Runtime.CompilerServices;
using Diligent.Core;

namespace Diligent.GUI;

/// What CSSValues keeps out of the public surface: calc()'s grammar and the color functions'
/// pieces.
internal static class CSSValuesDetail
{
    /// The unit spellings calc() accepts, in LengthUnit order.
    private static readonly string[] CalcUnits = ["px", "em", "rem", "vw", "vh", "%"];

    /// The arguments of a colour function, split at commas or, failing that, spaces (a `/` before
    /// an alpha read as a separator). Returns how many it found (at most 4).
    ///
    /// RANGES rather than the Beef's array of StringViews: a span of spans cannot
    /// exist, because a span's element may not itself be a ref struct. The ranges index back into
    /// the same text, so nothing is copied and the caller slices when it needs a part.
    public static int ColorArguments(ReadOnlySpan<char> inside, ref ArgumentRanges outParts)
    {
        bool comma = false;
        for (int i = 0; i < inside.Length; i++)
        {
            comma = comma || (inside[i] == ',');
        }

        int n = 0;
        int start = 0;
        for (int i = 0; (i <= inside.Length) && (n < 4); i++)
        {
            bool split = (i == inside.Length)
                || (comma ? (inside[i] == ',') : ((inside[i] == ' ') || (inside[i] == '/')));
            if (!split)
            {
                continue;
            }

            ReadOnlySpan<char> part = ParseUtil.Trim(inside[start..i]);
            if (part.Length != 0)
            {
                // The trimmed part's own bounds inside `inside`, so a slice gives it back.
                int offset = start + inside[start..i].IndexOf(part[0]);
                outParts[n++] = new ArgumentRange(offset, part.Length);
            }

            start = i + 1;
        }

        return n;
    }

    /// A number, or a percentage as its fraction of `full` (an alpha: of 1; a saturation: of 100).
    public static float? NumberOrPercent(ReadOnlySpan<char> t, float full)
    {
        if ((t.Length > 1) && (t[^1] == '%'))
        {
            float? v = CSSValues.ParseLength(t[..^1]);
            return v.HasValue ? (v.Value * full / 100.0f) : null;
        }

        return CSSValues.ParseLength(t);
    }

    /// hsl() to rgb (CSS Color 4's algorithm), hue in degrees, saturation and lightness 0 to 1.
    public static Color HslToRgb(float h, float s, float l, float a)
    {
        float hue = h - (360.0f * (int)(h / 360.0f));
        if (hue < 0.0f)
        {
            hue += 360.0f;
        }

        return new Color(HslChannel(0.0f, hue, s, l), HslChannel(8.0f, hue, s, l),
            HslChannel(4.0f, hue, s, l), a);
    }

    /// `name(...)` around the whole of `s`: true with what is between the parentheses.
    public static bool ColorFunction(ReadOnlySpan<char> s, ReadOnlySpan<char> name,
        out ReadOnlySpan<char> inside)
    {
        inside = default;
        if ((s.Length <= name.Length + 1) || !s[..name.Length].SequenceEqual(name)
            || (s[name.Length] != '(') || (s[^1] != ')'))
        {
            return false;
        }

        inside = s[(name.Length + 1)..^1];
        return true;
    }

    /// Up to four whitespace-separated parts of `s`, each read as a length; the count, or -1 when
    /// one does not read or there are more than four.
    ///
    /// The Beef passed a `delegate float?(StringView)` to choose between parsing and resolving;
    /// the choice arrives as `resolve` and the context instead, the two callers wanting exactly
    /// those two readings, and that spares an allocation and an indirection per part.
    ///
    /// AN EARLIER VERSION OF THIS COMMENT SAID that a delegate cannot take a span in C#, which is
    /// not so: a NAMED delegate type may, and TextRuns' TextMarkupColorResolver does. What cannot
    /// is a Func over a span, a ref struct being no valid generic argument. The shape here is a
    /// choice, then, and not a constraint.
    public static int ReadFour(ReadOnlySpan<char> s, ref PartArray parts, LengthContext ctx,
        float percentBase, bool resolve)
    {
        int count = 0;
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
                if (count == 4)
                {
                    // Too many.
                    return -1;
                }

                ReadOnlySpan<char> part = s[start..i];
                float? v = resolve
                    ? CSSValues.ResolveLength(part, ctx, percentBase)
                    : CSSValues.ParseLength(part);
                if (!v.HasValue)
                {
                    return -1;
                }

                parts[count++] = v.Value;
            }

            start = i + 1;
        }

        return count;
    }

    /// 1 to 4 values in CSS's side order (top, right, bottom, left) as a Thickness.
    public static Thickness SidesOf(PartArray parts, int count)
    {
        float top;
        float right;
        float bottom;
        float left;

        if (count == 1)
        {
            top = right = bottom = left = parts[0];
        }
        else if (count == 2)
        {
            top = bottom = parts[0];
            right = left = parts[1];
        }
        else if (count == 3)
        {
            top = parts[0];
            right = left = parts[1];
            bottom = parts[2];
        }
        else
        {
            top = parts[0];
            right = parts[1];
            bottom = parts[2];
            left = parts[3];
        }

        return new Thickness(left, top, right, bottom);
    }

    private static float HslChannel(float n, float h, float s, float l)
    {
        float k = n + (h / 30.0f);
        k -= 12.0f * (int)(k / 12.0f);
        float amount = s * System.Math.Min(l, 1.0f - l);
        return l - (amount * System.Math.Max(-1.0f,
            System.Math.Min(System.Math.Min(k - 3.0f, 9.0f - k), 1.0f)));
    }

    /// calc()'s grammar over a linear sum of units: + and - between terms, * and / by a plain
    /// number, parentheses and nested calc(). Each value is its terms and whether it is a plain
    /// number (what * and / need on one side).
    public struct CalcValue
    {
        public TermArray Terms;
        public float Number = 0.0f;
        public bool IsNumber = false;

        public CalcValue()
        {
        }
    }

    /// One colour argument's place in the text it came from.
    public readonly struct ArgumentRange
    {
        public ArgumentRange(int start, int length)
        {
            Start = start;
            Length = length;
        }

        public int Start { get; }

        public int Length { get; }
    }

    /// Four of them, which is as many as any colour function takes.
    [InlineArray(4)]
    public struct ArgumentRanges
    {
        private ArgumentRange m_element;

        /// The argument back out of the text it indexes.
        public readonly ReadOnlySpan<char> Slice(ReadOnlySpan<char> text, int index)
        {
            ArgumentRange range = this[index];
            return text.Slice(range.Start, range.Length);
        }
    }

    /// Four floats, for the shorthand readers.
    [InlineArray(4)]
    public struct PartArray
    {
        private float m_element;
    }

    /// A recursive descent reader over a calc() body.
    ///
    /// A ref struct, because it holds the span it reads. The Beef's was a mutable struct with
    /// `mut` methods, which is the same arrangement; here the span is what forces the kind.
    public ref struct CalcParser
    {
        private readonly ReadOnlySpan<char> m_text;
        private int m_at;

        public CalcParser(ReadOnlySpan<char> text)
        {
            m_text = text;
            m_at = 0;
        }

        public bool Parse(ref CalcValue outValue)
        {
            if (!Sum(ref outValue))
            {
                return false;
            }

            Skip();
            return m_at == m_text.Length;
        }

        private static void Scale(ref CalcValue v, float by)
        {
            v.Number *= by;
            for (int i = 0; i < LengthValue.LengthUnitCount; i++)
            {
                v.Terms[i] *= by;
            }
        }

        private void Skip()
        {
            while ((m_at < m_text.Length) && ((m_text[m_at] == ' ') || (m_text[m_at] == '\t')))
            {
                m_at++;
            }
        }

        private bool Sum(ref CalcValue outValue)
        {
            if (!Product(ref outValue))
            {
                return false;
            }

            while (true)
            {
                Skip();
                if ((m_at >= m_text.Length)
                    || ((m_text[m_at] != '+') && (m_text[m_at] != '-')))
                {
                    return true;
                }

                bool minus = m_text[m_at++] == '-';
                CalcValue rhs = default;
                if (!Product(ref rhs) || (rhs.IsNumber != outValue.IsNumber))
                {
                    // A number and a length do not add.
                    return false;
                }

                float sign = minus ? -1.0f : 1.0f;
                outValue.Number += sign * rhs.Number;
                for (int i = 0; i < LengthValue.LengthUnitCount; i++)
                {
                    outValue.Terms[i] += sign * rhs.Terms[i];
                }
            }
        }

        private bool Product(ref CalcValue outValue)
        {
            if (!Factor(ref outValue))
            {
                return false;
            }

            while (true)
            {
                Skip();
                if ((m_at >= m_text.Length)
                    || ((m_text[m_at] != '*') && (m_text[m_at] != '/')))
                {
                    return true;
                }

                bool divide = m_text[m_at++] == '/';
                CalcValue rhs = default;
                if (!Factor(ref rhs))
                {
                    return false;
                }

                if (divide)
                {
                    if (!rhs.IsNumber || (rhs.Number == 0.0f))
                    {
                        return false;
                    }

                    Scale(ref outValue, 1.0f / rhs.Number);
                }
                else if (rhs.IsNumber)
                {
                    Scale(ref outValue, rhs.Number);
                }
                else if (outValue.IsNumber)
                {
                    float by = outValue.Number;
                    outValue = rhs;
                    Scale(ref outValue, by);
                }
                else
                {
                    // A length times a length.
                    return false;
                }
            }
        }

        private bool Factor(ref CalcValue outValue)
        {
            Skip();
            if ((m_at < m_text.Length) && (m_text[m_at] == '('))
            {
                return Group(ref outValue);
            }

            if (m_text[m_at..].StartsWith("calc(", StringComparison.Ordinal))
            {
                m_at += 4;
                return Group(ref outValue);
            }

            int end = m_at;
            if ((end < m_text.Length) && ((m_text[end] == '+') || (m_text[end] == '-')))
            {
                end++;
            }

            while ((end < m_text.Length)
                && (ParseUtil.IsDigit(m_text[end]) || (m_text[end] == '.')))
            {
                end++;
            }

            float? number = CSSValues.ParseLength(m_text[m_at..end]);
            if (!number.HasValue)
            {
                return false;
            }

            int unitEnd = end;
            while ((unitEnd < m_text.Length)
                && (((m_text[unitEnd] >= 'a') && (m_text[unitEnd] <= 'z'))
                    || (m_text[unitEnd] == '%')))
            {
                unitEnd++;
            }

            ReadOnlySpan<char> unit = m_text[end..unitEnd];
            m_at = unitEnd;
            outValue = new CalcValue();

            if (unit.Length == 0)
            {
                outValue.IsNumber = true;
                outValue.Number = number.Value;
                return true;
            }

            for (int i = 0; i < LengthValue.LengthUnitCount; i++)
            {
                if (unit.SequenceEqual(CalcUnits[i]))
                {
                    outValue.Terms[i] = number.Value;
                    return true;
                }
            }

            return false;
        }

        private bool Group(ref CalcValue outValue)
        {
            // '('
            m_at++;
            if (!Sum(ref outValue))
            {
                return false;
            }

            Skip();
            if ((m_at >= m_text.Length) || (m_text[m_at] != ')'))
            {
                return false;
            }

            m_at++;
            return true;
        }
    }
}
