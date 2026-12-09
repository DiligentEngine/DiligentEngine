using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Fonts;

namespace Diligent.GUI;

// The inline formatter: lays a TextDocument's runs into lines. Text breaks after spaces and at
// line breaks, runs of different sizes share a baseline (each line as tall as its tallest run, or
// as the line height says), an icon sits on the baseline as tall as its run's text is big, and
// each line aligns on its own. What comes out is positioned glyphs per run, underlines, icon
// rectangles and link rectangles, in the layout's own coordinates; the widget draws them.
//
// A run that sets no font of its own draws in the style's font (the label's). One that sets a
// family, a size, bold or italic asks the font service; bold and italic take the family's
// "FAMILY Bold", "FAMILY Italic" or "FAMILY Bold Italic" face when one is loaded, and are
// synthesized when not (bold drawn twice a little apart, italic slanted), as browsers do. With no
// service, such a run draws in the style's font, its bold and italic synthesized. A character a
// run's face lacks takes the first of the style's fallback families that has it: a piece is
// measured in its faces' stretches, shaped with the whole list, and its glyphs come out as one run
// per face.
//
// What CSS's text properties need is here too: a line height, letter spacing, a clamp on the line
// count and an ellipsis at a line's end, start or middle, and what editing needs: every glyph and
// line knows the stretch of plain text it shows, so a caret finds its x and a point its offset.
// A font with no shaper still measures; its pieces come out as text to draw unshaped, each
// character placed by measuring, and they take no ellipsis.
//
// OFFSETS ARE CODE UNITS, not the Beef's bytes, which is the UTF-16 rule Fonts set. Every
// GlyphStart, GlyphEnd, line Start and End indexes the layout's Text the way a C# string is
// indexed, and a boundary never falls between a high and a low surrogate.
//
// A layout owns its lists and the style its family names, both with a deep Set, because the middle
// ellipsis and a Text's cache copy them. The ownership is the collector's now; the deep Set stays,
// because copying a layout and sharing one are different things to the code that does it.

public enum TextHAlign
{
    Left,
    Center,
    Right,

    /// The line's start: left, or right in a right-to-left paragraph.
    Start,

    /// The line's end.
    End,
}

public enum TextVAlign
{
    Top,
    Middle,
    Bottom,
}

/// CSS's white-space: whether spaces and line breaks collapse, and whether lines wrap.
public enum TextWhiteSpace : byte
{
    /// Collapse; wrap.
    Normal,

    /// Collapse; one line unless the text breaks it.
    NoWrap,

    /// Keep; break only where the text does.
    Pre,

    /// Keep; wrap.
    PreWrap,
}

/// CSS's text-overflow, with the GUI's start and middle ellipses (for paths).
public enum TextOverflow : byte
{
    Clip,

    /// "Long text that..."
    Ellipsis,

    /// "...the end of it"
    EllipsisStart,

    /// "/home/.../file.txt"
    EllipsisMiddle,
}

/// What CSS chooses of a font past its family and size: the families a character the font lacks
/// falls back to, the weight and the style.
public partial class FontSelection : IEquatable<FontSelection>
{
    /// The rest of a font-family list, comma separated, in order.
    public string FallbackFamilies { get; set; } = string.Empty;

    /// 100 to 900, CSS's font-weight.
    public ushort Weight { get; set; } = 400;

    public bool Italic { get; set; }

    /// Whether it chooses nothing past the family: no fallbacks, the normal weight, upright.
    public bool IsDefault =>
        (FallbackFamilies.Length == 0) && (Weight == 400) && !Italic;

    /// Makes this a copy of `other`.
    public void Set(FontSelection other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(other, this))
        {
            return;
        }

        FallbackFamilies = other.FallbackFamilies;
        Weight = other.Weight;
        Italic = other.Italic;
    }

    public bool Equals(FontSelection? other) =>
        (other != null)
        && string.Equals(FallbackFamilies, other.FallbackFamilies, StringComparison.Ordinal)
        && (Weight == other.Weight) && (Italic == other.Italic);

    public override bool Equals(object? obj) => Equals(obj as FontSelection);

    public override int GetHashCode() => HashCode.Combine(FallbackFamilies, Weight, Italic);
}

/// Which way a text's paragraphs run: one way, or (Auto) each as its first strong character
/// reads, one with none as `AutoRightToLeft` says, which is its node's way.
public partial struct ParagraphDirection : IEquatable<ParagraphDirection>
{
    public TextDirection Direction = TextDirection.LeftToRight;

    public bool AutoRightToLeft = false;

    public ParagraphDirection()
    {
    }

    public ParagraphDirection(TextDirection direction, bool autoRightToLeft)
    {
        Direction = direction;
        AutoRightToLeft = autoRightToLeft;
    }

    public readonly bool Equals(ParagraphDirection other) => this == other;

    public override readonly bool Equals(object? obj) =>
        (obj is ParagraphDirection other) && Equals(other);

    public override readonly int GetHashCode() => HashCode.Combine(Direction, AutoRightToLeft);

    public static bool operator ==(ParagraphDirection a, ParagraphDirection b) =>
        (a.Direction == b.Direction) && (a.AutoRightToLeft == b.AutoRightToLeft);

    public static bool operator !=(ParagraphDirection a, ParagraphDirection b) => !(a == b);
}

/// What a run takes when its markup leaves a style unset, and how the lines go.
public partial class TextLayoutStyle
{
    /// The label's font: plain runs draw in it. Borrowed.
    public CachedFont? Font { get; set; }

    /// Resolves a run's own family, size, bold and italic. Borrowed.
    public IFontService? Fonts { get; set; }

    /// The label's family as the service names it.
    public string Family { get; set; } = string.Empty;

    /// The label's fallback families, weight and style: a run takes its face from them.
    public FontSelection Selection { get; } = new FontSelection();

    /// The label's size in pixels.
    public float Size { get; set; } = 16.0f;

    public Color TextColor { get; set; } = Color.White;

    public TextHAlign Align { get; set; } = TextHAlign.Left;

    public bool Wrap { get; set; } = true;

    /// The width lines wrap at, align in and end in an ellipsis past; 0: unbounded.
    public float MaxWidth { get; set; }

    /// Each line's height in pixels; 0: its fonts' own.
    public float LineHeight { get; set; }

    /// Added after every character, in pixels.
    public float LetterSpacing { get; set; }

    /// overflow-wrap: a word wider than a line breaks between its graphemes.
    public bool BreakWords { get; set; }

    /// The most lines kept (line-clamp); 0: all.
    public uint MaxLines { get; set; }

    public TextOverflow Overflow { get; set; } = TextOverflow.Clip;

    /// Each paragraph's base direction: its node's, or (Auto) its first strong character's.
    public TextDirection Direction { get; set; } = TextDirection.LeftToRight;

    /// An Auto paragraph with no strong character runs right to left, as its node does.
    public bool AutoRightToLeft { get; set; }

    /// Makes this a copy of `other`.
    public void Set(TextLayoutStyle other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(other, this))
        {
            return;
        }

        Font = other.Font;
        Fonts = other.Fonts;
        Family = other.Family;
        Selection.Set(other.Selection);
        Size = other.Size;
        TextColor = other.TextColor;
        Align = other.Align;
        Wrap = other.Wrap;
        MaxWidth = other.MaxWidth;
        LineHeight = other.LineHeight;
        LetterSpacing = other.LetterSpacing;
        BreakWords = other.BreakWords;
        MaxLines = other.MaxLines;
        Overflow = other.Overflow;
        Direction = other.Direction;
        AutoRightToLeft = other.AutoRightToLeft;
    }
}

/// A run's glyphs on one line: positions in layout coordinates, y on the baseline.
public partial class LaidOutGlyphs
{
    /// Borrowed.
    public CachedFont? Font { get; set; }

    public List<GlyphPosition> Glyphs { get; } = [];

    /// Each glyph's stretch of the plain text, parallel to Glyphs. An ellipsis has none of its
    /// own: it covers what it stands for.
    public List<int> GlyphStart { get; } = [];

    public List<int> GlyphEnd { get; } = [];

    public Color TextColor { get; set; } = Color.White;

    public float Size { get; set; }

    /// No bold face: draw twice, `Size / 24` apart.
    public bool SyntheticBold { get; set; }

    /// No italic face: slant about the baseline.
    public bool SyntheticItalic { get; set; }

    /// Its font has no shaper: draw TextStart to TextEnd at X as text, its glyphs only placing
    /// carets.
    public bool Unshaped { get; set; }

    public float Baseline { get; set; }

    /// Where its first glyph starts.
    public float X { get; set; }

    /// Its advance.
    public float Width { get; set; }

    public int TextStart { get; set; }

    public int TextEnd { get; set; }

    public int Line { get; set; }

    /// Its run, or -1 for an ellipsis.
    public int Run { get; set; }

    /// Makes this a copy of `other`, its glyphs too.
    public void Set(LaidOutGlyphs other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(other, this))
        {
            return;
        }

        Font = other.Font;
        Glyphs.Clear();
        Glyphs.AddRange(other.Glyphs);
        GlyphStart.Clear();
        GlyphStart.AddRange(other.GlyphStart);
        GlyphEnd.Clear();
        GlyphEnd.AddRange(other.GlyphEnd);
        TextColor = other.TextColor;
        Size = other.Size;
        SyntheticBold = other.SyntheticBold;
        SyntheticItalic = other.SyntheticItalic;
        Unshaped = other.Unshaped;
        Baseline = other.Baseline;
        X = other.X;
        Width = other.Width;
        TextStart = other.TextStart;
        TextEnd = other.TextEnd;
        Line = other.Line;
        Run = other.Run;
    }
}

/// One laid out line.
public partial struct LaidOutLine
{
    public float Top = 0.0f;
    public float Height = 0.0f;
    public float Baseline = 0.0f;

    /// After alignment.
    public float Left = 0.0f;

    /// Without trailing spaces.
    public float Width = 0.0f;

    /// Its stretch of the plain text, its line break left out.
    public int Start = 0;
    public int End = 0;

    /// An ellipsis stands for some of its text.
    public bool Ellipsized = false;

    /// Its paragraph runs right to left: its start is on its right.
    public bool RightToLeft = false;

    public LaidOutLine()
    {
    }
}

/// A rectangle a part of the text covers, with its run: an icon's, an underline's, a link's.
public partial struct LaidOutBox
{
    public Rectangle Rect = default;
    public int Run = 0;
    public int Line = 0;

    /// An underline's colour.
    public Color TextColor = Color.White;

    public LaidOutBox()
    {
    }
}

/// A document laid out.
public partial class TextLayout
{
    public List<LaidOutLine> Lines { get; } = [];

    public List<LaidOutGlyphs> GlyphRuns { get; } = [];

    public List<LaidOutBox> Icons { get; } = [];

    public List<LaidOutBox> Underlines { get; } = [];

    /// One per run per line it spans.
    public List<LaidOutBox> Links { get; } = [];

