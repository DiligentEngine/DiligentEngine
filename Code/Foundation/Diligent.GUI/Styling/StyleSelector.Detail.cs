using System;
using System.Collections.Generic;
using System.Text;

namespace Diligent.GUI;

// The specificity buckets, the pseudo-class names, and the parsing and reading of a compound's
// parts.
//
// SPECIFICITY IS PACKED INTO ONE NUMBER rather than compared as a tuple. The buckets are far
// enough apart that an id always outranks any number of classes and a class any number of tags,
// so the usual lexicographic comparison falls out of a single integer compare.
//
// AN `an+b` INTEGER IS BOUNDED WHILE IT PARSES. The guard is not about correctness of the result
// but about the input: a sheet is untrusted, and the check stops one more digit from overflowing
// rather than letting it wrap into a small number that would then match.
//
// `n` IS FOUND BY THE LAST OCCURRENCE, which is what makes `-n+3` parse: the text before the `n`
// is the step and the text after is the offset, and an empty or bare-sign step means one.
//
// AN ATTRIBUTE IS READ FROM THREE PLACES: `id` and `class` are the widget's own, and any other
// name is a reflected property found by its CSS name. So `[checked]` and `[placeholder^=Search]`
// work on any widget that declares those properties, with nothing here knowing about them.
//
// A LANGUAGE RANGE MATCHES A PREFIX AT A DASH BOUNDARY, so `:lang(pt)` matches `pt` and `pt-BR`
// but not `ptx`. Underscores read as dashes and case is ignored, since a host may report either
// spelling.
//
// POSITION AMONG SIBLINGS COUNTS WIDGETS, NOT CHILDREN. A non-widget node in the middle of a
// parent's children does not take a position, which is what keeps `:nth-child` counting what a
// sheet's author can see.

internal static partial class StyleSelectorDetail
{
    // CSS specificity buckets, packed: id > class > tag lexicographically. See the file comment.
    public const long SpecificityId = 1048576;
    public const long SpecificityClass = 1024;
    public const long SpecificityTag = 1;

    public static readonly (string Name, uint Flag)[] PseudoNames =
    [
        ("hover", Pseudo.Hover),
        ("focus", Pseudo.Focus),
        ("focus-visible", Pseudo.FocusVisible),
        ("focus-within", Pseudo.FocusWithin),
        ("active", Pseudo.Active),
        ("disabled", Pseudo.Disabled),
        ("enabled", Pseudo.Enabled),
        ("checked", Pseudo.Checked),
        ("indeterminate", Pseudo.Indeterminate),
        ("read-only", Pseudo.ReadOnly),
        ("read-write", Pseudo.ReadWrite),
        ("placeholder-shown", Pseudo.PlaceholderShown),
        ("selected", Pseudo.Selected),
        ("drop-target", Pseudo.DropTarget),
        ("drag-source", Pseudo.DragSource),
        ("leaving", Pseudo.Leaving),
        ("entering", Pseudo.Entering),
        ("empty", Pseudo.Empty),
        ("root", Pseudo.Root),
        ("first-child", Pseudo.FirstChild),
        ("last-child", Pseudo.LastChild),
        ("only-child", Pseudo.OnlyChild),
        ("first-of-type", Pseudo.FirstOfType),
        ("last-of-type", Pseudo.LastOfType),
    ];

    /// `an+b`, `odd`, `even`, `n`, `-n+3`, `5`. See the file comment.
    public static NthPattern? ParseNth(ReadOnlySpan<char> text)
    {
        StringBuilder compact = new StringBuilder();
        for (int i = 0; i < text.Length; i++)
        {
            if (!ParseUtil.IsWhiteSpace(text[i]))
            {
                compact.Append(text[i]);
            }
        }

        string t = compact.ToString();
        if (string.Equals(t, "odd", StringComparison.Ordinal))
        {
            return new NthPattern(2, 1);
        }

        if (string.Equals(t, "even", StringComparison.Ordinal))
        {
            return new NthPattern(2, 0);
        }

        // The LAST `n`. See the file comment.
        int nAt = -1;
        for (int i = 0; i < t.Length; i++)
        {
            if ((t[i] == 'n') || (t[i] == 'N'))
            {
                nAt = i;
            }
        }

        NthPattern result = new NthPattern();
        if (nAt < 0)
        {
            result.A = 0;
            if (!Integer(t, out int only))
            {
                return null;
            }

            result.B = only;
            return result;
        }

        ReadOnlySpan<char> a = t.AsSpan(0, nAt);
        ReadOnlySpan<char> b = t.AsSpan(nAt + 1);

        if ((a.Length == 0) || a.Equals("+", StringComparison.Ordinal))
        {
            result.A = 1;
        }
        else if (a.Equals("-", StringComparison.Ordinal))
        {
            result.A = -1;
        }
        else if (Integer(a, out int step))
        {
            result.A = step;
        }
        else
        {
            return null;
        }

        result.B = 0;
        if (b.Length != 0)
        {
            if (!Integer(b, out int offset))
            {
                return null;
            }

            result.B = offset;
        }

        return result;
    }

