using System;

namespace Diligent.GUI;

// A document's search: a needle found from a place, forward and round, case folded for ASCII
// letters unless asked, and only where no name runs on either side when whole words are asked.
public partial class CodeDocument
{
    /// The first match of `needle` (line feeds in it span lines) at or after `from`, going on from
    /// the start to `from` when `wrap`; case folded for ASCII letters unless `matchCase`, only
    /// where no name runs on either side when `wholeWord`. False when there is none.
    public bool Find(ReadOnlySpan<char> needle, CodePosition from, bool matchCase,
        bool wholeWord, bool wrap, out CodeRange found)
    {
        found = default;
        if (needle.Length == 0)
        {
            return false;
        }

        from = Clamp(from);
        for (uint line = from.Line; line < LineCount; line++)
        {
            if (FindOnLine(
                needle,
                line,
                (line == from.Line) ? (int)from.Column : 0,
                int.MaxValue,
                matchCase,
                wholeWord,
                out found))
            {
                return true;
            }
        }

        if (!wrap)
        {
            return false;
        }

        for (uint line = 0; (line <= from.Line) && (line < LineCount); line++)
        {
            if (FindOnLine(
                needle,
                line,
                0,
                (line == from.Line) ? (int)from.Column : int.MaxValue,
                matchCase,
                wholeWord,
                out found))
            {
                return true;
            }
        }

        return false;
    }

    private static char Folded(char c, bool matchCase) =>
        (!matchCase && (c >= 'A') && (c <= 'Z')) ? (char)(c - 'A' + 'a') : c;

    private static bool IsNameChar(char c) =>
        ((c >= 'a') && (c <= 'z')) || ((c >= 'A') && (c <= 'Z'))
            || ((c >= '0') && (c <= '9')) || (c == '_') || (c >= 0x80);

    private static bool SameText(ReadOnlySpan<char> a, ReadOnlySpan<char> b, bool matchCase)
    {
        if (a.Length != b.Length)
        {
            return false;
        }

        for (int i = 0; i < a.Length; i++)
        {
            if (Folded(a[i], matchCase) != Folded(b[i], matchCase))
            {
                return false;
            }
        }

        return true;
    }

    // A match beginning on `line` at a column in [first, last).
    private bool FindOnLine(ReadOnlySpan<char> needle, uint line, int first, int last,
        bool matchCase, bool wholeWord, out CodeRange found)
    {
        found = default;
        int split = 0;
        while ((split < needle.Length) && (needle[split] != '\n'))
        {
            split++;
        }

        ReadOnlySpan<char> head = needle[..split];
        string text = LineText(line);
        bool spans = split < needle.Length;
        for (int column = first;
            (column + head.Length <= text.Length) && (column < last);
            column++)
        {
            if (char.IsLowSurrogate(text[column]))
            {
                // Inside a character.
                continue;
            }

            if (spans && (column + head.Length != text.Length))
            {
                // A match across lines begins with a line's end.
                continue;
            }

            if (!SameText(text.AsSpan(column, head.Length), head, matchCase))
            {
                continue;
            }

            CodePosition end = new CodePosition(line, (uint)(column + head.Length));
            if (spans && !MatchesOn(needle, split, line, matchCase, ref end))
            {
                continue;
            }

            if (wholeWord)
            {
                string endLine = LineText(end.Line);
                if (((column > 0) && IsNameChar(text[column - 1]))
                    || ((end.Column < (uint)endLine.Length)
                        && IsNameChar(endLine[(int)end.Column])))
                {
                    continue;
                }
            }

            found = new CodeRange(new CodePosition(line, (uint)column), end);
            return true;
        }

        return false;
    }

    // The rest of a needle that spans lines: each whole line between, then the next line's start.
    private bool MatchesOn(ReadOnlySpan<char> needle, int split, uint line, bool matchCase,
        ref CodePosition end)
    {
        int at = split + 1;
        uint next = line + 1;
        while (true)
        {
            int stop = at;
            while ((stop < needle.Length) && (needle[stop] != '\n'))
            {
                stop++;
            }

            ReadOnlySpan<char> part = needle[at..stop];
            if (next >= LineCount)
            {
                return false;
            }

            string there = LineText(next);
            if (stop < needle.Length)
            {
                if (!SameText(there, part, matchCase))
                {
                    return false;
                }

                at = stop + 1;
                next++;
                continue;
            }

            if ((part.Length > there.Length)
                || !SameText(there.AsSpan(0, part.Length), part, matchCase))
            {
                return false;
            }

            end = new CodePosition(next, (uint)part.Length);
            return true;
        }
    }
}