    /// The plain text the offsets index, so that a ligature's inner caret places can be found.
    ///
    /// A STRING where the Beef had an owned String the document appended into. Every reader wants
    /// its length or a span of it, and a string gives both; the one writer builds it and assigns.
    public string Text { get; set; } = string.Empty;

    /// The widest line.
    public float Width { get; set; }

    /// Every line.
    public float Height { get; set; }

    /// Lines past the clamp were left out.
    public bool Clamped { get; set; }

    /// Empties it, as a layout of nothing before its first line.
    public void Clear()
    {
        Lines.Clear();
        GlyphRuns.Clear();
        Icons.Clear();
        Underlines.Clear();
        Links.Clear();
        Text = string.Empty;
        Width = 0.0f;
        Height = 0.0f;
        Clamped = false;
    }

    /// Makes this a copy of `other`, its glyph runs copied too.
    public void Set(TextLayout other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(other, this))
        {
            return;
        }

        Clear();
        Lines.AddRange(other.Lines);
        foreach (LaidOutGlyphs run in other.GlyphRuns)
        {
            LaidOutGlyphs copy = new LaidOutGlyphs();
            copy.Set(run);
            GlyphRuns.Add(copy);
        }

        Icons.AddRange(other.Icons);
        Underlines.AddRange(other.Underlines);
        Links.AddRange(other.Links);
        Text = other.Text;
        Width = other.Width;
        Height = other.Height;
        Clamped = other.Clamped;
    }

    /// The run of the link under a point, or -1.
    public int LinkAt(Float2 point)
    {
        foreach (LaidOutBox area in Links)
        {
            if ((point.X >= area.Rect.X) && (point.X < (area.Rect.X + area.Rect.Width))
                && (point.Y >= area.Rect.Y) && (point.Y < (area.Rect.Y + area.Rect.Height)))
            {
                return area.Run;
            }
        }

        return -1;
    }

    /// The line a caret at `offset` stands on; at a wrap, the line it starts.
    public int LineOf(int offset)
    {
        for (int i = 0; i < Lines.Count; i++)
        {
            if ((offset < Lines[i].End)
                || ((offset == Lines[i].End)
                    && (((i + 1) == Lines.Count) || (Lines[i + 1].Start > offset))))
            {
                return i;
            }
        }

        return (Lines.Count == 0) ? 0 : (Lines.Count - 1);
    }

    /// Where a caret at `offset` stands across its line. `upstream`: after the text before it,
    /// where that is elsewhere, at a direction's boundary.
    public float CaretX(int offset, bool upstream = false) =>
        (Lines.Count == 0) ? 0.0f : CaretXOnLine(offset, LineOf(offset), upstream);

    /// Where a caret at `offset` stands across line `line`; a wrapped line's end is its own and
    /// not the next line's start. Downstream, the default, it is before the text after it;
    /// `upstream`, after the text before it, and the two differ where the directions meet.
    public float CaretXOnLine(int offset, int line, bool upstream = false)
    {
        if (line >= Lines.Count)
        {
            return 0.0f;
        }

        if (upstream)
        {
            foreach (LaidOutGlyphs run in GlyphRuns)
            {
                if ((run.Line != line) || (run.Run < 0))
                {
                    continue;
                }

                for (int g = 0; g < run.Glyphs.Count; g++)
                {
                    if ((run.GlyphEnd[g] == offset) && (run.GlyphStart[g] < offset))
                    {
                        return run.Glyphs[g].RightToLeft
                            ? run.Glyphs[g].X
                            : run.Glyphs[g].X + run.Glyphs[g].Advance;
                    }
                }
            }
        }

        // The leading edge of the glyph the offset starts, a right-to-left glyph's being its
        // right; else the trailing edge of the one before it; else the line's start.
        LaidOutLine at = Lines[line];
        float x = at.RightToLeft ? (at.Left + at.Width) : at.Left;
        int before = 0;
        bool found = false;
        foreach (LaidOutGlyphs run in GlyphRuns)
        {
            if ((run.Line != line) || (run.Run < 0))
            {
                continue;
            }

            for (int g = 0; g < run.Glyphs.Count; g++)
            {
                GlyphPosition glyph = run.Glyphs[g];
                int start = run.GlyphStart[g];
                int end = run.GlyphEnd[g];

                if ((offset >= start) && (offset < end))
                {
                    // Inside a ligature: the share of its advance before the offset.
                    float share = (end > start) ? ((float)(offset - start) / (end - start)) : 0.0f;
                    return glyph.RightToLeft
                        ? glyph.X + (glyph.Advance * (1.0f - share))
                        : glyph.X + (glyph.Advance * share);
                }

                if ((offset >= end) && (!found || (end >= before)))
                {
                    x = glyph.RightToLeft ? glyph.X : glyph.X + glyph.Advance;
                    before = end;
                    found = true;
                }
            }
        }

        return x;
    }

    /// The offset a caret takes for a point: the line under its y (the first above, the last
    /// below), then the glyph edge nearest its x.
    public int OffsetAt(Float2 point) => OffsetAtImpl(point, false, out _);

    /// As OffsetAt; `upstream` says the edge was the trailing one of the text before the offset.
    public int OffsetAt(Float2 point, out bool upstream) =>
        OffsetAtImpl(point, true, out upstream);

    /// The offset on line `line` nearest across to `x`.
    public int OffsetOnLine(int line, float x) => OffsetOnLineImpl(line, x, false, out _);

    /// As OffsetOnLine; `upstream` as OffsetAt's.
    public int OffsetOnLine(int line, float x, out bool upstream) =>
        OffsetOnLineImpl(line, x, true, out upstream);

    /// `wantUpstream` where the Beef passed a `bool*` and read null as "do not work it out": the
    /// last step of it costs two more caret measurements, which the overloads that do not ask for
    /// it should not pay.
    private int OffsetAtImpl(Float2 point, bool wantUpstream, out bool upstream)
    {
        upstream = false;
        if (Lines.Count == 0)
        {
            return 0;
        }

        int line = Lines.Count - 1;
        for (int i = 0; i < Lines.Count; i++)
        {
            if (point.Y < (Lines[i].Top + Lines[i].Height))
            {
                line = i;
                break;
            }
        }

        return OffsetOnLineImpl(line, point.X, wantUpstream, out upstream);
    }

    private int OffsetOnLineImpl(int line, float x, bool wantUpstream, out bool upstream)
    {
        upstream = false;
        if (line >= Lines.Count)
        {
            return 0;
        }

        LaidOutLine at = Lines[line];
        bool trailing = false;
        int best = at.Start;

        // The last glyph's start: a wrapped line's end.
        int lastStart = at.Start;
        float bestDistance = MathF.Abs(x - (at.RightToLeft ? (at.Left + at.Width) : at.Left));

        foreach (LaidOutGlyphs run in GlyphRuns)
        {
            if ((run.Line != line) || (run.Run < 0))
            {
                continue;
            }

            for (int g = 0; g < run.Glyphs.Count; g++)
            {
                GlyphPosition glyph = run.Glyphs[g];
                float left = MathF.Abs(x - glyph.X);
                float right = MathF.Abs(x - (glyph.X + glyph.Advance));

                // A right-to-left glyph's start is on its right.
                int leftOffset = glyph.RightToLeft ? run.GlyphEnd[g] : run.GlyphStart[g];
                int rightOffset = glyph.RightToLeft ? run.GlyphStart[g] : run.GlyphEnd[g];

                if (left < bestDistance)
                {
                    bestDistance = left;
                    best = leftOffset;

                    // A right-to-left glyph's left edge is its end.
                    trailing = glyph.RightToLeft;
                }

                if (right < bestDistance)
                {
                    bestDistance = right;
                    best = rightOffset;
                    trailing = !glyph.RightToLeft;
                }

                lastStart = System.Math.Max(lastStart, run.GlyphStart[g]);
            }
        }

        best = System.Math.Min(best, at.End);

        // Where a line wraps, its end is the next line's start: a caret there would stand on the
        // next line, so the end of a wrapped line is before its last space.
        if ((best == at.End) && ((line + 1) < Lines.Count) && (Lines[line + 1].Start == best))
        {
            best = lastStart;
            trailing = false;
        }

        // Upstream only where it stands apart from downstream, at a direction's boundary.
        if (wantUpstream && trailing && (best > at.Start))
        {
            upstream = CaretXOnLine(best, line, true) != CaretXOnLine(best, line, false);
        }

        return best;
    }

    /// A caret place across a line, for OffsetVisually.
    private partial struct Stop
    {
        public float X;
        public int Offset;
        public bool Upstream;

        public Stop(float x, int offset, bool upstream)
        {
            X = x;
            Offset = offset;
            Upstream = upstream;
        }
    }

    /// A caret place on `line`, unless one already stands at its x.
    private void AddStop(List<Stop> stops, int line, int at, bool up)
    {
        float x = CaretXOnLine(at, line, up);
        foreach (Stop s in stops)
        {
            if (MathF.Abs(s.X - x) < 0.01f)
            {
                // A place already reached.
                return;
            }
        }

        stops.Add(new Stop(x, at, up));
    }

    /// The caret one stop across from (`offset`, `upstream`) on its line, left (`step` below 0)
    /// or right, in visual order: the line's caret places sorted by x, each once. Past the line's
    /// edge it goes on to the next line where the line reads that way, and to the one before
    /// where it reads the other way. False when there is nowhere to go, the out values then being
    /// the start.
    public bool OffsetVisually(int offset, bool upstream, int step, out int outOffset,
        out bool outUpstream)
    {
        outOffset = offset;
        outUpstream = upstream;
        if (Lines.Count == 0)
        {
            return false;
        }

        int line = LineOf(offset);
        List<Stop> stops = [];

        // Downstream first, so a place both reach keeps the plain caret.
        AddStop(stops, line, Lines[line].Start, false);

        for (int pass = 0; pass < 2; pass++)
        {
            bool up = pass == 1;
            foreach (LaidOutGlyphs run in GlyphRuns)
            {
                if ((run.Line != line) || (run.Run < 0))
                {
                    continue;
                }

                for (int g = 0; g < run.Glyphs.Count; g++)
                {
                    AddStop(stops, line, up ? run.GlyphEnd[g] : run.GlyphStart[g], up);

                    // Inside a ligature (fi, lam-alef), a place between each of its graphemes.
                    if (!up && (run.GlyphEnd[g] <= Text.Length))
                    {
                        for (int inner = TextSegmentation.NextGrapheme(Text, run.GlyphStart[g]);
                            inner < run.GlyphEnd[g];
                            inner = TextSegmentation.NextGrapheme(Text, inner))
                        {
                            AddStop(stops, line, inner, false);
                        }
                    }
                }
            }
        }

        // Insertion sort: a line's stops are few.
        for (int i = 1; i < stops.Count; i++)
        {
            for (int j = i; (j > 0) && (stops[j].X < stops[j - 1].X); j--)
            {
                (stops[j], stops[j - 1]) = (stops[j - 1], stops[j]);
            }
        }

        float x = CaretXOnLine(offset, line, upstream);
        int at = 0;
        for (int i = 0; i < stops.Count; i++)
        {
            if (MathF.Abs(stops[i].X - x) < MathF.Abs(stops[at].X - x))
            {
                at = i;
            }
        }

        if ((step > 0) && ((at + 1) < stops.Count))
        {
            outOffset = stops[at + 1].Offset;
            outUpstream = stops[at + 1].Upstream;
            return true;
        }

        if ((step < 0) && (at > 0))
        {
            outOffset = stops[at - 1].Offset;
            outUpstream = stops[at - 1].Upstream;
            return true;
        }

        bool towardsEnd = (step > 0) != Lines[line].RightToLeft;
        if (towardsEnd && ((line + 1) < Lines.Count))
        {
            outOffset = Lines[line + 1].Start;
            outUpstream = false;
            return true;
        }

        if (!towardsEnd && (line > 0))
        {
            outOffset = Lines[line - 1].End;
            outUpstream = true;
            return true;
        }

        return false;
    }

    /// How much of the plain text an icon stands for: U+FFFC, the object replacement character.
    ///
    /// ONE, not the Beef's 3. Three is that character's length in UTF-8 bytes; it is one UTF-16
    /// code unit. Every offset after an icon would be out by two if this were transcribed, and
    /// nothing would have said so: carets would land in the wrong place only in texts with icons.
    public const int IconTextLength = 1;

    public static bool CollapsesSpaces(TextWhiteSpace w) =>
        (w == TextWhiteSpace.Normal) || (w == TextWhiteSpace.NoWrap);

    public static bool Wraps(TextWhiteSpace w) =>
        (w == TextWhiteSpace.Normal) || (w == TextWhiteSpace.PreWrap);

    /// Whether `font` draws every character of `text`: its atlas holds a glyph for each, a font
    /// with no atlas being taken at its word. Atlases are baked over a range of codepoints, so a
    /// widget's own marks, an ellipsis or a password's bullet, fall back to ones it has.
    public static bool FontDraws(CachedFont? font, ReadOnlySpan<char> text)
    {
        if (font == null)
        {
            return false;
        }

        if (font.Atlas == null)
        {
            return true;
        }

        int i = 0;
        while (i < text.Length)
        {
            int glyph = font.Atlas.GlyphFor((int)TextUtil.DecodeCodepoint(text, ref i));
            if ((glyph <= 0) || !font.Atlas.Contains(glyph))
            {
                return false;
            }
        }

        return true;
    }

    /// The ellipsis `font` draws: U+2026, or three full stops.
    public static string EllipsisFor(CachedFont? font) => FontDraws(font, "…") ? "…" : "...";

    /// Every family of a CSS `font-family` list, in order: split at commas, with the spaces and
    /// quotes around each taken off, as in `"Roboto", 'Noto Sans Arabic', sans-serif`.
    ///
    /// A LIST where the Beef called a `delegate void(StringView family)` per family: both callers
    /// wanted the families one after another, and one of them had to add them to a list anyway.
    public static void EachFamily(ReadOnlySpan<char> list, List<string> outFamilies)
    {
        ArgumentNullException.ThrowIfNull(outFamilies);

        int start = 0;
        while (start <= list.Length)
        {
            int end = start;
            while ((end < list.Length) && (list[end] != ','))
            {
                end++;
            }

            ReadOnlySpan<char> family = TextRunsDetail.Trimmed(list[start..end]);
            if ((family.Length >= 2) && ((family[0] == '"') || (family[0] == '\''))
                && (family[^1] == family[0]))
            {
                family = TextRunsDetail.Trimmed(family[1..^1]);
            }

            if (family.Length != 0)
            {
                outFamilies.Add(new string(family));
            }

            start = end + 1;
        }
    }

    /// The faces a run falls back to, at its size: for a run of its own family the label's family
    /// first, then the rest of the label's list, up to ResolvedRunFont.MaxFallbacks, a face
    /// already chosen not added again. They are the families' regular faces, so a bold run's
    /// fallback glyphs are not bold.
    public static void AddFallbacks(ref ResolvedRunFont result, TextLayoutStyle style,
        bool ownFamily)
    {
        ArgumentNullException.ThrowIfNull(style);

        if ((style.Fonts == null) || (result.Font == null))
        {
            return;
        }

        if (ownFamily && (style.Family.Length != 0))
        {
            TextLayoutDetail.AddFallback(ref result, style, style.Family);
        }

        List<string> families = [];
        EachFamily(style.Selection.FallbackFamilies, families);
        foreach (string family in families)
        {
            TextLayoutDetail.AddFallback(ref result, style, family);
        }
    }

    public static ResolvedRunFont ResolveRunFont(TextRun run, TextLayoutStyle style)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(style);

        ResolvedRunFont result = new ResolvedRunFont
        {
            Font = style.Font,
            Size = run.Size ?? style.Size,
        };

        // A run's bold is CSS's bolder and its italic is italic, over the label's own weight and
        // style.
        ushort weight = run.Bold
            ? TextLayoutDetail.Bolder(style.Selection.Weight)
            : style.Selection.Weight;
        bool italic = run.Italic || style.Selection.Italic;
        bool ownFont = (run.Family != null) || run.Size.HasValue || (weight != 400) || italic;

        if (!ownFont)
        {
            AddFallbacks(ref result, style, false);
            return result;
        }

        if (style.Fonts == null)
        {
            // No service to ask: the label's font, its style synthesized.
            result.Size = style.Size;
            result.SyntheticBold = weight >= 600;
            result.SyntheticItalic = italic;
            return result;
        }

        IFontService service = style.Fonts;
        string family = run.Family ?? style.Family;
        TextLayoutDetail.FaceChoice face = new TextLayoutDetail.FaceChoice();
        TextLayoutDetail.ChooseFace(service, family, weight, italic, face);
        result.SyntheticBold = face.SyntheticBold;
        result.SyntheticItalic = face.SyntheticItalic;

        CachedFont? font = service.GetFont(face.Face, result.Size);
        if (font != null)
        {
            result.Font = font;
        }

        AddFallbacks(ref result, style, run.Family != null);
        return result;
    }

    /// Lays a document out, in `outLayout`, cleared first, which it returns.
    public static TextLayout LayOutText(TextDocument document, TextLayoutStyle style,
        TextLayout outLayout)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(style);
        ArgumentNullException.ThrowIfNull(outLayout);

        TextLayout layout = outLayout;
        layout.Clear();
        float spacing = style.LetterSpacing;
        List<TextLayoutDetail.TextPiece> pieces = [];

        // The run's first code unit in the plain text.
        int runStart = 0;
        for (int r = 0; r < document.Runs.Count; r++)
        {
            TextRun run = document.Runs[r];
            ResolvedRunFont font = ResolveRunFont(run, style);

            if (run.IsIcon)
            {
                TextLayoutDetail.TextPiece icon = new TextLayoutDetail.TextPiece
                {
                    Run = r,
                    Start = runStart,
                    Font = font,
                    Icon = true,
                };
                TextLayoutDetail.MeasurePiece(ref icon, spacing);
                icon.Width = font.Size;
                icon.Ascent = MathF.Max(icon.Ascent, font.Size);
                pieces.Add(icon);
                runStart += IconTextLength;
                continue;
            }

            string text = run.Text;
            int start = 0;
            int i = 0;

            // The codepoint before i, for the breaks between characters.
            uint previous = 0;
            while (i < text.Length)
            {
                if (text[i] == '\n')
                {
                    TextLayoutDetail.EmitPiece(pieces, r, text, start, i, runStart, font,
                        spacing);
                    TextLayoutDetail.TextPiece lineBreak = new TextLayoutDetail.TextPiece
                    {
                        Run = r,
                        Source = text,
                        At = i..i,
                        Start = runStart + i,
                        Font = font,
                        LineBreak = true,
                    };
                    TextLayoutDetail.MeasurePiece(ref lineBreak, spacing);
                    pieces.Add(lineBreak);
                    start = ++i;
                    continue;
                }

                if (text[i] == ' ')
                {
                    while ((i < text.Length) && (text[i] == ' '))
                    {
                        i++;
                    }

                    // A word takes the spaces after it.
                    TextLayoutDetail.EmitPiece(pieces, r, text, start, i, runStart, font,
                        spacing);
                    start = i;
                    continue;
                }

                // Text with no spaces (CJK) breaks between its characters: each place a line may
                // break ends a piece, so a line wraps there as it would after a space.
                int next = i;
                uint here = TextUtil.DecodeCodepoint(text, ref next);
                if ((i > start) && TextSegmentation.IsLineBreakBetween(previous, here))
                {
                    TextLayoutDetail.EmitPiece(pieces, r, text, start, i, runStart, font,
                        spacing);
                    start = i;
                }

                previous = here;
                i = next;
            }

            TextLayoutDetail.EmitPiece(pieces, r, text, start, text.Length, runStart, font,
                spacing);
            runStart += text.Length;
        }

        bool bidi = TextLayoutDetail.ResolveBidi(pieces, style.Direction, style.AutoRightToLeft,
            spacing);

        // The base font's metrics size an empty line.
        TextLayoutDetail.TextPiece empty = new TextLayoutDetail.TextPiece
        {
            Font = ResolveRunFont(new TextRun(), style),
        };
        TextLayoutDetail.MeasurePiece(ref empty, spacing);

        System.Text.StringBuilder plain = new System.Text.StringBuilder();
        document.PlainText(plain);
        layout.Text = plain.ToString();

        bool bounded = style.MaxWidth > 0.0f;

        // Each line's first piece; its last is before the next's first.
        List<int> lineFirstPiece = [];
        TextLayoutDetail.LineBuilder lines = new TextLayoutDetail.LineBuilder
        {
            Pieces = pieces,
            Layout = layout,
            Style = style,
            Empty = empty,
            LineFirstPiece = lineFirstPiece,
        };

        for (int p = 0; p < pieces.Count; p++)
        {
            if (pieces[p].LineBreak)
            {
                lines.FinishLine(p + 1);
                continue;
            }

            if (style.Wrap && bounded && (p > lines.LineStart)
                && ((lines.X + pieces[p].Width - pieces[p].TrailingSpace) > style.MaxWidth))
            {
                lines.FinishLine(p);
            }

            // overflow-wrap: a word wider than the whole line breaks where the line ends, between
            // graphemes, one at the least, the rest going on as a piece of its own.
            if (style.Wrap && style.BreakWords && bounded && !pieces[p].Icon
                && (p == lines.LineStart)
                && ((pieces[p].Width - pieces[p].TrailingSpace) > style.MaxWidth))
            {
                int cut = TextLayoutDetail.FittingPrefix(pieces[p], style.MaxWidth, spacing);
                if (cut < pieces[p].Text.Length)
                {
                    int at = pieces[p].At.Start.Value;
                    int end = pieces[p].At.End.Value;

                    TextLayoutDetail.TextPiece rest = pieces[p];
                    rest.At = (at + cut)..end;
                    rest.Start = pieces[p].Start + cut;
                    rest.Width = 0.0f;
                    rest.TrailingSpace = 0.0f;
                    TextLayoutDetail.MeasurePiece(ref rest, spacing);

                    Span<TextLayoutDetail.TextPiece> span = CollectionsMarshal.AsSpan(pieces);
                    span[p].At = at..(at + cut);
                    span[p].Width = 0.0f;
                    span[p].TrailingSpace = 0.0f;
                    TextLayoutDetail.MeasurePiece(ref span[p], spacing);

                    pieces.Insert(p + 1, rest);
                }
            }

            CollectionsMarshal.AsSpan(pieces)[p].X = lines.X;
            lines.X += pieces[p].Width;
        }

        if ((lines.LineStart < pieces.Count) || (layout.Lines.Count == 0)
            || ((pieces.Count != 0) && pieces[^1].LineBreak))
        {
            lines.FinishLine(pieces.Count);
        }

        // The clamp: the lines past it go.
        int keptLines = layout.Lines.Count;
        if ((style.MaxLines > 0) && (keptLines > (int)style.MaxLines))
        {
            keptLines = (int)style.MaxLines;
            layout.Lines.RemoveRange(keptLines, layout.Lines.Count - keptLines);
            layout.Clamped = true;
            layout.Height = layout.Lines[^1].Top + layout.Lines[^1].Height;
        }

        // Each line in visual order, its pieces placed again from its left.
        if (bidi)
        {
            byte baseLevel = ((style.Direction == TextDirection.RightToLeft)
                || ((style.Direction == TextDirection.Auto) && style.AutoRightToLeft))
                ? (byte)1 : (byte)0;
            for (int l = 0; l < keptLines; l++)
            {
                Span<LaidOutLine> lineSpan = CollectionsMarshal.AsSpan(layout.Lines);
                TextLayoutDetail.OrderLine(pieces, lineFirstPiece[l],
                    ((l + 1) < lineFirstPiece.Count) ? lineFirstPiece[l + 1] : pieces.Count,
                    baseLevel, ref lineSpan[l]);
            }
        }

        // Glyphs, icons, underlines and links, from each line's start.
        List<int> offsets = [];
        for (int p = 0; p < pieces.Count; p++)
        {
            TextLayoutDetail.TextPiece piece = pieces[p];
            if (piece.LineBreak || (piece.Line >= keptLines))
            {
                continue;
            }

            LaidOutLine at = layout.Lines[piece.Line];
            TextRun run = document.Runs[piece.Run];
            Color color = run.TextColor ?? style.TextColor;
            float visible = piece.Width - piece.TrailingSpace;

            if (piece.Icon)
            {
                layout.Icons.Add(new LaidOutBox
                {
                    Rect = new Rectangle(piece.X, at.Baseline - piece.Font.Size,
                        piece.Font.Size, piece.Font.Size),
                    Run = piece.Run,
                    Line = piece.Line,
                });
            }
            else if (piece.Font.Font != null)
            {
                LaidOutGlyphs glyphs = new LaidOutGlyphs
                {
                    Font = piece.Font.Font,
                    TextColor = color,
                    Size = piece.Font.Size,
                    SyntheticBold = piece.Font.SyntheticBold,
                    SyntheticItalic = piece.Font.SyntheticItalic,
                    Baseline = at.Baseline,
                    X = piece.X,
                    Width = piece.Width,
                    TextStart = piece.Start,
                    TextEnd = piece.Start + piece.Text.Length,
                    Line = piece.Line,
                    Run = piece.Run,
                };

                // Shaped as it reads: one way, the level its piece is at.
                bool shaped = false;
                ITextShaper? shaper = piece.Font.Font.Shaper;
                if (shaper != null)
                {
                    if (!bidi && (piece.Font.FallbackCount == 0))
                    {
                        shaped = shaper.ShapeText(piece.Font.Font.Font, piece.Text, piece.X,
                            at.Baseline, glyphs.Glyphs).TryGetValue(out _);
                    }
                    else
                    {
                        // Its faces in order: a character takes the first that has it.
                        IFont[] list = TextLayoutDetail.FaceListFor(piece.Font);
                        ShapeRequest request = new ShapeRequest(piece.Text,
                            list.AsSpan()[..piece.Font.FaceCount])
                        {
                            Direction = piece.Shaping,
                            StartX = piece.X,
                            StartY = at.Baseline,
                        };
                        shaped = shaper.Shape(request, glyphs.Glyphs).TryGetValue(out _);
                    }
                }

                if (shaped)
                {
                    // Each glyph's stretch from its cluster, which is a codepoint index; letter
                    // spacing after every character before it.
                    TextLayoutDetail.CodepointOffsets(piece.Text, piece.Start, offsets);
                    int count = offsets.Count - 1;
                    Span<GlyphPosition> span = CollectionsMarshal.AsSpan(glyphs.Glyphs);
                    for (int k = 0; k < span.Length; k++)
                    {
                        int first = System.Math.Min(System.Math.Max(0, span[k].Cluster), count);
                        int last = System.Math.Min(System.Math.Max(0, span[k].ClusterEnd), count);
                        glyphs.GlyphStart.Add(offsets[first]);
                        glyphs.GlyphEnd.Add(offsets[last]);
                        span[k].X += spacing * first;
                        span[k].Advance += spacing * (last - first);
                    }
                }
                else
                {
                    // No shaper: a position for each character from the widths of what comes
                    // before it, so carets still find their places; drawn as text.
                    glyphs.Glyphs.Clear();
                    glyphs.Unshaped = true;
                    TextLayoutDetail.CodepointOffsets(piece.Text, piece.Start, offsets);
                    float before = 0.0f;
                    for (int c = 0; (c + 1) < offsets.Count; c++)
                    {
                        int end = offsets[c + 1] - piece.Start;
                        float after = piece.Font.Font.Font.MeasureString(piece.Text[..end])
                            + (spacing * (c + 1));
                        glyphs.Glyphs.Add(new GlyphPosition
                        {
                            Cluster = c,
                            X = piece.X + before,
                            Y = at.Baseline,
                            Advance = after - before,
                        });
                        glyphs.GlyphStart.Add(offsets[c]);
                        glyphs.GlyphEnd.Add(offsets[c + 1]);
                        before = after;
                    }
                }

                if ((piece.Font.FallbackCount == 0) || glyphs.Unshaped)
                {
                    layout.GlyphRuns.Add(glyphs);
                }
                else
                {
                    TextLayoutDetail.SplitByFace(layout, glyphs, piece.Font);
                }
            }

            if (run.Underline && (visible > 0.0f) && (piece.Font.Font != null))
            {
                TextDecorationMetrics decorations = piece.Font.Font.Font.Metrics.Decorations;

                // A word's underline runs on under the spaces after it unless it ends the line.
                // Its spaces are on its left when it reads right to left.
                bool lastOnLine = ((p + 1) >= pieces.Count) || pieces[p + 1].LineBreak
                    || (pieces[p + 1].Line != piece.Line);
                float hang = (lastOnLine && ((piece.Level & 1) != 0)) ? piece.TrailingSpace : 0.0f;
                layout.Underlines.Add(new LaidOutBox
                {
                    Rect = new Rectangle(piece.X + hang,
                        at.Baseline + decorations.UnderlinePosition,
                        lastOnLine ? visible : piece.Width, decorations.UnderlineThickness),
                    Run = piece.Run,
                    Line = piece.Line,
                    TextColor = color,
                });
            }

            if (run.Link.Length != 0)
            {
                layout.Links.Add(new LaidOutBox
                {
                    Rect = new Rectangle(piece.X, at.Top, piece.Width, at.Height),
                    Run = piece.Run,
                    Line = piece.Line,
                });
            }
        }

        // An ellipsis where a line passes the width, or ends a clamped paragraph, then alignment.
        for (int l = 0; l < layout.Lines.Count; l++)
        {
            bool forced = layout.Clamped && ((l + 1) == layout.Lines.Count)
                && (style.Overflow != TextOverflow.Clip);

            // A right-to-left line ends on its left: its end ellipsis is the visual start's.
            TextOverflow overflow = style.Overflow;
            if (layout.Lines[l].RightToLeft && (overflow == TextOverflow.Ellipsis))
            {
                overflow = TextOverflow.EllipsisStart;
            }
            else if (layout.Lines[l].RightToLeft && (overflow == TextOverflow.EllipsisStart))
            {
                overflow = TextOverflow.Ellipsis;
            }

            if (bounded && (style.Overflow != TextOverflow.Clip)
                && (forced || (layout.Lines[l].Width > (style.MaxWidth + 0.01f))))
            {
                TextLayoutDetail.Ellipsize(layout, l, style.MaxWidth, overflow, forced,
                    layout.Lines[l].RightToLeft);
            }

            Span<LaidOutLine> lineSpan = CollectionsMarshal.AsSpan(layout.Lines);

            // Start and end are the paragraph's.
            TextHAlign align = style.Align;
            if (align == TextHAlign.Start)
            {
                align = lineSpan[l].RightToLeft ? TextHAlign.Right : TextHAlign.Left;
            }
            else if (align == TextHAlign.End)
            {
                align = lineSpan[l].RightToLeft ? TextHAlign.Left : TextHAlign.Right;
            }

            if (bounded && (align == TextHAlign.Center))
            {
                lineSpan[l].Left = (style.MaxWidth - lineSpan[l].Width) * 0.5f;
            }
            else if (bounded && (align == TextHAlign.Right))
            {
                lineSpan[l].Left = style.MaxWidth - lineSpan[l].Width;
            }

            TextLayoutDetail.ShiftLine(layout, l, lineSpan[l].Left);
            layout.Width = MathF.Max(layout.Width, lineSpan[l].Width);
        }

        return layout;
    }

    /// The boxes across line `line` that [start, end) of the text covers, one per stretch of
    /// glyphs side by side, so that a selection in mixed-direction text falls in pieces, left to
    /// right, as x ranges with X the left and Y the right, in `outRanges`, cleared first.
    public void RangeOnLine(int start, int end, int line, List<Float2> outRanges)
    {
        ArgumentNullException.ThrowIfNull(outRanges);

        outRanges.Clear();
        if ((line >= Lines.Count) || (end <= start))
        {
            return;
        }

        foreach (LaidOutGlyphs run in GlyphRuns)
        {
            if ((run.Line != line) || (run.Run < 0))
            {
                continue;
            }

            for (int g = 0; g < run.Glyphs.Count; g++)
            {
                int a = System.Math.Max(start, run.GlyphStart[g]);
                int b = System.Math.Min(end, run.GlyphEnd[g]);
                if (b <= a)
                {
                    continue;
                }

                GlyphPosition glyph = run.Glyphs[g];
                int span = run.GlyphEnd[g] - run.GlyphStart[g];

                // A ligature's share, from its start's side.
                float from = (float)(a - run.GlyphStart[g]) / span;
                float to = (float)(b - run.GlyphStart[g]) / span;
                if (glyph.RightToLeft)
                {
                    float f = 1.0f - to;
                    to = 1.0f - from;
                    from = f;
                }

                outRanges.Add(new Float2(glyph.X + (glyph.Advance * from),
                    glyph.X + (glyph.Advance * to)));
            }
        }

        for (int i = 1; i < outRanges.Count; i++)
        {
            for (int j = i; (j > 0) && (outRanges[j].X < outRanges[j - 1].X); j--)
            {
                (outRanges[j], outRanges[j - 1]) = (outRanges[j - 1], outRanges[j]);
            }
        }

        int kept = 0;
        for (int i = 0; i < outRanges.Count; i++)
        {
            if ((kept > 0) && (outRanges[i].X <= (outRanges[kept - 1].Y + 0.01f)))
            {
                // Touching: one box.
                Float2 merged = outRanges[kept - 1];
                merged.Y = MathF.Max(merged.Y, outRanges[i].Y);
                outRanges[kept - 1] = merged;
            }
            else
            {
                outRanges[kept++] = outRanges[i];
            }
        }

        if (kept < outRanges.Count)
        {
            outRanges.RemoveRange(kept, outRanges.Count - kept);
        }
    }
}

