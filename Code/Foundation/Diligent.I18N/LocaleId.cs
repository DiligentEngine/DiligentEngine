using System;
using System.Text;

namespace Diligent.I18N;

/// Locale ids shaped as BCP 47 (`en`, `pt-BR`, `zh-Hans-CN`), with no database of locales: a
/// locale's parent, a normal form for comparing, and whether an id has the shape. Which way a
/// language is written and how it counts are the string tables' to say, never this code's.
public static class LocaleId
{
    /// The locale one subtag shorter (`pt-BR` to `pt`, `zh-Hans-CN` to `zh-Hans`); empty when
    /// there is none. Takes `-` or `_` between subtags.
    public static ReadOnlySpan<char> Parent(ReadOnlySpan<char> locale)
    {
        for (int i = locale.Length - 1; i >= 0; i--)
        {
            if ((locale[i] == '-') || (locale[i] == '_'))
            {
                return locale.Slice(0, i);
            }
        }

        return default;
    }

    /// The form two ids compare in: the language lowercased, subtags joined by `-`, the rest as
    /// written (`en_us` and `en-us` are both `en-us`; `EN-US` is `en-US`).
    ///
    /// Returned, where the Beef appended into a caller's String: a C# string is immutable, so
    /// handing one back is the same thing without the out parameter.
    public static string Normalize(ReadOnlySpan<char> locale)
    {
        StringBuilder text = new StringBuilder(locale.Length);
        bool inLanguage = true;
        foreach (char original in locale)
        {
            char c = original;
            if ((c == '_') || (c == '-'))
            {
                inLanguage = false;
                text.Append('-');
                continue;
            }

            if (inLanguage && (c >= 'A') && (c <= 'Z'))
            {
                c = (char)(c - 'A' + 'a');
            }

            text.Append(c);
        }

        return text.ToString();
    }

    /// Whether two ids name the same locale, by their normal forms and ignoring the case of the
    /// region and script subtags as well.
    public static bool Same(ReadOnlySpan<char> a, ReadOnlySpan<char> b)
    {
        if (a.Length != b.Length)
        {
            return false;
        }

        for (int i = 0; i < a.Length; i++)
        {
            if (Folded(a[i]) != Folded(b[i]))
            {
                return false;
            }
        }

        return true;
    }

    /// Whether `locale` has a locale's shape: a language of two or three letters, then a script of
    /// four letters, a region of two letters or three digits, or both in that order (`en`, `fil`,
    /// `pt-BR`, `zh-Hans`, `zh-Hans-CN`, `es-419`). The shape only: never whether it exists.
    public static bool IsShaped(ReadOnlySpan<char> locale)
    {
        Span<Range> parts = stackalloc Range[4];
        int count = 0;
        int start = 0;
        for (int i = 0; i <= locale.Length; i++)
        {
            if ((i == locale.Length) || (locale[i] == '-') || (locale[i] == '_'))
            {
                if (count == 4)
                {
                    return false;
                }

                parts[count++] = new Range(start, i);
                start = i + 1;
            }
        }

        ReadOnlySpan<char> language = locale[parts[0]];
        if ((language.Length < 2) || (language.Length > 3) || !AllLetters(language))
        {
            return false;
        }

        int at = 1;

        // A script.
        if ((at < count) && (locale[parts[at]].Length == 4) && AllLetters(locale[parts[at]]))
        {
            at++;
        }

        // A region.
        if ((at < count) && (((locale[parts[at]].Length == 2) && AllLetters(locale[parts[at]]))
            || ((locale[parts[at]].Length == 3) && AllDigits(locale[parts[at]]))))
        {
            at++;
        }

        return at == count;
    }

    private static char Folded(char c)
    {
        if (c == '_')
        {
            return '-';
        }

        if ((c >= 'A') && (c <= 'Z'))
        {
            return (char)(c - 'A' + 'a');
        }

        return c;
    }

    private static bool AllLetters(ReadOnlySpan<char> text)
    {
        foreach (char c in text)
        {
            if (!(((c >= 'a') && (c <= 'z')) || ((c >= 'A') && (c <= 'Z'))))
            {
                return false;
            }
        }

        return true;
    }

    private static bool AllDigits(ReadOnlySpan<char> text)
    {
        foreach (char c in text)
        {
            if ((c < '0') || (c > '9'))
            {
                return false;
            }
        }

        return true;
    }
}
