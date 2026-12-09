using System;
using Diligent.Fonts;

namespace Diligent.GUI;

// Where a caret may stand and what a word is, over UTF-16 code unit offsets. A grapheme is what a
// reader sees as one character: a base with the marks that combine with it, CR LF, an emoji with
// its modifiers, variation selectors and zero-width-joined parts, a flag's pair of regional
// indicators. The rules are UAX #29's that an editor feels, over tables of the common ranges rather
// than the whole Unicode database: neither fonts nor core segments text, and a caret that splits
// "é" written as e + U+0301 is the bug these rules exist for.
//
// Words are runs of letters, digits and '_' (any character past ASCII that is not a space or
// punctuation counts as a letter); word movement and deletion follow foundation.ui's editor: to the
// right, over the rest of a word and the gap after it; to the left, over the gap and then the word,
// never across a line break.
//
// THE OFFSETS ARE CODE UNITS, not UTF-8 bytes. The Beef's StringView is UTF-8 and these functions
// walked its continuation bytes; `Fonts` already settled that text is UTF-16 throughout here and
// the Beef's byte offsets become code unit offsets, so the same walk is over surrogate pairs
// instead: the place a caret may not stand is between a high and a low surrogate rather than on a
// continuation byte. Nothing above this changes unit, because every caller was already using
// whatever unit the string is in.

/// What a character is to word movement.
public enum WordClass : byte
{
    Word,
    Space,
    Punctuation,
    LineBreak,
}

/// A range of code units.
public struct TextRange : IEquatable<TextRange>
{
    public int Start = 0;
    public int End = 0;

    public TextRange()
    {
    }

    public TextRange(int start, int end)
    {
        Start = start;
        End = end;
    }

    public readonly bool IsEmpty => Start == End;

    public static bool operator ==(TextRange a, TextRange b) =>
        (a.Start == b.Start) && (a.End == b.End);

    /// The Beef declared `==` alone and marked it `[Commutable]`; C# wants the pair, and Equals
    /// and GetHashCode with them.
    public static bool operator !=(TextRange a, TextRange b) => !(a == b);

    public readonly bool Equals(TextRange other) => this == other;

    public override readonly bool Equals(object? obj) => (obj is TextRange other) && Equals(other);

    public override readonly int GetHashCode() => HashCode.Combine(Start, End);
}

/// Caret positions, grapheme boundaries, word and line runs.
///
/// A static CLASS, where the Beef used a bare `static { }` block at namespace scope: C# has no
/// free functions, so the same rule as elsewhere in this port applies and they gather under a
/// type named for what they do.
public static class TextSegmentation
{
    /// Whether `c` is of the ideographic line-break class: a line may break before and after it.
    public static bool IsIdeographic(uint c) =>
        (c >= 0x1100) && TextSegmentationDetail.InRanges(c, TextSegmentationDetail.Ideographic);

    /// Whether a line may break between `before` and `after` without a space: either is
    /// ideographic, `after` may start a line and `before` may end one.
    ///
    /// Space-separated text breaks after its spaces; CJK has none, and breaks between its
    /// characters (ideographs, kana, Hangul syllables, full-width forms). Two exceptions keep
    /// punctuation where a reader expects it: no line starts with a closing mark or a small kana
    /// ("。", "、", "）", "ー", "っ"), and none ends with an opening mark ("「", "（").
    public static bool IsLineBreakBetween(uint before, uint after)
    {
        if (!IsIdeographic(before) && !IsIdeographic(after))
        {
            return false;
        }

        if (TextSegmentationDetail.IsIn(after, TextSegmentationDetail.NoLineStart))
        {
            return false;
        }

        return !TextSegmentationDetail.IsIn(before, TextSegmentationDetail.NoLineEnd);
    }