/// The font a run draws in, the faces it falls back to for what that one lacks (the rest of its
/// `font-family` list), and what of its style the face lacks, to synthesize.
public partial struct ResolvedRunFont
{
    public const int MaxFallbacks = 4;

    /// Borrowed, as its fallbacks are.
    public CachedFont? Font = null;

    public FallbackFaces Fallbacks = default;

    public byte FallbackCount = 0;

    public float Size = 16.0f;

    public bool SyntheticBold = false;

    public bool SyntheticItalic = false;

    public ResolvedRunFont()
    {
    }

    /// The Beef's `CachedFont[cMaxFallbacks]`, a sized array of references inside a struct, which
    /// C# writes as an inline array as the rest of this port does.
    [InlineArray(MaxFallbacks)]
    public struct FallbackFaces
    {
        private CachedFont? m_first;
    }

    public readonly int FaceCount => (Font != null) ? (1 + FallbackCount) : 0;

    /// Face `i` of the list: 0 the run's font, then its fallbacks.
    public readonly CachedFont? Face(int i) => (i == 0) ? Font : Fallbacks[i - 1];

    /// The first face that has `codepoint`, and the run's font when none has it, its missing
    /// glyph then drawn as that font draws one.
    public readonly int FaceFor(int codepoint)
    {
        for (int i = 0; i < FaceCount; i++)
        {
            CachedFont? face = Face(i);
            if ((face?.Font != null) && face.Font.HasGlyph(codepoint))
            {
                return i;
            }
        }

        return 0;
    }
}

