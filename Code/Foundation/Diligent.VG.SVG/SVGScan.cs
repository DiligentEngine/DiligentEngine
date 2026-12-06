using System;
using System.Globalization;

namespace Diligent.VG.SVG;

/// The character level scanning every SVG parser here shares.
///
/// Hand written rather than routed through a general parser, because SVG's attribute grammars are
/// small, positional, and each slightly different: a path's numbers may be separated by nothing at
/// all, and a transform's may not.
public static class SVGScan
{
    public static bool IsDigit(char c) => (c >= '0') && (c <= '9');

    /// A character that could START a number. Used to decide whether an optional argument is
    /// present.
    public static bool IsDigitOrSign(char c)
        => IsDigit(c) || (c == '-') || (c == '+') || (c == '.');

    public static char ToLower(char c)
        => ((c >= 'A') && (c <= 'Z')) ? (char)(c - 'A' + 'a') : c;

    public static bool EqualsIgnoreCase(ReadOnlySpan<char> a, ReadOnlySpan<char> b)
    {
        if (a.Length != b.Length)
        {
            return false;
        }

        for (int i = 0; i < a.Length; i++)
        {
            if (ToLower(a[i]) != ToLower(b[i]))
            {
                return false;
            }
        }

        return true;
    }

    public static bool IsWhitespace(char c)
        => (c == ' ') || (c == '\t') || (c == '\n') || (c == '\r');

    public static void SkipWhitespace(ReadOnlySpan<char> s, ref int pos)
    {
        while ((pos < s.Length) && IsWhitespace(s[pos]))
        {
            pos++;
        }
    }

    /// Whitespace, then at most ONE comma, then whitespace. A second comma is a separator with
    /// nothing between it, which the grammar does not allow.
    public static void SkipComma(ReadOnlySpan<char> s, ref int pos)
    {
        SkipWhitespace(s, ref pos);
        if ((pos < s.Length) && (s[pos] == ','))
        {
            pos++;
        }

        SkipWhitespace(s, ref pos);
    }

    /// Path data allows a run of either, in any order.
    public static void SkipWhitespaceAndCommas(ReadOnlySpan<char> s, ref int pos)
    {
        while ((pos < s.Length) && (IsWhitespace(s[pos]) || (s[pos] == ',')))
        {
            pos++;
        }
    }

    public static bool StartsWith(ReadOnlySpan<char> s, int pos, ReadOnlySpan<char> prefix)
    {
        if ((pos < 0) || ((pos + prefix.Length) > s.Length))
        {
            return false;
        }

        return s.Slice(pos, prefix.Length).SequenceEqual(prefix);
    }

    public static ReadOnlySpan<char> Trim(ReadOnlySpan<char> text)
    {
        ReadOnlySpan<char> s = text;
        while (!s.IsEmpty && ((s[0] == ' ') || (s[0] == '\t')))
        {
            s = s.Slice(1);
        }

        while (!s.IsEmpty && ((s[s.Length - 1] == ' ') || (s[s.Length - 1] == '\t')))
        {
            s = s.Slice(0, s.Length - 1);
        }

        return s;
    }

    /// Scans one number and advances past it.
    ///
    /// The SCAN is hand written and the conversion delegated, so a leading dot, an exponent, and a
    /// sign are all recognised as part of one token rather than ending it.
    public static bool ScanNumber(ReadOnlySpan<char> s, ref int pos, out float value)
    {
        value = 0.0f;
        if (pos >= s.Length)
        {
            return false;
        }

        int start = pos;
        if ((s[pos] == '-') || (s[pos] == '+'))
        {
            pos++;
        }

        while ((pos < s.Length) && IsDigit(s[pos]))
        {
            pos++;
        }

        if ((pos < s.Length) && (s[pos] == '.'))
        {
            pos++;
            while ((pos < s.Length) && IsDigit(s[pos]))
            {
                pos++;
            }
        }

        if ((pos < s.Length) && ((s[pos] == 'e') || (s[pos] == 'E')))
        {
            pos++;
            if ((pos < s.Length) && ((s[pos] == '-') || (s[pos] == '+')))
            {
                pos++;
            }

            while ((pos < s.Length) && IsDigit(s[pos]))
            {
                pos++;
            }
        }

        if (pos == start)
        {
            return false;
        }

        // Past what a float holds ("1e999" reads as infinity, and an infinite coordinate or scale
        // turns the geometry built from it into NaNs): refused, as no number.
        if (float.TryParse(s.Slice(start, pos - start), NumberStyles.Float,
            CultureInfo.InvariantCulture, out float parsed))
        {
            if (!float.IsFinite(parsed))
            {
                return false;
            }

            value = parsed;
            return true;
        }

        return false;
    }
}
