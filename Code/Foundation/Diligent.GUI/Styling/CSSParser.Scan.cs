using System;
using System.Collections.Generic;
using System.Text;

namespace Diligent.GUI;

// The scanning the parser's parts share, and the record of where a block sits in its source.
//
// A QUOTED STRING IS WHOLE, as CSS tokenizes one. No `;`, brace or comment opener inside a string
// ends or starts anything, which is why every scan here goes through SkipQuoted first rather than
// looking at characters in order. An inline SVG in a `url()` is the case that makes it matter.
//
// A `;` INSIDE PARENTHESES DOES NOT END A DECLARATION either, which is what the depth count in
// ScanTo is for: `url(data:image/svg+xml;base64,...)` holds one.
//
// COMMENTS ARE BLANKED, NOT REMOVED, and their line breaks are kept. A rule's place in the
// cleaned text is then its place in the source, so the line the inspector reports is the line in
// the file. Deleting the comment text instead would shift every rule after it.
//
// A PART IS A RANGE, NOT A DETACHED VIEW. The Beef passed StringView slices and recovered a part's
// position by subtracting its pointer from the whole source's; a C# span cannot be located inside
// its parent, so every part travels as a Range into Source.Whole and all positions are absolute.
// That removes the relative-to-absolute step the Beef needed rather than adding one.
//
// THE LINE IS FOUND BY BISECTION over the line starts, and from the part's first NON-SPACE
// character: a block that begins with the newline after the brace would otherwise be reported one
// line early.

public static partial class CSSParser
{
    private const int NotFound = -1;

    // The whole source, every block being a part of it, and where its lines start.
    private partial class Source
    {
        public string Whole { get; set; } = string.Empty;

        public List<int> LineStarts { get; } = [];

        /// Where what is skipped is said; null means nowhere.
        public List<GuiDiagnostic>? Diagnostics { get; set; }

        /// Says what was skipped at `part`, when diagnostics were asked for.
        public void Skipped(Range part, string message)
        {
            if (Diagnostics == null)
            {
                return;
            }

            Diagnostics.Add(new GuiDiagnostic
            {
                Level = GuiDiagnostic.Severity.Warning,
                Line = LineOf(part),
                Message = message,
            });
        }

        /// The 1-based line of `part`'s first character other than white space. See the file
        /// comment.
        public uint LineOf(Range part)
        {
            (int offset, int length) = part.GetOffsetAndLength(Whole.Length);
            int at = offset;
            for (int k = 0; (k < length) && ParseUtil.IsWhiteSpace(Whole[offset + k]); k++)
            {
                at++;
            }

            int lo = 0;
            int hi = LineStarts.Count;
            while ((hi - lo) > 1)
            {
                int mid = (lo + hi) / 2;
                if (LineStarts[mid] <= at)
                {
                    lo = mid;
                }
                else
                {
                    hi = mid;
                }
            }

            return (uint)(lo + 1);
        }
    }
}

/// What CSSParser keeps out of the public surface: the scanning its parts share.
internal static partial class CSSParserDetail
{
    /// Past the quoted string starting at `i`, a backslash escaping its closing quote; `i` when
    /// no string starts there.
    public static int SkipQuoted(ReadOnlySpan<char> s, int i)
    {
        if ((i >= s.Length) || ((s[i] != '"') && (s[i] != '\'')))
        {
            return i;
        }

        char quote = s[i++];
        while ((i < s.Length) && (s[i] != quote))
        {
            i += ((s[i] == '\\') && ((i + 1) < s.Length)) ? 2 : 1;
        }

        return (i < s.Length) ? i + 1 : i;
    }

    /// The first of `stops` from `i` outside quoted strings and parentheses; the end when none.
    /// See the file comment on both exclusions.
    public static int ScanTo(ReadOnlySpan<char> s, int i, ReadOnlySpan<char> stops)
    {
        int depth = 0;
        while (i < s.Length)
        {
            int past = SkipQuoted(s, i);
            if (past != i)
            {
                i = past;
                continue;
            }

            char c = s[i];
            if (depth == 0)
            {
                foreach (char stop in stops)
                {
                    if (c == stop)
                    {
                        return i;
                    }
                }
            }

            if (c == '(')
            {
                depth++;
            }
            else if ((c == ')') && (depth > 0))
            {
                depth--;
            }

            i++;
        }

        return i;
    }

    /// Blanks out `/* ... */` comments, keeping their line breaks. See the file comment.
    public static void StripComments(ReadOnlySpan<char> s, StringBuilder outText)
    {
        ArgumentNullException.ThrowIfNull(outText);

        int n = s.Length;
        int runStart = 0;
        int i = 0;
        while (i < n)
        {
            int past = SkipQuoted(s, i);
            if (past != i)
            {
                // A string's "/*" is its text.
                i = past;
            }
            else if (((i + 1) < n) && (s[i] == '/') && (s[i + 1] == '*'))
            {
                outText.Append(s[runStart..i]);
                int start = i;
                i += 2;
                while (((i + 1) < n) && !((s[i] == '*') && (s[i + 1] == '/')))
                {
                    i++;
                }

                // Skip the closing marker, or run to the end.
                i = ((i + 1) < n) ? i + 2 : n;
                for (int k = start; k < i; k++)
                {
                    outText.Append((s[k] == '\n') ? '\n' : ' ');
                }

                runStart = i;
            }
            else
            {
                i++;
            }
        }

        outText.Append(s[runStart..n]);
    }
}