/// What TextLayout keeps out of the public surface: the face matching, the measuring, the bidi
/// and ellipsis steps, the pieces a line is built from, and the builder itself.
internal static partial class TextLayoutDetail
{
    /// The face a family draws a weight and style in, and what of them it must synthesize.
    public partial class FaceChoice
    {
        public string Face { get; set; } = string.Empty;

        public bool SyntheticBold { get; set; }

        public bool SyntheticItalic { get; set; }
    }

    /// A piece the lines are made of: a word with the spaces after it, an icon, or a break.
    ///
    /// Its text is its run's STRING and a range into it, where the Beef borrowed a StringView: a
    /// piece lives in a list and a span cannot, and the string is a reference rather than a copy,
    /// so this borrows exactly as much as the Beef did.
    public partial struct TextPiece
    {
        public int Run = 0;

        /// The run's text, which `At` indexes.
        public string Source = string.Empty;

        /// Where its text is in its run's.
        public Range At = default;

        public readonly ReadOnlySpan<char> Text => Source.AsSpan()[At];

        /// Its stretch of the plain text, in code units.
        public int Start = 0;

        public ResolvedRunFont Font = new ResolvedRunFont();

        public float Width = 0.0f;

        /// The width of the spaces it ends with.
        public float TrailingSpace = 0.0f;