    public static AttributeTest ParseAttribute(ReadOnlySpan<char> inner)
    {
        AttributeTest test = new AttributeTest();
        int i = 0;
        while ((i < inner.Length) && ParseUtil.IsWhiteSpace(inner[i]))
        {
            i++;
        }

        int nameStart = i;
        while ((i < inner.Length) && ParseUtil.IsIdentChar(inner[i]))
        {
            i++;
        }

        test.Name = inner[nameStart..i].ToString();
        while ((i < inner.Length) && ParseUtil.IsWhiteSpace(inner[i]))
        {
            i++;
        }

        if (i >= inner.Length)
        {
            return test;
        }

        char c = inner[i];
        if (c == '=')
        {
            test.Operation = AttributeTest.Op.Equals;
            i++;
        }
        else if ((i + 1 < inner.Length) && (inner[i + 1] == '='))
        {
            test.Operation = c switch
            {
                '^' => AttributeTest.Op.Prefix,
                '$' => AttributeTest.Op.Suffix,
                '*' => AttributeTest.Op.Contains,
                '~' => AttributeTest.Op.Word,
                _ => AttributeTest.Op.Dash,
            };
            i += 2;
        }

        ReadOnlySpan<char> value = ParseUtil.Trim(inner[i..]);
        if ((value.Length >= 2) && ((value[0] == '"') || (value[0] == '\''))
            && (value[^1] == value[0]))
        {
            value = value[1..^1];
        }

        test.Value = value.ToString();
        return test;
    }

    /// The text of a widget's attribute; false when it has no such attribute. See the file
    /// comment on the three places.
    public static bool AttributeText(UIWidget element, ReadOnlySpan<char> name,
        StringBuilder outText)
    {
        if (name.Equals("id", StringComparison.Ordinal))
        {
            if (element.Id.Length == 0)
            {
                return false;
            }

            outText.Append(element.Id);
            return true;
        }

        if (name.Equals("class", StringComparison.Ordinal))
        {
            int start = outText.Length;
            foreach (string c in element.Classes)
            {
                if (outText.Length != start)
                {
                    outText.Append(' ');
                }

                outText.Append(c);
            }

            return outText.Length != start;
        }

        GuiPropertyInfo? property = element.GuiType.FindCss(name);
        if (property == null)
        {
            return false;
        }

        object? value = property.Get(element);
        if (value == null)
        {
            return false;
        }

        outText.Append(GuiValue.Format(value));
        return true;
    }

    public static bool AttributeMatches(AttributeTest test, UIWidget element)
    {
        StringBuilder text = new StringBuilder();
        if (!AttributeText(element, test.Name, text))
        {
            return false;
        }

        string v = text.ToString();
        string want = test.Value;

        switch (test.Operation)
        {
            case AttributeTest.Op.Exists:
                return true;

            case AttributeTest.Op.Equals:
                return string.Equals(v, want, StringComparison.Ordinal);

            case AttributeTest.Op.Prefix:
                return (want.Length != 0) && v.StartsWith(want, StringComparison.Ordinal);

            case AttributeTest.Op.Suffix:
                return (want.Length != 0) && v.EndsWith(want, StringComparison.Ordinal);

            case AttributeTest.Op.Contains:
                return (want.Length != 0) && v.Contains(want, StringComparison.Ordinal);

            case AttributeTest.Op.Word:
            {
                List<Range> words = [];
                ParseUtil.SplitTopLevel(v, ' ', words);
                foreach (Range w in words)
                {
                    if (v.AsSpan()[w].Equals(want, StringComparison.Ordinal))
                    {
                        return true;
                    }
                }

                return false;
            }

            case AttributeTest.Op.Dash:
                return string.Equals(v, want, StringComparison.Ordinal)
                    || ((v.Length > want.Length) && v.StartsWith(want, StringComparison.Ordinal)
                        && (v[want.Length] == '-'));

            default:
                return false;
        }
    }

    /// Whether `language` falls under one of `ranges`. See the file comment.
    public static bool LanguageMatches(ReadOnlySpan<char> language, List<string> ranges)
    {
        foreach (string range in ranges)
        {
            if (range.Length > language.Length)
            {
                continue;
            }

            bool same = true;
            for (int i = 0; same && (i < range.Length); i++)
            {
                same = Lower(range[i]) == Lower(language[i]);
            }

            if (same && ((range.Length == language.Length)
                || (language[range.Length] == '-') || (language[range.Length] == '_')))
            {
                return true;
            }
        }

        return false;

        static char Lower(char c) =>
            (c == '_') ? '-'
            : (((c >= 'A') && (c <= 'Z')) ? (char)(c - 'A' + 'a') : c);
    }

    /// The 1-based position of `element` among its parent's widgets, of its tag when `ofType`,
    /// from the start or the end. See the file comment.
    public static int PositionAmongSiblings(UIWidget element, bool ofType, bool fromEnd)
    {
        if (!ofType)
        {
            element.PositionAmongWidgets(out int at, out int total);
            return fromEnd ? total - at + 1 : at;
        }

        Node? parent = element.Parent;
        if (parent == null)
        {
            return 1;
        }

        int position = 0;
        int count = parent.ChildCount;
        for (int k = 0; k < count; k++)
        {
            int i = fromEnd ? count - 1 - k : k;
            if ((parent.GetChildAt(i) is not UIWidget w)
                || (ofType && !string.Equals(w.Tag, element.Tag, StringComparison.Ordinal)))
            {
                continue;
            }

            position++;
            if (w == element)
            {
                return position;
            }
        }

        return position;
    }

    /// A bounded integer. See the file comment on the guard.
    private static bool Integer(ReadOnlySpan<char> s, out int outValue)
    {
        outValue = 0;
        if (s.Length == 0)
        {
            return false;
        }

        int k = 0;
        bool negative = false;
        if ((s[0] == '+') || (s[0] == '-'))
        {
            negative = s[0] == '-';
            k++;
        }

        if (k == s.Length)
        {
            return false;
        }

        int v = 0;
        for (; k < s.Length; k++)
        {
            if ((s[k] < '0') || (s[k] > '9'))
            {
                return false;
            }

            // Past any sibling count; one more digit would overflow.
            if (v > 100000000)
            {
                return false;
            }

            v = (v * 10) + (s[k] - '0');
        }

        outValue = negative ? -v : v;
        return true;
    }
}
