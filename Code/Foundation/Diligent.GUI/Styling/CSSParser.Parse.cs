using System;
using System.Collections.Generic;
using System.Text;

namespace Diligent.GUI;

// Turning `.css` text into a StyleSheet: comments, selector lists, declaration blocks, `@media`,
// `@keyframes`, `@font-face`, `@spritesheet` and `@import`.
//
// IT IS BEST EFFORT AND SAYS WHAT IT SKIPS. A malformed piece is passed over rather than failing
// the sheet, because one bad rule should not cost a screen its styling; given a diagnostics list,
// every skip is recorded with its line so a cook can report it. What is skipped: an at-rule it
// does not read, a declaration with no colon, text with no rule block, a rule not closed, and a
// selector that can match nothing.
//
// A STRAY `}` IS CONSUMED AND THE RULES AFTER IT ARE STILL READ. The alternative is to stop at the
// first unbalanced brace, which would silently drop the rest of the file.
//
// A SELECTOR THAT MATCHES NOTHING IS STILL ADDED, and only reported. It is a typo rather than a
// syntax error, and dropping it would make the inspector unable to show the author the rule they
// wrote.
//
// NESTED `@media` REPLACES THE OUTER ONE rather than combining with it, which the Beef marks as a
// first version; the nesting is capped because each level is a recursive call.
//
// A KEYFRAME OFFSET IS ALWAYS READ AS A PERCENTAGE. `from` and `to` are handled by name, and
// everything else is divided by a hundred whether it carried a `%` or not, so `50` and `50%` mean
// the same stop.
//
// COMMA-SEPARATED KEYFRAME OFFSETS SHARE A BLOCK, so `0%, 100% { ... }` parses the same
// declarations once per stop; the stops hold their own copies.
//
// A SPRITESHEET WITHOUT A SOURCE IS DROPPED, and a font face without both a family and a source,
// since neither can be resolved to anything later.
//
// PARTS TRAVEL AS RANGES into Source.Whole, so every index here is absolute. See CSSParser.Scan.

public static partial class CSSParser
{
    /// Each `@media` level is a recursive call; deeper blocks are skipped with a warning.
    private const int MaxMediaNesting = 16;

    /// Parses CSS source into `outSheet`, after any rules it has.
    public static void Parse(ReadOnlySpan<char> css, StyleSheet outSheet) =>
        Parse(css, default, null, outSheet);

    /// Parses CSS source into `outSheet`, naming it `name`: where its rules came from, which each
    /// rule keeps with its line and selector, for the inspector.
    public static void Parse(ReadOnlySpan<char> css, ReadOnlySpan<char> name,
        StyleSheet outSheet) =>
        Parse(css, name, null, outSheet);

    /// As Parse; given `diagnostics`, what it skips is said there.
    public static void Parse(ReadOnlySpan<char> css, ReadOnlySpan<char> name,
        List<GuiDiagnostic>? diagnostics, StyleSheet outSheet)
    {
        ArgumentNullException.ThrowIfNull(outSheet);

        StringBuilder cleaned = new StringBuilder();
        CSSParserDetail.StripComments(css, cleaned);

        outSheet.Name = name.ToString();

        Source source = new Source
        {
            Whole = cleaned.ToString(),
            Diagnostics = diagnostics,
        };

        source.LineStarts.Add(0);
        for (int i = 0; i < source.Whole.Length; i++)
        {
            if (source.Whole[i] == '\n')
            {
                source.LineStarts.Add(i + 1);
            }
        }

        ParseBlock(outSheet, source, 0..source.Whole.Length, new MediaQuery());
    }