        public float Ascent = 0.0f;

        /// Below the baseline, positive.
        public float Descent = 0.0f;

        public float Gap = 0.0f;

        public bool Icon = false;

        public bool LineBreak = false;

        /// Placed, from its line's start.
        public float X = 0.0f;

        /// The line it landed on.
        public int Line = 0;

        /// Its bidi embedding level: odd reads right to left.
        public byte Level = 0;

        /// Its paragraph's.
        public byte ParagraphLevel = 0;

        /// The direction it is shaped in.
        public TextDirection Shaping = TextDirection.Auto;

        public TextPiece()
        {
        }
    }

    /// The weights' common names, as font files name them.
    public static readonly string[] WeightSuffixes =
        [" Thin", " ExtraLight", " Light", string.Empty, " Medium", " SemiBold", " Bold",
         " ExtraBold", " Black"];

    /// The name a family's face of a weight is loaded under: "Roboto Light", "Roboto", "Roboto
    /// Bold".
    public static string WeightSuffix(ushort weight) =>
        WeightSuffixes[((System.Math.Clamp((int)weight, 100, 900) + 50) / 100) - 1];

    /// CSS's bolder, from the weight inherited.
    public static ushort Bolder(ushort weight) =>
        (weight < 350) ? (ushort)400 : ((weight < 550) ? (ushort)700 : (ushort)900);

    /// CSS's lighter.
    public static ushort Lighter(ushort weight) =>
        (weight < 550) ? (ushort)100 : ((weight < 750) ? (ushort)400 : (ushort)700);

    /// The weights CSS tries for `desired`, nearest first, by hundreds, after CSS Fonts 4 section
    /// 5.2: from 400 to 500 up to 500 then down then above 500; below 400 down then up; above 500
    /// up then down. `outOrder` takes nine.
    public static void WeightOrder(ushort desired, Span<ushort> outOrder)
    {
        int want = ((System.Math.Clamp((int)desired, 100, 900) + 50) / 100) * 100;
        int n = 0;

        if ((want >= 400) && (want <= 500))
        {
            for (int w = want; w <= 500; w += 100)
            {
                outOrder[n++] = (ushort)w;
            }

            for (int w = want - 100; w >= 100; w -= 100)
            {
                outOrder[n++] = (ushort)w;
            }

            for (int w = 600; w <= 900; w += 100)
            {
                outOrder[n++] = (ushort)w;
            }
        }
        else if (want < 400)
        {
            for (int w = want; w >= 100; w -= 100)
            {
                outOrder[n++] = (ushort)w;
            }

            for (int w = want + 100; w <= 900; w += 100)
            {
                outOrder[n++] = (ushort)w;
            }
        }
        else
        {
            for (int w = want; w <= 900; w += 100)
            {
                outOrder[n++] = (ushort)w;
            }

            for (int w = want - 100; w >= 100; w -= 100)
            {
                outOrder[n++] = (ushort)w;
            }
        }
    }

    /// CSS's matching over the faces the service has: the style first, an italic face of any
    /// weight before an upright one, then the nearest weight. Bold is synthesized where 600 or
    /// more was asked for and the face is lighter than 600, italic where no italic face is; with
    /// no face of the family at all, the family is asked for as it is.
    ///
    /// The name is built as a STRING per probe, where the Beef refilled one buffer: the font
    /// service takes a string, so there is nothing to hand it a span of.
    public static void ChooseFace(IFontService service, string family, ushort weight, bool italic,
        FaceChoice outChoice)
    {
        ArgumentNullException.ThrowIfNull(service);
        ArgumentNullException.ThrowIfNull(outChoice);

        Span<ushort> order = stackalloc ushort[9];
        WeightOrder(weight, order);

        for (int pass = 0; pass < 2; pass++)
        {
            bool slanted = pass == 0;
            if (slanted && !italic)
            {
                continue;
            }

            foreach (ushort w in order)
            {
                string name = family + WeightSuffix(w) + (slanted ? " Italic" : string.Empty);
                if (!service.HasFamily(name))
                {
                    continue;
                }

                outChoice.Face = name;
                outChoice.SyntheticBold = (weight >= 600) && (w < 600);
                outChoice.SyntheticItalic = italic && !slanted;
                return;
            }
        }

        outChoice.Face = family;
        outChoice.SyntheticBold = weight >= 600;
        outChoice.SyntheticItalic = italic;
    }

    /// One fallback face of AddFallbacks: `family` at the run's size, unless the list is full, the
    /// service lacks it, or it is a face already chosen.
    public static void AddFallback(ref ResolvedRunFont result, TextLayoutStyle style,
        string family)
    {
        if ((result.FallbackCount >= ResolvedRunFont.MaxFallbacks) || (style.Fonts == null)
            || !style.Fonts.HasFamily(family))
        {
            return;
        }

        CachedFont? face = style.Fonts.GetFont(family, result.Size);
        if ((face == null) || ReferenceEquals(face, result.Font))
        {
            return;
        }

        for (int i = 0; i < result.FallbackCount; i++)
        {
            if (ReferenceEquals(result.Fallbacks[i], face))
            {
                return;
            }
        }

        result.Fallbacks[result.FallbackCount++] = face;
    }

    /// How many codepoints `text` holds.
    ///
    /// The Beef counted the bytes that are not UTF-8 continuation bytes. The same count over
    /// UTF-16 is the chars that are not the low half of a surrogate pair, which is what this does:
    /// a transcription of the byte test would have counted code units instead, and every glyph to
    /// text mapping past the basic plane would have been out.
    public static int CodepointCount(ReadOnlySpan<char> text)
    {
        int count = 0;
        foreach (char c in text)
        {
            if (!char.IsLowSurrogate(c))
            {
                count++;
            }
        }

        return count;
    }

    /// A space, an ASCII digit or punctuation: it stays in the stretch's face where that has it.
    private static bool IsNeutral(int cp) =>
        (cp == ' ') || (cp == '\t') || (cp == 0xA0) || ((cp >= 0x21) && (cp <= 0x40))
        || ((cp >= 0x5B) && (cp <= 0x60)) || ((cp >= 0x7B) && (cp <= 0x7E));

    /// One stretch of a piece's text and the face that draws it.
    public readonly record struct FaceStretch(int Face, Range At);