    /// Whether a caret may stand between the codepoints before and after `offset`.
    public static bool IsGraphemeBoundary(ReadOnlySpan<char> text, int offset)
    {
        if ((offset == 0) || (offset >= text.Length))
        {
            return true;
        }

        uint after = TextSegmentationDetail.CodepointAt(text, offset, out _);
        uint before = TextSegmentationDetail.CodepointBefore(text, offset, out _);

        if ((before == '\r') && (after == '\n'))
        {
            return false;
        }

        if ((before == '\r') || (before == '\n') || (after == '\r') || (after == '\n'))
        {
            return true;
        }

        if (TextSegmentationDetail.IsExtend(after)
            || (after == TextSegmentationDetail.ZeroWidthJoiner))
        {
            return false;
        }

        // An emoji's parts, joined.
        if ((before == TextSegmentationDetail.ZeroWidthJoiner) && (after >= 0x80))
        {
            return false;
        }

        if (TextSegmentationDetail.IsRegionalIndicator(before)
            && TextSegmentationDetail.IsRegionalIndicator(after))
        {
            // Flags pair up: a break falls after an even count of indicators.
            int count = 0;
            int at = offset;
            while (at > 0)
            {
                if (!TextSegmentationDetail.IsRegionalIndicator(
                    TextSegmentationDetail.CodepointBefore(text, at, out int start)))
                {
                    break;
                }

                count++;
                at = start;
            }

            return count % 2 == 0;
        }

        return true;
    }

    /// The next caret position after `offset` (the text's end at most).
    public static int NextGrapheme(ReadOnlySpan<char> text, int offset)
    {
        if (offset >= text.Length)
        {
            return text.Length;
        }

        int at = TextSegmentationDetail.NextBoundary(text, offset);
        while ((at < text.Length) && !IsGraphemeBoundary(text, at))
        {
            at = TextSegmentationDetail.NextBoundary(text, at);
        }

        return at;
    }

    /// The caret position before `offset` (0 at least).
    public static int PrevGrapheme(ReadOnlySpan<char> text, int offset)
    {
        if (offset == 0)
        {
            return 0;
        }

        int at = TextSegmentationDetail.PrevBoundary(text, System.Math.Min(offset, text.Length));
        while ((at > 0) && !IsGraphemeBoundary(text, at))
        {
            at = TextSegmentationDetail.PrevBoundary(text, at);
        }

        return at;
    }

    /// How many graphemes `text` holds (what a reader counts as characters).
    public static int GraphemeCount(ReadOnlySpan<char> text)
    {
        int count = 0;
        for (int at = 0; at < text.Length; at = NextGrapheme(text, at))
        {
            count++;
        }

        return count;
    }

    public static WordClass ClassifyForWords(uint c)
    {
        if ((c == '\n') || (c == '\r'))
        {
            return WordClass.LineBreak;
        }

        if ((c == ' ') || (c == '\t') || (c == 0xA0) || ((c >= 0x2000) && (c <= 0x200B))
            || (c == 0x3000))
        {
            return WordClass.Space;
        }

        if (((c >= '0') && (c <= '9')) || ((c >= 'a') && (c <= 'z'))
            || ((c >= 'A') && (c <= 'Z')) || (c == '_'))
        {
            return WordClass.Word;
        }

        if (c < 0x80)
        {
            return WordClass.Punctuation;
        }

        if (((c >= 0x2010) && (c <= 0x206F)) || ((c >= 0x3001) && (c <= 0x303F))
            || ((c >= 0xFF01) && (c <= 0xFF0F))
            || ((c >= 0x00A1) && (c <= 0x00BF) && (c != 0xAA) && (c != 0xB5) && (c != 0xBA))
            || (c == 0xD7) || (c == 0xF7))
        {
            return WordClass.Punctuation;
        }

        // A letter of some script, or a mark (which stays with its word).
        return WordClass.Word;
    }