    /// A run of rules, and nested `@media` blocks, attaching `media` to each rule.
    private static void ParseBlock(StyleSheet sheet, Source source, Range src, MediaQuery media,
        int mediaDepth = 0)
    {
        string whole = source.Whole;
        (int from, int length) = src.GetOffsetAndLength(whole.Length);
        int n = from + length;
        int i = from;

        while (i < n)
        {
            while ((i < n) && ParseUtil.IsWhiteSpace(whole[i]))
            {
                i++;
            }

            if (i >= n)
            {
                break;
            }

            if (whole[i] == '@')
            {
                if (!AtRule(sheet, source, whole, n, ref i, mediaDepth))
                {
                    break;
                }

                continue;
            }

            // A normal rule: its selector list up to the brace.
            int selStart = i;
            i = ScanWithin(whole, i, n, "{}");
            if ((i >= n) || (whole[i] != '{'))
            {
                string stray = ParseUtil.Trim(whole.AsSpan(selStart, i - selStart)).ToString();
                source.Skipped(selStart..i, $"text with no rule block: {stray}");
                if (i >= n)
                {
                    break;
                }

                // A stray brace: skipped with what came before it. See the file comment.
                i++;
                continue;
            }

            Range selectorList = selStart..i;
            i++;

            int blockStart = i;
            i = ScanWithin(whole, i, n, "}");
            Range block = blockStart..i;
            if (i < n)
            {
                i++;
            }
            else
            {
                string text = ParseUtil.Trim(whole.AsSpan()[selectorList]).ToString();
                source.Skipped(selectorList, $"the rule for {text} is not closed");
            }

            EmitRules(source, sheet, source.LineOf(selectorList), selectorList, block, media);
        }
    }

    /// One at-rule, from its `@`. False when the source ran out mid-rule.
    private static bool AtRule(StyleSheet sheet, Source source, string whole, int n, ref int i,
        int mediaDepth)
    {
        int atStart = i;
        i = ScanWithin(whole, i, n, "{;");
        Range preludeRange = atStart..i;
        ReadOnlySpan<char> prelude = ParseUtil.Trim(whole.AsSpan()[preludeRange]);

        if ((i < n) && (whole[i] == ';'))
        {
            i++;

            // `@import url(path)` or a quoted path; other at-statements are skipped.
            bool read = false;
            if ((prelude.Length > 7) && prelude[..7].Equals("@import", StringComparison.Ordinal))
            {
                ReadOnlySpan<char> path = ImportPath(prelude[7..]);
                if (path.Length != 0)
                {
                    sheet.AddImport(path);
                    read = true;
                }
            }

            if (!read)
            {
                source.Skipped(preludeRange,
                    $"an at-rule it does not read: {prelude.ToString()}");
            }

            return true;
        }

        if (i >= n)
        {
            return false;
        }

        // Its brace-matched block.
        i++;
        int atBlockStart = i;
        int depth = 1;
        while ((i < n) && (depth > 0))
        {
            int past = CSSParserDetail.SkipQuoted(whole.AsSpan(0, n), i);
            if (past != i)
            {
                i = past;
                continue;
            }

            if (whole[i] == '{')
            {
                depth++;
            }
            else if (whole[i] == '}')
            {
                depth--;
                if (depth == 0)
                {
                    break;
                }
            }

            i++;
        }

        Range inner = atBlockStart..i;
        if (i < n)
        {
            i++;
        }

        if (IsMedia(prelude) && (mediaDepth >= MaxMediaNesting))
        {
            source.Skipped(preludeRange, $"@media nested more than {MaxMediaNesting} deep");
        }
        else if (IsMedia(prelude))
        {
            ReadOnlySpan<char> condition = ParseUtil.Trim(prelude[6..]);

            // The inner media replaces the outer. See the file comment.
            ParseBlock(sheet, source, inner, new MediaQuery(condition), mediaDepth + 1);
        }
        else if (IsKeyframes(prelude))
        {
            ParseKeyframes(source, sheet, ParseUtil.Trim(prelude[10..]), inner);
        }
        else if (prelude.Equals("@font-face", StringComparison.Ordinal))
        {
            ParseFontFace(source, sheet, inner);
        }
        else if ((prelude.Length > 13)
            && prelude[..13].Equals("@spritesheet ", StringComparison.Ordinal))
        {
            ParseSpritesheet(source, sheet, ParseUtil.Trim(prelude[13..]), inner);
        }
        else
        {
            source.Skipped(preludeRange,
                $"an at-rule it does not read: {prelude.ToString()}");
        }

        return true;
    }