    /// The stretches of `text` each face of `font` draws, as the shapers split a font list: a
    /// character takes the first face that has it, a neutral one (a space, an ASCII digit or
    /// punctuation) the stretch's face where that has it.
    ///
    /// A LIST OF RANGES where the Beef called a `delegate void(int face, StringView stretch)` per
    /// stretch. Its two callers both wanted to walk the stretches, one of them accumulating into a
    /// variable a lambda could not capture by reference, and a list spares a delegate call per
    /// stretch as well.
    public static void FaceStretches(ResolvedRunFont font, ReadOnlySpan<char> text,
        List<FaceStretch> outStretches)
    {
        ArgumentNullException.ThrowIfNull(outStretches);

        outStretches.Clear();
        if (font.FallbackCount == 0)
        {
            outStretches.Add(new FaceStretch(0, 0..text.Length));
            return;
        }

        int start = 0;
        int face = 0;
        int i = 0;
        while (i < text.Length)
        {
            int at = i;
            int cp = (int)TextUtil.DecodeCodepoint(text, ref i);
            IFont? current = font.Face(face)?.Font;
            int next = ((at != 0) && IsNeutral(cp) && (current != null) && current.HasGlyph(cp))
                ? face
                : font.FaceFor(cp);

            if (at == 0)
            {
                face = next;
            }
            else if (next != face)
            {
                outStretches.Add(new FaceStretch(face, start..at));
                start = at;
                face = next;
            }
        }

        if (start < text.Length)
        {
            outStretches.Add(new FaceStretch(face, start..text.Length));
        }
    }

    /// The width `font` draws `text` in, its faces each measuring their own stretches; `used`
    /// gathers the faces that drew any, a bit each.
    public static float MeasureInFaces(ResolvedRunFont font, ReadOnlySpan<char> text,
        out uint used)
    {
        used = 0;
        float width = 0.0f;
        List<FaceStretch> stretches = [];
        FaceStretches(font, text, stretches);
        foreach (FaceStretch stretch in stretches)
        {
            IFont? f = font.Face(stretch.Face)?.Font;
            if (f != null)
            {
                width += f.MeasureString(text[stretch.At]);
            }

            used |= 1u << stretch.Face;
        }

        return width;
    }

    public static float MeasureInFaces(ResolvedRunFont font, ReadOnlySpan<char> text) =>
        MeasureInFaces(font, text, out _);

    /// The face list a shape request is given, reused per thread.
    ///
    /// The Beef put this on the stack as an `IFont[1 + cMaxFallbacks]`. C# cannot stackalloc an
    /// array of a managed type, and measuring runs per piece per line, so allocating one each
    /// time would make the layout litter. One buffer a thread does instead: a request holds it
    /// only for the call.
    [ThreadStatic]
    private static IFont[]? s_faceList;

    private static IFont[] FaceList =>
        s_faceList ??= new IFont[1 + ResolvedRunFont.MaxFallbacks];

    /// The same buffer, filled with `font`'s faces in order, for a caller building a request.
    public static IFont[] FaceListFor(ResolvedRunFont font)
    {
        IFont[] list = FaceList;
        for (int f = 0; f < font.FaceCount; f++)
        {
            list[f] = font.Face(f)!.Font;
        }

        return list;
    }

    /// `text` shaped with `font`'s faces as it will be drawn, so ligatures, joined forms and
    /// kerning all count: its advance, and in `trailing` that of the glyphs from codepoint
    /// `trailingFrom` on; the faces that drew any gathered in `used`. False with no shaper, and
    /// the caller measures instead.
    public static bool MeasureShaped(ResolvedRunFont font, ReadOnlySpan<char> text,
        int trailingFrom, out float advance, out float trailing, ref uint used)
    {
        advance = 0.0f;
        trailing = 0.0f;
        if (font.Font?.Shaper == null)
        {
            return false;
        }

        IFont[] list = FaceList;
        for (int f = 0; f < font.FaceCount; f++)
        {
            list[f] = font.Face(f)!.Font;
        }

        ShapeRequest request = new ShapeRequest(text, list.AsSpan()[..font.FaceCount]);
        List<GlyphPosition> glyphs = [];
        if (!font.Font.Shaper.Shape(request, glyphs).TryGetValue(out _))
        {
            return false;
        }

        foreach (GlyphPosition g in glyphs)
        {
            advance += g.Advance;
            if (System.Math.Max(0, g.Cluster) >= trailingFrom)
            {
                trailing += g.Advance;
            }

            used |= 1u << g.Font;
        }

        return true;
    }

    public static void MeasurePiece(ref TextPiece piece, float letterSpacing)
    {
        if (piece.Font.Font == null)
        {
            return;
        }

        // The run's own face sets the line's height even where a fallback draws all of it.
        uint used = 1;

        ReadOnlySpan<char> text = piece.Text;
        int spaces = text.Length;
        while ((spaces > 0) && (text[spaces - 1] == ' '))
        {
            spaces--;
        }

        ReadOnlySpan<char> kept = text[..spaces];
        int characters = CodepointCount(text);
        int keptCharacters = CodepointCount(kept);

        if (text.Length != 0)
        {
            // Measured as it is shaped, so a line is as wide as what it draws; measured by its
            // characters' advances only where there is no shaper, it drawing unshaped then.
            if (!MeasureShaped(piece.Font, text, keptCharacters, out float advance,
                out float trailing, ref used))
            {
                advance = MeasureInFaces(piece.Font, text, out used);
                trailing = (spaces < text.Length)
                    ? (advance - MeasureInFaces(piece.Font, kept))
                    : 0.0f;
            }

            piece.Width = advance + (letterSpacing * characters);
            piece.TrailingSpace = trailing + (letterSpacing * (characters - keptCharacters));
        }

        // Its line holds the tallest face it draws in.
        for (int f = 0; f < piece.Font.FaceCount; f++)
        {
            IFont? face = piece.Font.Face(f)?.Font;
            if (((used & (1u << f)) != 0) && (face != null))
            {
                FontMetrics metrics = face.Metrics;
                piece.Ascent = MathF.Max(piece.Ascent, metrics.Ascent);
                piece.Descent = MathF.Max(piece.Descent, MathF.Abs(metrics.Descent));
                piece.Gap = MathF.Max(piece.Gap, metrics.LineGap);
            }
        }
    }

    /// A word of run `run`, [start, end) of its text, measured, onto `pieces`; nothing when it is
    /// empty.
    public static void EmitPiece(List<TextPiece> pieces, int run, string text, int start, int end,
        int runStart, ResolvedRunFont font, float spacing)
    {
        if (end <= start)
        {
            return;
        }

        TextPiece piece = new TextPiece
        {
            Run = run,
            Source = text,
            At = start..end,
            Start = runStart + start,
            Font = font,
        };
        MeasurePiece(ref piece, spacing);
        pieces.Add(piece);
    }

    /// How much of `piece` from its start fits in `width`: whole graphemes, one at the least,
    /// because a line holds something.
    public static int FittingPrefix(TextPiece piece, float width, float letterSpacing)
    {
        ReadOnlySpan<char> text = piece.Text;
        int fits = TextSegmentation.NextGrapheme(text, 0);
        for (int at = fits; at < text.Length;)
        {
            int next = TextSegmentation.NextGrapheme(text, at);
            ReadOnlySpan<char> head = text[..next];
            uint used = 0;

            // `head.Length` as the trailing start is the Beef's: a length in units is past every
            // cluster index, so nothing counts as trailing here, which is what this wants.
            if (!MeasureShaped(piece.Font, head, head.Length, out float advance, out _, ref used))
            {
                advance = MeasureInFaces(piece.Font, head);
            }

            if ((advance + (letterSpacing * CodepointCount(head))) > width)
            {
                break;
            }

            fits = next;
            at = next;
        }

        return fits;
    }

    /// The offset of each codepoint of `text` from `basis`, and the end, so one more than the
    /// count, in `outOffsets`, cleared first.
    ///
    /// The Beef found a codepoint's start by the bytes that are not UTF-8 continuation bytes. In
    /// UTF-16 a codepoint starts at every char that is not the low half of a surrogate pair.
    public static void CodepointOffsets(ReadOnlySpan<char> text, int basis, List<int> outOffsets)
    {
        ArgumentNullException.ThrowIfNull(outOffsets);

        outOffsets.Clear();
        for (int i = 0; i < text.Length; i++)
        {
            if (!char.IsLowSurrogate(text[i]))
            {
                outOffsets.Add(basis + i);
            }
        }

        outOffsets.Add(basis + text.Length);
    }

    /// The first strongly directional character's way: 1 right to left (Hebrew, Arabic, Syriac,
    /// Thaana, N'Ko and their presentation forms), 0 left to right (the letters of the scripts
    /// that read so), -1 none (digits, spaces, punctuation and symbols only). That is an auto
    /// paragraph's direction, by the rule of Unicode's P2 over the common scripts.
    public static int FirstStrongDirection(List<uint> codepoints)
    {
        ArgumentNullException.ThrowIfNull(codepoints);

        foreach (uint cp in codepoints)
        {
            if (((cp >= 0x0590) && (cp <= 0x08FF)) || ((cp >= 0xFB1D) && (cp <= 0xFDFF))
                || ((cp >= 0xFE70) && (cp <= 0xFEFF)))
            {
                return 1;
            }

            bool letter = ((cp >= 'A') && (cp <= 'Z')) || ((cp >= 'a') && (cp <= 'z'))
                || ((cp >= 0xC0) && (cp <= 0x058F) && (cp != 0xD7) && (cp != 0xF7))
                || ((cp >= 0x0900) && (cp < 0x2000)) || ((cp >= 0x3040) && (cp < 0xFB1D));
            if (letter)
            {
                return 0;
            }
        }

        return -1;
    }

