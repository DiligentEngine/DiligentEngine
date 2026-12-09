using System;
using System.Collections.Generic;

namespace Diligent.GUI;

/// CSS identifier scanning for the styling parsers: the CSS identifier grammar ([A-Za-z0-9_-],
/// which includes '-' for kebab-case names), CSS-flavoured rather than generic. Also the ASCII
/// classification and trimming the value parsers share: CSS's whitespace is ASCII's six, wider
/// than char.IsWhiteSpace would give here (which would also accept Unicode space separators).
internal static class ParseUtil
{
    /// Space, tab, line feed, carriage return, form feed or vertical tab.
    public static bool IsWhiteSpace(char c) =>
        (c == ' ') || (c == '\t') || (c == '\n') || (c == '\r') || (c == '\f') || (c == '\v');

    public static bool IsDigit(char c) => (c >= '0') && (c <= '9');

    /// A hex digit's value (0 to 15), or -1 when `c` is none.
    public static int HexValue(char c)
    {
        if ((c >= '0') && (c <= '9'))
        {
            return c - '0';
        }

        if ((c >= 'a') && (c <= 'f'))
        {
            return c - 'a' + 10;
        }

        if ((c >= 'A') && (c <= 'F'))
        {
            return c - 'A' + 10;
        }

        return -1;
    }

    /// `s` without its leading and trailing whitespace.
    ///
    /// A span where the Beef took and returned a `StringView`, which is the same thing: a
    /// pointer and a length over the caller's characters, copying nothing.
    public static ReadOnlySpan<char> Trim(ReadOnlySpan<char> s)
    {
        int begin = 0;
        int end = s.Length;
        while ((begin < end) && IsWhiteSpace(s[begin]))
        {
            begin++;
        }

        while ((end > begin) && IsWhiteSpace(s[end - 1]))
        {
            end--;
        }

        return s[begin..end];
    }

    /// A CSS identifier character: letters, digits, '-' (kebab-case) and '_'.
    public static bool IsIdentChar(char c) =>
        ((c >= 'a') && (c <= 'z')) || ((c >= 'A') && (c <= 'Z'))
        || ((c >= '0') && (c <= '9')) || (c == '-') || (c == '_');

    /// Reads an identifier starting at `i`, advancing `i` past it.
    public static ReadOnlySpan<char> ReadIdent(ReadOnlySpan<char> s, ref int i)
    {
        int start = i;
        while ((i < s.Length) && IsIdentChar(s[i]))
        {
            i++;
        }

        return s[start..i];
    }

    // SPLITTING. These two are the Beef's SplitTopLevel and SplitFunction, free functions in a
    // `static {}` block in StyleValue.bf. They are here because they depend on nothing but the
    // trimming above, and StyleValue is inside the module's cycle: Easing and Motion both parse
    // through them and would otherwise have to wait for it. Same move, and the same reason, as
    // the three helpers GuiValue took out of DataModel.
    //
    // RANGES rather than the Beef's List<StringView> and out StringViews, for the reason
    // CSSValues gives about its own argument list: a span cannot be the element of a generic
    // collection, and one handed back through `out` could outlive what it points at. What comes
    // back is WHERE each part is in `value`, and the caller slices it.

    /// The parts of `value` separated by `separator` at the top level, meaning outside
    /// parentheses and quotes, each trimmed, with empty parts dropped, appended to `outParts`. A
    /// space separator splits at any run of whitespace.
    public static void SplitTopLevel(ReadOnlySpan<char> value, char separator,
        List<Range> outParts)
    {
        ArgumentNullException.ThrowIfNull(outParts);

        int depth = 0;
        char quote = '\0';
        int start = 0;
        for (int i = 0; i <= value.Length; i++)
        {
            bool end = i == value.Length;
            char c = end ? '\0' : value[i];

            if (!end && (quote != '\0'))
            {
                if (c == quote)
                {
                    quote = '\0';
                }

                continue;
            }

            if (!end && ((c == '"') || (c == '\'')))
            {
                quote = c;
                continue;
            }

            if (!end && (c == '('))
            {
                depth++;
                continue;
            }

            if (!end && (c == ')'))
            {
                depth--;
                continue;
            }

            bool isSeparator = (separator == ' ') ? IsWhiteSpace(c) : (c == separator);
            if (end || ((depth == 0) && isSeparator))
            {
                Range part = Trimmed(value, start, i);
                if (part.End.Value > part.Start.Value)
                {
                    outParts.Add(part);
                }

                start = i + 1;
            }
        }
    }

    /// `name(arguments)`: true, with where the name is in `value` and where what stands between
    /// the parentheses is.
    public static bool SplitFunction(ReadOnlySpan<char> value, out Range name,
        out Range arguments)
    {
        name = default;
        arguments = default;

        Range whole = Trimmed(value, 0, value.Length);
        int lo = whole.Start.Value;
        int hi = whole.End.Value;

        int open = lo;
        while ((open < hi) && (value[open] != '('))
        {
            open++;
        }

        if ((open == lo) || (open >= hi) || (value[hi - 1] != ')'))
        {
            return false;
        }

        name = Trimmed(value, lo, open);
        arguments = Trimmed(value, open + 1, hi - 1);
        return true;
    }

    /// Where `s[start..end]` is once its surrounding whitespace is off, as a range into `s`.
    private static Range Trimmed(ReadOnlySpan<char> s, int start, int end)
    {
        while ((start < end) && IsWhiteSpace(s[start]))
        {
            start++;
        }

        while ((end > start) && IsWhiteSpace(s[end - 1]))
        {
            end--;
        }

        return start..end;
    }
}