    private static bool IsMedia(ReadOnlySpan<char> prelude) =>
        (prelude.Length >= 6) && prelude[..6].Equals("@media", StringComparison.Ordinal);

    private static bool IsKeyframes(ReadOnlySpan<char> prelude) =>
        (prelude.Length >= 10) && prelude[..10].Equals("@keyframes", StringComparison.Ordinal);

    /// ScanTo over a window of the whole text, returning an absolute index.
    private static int ScanWithin(string whole, int i, int n, ReadOnlySpan<char> stops) =>
        CSSParserDetail.ScanTo(whole.AsSpan(0, n), i, stops);

    /// An @import's path: its url() or its quoted string. A media list after it is ignored.
    private static ReadOnlySpan<char> ImportPath(ReadOnlySpan<char> rest)
    {
        ReadOnlySpan<char> s = ParseUtil.Trim(rest);
        if ((s.Length > 5) && s[..4].Equals("url(", StringComparison.Ordinal))
        {
            int close = 4;
            while ((close < s.Length) && (s[close] != ')'))
            {
                close++;
            }

            s = ParseUtil.Trim(s[4..close]);
        }
        else if ((s.Length != 0) && ((s[0] == '"') || (s[0] == '\'')))
        {
            int close = 1;
            while ((close < s.Length) && (s[close] != s[0]))
            {
                close++;
            }

            return s[1..close];
        }

        if ((s.Length >= 2) && ((s[0] == '"') || (s[0] == '\'')) && (s[^1] == s[0]))
        {
            s = s[1..^1];
        }

        return s;
    }

    /// An @spritesheet's block: a src, and a `name: x y width height` per sprite, in the image's
    /// pixels. One without a source is dropped.
    private static void ParseSpritesheet(Source source, StyleSheet sheet,
        ReadOnlySpan<char> name, Range block)
    {
        Spritesheet output = new Spritesheet { Name = name.ToString() };

        List<StyleProperty> declarations = [];
        ParseDeclList(source, block, declarations);

        // One buffer for the whole block, cleared per sprite: a stackalloc inside the loop would
        // grow the frame once per declaration.
        Span<float> v = stackalloc float[4];

        foreach (StyleProperty p in declarations)
        {
            ReadOnlySpan<char> value = ParseUtil.Trim(p.Value);
            if (string.Equals(p.Name, "src", StringComparison.Ordinal))
            {
                output.Source = Unwrap(value).ToString();
                continue;
            }

            v.Clear();
            int count = 0;
            int start = 0;
            for (int i = 0; (i <= value.Length) && (count < 4); i++)
            {
                if ((i == value.Length) || (value[i] == ' '))
                {
                    ReadOnlySpan<char> token = value[start..i];
                    if ((token.Length > 2)
                        && token[^2..].Equals("px", StringComparison.Ordinal))
                    {
                        token = token[..^2];
                    }

                    float? number = CSSValues.ParseLength(token);
                    if ((token.Length != 0) && number.HasValue)
                    {
                        v[count++] = number.Value;
                    }

                    start = i + 1;
                }
            }

            if (count == 4)
            {
                output.Sprites.Add(new Sprite(p.Name, v[0], v[1], v[2], v[3]));
            }
        }

        if (output.Source.Length != 0)
        {
            sheet.AddSpritesheet(output);
        }
    }

    /// A url() and any quotes taken off.
    private static ReadOnlySpan<char> Unwrap(ReadOnlySpan<char> value)
    {
        ReadOnlySpan<char> s = value;
        if ((s.Length > 5) && s[..4].Equals("url(", StringComparison.Ordinal)
            && (s[^1] == ')'))
        {
            s = ParseUtil.Trim(s[4..^1]);
        }

        if ((s.Length >= 2) && ((s[0] == '"') || (s[0] == '\'')) && (s[^1] == s[0]))
        {
            s = s[1..^1];
        }

        return s;
    }