    /// Bidi: each paragraph's embedding levels from the installed resolver over its pieces'
    /// characters, an icon counting as U+FFFC, and a piece crossing a level change split there so
    /// that each piece reads one way. False when nothing reads right to left and the base
    /// direction is left to right, the layout then running as it always has with the pieces
    /// untouched. With no resolver installed, a right-to-left paragraph keeps its pieces in order,
    /// only its start moving to the right, and each is shaped as its script reads.
    public static bool ResolveBidi(List<TextPiece> pieces, TextDirection direction,
        bool autoRightToLeft, float letterSpacing)
    {
        ArgumentNullException.ThrowIfNull(pieces);

        bool automatic = direction == TextDirection.Auto;
        byte baseLevel = ((direction == TextDirection.RightToLeft)
            || (automatic && autoRightToLeft)) ? (byte)1 : (byte)0;

        // A right-to-left base needs the path even for no text. The Beef tested a UTF-8 LEAD BYTE
        // of 0xD6 or above, which is U+0590 and above; UTF-16 says that directly.
        bool rightToLeftText = false;
        foreach (TextPiece piece in pieces)
        {
            ReadOnlySpan<char> text = piece.Text;
            for (int i = 0; (i < text.Length) && !rightToLeftText; i++)
            {
                rightToLeftText = text[i] >= 0x0590;
            }

            if (rightToLeftText)
            {
                break;
            }
        }

        if ((baseLevel == 0) && !rightToLeftText)
        {
            return false;
        }

        IBidiResolver? resolver = BidiResolverFactory.Resolver;
        List<TextPiece> result = [];
        List<uint> codepoints = [];

        // Each character's piece, and where in that piece's text it is.
        List<int> owner = [];
        List<int> within = [];
        BidiLevels levels = new BidiLevels();

        bool any = baseLevel != 0;
        int first = 0;
        while (first < pieces.Count)
        {
            // A paragraph runs to its break.
            int last = first;
            while ((last < pieces.Count) && !pieces[last].LineBreak)
            {
                last++;
            }

            codepoints.Clear();
            owner.Clear();
            within.Clear();
            for (int p = first; p < last; p++)
            {
                if (pieces[p].Icon)
                {
                    codepoints.Add(0xFFFC);
                    owner.Add(p);
                    within.Add(0);
                    continue;
                }

                ReadOnlySpan<char> t = pieces[p].Text;
                int i = 0;
                while (i < t.Length)
                {
                    within.Add(i);
                    codepoints.Add(TextUtil.DecodeCodepoint(t, ref i));
                    owner.Add(p);
                }
            }

            // An auto paragraph runs as its first strong character reads, else as its node does;
            // the resolver is then told which, a resolver alone making it left to right.
            byte paragraph = baseLevel;
            TextDirection paragraphDirection = direction;
            if (automatic)
            {
                int strong = FirstStrongDirection(codepoints);
                paragraph = (strong >= 0) ? (byte)strong : baseLevel;
                paragraphDirection = (paragraph != 0)
                    ? TextDirection.RightToLeft
                    : TextDirection.LeftToRight;
            }

            levels.Levels.Clear();
            bool resolved = (resolver != null) && (codepoints.Count != 0);
            if (resolved)
            {
                resolver!.Resolve(CollectionsMarshal.AsSpan(codepoints), paragraphDirection,
                    levels);
                paragraph = levels.ParagraphLevel;
            }

            while (levels.Levels.Count < codepoints.Count)
            {
                levels.Levels.Add(resolved ? paragraph : (byte)0);
            }

            any = any || (paragraph != 0);

            int c = 0;
            for (int p = first; p < last; p++)
            {
                TextPiece piece = pieces[p];
                int begin = c;
                while ((c < owner.Count) && (owner[c] == p))
                {
                    c++;
                }

                if (begin == c)
                {
                    TextPiece whole = piece;
                    whole.Level = paragraph;
                    whole.ParagraphLevel = paragraph;
                    result.Add(whole);
                    continue;
                }

                int from = begin;
                for (int k = begin + 1; k <= c; k++)
                {
                    if ((k < c) && (levels.Levels[k] == levels.Levels[from]))
                    {
                        continue;
                    }

                    TextPiece part = piece;
                    part.Level = levels.Levels[from];
                    part.ParagraphLevel = paragraph;
                    part.Shaping = !resolved
                        ? TextDirection.Auto
                        : (((part.Level & 1) != 0)
                            ? TextDirection.RightToLeft
                            : TextDirection.LeftToRight);

                    if (!piece.Icon && ((from != begin) || (k != c)))
                    {
                        int a = within[from];
                        int b = (k == c) ? piece.Text.Length : within[k];
                        int at = piece.At.Start.Value;
                        part.At = (at + a)..(at + b);
                        part.Start = piece.Start + a;
                        part.Width = 0.0f;
                        part.TrailingSpace = 0.0f;
                        MeasurePiece(ref part, letterSpacing);
                    }

                    any = any || (part.Level != 0);
                    result.Add(part);
                    from = k;
                }
            }

            if (last < pieces.Count)
            {
                TextPiece lineBreak = pieces[last];
                lineBreak.Level = paragraph;
                lineBreak.ParagraphLevel = paragraph;
                result.Add(lineBreak);
            }

            first = last + 1;
        }

        pieces.Clear();
        pieces.AddRange(result);
        return any;
    }

    /// Places piece `p` at `x` and moves `x` past it: the line's last piece in logical order
    /// loses its trailing spaces' width, which hang past its end, to its left when it reads right
    /// to left.
    private static void PlacePiece(List<TextPiece> pieces, int p, int lastLogical, ref float x)
    {
        Span<TextPiece> span = CollectionsMarshal.AsSpan(pieces);
        float width = span[p].Width;
        float hang = 0.0f;
        if (p == lastLogical)
        {
            width -= span[p].TrailingSpace;
            if ((span[p].Level & 1) != 0)
            {
                hang = span[p].TrailingSpace;
            }
        }

        span[p].X = x - hang;
        x += width;
    }

    /// Places pieces [begin, finish) of one line in visual order: rule L1, its trailing spaces at
    /// the paragraph's level, and L2, the runs at each level reversed, each from where the one to
    /// its left ends.
    public static void OrderLine(List<TextPiece> pieces, int begin, int finish, byte baseLevel,
        ref LaidOutLine line)
    {
        ArgumentNullException.ThrowIfNull(pieces);

        List<int> items = [];
        for (int p = begin; p < finish; p++)
        {
            if (!pieces[p].LineBreak)
            {
                items.Add(p);
            }
        }

        // An empty text takes the base's.
        byte paragraph = (begin < finish) ? pieces[begin].ParagraphLevel : baseLevel;
        line.RightToLeft = (paragraph & 1) != 0;
        if (items.Count == 0)
        {
            return;
        }

        BidiLevels levels = new BidiLevels { ParagraphLevel = paragraph };

        // No character is whitespace to ReorderLine: L1 is applied by piece here.
        List<uint> marks = [];
        foreach (int p in items)
        {
            levels.Levels.Add(pieces[p].Level);
            marks.Add('x');
        }

        for (int k = items.Count - 1; k >= 0; k--)
        {
            TextPiece piece = pieces[items[k]];
            if (piece.Icon || (piece.Text.Length == 0)
                || (piece.TrailingSpace < (piece.Width - 0.001f)))
            {
                break;
            }

            // A piece of nothing but spaces at the line's end.
            levels.Levels[k] = paragraph;
        }

        List<BidiRun> runs = [];
        BidiReorder.ReorderLine(levels, CollectionsMarshal.AsSpan(marks), 0, items.Count, runs);

        int lastLogical = items[^1];
        float x = 0.0f;
        foreach (BidiRun run in runs)
        {
            if (run.RightToLeft)
            {
                for (int k = run.End - 1; k >= run.Start; k--)
                {
                    PlacePiece(pieces, items[k], lastLogical, ref x);
                }
            }
            else
            {
                for (int k = run.Start; k < run.End; k++)
                {
                    PlacePiece(pieces, items[k], lastLogical, ref x);
                }
            }
        }
    }

    /// A piece's glyphs from a list of faces, as runs of one face each, the face a run is drawn
    /// and measured with, in order, onto the layout. `glyphs` stays the caller's.
    public static void SplitByFace(TextLayout layout, LaidOutGlyphs glyphs, ResolvedRunFont font)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(glyphs);