    /// Where word movement to the right from `offset` stops: past the rest of a word and the gap
    /// after it (the next word's start), at a line break at the latest.
    public static int NextWordBoundary(ReadOnlySpan<char> text, int offset)
    {
        int at = System.Math.Min(offset, text.Length);
        if ((at < text.Length)
            && (TextSegmentationDetail.ClassAt(text, at) == WordClass.LineBreak))
        {
            // Over the break itself.
            return NextGrapheme(text, at);
        }

        while ((at < text.Length)
            && (TextSegmentationDetail.ClassAt(text, at) == WordClass.Word))
        {
            at = NextGrapheme(text, at);
        }

        while ((at < text.Length)
            && (TextSegmentationDetail.ClassAt(text, at) != WordClass.Word)
            && (TextSegmentationDetail.ClassAt(text, at) != WordClass.LineBreak))
        {
            at = NextGrapheme(text, at);
        }

        return at;
    }

    /// Where word movement to the left from `offset` stops: back over the gap and then the word (a
    /// word's start), after a line break at the latest.
    public static int PrevWordBoundary(ReadOnlySpan<char> text, int offset)
    {
        int at = System.Math.Min(offset, text.Length);
        if ((at > 0)
            && (TextSegmentationDetail.ClassBefore(text, at) == WordClass.LineBreak))
        {
            return PrevGrapheme(text, at);
        }

        while ((at > 0)
            && (TextSegmentationDetail.ClassBefore(text, at) != WordClass.Word)
            && (TextSegmentationDetail.ClassBefore(text, at) != WordClass.LineBreak))
        {
            at = PrevGrapheme(text, at);
        }

        while ((at > 0)
            && (TextSegmentationDetail.ClassBefore(text, at) == WordClass.Word))
        {
            at = PrevGrapheme(text, at);
        }

        return at;
    }

    /// The run a double click selects at `offset`: the word, the spaces or the punctuation there
    /// (the character after the offset decides, the one before it at the end of a line).
    public static TextRange WordRangeAt(ReadOnlySpan<char> text, int offset)
    {
        int at = System.Math.Min(offset, text.Length);
        if (text.Length == 0)
        {
            return new TextRange();
        }

        WordClass kind;
        if ((at < text.Length)
            && (TextSegmentationDetail.ClassAt(text, at) != WordClass.LineBreak))
        {
            kind = TextSegmentationDetail.ClassAt(text, at);
        }
        else if ((at > 0)
            && (TextSegmentationDetail.ClassBefore(text, at) != WordClass.LineBreak))
        {
            kind = TextSegmentationDetail.ClassBefore(text, at);
        }
        else
        {
            return new TextRange(at, at);
        }

        int start = at;
        while ((start > 0) && (TextSegmentationDetail.ClassBefore(text, start) == kind))
        {
            start = PrevGrapheme(text, start);
        }

        int end = at;
        while ((end < text.Length) && (TextSegmentationDetail.ClassAt(text, end) == kind))
        {
            end = NextGrapheme(text, end);
        }

        return new TextRange(start, end);
    }

    /// The logical line (between line breaks) holding `offset`, its break left out.
    public static TextRange LineRangeAt(ReadOnlySpan<char> text, int offset)
    {
        int at = System.Math.Min(offset, text.Length);
        int start = at;
        while ((start > 0) && (text[start - 1] != '\n'))
        {
            start--;
        }

        int end = at;
        while ((end < text.Length) && (text[end] != '\n'))
        {
            end++;
        }

        if ((end > start) && (text[end - 1] == '\r'))
        {
            end--;
        }

        return new TextRange(start, end);
    }
}

/// The tables and steps TextSegmentation keeps out of the public surface.
internal static class TextSegmentationDetail
{
    public const uint ZeroWidthJoiner = 0x200D;