    /// An @font-face's block. One without both a family and a source is dropped.
    private static void ParseFontFace(Source source, StyleSheet sheet, Range block)
    {
        FontFaceRule face = new FontFaceRule();

        List<StyleProperty> declarations = [];
        ParseDeclList(source, block, declarations);

        foreach (StyleProperty p in declarations)
        {
            ReadOnlySpan<char> value = ParseUtil.Trim(p.Value);
            if (string.Equals(p.Name, "font-family", StringComparison.Ordinal))
            {
                ReadOnlySpan<char> family = value;
                if ((family.Length >= 2) && ((family[0] == '"') || (family[0] == '\''))
                    && (family[^1] == family[0]))
                {
                    family = ParseUtil.Trim(family[1..^1]);
                }

                face.Family = family.ToString();
            }
            else if (string.Equals(p.Name, "src", StringComparison.Ordinal))
            {
                // The first source of a list.
                int end = 0;
                while ((end < value.Length) && (value[end] != ')') && (value[end] != ','))
                {
                    end++;
                }

                int stop = ((end < value.Length) && (value[end] == ')')) ? end + 1 : end;
                face.Source = Unwrap(ParseUtil.Trim(value[..stop])).ToString();
            }
            else if (string.Equals(p.Name, "font-weight", StringComparison.Ordinal))
            {
                if (value.Equals("bold", StringComparison.Ordinal))
                {
                    face.Weight = 700;
                }
                else
                {
                    double? w = TextRunsDetail.ParseFloat(value);
                    if (w.HasValue && (w.Value >= 1.0) && (w.Value <= 1000.0))
                    {
                        face.Weight = (ushort)w.Value;
                    }
                }
            }
            else if (string.Equals(p.Name, "font-style", StringComparison.Ordinal))
            {
                face.Italic = value.Equals("italic", StringComparison.Ordinal)
                    || value.StartsWith("oblique", StringComparison.Ordinal);
            }
        }

        if ((face.Family.Length != 0) && (face.Source.Length != 0))
        {
            sheet.AddFontFace(face);
        }
    }

    /// The inner of an @keyframes: a run of `offset-list { declarations }` stops. See the file
    /// comment on shared blocks.
    private static void ParseKeyframes(Source source, StyleSheet sheet, ReadOnlySpan<char> name,
        Range inner)
    {
        Keyframes keyframes = new Keyframes { Name = name.ToString() };

        string whole = source.Whole;
        (int from, int length) = inner.GetOffsetAndLength(whole.Length);
        int n = from + length;
        int i = from;

        while (i < n)
        {
            while ((i < n) && ParseUtil.IsWhiteSpace(whole[i]))
            {
                i++;
            }

            if (i >= n)
            {
                break;
            }

            int selStart = i;
            i = ScanWithin(whole, i, n, "{");
            if (i >= n)
            {
                break;
            }

            ReadOnlySpan<char> offsetList = whole.AsSpan(selStart, i - selStart);
            i++;

            int blockStart = i;
            i = ScanWithin(whole, i, n, "}");
            Range block = blockStart..i;
            if (i < n)
            {
                i++;
            }

            // A stop per comma-separated offset, sharing the declarations.
            int s = 0;
            int on = offsetList.Length;
            for (int k = 0; k <= on; k++)
            {
                if ((k == on) || (offsetList[k] == ','))
                {
                    ReadOnlySpan<char> spec = ParseUtil.Trim(offsetList[s..k]);
                    if (ParseKeyframeOffset(spec, out float offset))
                    {
                        KeyframeStop stop = new KeyframeStop { Offset = offset };
                        ParseDeclList(source, block, stop.Properties);
                        keyframes.Stops.Add(stop);
                    }

                    s = k + 1;
                }
            }
        }

        sheet.AddKeyframes(keyframes);
    }