        int g = 0;
        while (g < glyphs.Glyphs.Count)
        {
            byte face = glyphs.Glyphs[g].Font;
            LaidOutGlyphs part = new LaidOutGlyphs
            {
                Font = (face < font.FaceCount) ? font.Face(face) : font.Font,
                TextColor = glyphs.TextColor,
                Size = glyphs.Size,
                SyntheticBold = glyphs.SyntheticBold,
                SyntheticItalic = glyphs.SyntheticItalic,
                Baseline = glyphs.Baseline,
                Line = glyphs.Line,
                Run = glyphs.Run,
                TextStart = glyphs.GlyphStart[g],
                TextEnd = glyphs.GlyphEnd[g],
            };

            float left = glyphs.Glyphs[g].X;
            float right = left;
            for (; (g < glyphs.Glyphs.Count) && (glyphs.Glyphs[g].Font == face); g++)
            {
                GlyphPosition glyph = glyphs.Glyphs[g];
                part.Glyphs.Add(glyph);
                part.GlyphStart.Add(glyphs.GlyphStart[g]);
                part.GlyphEnd.Add(glyphs.GlyphEnd[g]);
                part.TextStart = System.Math.Min(part.TextStart, glyphs.GlyphStart[g]);
                part.TextEnd = System.Math.Max(part.TextEnd, glyphs.GlyphEnd[g]);
                left = MathF.Min(left, glyph.X);
                right = MathF.Max(right, glyph.X + glyph.Advance);
            }

            part.X = left;
            part.Width = right - left;
            layout.GlyphRuns.Add(part);
        }
    }

    /// Shifts everything laid out on `line` across by `dx`.
    public static void ShiftLine(TextLayout layout, int line, float dx)
    {
        ArgumentNullException.ThrowIfNull(layout);

        if (dx == 0.0f)
        {
            return;
        }

        foreach (LaidOutGlyphs run in layout.GlyphRuns)
        {
            if (run.Line != line)
            {
                continue;
            }

            run.X += dx;

            // In place, where the Beef's list indexer handed back a reference: a C# one hands
            // back a copy, so a glyph moved through it would move nothing.
            Span<GlyphPosition> glyphs = CollectionsMarshal.AsSpan(run.Glyphs);
            for (int g = 0; g < glyphs.Length; g++)
            {
                glyphs[g].X += dx;
            }
        }

        ShiftBoxes(layout.Icons, line, dx);
        ShiftBoxes(layout.Underlines, line, dx);
        ShiftBoxes(layout.Links, line, dx);
    }

    private static void ShiftBoxes(List<LaidOutBox> boxes, int line, float dx)
    {
        Span<LaidOutBox> span = CollectionsMarshal.AsSpan(boxes);
        for (int b = 0; b < span.Length; b++)
        {
            if (span[b].Line == line)
            {
                span[b].Rect.X += dx;
            }
        }
    }

    /// What of `boxes` on `line` lies in [from, to) across; an icon, which `whole` says, is not
    /// cut in two, and widens what stayed.
    private static void KeepBoxes(List<LaidOutBox> boxes, bool whole, int line, float from,
        float to, ref float right, ref float leftmost)
    {
        for (int b = boxes.Count - 1; b >= 0; b--)
        {
            LaidOutBox area = boxes[b];
            if (area.Line != line)
            {
                continue;
            }

            float left = MathF.Max(area.Rect.X, from);
            float boxRight = MathF.Min(area.Rect.X + area.Rect.Width, to);
            if ((boxRight <= left)
                || (whole && (((area.Rect.X < (from - 0.01f)))
                    || ((area.Rect.X + area.Rect.Width) > (to + 0.01f)))))
            {
                boxes.RemoveAt(b);
                continue;
            }

            area.Rect.X = left;
            area.Rect.Width = boxRight - left;
            boxes[b] = area;
            if (whole)
            {
                right = MathF.Max(right, boxRight);
                leftmost = MathF.Min(leftmost, left);
            }
        }
    }

    /// Keeps only what of `line` lies in [from, to) across; what straddles an edge is cut, a
    /// glyph going whole and a box being narrowed. Returns the right edge of what stayed, and
    /// sets `leftEdge` to its left edge.
    public static float KeepSpan(TextLayout layout, int line, float from, float to,
        out float leftEdge)
    {
        ArgumentNullException.ThrowIfNull(layout);

        float right = from;
        float leftmost = to;
        List<GlyphPosition> glyphs = [];
        List<int> starts = [];
        List<int> ends = [];

        foreach (LaidOutGlyphs run in layout.GlyphRuns)
        {
            if ((run.Line != line) || run.Unshaped)
            {
                continue;
            }

            glyphs.Clear();
            starts.Clear();
            ends.Clear();
            for (int g = 0; g < run.Glyphs.Count; g++)
            {
                GlyphPosition glyph = run.Glyphs[g];
                if ((glyph.X < (from - 0.01f)) || ((glyph.X + glyph.Advance) > (to + 0.01f)))
                {
                    continue;
                }

                glyphs.Add(glyph);
                starts.Add(run.GlyphStart[g]);
                ends.Add(run.GlyphEnd[g]);
                right = MathF.Max(right, glyph.X + glyph.Advance);
                leftmost = MathF.Min(leftmost, glyph.X);
            }

            if (glyphs.Count != 0)
            {
                // Its start and advance are its glyphs' that stayed.
                run.X = glyphs[0].X;
                run.Width = (glyphs[^1].X + glyphs[^1].Advance) - run.X;
            }

            run.Glyphs.Clear();
            run.Glyphs.AddRange(glyphs);
            run.GlyphStart.Clear();
            run.GlyphStart.AddRange(starts);
            run.GlyphEnd.Clear();
            run.GlyphEnd.AddRange(ends);
        }

        for (int r = layout.GlyphRuns.Count - 1; r >= 0; r--)
        {
            LaidOutGlyphs run = layout.GlyphRuns[r];
            if ((run.Line == line) && !run.Unshaped && (run.Glyphs.Count == 0))
            {
                layout.GlyphRuns.RemoveAt(r);
            }
        }

        KeepBoxes(layout.Icons, true, line, from, to, ref right, ref leftmost);
        KeepBoxes(layout.Underlines, false, line, from, to, ref right, ref leftmost);
        KeepBoxes(layout.Links, false, line, from, to, ref right, ref leftmost);

        leftEdge = leftmost;
        return right;
    }

    public static float KeepSpan(TextLayout layout, int line, float from, float to) =>
        KeepSpan(layout, line, from, to, out _);

    /// An ellipsis on `line` at x in the style of `like`.
    public static void AddEllipsis(TextLayout layout, int line, float x, LaidOutGlyphs like,
        int offset)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(like);

        if ((like.Font?.Shaper == null))
        {
            return;
        }

        LaidOutGlyphs ellipsis = new LaidOutGlyphs
        {
            Font = like.Font,
            TextColor = like.TextColor,
            Size = like.Size,
            SyntheticBold = like.SyntheticBold,
            SyntheticItalic = like.SyntheticItalic,
            Baseline = layout.Lines[line].Baseline,
            X = x,
            Line = line,
            Run = -1,
            TextStart = offset,
            TextEnd = offset,
        };

        if (!like.Font.Shaper.ShapeText(like.Font.Font, TextLayout.EllipsisFor(like.Font), x,
            ellipsis.Baseline, ellipsis.Glyphs).TryGetValue(out _))
        {
            return;
        }

        foreach (GlyphPosition g in ellipsis.Glyphs)
        {
            ellipsis.Width += g.Advance;
            ellipsis.GlyphStart.Add(offset);
            ellipsis.GlyphEnd.Add(offset);
        }

        layout.GlyphRuns.Add(ellipsis);
    }

    public static float EllipsisWidth(LaidOutGlyphs like) =>
        (like.Font != null) ? like.Font.Font.MeasureString(TextLayout.EllipsisFor(like.Font))
            : 0.0f;

    /// What of `tail`'s line `line` moves into `layout`, shifted across by `shift`: its shaped
    /// glyph runs, taken from the tail, and its boxes.
    ///
    /// The Beef nulled each run's slot in the tail so that the tail's destructor would not delete
    /// what had moved. Nothing is deleted here, so the runs are simply removed from the tail.
    private static void MoveTail(TextLayout tail, TextLayout layout, int line, float shift)
    {
        for (int r = tail.GlyphRuns.Count - 1; r >= 0; r--)
        {
            LaidOutGlyphs run = tail.GlyphRuns[r];
            if ((run.Line != line) || run.Unshaped)
            {
                continue;
            }

            run.X += shift;
            Span<GlyphPosition> glyphs = CollectionsMarshal.AsSpan(run.Glyphs);
            for (int g = 0; g < glyphs.Length; g++)
            {
                glyphs[g].X += shift;
            }

            layout.GlyphRuns.Add(run);
            tail.GlyphRuns.RemoveAt(r);
        }

        MoveTailBoxes(tail.Icons, layout.Icons, line, shift);
        MoveTailBoxes(tail.Underlines, layout.Underlines, line, shift);
        MoveTailBoxes(tail.Links, layout.Links, line, shift);
    }

    private static void MoveTailBoxes(List<LaidOutBox> from, List<LaidOutBox> to, int line,
        float shift)
    {
        foreach (LaidOutBox box in from)
        {
            if (box.Line != line)
            {
                continue;
            }

            LaidOutBox area = box;
            area.Rect.X += shift;
            to.Add(area);
        }
    }

    /// Ends `line` in an ellipsis where it passes `maxWidth`, and always when `forced`, which is
    /// the clamp having cut the lines after it, at its end, start or middle. The line is still
    /// unaligned, from 0.
    public static void Ellipsize(TextLayout layout, int line, float maxWidth, TextOverflow mode,
        bool forced, bool rightToLeft = false)
    {
        ArgumentNullException.ThrowIfNull(layout);

        LaidOutGlyphs? first = null;
        LaidOutGlyphs? last = null;
        foreach (LaidOutGlyphs run in layout.GlyphRuns)
        {
            if ((run.Line == line) && !run.Unshaped && (run.Glyphs.Count != 0))
            {
                first ??= run;
                last = run;
            }
        }

        if (last == null)
        {
            // Nothing shaped to cut.
            return;
        }

        // Copies: the runs change below.
        LaidOutGlyphs firstStyle = new LaidOutGlyphs();
        firstStyle.Set(first!);
        LaidOutGlyphs lastStyle = new LaidOutGlyphs();
        lastStyle.Set(last);

        float width = layout.Lines[line].Width;
        if (forced)
        {
            // A clamped paragraph ends at its end, which is its left in right to left.
            mode = rightToLeft ? TextOverflow.EllipsisStart : TextOverflow.Ellipsis;
        }

        float e = EllipsisWidth((mode == TextOverflow.EllipsisStart) ? firstStyle : lastStyle);
        float room = MathF.Max(0.0f, maxWidth - e);

        Span<LaidOutLine> lines = CollectionsMarshal.AsSpan(layout.Lines);
        if (mode == TextOverflow.Ellipsis)
        {
            float limit = (forced && ((width + e) <= maxWidth)) ? width : room;
            float right = KeepSpan(layout, line, 0.0f, limit);
            AddEllipsis(layout, line, right, lastStyle, lines[line].End);
            lines[line].Width = right + e;
        }
        else if (mode == TextOverflow.EllipsisStart)
        {
            // The tail from where its first whole glyph starts, moved up to the ellipsis.
            float cut = width - room;
            KeepSpan(layout, line, cut, width + 1.0f, out float kept);
            ShiftLine(layout, line, e - kept);
            AddEllipsis(layout, line, 0.0f, firstStyle, lines[line].Start);
            lines[line].Width = (width - kept) + e;
        }
        else
        {
            // A head and a tail of half the room each, the ellipsis between. The tail moves next
            // to the head: kept apart, then shifted.
            float half = room * 0.5f;
            float tailFrom = width - half;
            TextLayout tail = new TextLayout();
            tail.Set(layout);
            float headRight = KeepSpan(layout, line, 0.0f, half);
            KeepSpan(tail, line, tailFrom, width + 1.0f, out float tailLeft);
            float shift = (headRight + e) - tailLeft;
            MoveTail(tail, layout, line, shift);
            AddEllipsis(layout, line, headRight, lastStyle, lines[line].Start);
            lines[line].Width = headRight + e + (width - tailLeft);
        }

        lines[line].Ellipsized = true;
    }

    /// The lines LayOutText makes as it walks its pieces: where the current line starts, how far
    /// across it has come, and where the next line's text starts. Its lists are borrowed.
    public partial struct LineBuilder
    {
        public List<TextPiece>? Pieces = null;
        public TextLayout? Layout = null;
        public TextLayoutStyle? Style = null;

        /// Sizes a line with nothing on it and no break of its own.
        public TextPiece Empty = new TextPiece();

        /// Each line's first piece.
        public List<int>? LineFirstPiece = null;

        public int LineStart = 0;
        public float X = 0.0f;

        /// Where the next line's text starts.
        public int NextOffset = 0;

        public LineBuilder()
        {
        }

        /// Ends the line at piece `end`: the pieces from LineStart before it are on it.
        public void FinishLine(int end)
        {
            List<TextPiece> pieces = Pieces!;
            TextLayout layout = Layout!;
            TextLayoutStyle style = Style!;

            LineFirstPiece!.Add(LineStart);
            LaidOutLine line = new LaidOutLine { Top = layout.Height };

            float ascent = 0.0f;
            float descent = 0.0f;
            float gap = 0.0f;
            bool any = false;
            for (int p = LineStart; p < end; p++)
            {
                ascent = MathF.Max(ascent, pieces[p].Ascent);
                descent = MathF.Max(descent, pieces[p].Descent);
                gap = MathF.Max(gap, pieces[p].Gap);
                any = any || !pieces[p].LineBreak;
            }

            if (!any)
            {
                // A line with nothing on it is as tall as its break's font, or the base font's.
                TextPiece sized = (end > LineStart) ? pieces[LineStart] : Empty;
                ascent = sized.Ascent;
                descent = sized.Descent;
                gap = sized.Gap;
            }

            if (style.LineHeight > 0.0f)
            {
                // CSS's half-leading: the line's extra height, or what it lacks, split above and
                // below.
                line.Height = style.LineHeight;
                line.Baseline = line.Top + ((style.LineHeight - (ascent + descent)) * 0.5f)
                    + ascent;
            }
            else
            {
                line.Height = ascent + descent + gap;
                line.Baseline = line.Top + ascent;
            }

            line.Width = X;
            for (int p = end; p > LineStart; p--)
            {
                if (pieces[p - 1].LineBreak)
                {
                    continue;
                }

                line.Width -= pieces[p - 1].TrailingSpace;
                break;
            }

            line.Start = NextOffset;
            line.End = NextOffset;

            Span<TextPiece> span = CollectionsMarshal.AsSpan(pieces);
            for (int p = LineStart; p < end; p++)
            {
                span[p].Line = layout.Lines.Count;
                if (span[p].LineBreak)
                {
                    line.End = span[p].Start;
                    NextOffset = span[p].Start + 1;
                }
                else
                {
                    line.End = span[p].Start
                        + (span[p].Icon ? TextLayout.IconTextLength : span[p].Text.Length);
                    NextOffset = line.End;
                }
            }

            layout.Lines.Add(line);
            layout.Height += line.Height;
            LineStart = end;
            X = 0.0f;
        }
    }
}