    /// Marks that combine with what comes before them (Unicode's Extend and SpacingMark, the
    /// common ranges).
    private static readonly CodeRange[] ExtendTable =
    [
        new CodeRange(0x0300, 0x036F), new CodeRange(0x0483, 0x0489),
        new CodeRange(0x0591, 0x05BD), new CodeRange(0x05BF, 0x05BF),
        new CodeRange(0x05C1, 0x05C2), new CodeRange(0x05C4, 0x05C5),
        new CodeRange(0x05C7, 0x05C7), new CodeRange(0x0610, 0x061A),
        new CodeRange(0x064B, 0x065F), new CodeRange(0x0670, 0x0670),
        new CodeRange(0x06D6, 0x06DC), new CodeRange(0x06DF, 0x06E4),
        new CodeRange(0x06E7, 0x06E8), new CodeRange(0x06EA, 0x06ED),
        new CodeRange(0x0900, 0x0903), new CodeRange(0x093A, 0x093C),
        new CodeRange(0x093E, 0x094F), new CodeRange(0x0951, 0x0957),
        new CodeRange(0x0962, 0x0963), new CodeRange(0x0981, 0x0983),
        new CodeRange(0x09BC, 0x09BC), new CodeRange(0x09BE, 0x09CD),
        new CodeRange(0x0E31, 0x0E31), new CodeRange(0x0E34, 0x0E3A),
        new CodeRange(0x0E47, 0x0E4E), new CodeRange(0x1AB0, 0x1AFF),
        new CodeRange(0x1DC0, 0x1DFF), new CodeRange(0x200C, 0x200C),
        new CodeRange(0x20D0, 0x20FF), new CodeRange(0x302A, 0x302F),
        new CodeRange(0x3099, 0x309A), new CodeRange(0xFE00, 0xFE0F),
        new CodeRange(0xFE20, 0xFE2F), new CodeRange(0x1F3FB, 0x1F3FF),
        new CodeRange(0xE0020, 0xE007F), new CodeRange(0xE0100, 0xE01EF),
    ];

    /// The ideographic line-break class (UAX #14's ID, the common ranges): ideographs, kana,
    /// Hangul, full-width forms.
    private static readonly CodeRange[] IdeographicTable =
    [
        new CodeRange(0x1100, 0x115F), new CodeRange(0x2E80, 0x2FFF),
        new CodeRange(0x3040, 0x309F), new CodeRange(0x30A0, 0x30FF),
        new CodeRange(0x3100, 0x312F), new CodeRange(0x3130, 0x318F),
        new CodeRange(0x3190, 0x31FF), new CodeRange(0x3200, 0x33FF),
        new CodeRange(0x3400, 0x4DBF), new CodeRange(0x4E00, 0x9FFF),
        new CodeRange(0xA000, 0xA4CF), new CodeRange(0xAC00, 0xD7AF),
        new CodeRange(0xF900, 0xFAFF), new CodeRange(0xFE30, 0xFE4F),
        new CodeRange(0xFF00, 0xFF60), new CodeRange(0xFFE0, 0xFFE6),
        new CodeRange(0x20000, 0x2FFFD), new CodeRange(0x30000, 0x3FFFD),
    ];

    /// The two tables above as spans. A property rather than a field so callers cannot swap the
    /// array, and allocated once rather than per call.
    public static ReadOnlySpan<CodeRange> Extend => ExtendTable;

    public static ReadOnlySpan<CodeRange> Ideographic => IdeographicTable;

    /// No line starts with these: closing punctuation, iteration and prolonged-sound marks, and
    /// the small kana (UAX #14's CL, CP, EX and NS, as Japanese kinsoku rules use them).
    public static ReadOnlySpan<uint> NoLineStart =>
    [
        0x3001, 0x3002, 0xFF0C, 0xFF0E, 0xFF01, 0xFF1F, 0xFF1A, 0xFF1B, 0x30FB, 0x300D, 0x300F,
        0x3011, 0x3015, 0x3009, 0x300B, 0x3017, 0x3019, 0x301B, 0xFF09, 0xFF3D, 0xFF5D, 0x30FC,
        0x3005, 0x309D, 0x309E, 0x30FD, 0x30FE, 0x3041, 0x3043, 0x3045, 0x3047, 0x3049, 0x3063,
        0x3083, 0x3085, 0x3087, 0x308E, 0x30A1, 0x30A3, 0x30A5, 0x30A7, 0x30A9, 0x30C3, 0x30E3,
        0x30E5, 0x30E7, 0x30EE, 0x30F5, 0x30F6, 0x0021, 0x0029, 0x002C, 0x002E, 0x003A, 0x003B,
        0x003F, 0x005D, 0x007D,
    ];