    /// A percentage to a fraction; `from` is 0 and `to` is 1. See the file comment: a bare number
    /// is read as a percentage too.
    private static bool ParseKeyframeOffset(ReadOnlySpan<char> spec, out float outOffset)
    {
        outOffset = 0.0f;
        if (spec.Equals("from", StringComparison.Ordinal))
        {
            return true;
        }

        if (spec.Equals("to", StringComparison.Ordinal))
        {
            outOffset = 1.0f;
            return true;
        }

        int len = spec.Length;
        if (len == 0)
        {
            return false;
        }

        if (spec[len - 1] == '%')
        {
            len--;
        }

        float value = 0.0f;
        float scale = 1.0f;
        bool seenDot = false;
        bool any = false;
        for (int k = 0; k < len; k++)
        {
            char c = spec[k];
            if (c == '.')
            {
                seenDot = true;
                continue;
            }

            if ((c < '0') || (c > '9'))
            {
                return false;
            }

            any = true;
            float digit = c - '0';
            if (seenDot)
            {
                scale *= 0.1f;
                value += digit * scale;
            }
            else
            {
                value = (value * 10.0f) + digit;
            }
        }

        if (!any)
        {
            return false;
        }

        outOffset = value * 0.01f;
        return true;
    }

    /// One rule per comma-separated selector, each carrying the block's declarations and media.
    private static void EmitRules(Source source, StyleSheet sheet, uint line, Range selectorList,
        Range block, MediaQuery media)
    {
        string whole = source.Whole;
        ReadOnlySpan<char> list = whole.AsSpan()[selectorList];

        // Commas inside :is(), :not() or an attribute value do not split.
        List<Range> selectors = [];
        StyleSelector.SplitList(list, selectors);

        foreach (Range r in selectors)
        {
            ReadOnlySpan<char> selector = list[r];
            StyleRule rule = new StyleRule(selector);
            rule.SetSource(ParseUtil.Trim(selector), line);

            if (rule.Selector.IsNever)
            {
                // Said, not dropped. See the file comment.
                source.Skipped(selectorList,
                    $"the selector {ParseUtil.Trim(selector).ToString()} matches nothing "
                    + "(a pseudo-class or function it does not know, or a typo)");
            }

            ApplyDeclarations(source, rule, block);
            if (!media.IsEmpty)
            {
                rule.Media = media;
            }

            sheet.AddRule(rule);
        }
    }

    private static void ApplyDeclarations(Source source, StyleRule rule, Range block)
    {
        List<StyleProperty> declarations = [];
        ParseDeclList(source, block, declarations);
        foreach (StyleProperty p in declarations)
        {
            rule.SetProperty(p.Name, p.Value, p.Important);
        }
    }

    private static void ParseDeclList(Source source, Range block,
        List<StyleProperty> outProperties)
    {
        string whole = source.Whole;
        (int from, int length) = block.GetOffsetAndLength(whole.Length);
        int n = from + length;
        int start = from;

        while (start <= n)
        {
            int end = ScanWithin(whole, start, n, ";");
            Range declRange = start..end;
            ReadOnlySpan<char> decl = whole.AsSpan()[declRange];
            start = end + 1;

            int colon = decl.IndexOf(':');
            if (colon == NotFound)
            {
                if (ParseUtil.Trim(decl).Length != 0)
                {
                    source.Skipped(declRange,
                        $"a declaration with no colon: {ParseUtil.Trim(decl).ToString()}");
                }

                continue;
            }

            ReadOnlySpan<char> name = ParseUtil.Trim(decl[..colon]);
            ReadOnlySpan<char> value = ParseUtil.Trim(decl[(colon + 1)..]);

            const string Flag = "!important";
            bool important = false;
            if ((value.Length >= Flag.Length)
                && value[^Flag.Length..].Equals(Flag, StringComparison.Ordinal))
            {
                important = true;
                value = ParseUtil.Trim(value[..^Flag.Length]);
            }

            if (name.Length != 0)
            {
                outProperties.Add(new StyleProperty(name, value, important));
            }
        }
    }
}
