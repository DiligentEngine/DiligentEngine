using System;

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
}