    /// No line ends with these: opening punctuation (OP).
    public static ReadOnlySpan<uint> NoLineEnd =>
    [
        0x300C, 0x300E, 0x3010, 0x3014, 0x3008, 0x300A, 0x3016, 0x3018, 0x301A, 0xFF08, 0xFF3B,
        0xFF5B, 0x0028, 0x005B, 0x007B,
    ];

    public static bool IsIn(uint c, ReadOnlySpan<uint> list)
    {
        foreach (uint entry in list)
        {
            if (entry == c)
            {
                return true;
            }
        }

        return false;
    }

    public static bool InRanges(uint c, ReadOnlySpan<CodeRange> ranges)
    {
        foreach (CodeRange range in ranges)
        {
            if ((c >= range.First) && (c <= range.Last))
            {
                return true;
            }
        }

        return false;
    }

    public static bool IsExtend(uint c) => (c >= 0x0300) && InRanges(c, Extend);

    public static bool IsRegionalIndicator(uint c) => (c >= 0x1F1E6) && (c <= 0x1F1FF);

    /// The start of the code point before `index` (0 at or before the start).
    ///
    /// Where the Beef walked back over UTF-8 continuation bytes, this steps back one code unit
    /// and takes a second when that landed on the low half of a surrogate pair, which is the same
    /// rule in the other encoding: do not stop inside one character.
    public static int PrevBoundary(ReadOnlySpan<char> s, int index)
    {
        if (index <= 0)
        {
            return 0;
        }

        int at = System.Math.Min(index, s.Length) - 1;
        if ((at > 0) && char.IsLowSurrogate(s[at]) && char.IsHighSurrogate(s[at - 1]))
        {
            at--;
        }

        return at;
    }

    /// Just past the code point starting at `index` (the length at or past the end).
    public static int NextBoundary(ReadOnlySpan<char> s, int index)
    {
        if (index >= s.Length)
        {
            return s.Length;
        }

        int at = index + 1;
        if ((at < s.Length) && char.IsHighSurrogate(s[index]) && char.IsLowSurrogate(s[at]))
        {
            at++;
        }

        return at;
    }

    /// The code point at `offset` (which is on a code point boundary), and where the next starts.
    public static uint CodepointAt(ReadOnlySpan<char> text, int offset, out int next)
    {
        next = offset;
        if (offset >= text.Length)
        {
            return 0;
        }

        return TextUtil.DecodeCodepoint(text, ref next);
    }

    /// The code point before `offset`, and where it starts.
    public static uint CodepointBefore(ReadOnlySpan<char> text, int offset, out int start)
    {
        start = PrevBoundary(text, offset);
        int next = start;
        if (start >= text.Length)
        {
            return 0;
        }

        return TextUtil.DecodeCodepoint(text, ref next);
    }

    public static WordClass ClassAt(ReadOnlySpan<char> text, int offset) =>
        TextSegmentation.ClassifyForWords(CodepointAt(text, offset, out _));

    public static WordClass ClassBefore(ReadOnlySpan<char> text, int offset) =>
        TextSegmentation.ClassifyForWords(CodepointBefore(text, offset, out _));

    public struct CodeRange
    {
        public uint First;
        public uint Last;

        public CodeRange(uint first, uint last)
        {
            First = first;
            Last = last;
        }
    }
}
