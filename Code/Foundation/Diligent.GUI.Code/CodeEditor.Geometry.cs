using System;
using Diligent.Core;
using CoreMath = Diligent.Core.Math;

namespace Diligent.GUI;

// The code editor's geometry (its own space), the lines it lays out, and the tokens it keeps per
// line.
public partial class CodeEditor
{
    public float LineHeight
    {
        get
        {
            float height = m_measure.LineHeight;
            return (height > 0.0f) ? height : 16.0f;
        }
    }

    /// Where the text starts across: past the gutter and its gap.
    public float TextLeft => ContentBounds.X + GutterWidth;

    public float GutterWidth
    {
        get
        {
            uint digits = 1;
            for (uint n = m_doc.LineCount; n >= 10; n /= 10)
            {
                digits++;
            }

            return MarkerColumn + (System.Math.Max(digits, 3u) * DigitWidth())
                + (2.0f * GutterPad) + FoldColumn + TextGap;
        }
    }

    /// The current line, to a screen reader.
    [GuiProperty("", GuiPropertyFlags.None, "value")]
    public string AccessValue => m_doc.LineText(Primary.Head.Line);

    // Platform text input while focused, at the primary caret.
    public override bool WantsTextInput => IsTreeEnabled && !m_readOnly;

    /// The position nearest a point.
    public CodePosition PositionAt(Float2 local)
    {
        Rect content = ContentBounds;
        Float2 shift = ScrollShift;
        float row = (local.Y - content.Y + shift.Y) / LineHeight;
        if (row < 0.0f)
        {
            return new CodePosition(0, 0);
        }

        if ((uint)row >= RowCount)
        {
            return m_doc.End();
        }

        uint line = LineOfRow((uint)row, out uint sub);
        return new CodePosition(line, ColumnAt(line, sub, local.X - TextLeft + shift.X));
    }

    /// A position's caret: its left, top and the line's height.
    public Rect CaretRect(CodePosition at)
    {
        CodePosition clamped = m_doc.Clamp(at);
        Rect content = ContentBounds;
        Float2 shift = ScrollShift;
        float lh = LineHeight;
        Place place = PlaceOf(clamped);
        return new Rect(
            TextLeft + place.X - shift.X,
            content.Y + (place.Row * lh) - shift.Y,
            1.5f,
            lh);
    }

    /// Scrolls by the least that shows the primary caret.
    public void ScrollToCaret()
    {
        Rect content = ContentBounds;
        if (content.Height <= 0.0f)
        {
            return;
        }

        CodePosition at = m_doc.Clamp(Primary.Head);
        float lh = LineHeight;
        Float2 offset = ScrollOffset;
        Place place = PlaceOf(at);
        float top = place.Row * lh;
        if (top < offset.Y)
        {
            offset.Y = top;
        }
        else if (top + lh > offset.Y + content.Height)
        {
            offset.Y = top + lh - content.Height;
        }

        float x = place.X;
        float room = content.Width - GutterWidth;
        if (x < offset.X)
        {
            offset.X = CoreMath.Max(0.0f, x - (room * 0.25f));
        }
        else if (x + DigitWidth() > offset.X + room)
        {
            offset.X = x + DigitWidth() - room + (room * 0.25f);
        }

        ScrollOffset = offset;
    }

    /// The lines in view now, first to last (inclusive).
    public void VisibleLines(out uint first, out uint last)
    {
        Rect content = ContentBounds;
        float top = ScrollShift.Y;
        float lh = LineHeight;
        uint rows = RowCount;
        first = LineOfRow(System.Math.Min((uint)CoreMath.Max(0.0f, top / lh), rows - 1));
        last = LineOfRow(System.Math.Min(
            (uint)CoreMath.Max(0.0f, (top + content.Height) / lh), rows - 1));
    }

    public override bool GetTextInputArea(out Rect outArea, out float outCaretX)
    {
        Rect caret = CaretRect(Primary.Head);
        outArea = new Rect(
            caret.X, caret.Y, CoreMath.Max(1.0f, ComposedWidth()), caret.Height);
        outCaretX = caret.X;
        return true;
    }

    private static bool IsNameChar(char c) =>
        ((c >= 'a') && (c <= 'z')) || ((c >= 'A') && (c <= 'Z'))
            || ((c >= '0') && (c <= '9')) || (c == '_') || (c >= 0x80);

    private static uint IndentOf(ReadOnlySpan<char> text)
    {
        uint n = 0;
        while (((int)n < text.Length) && ((text[(int)n] == ' ') || (text[(int)n] == '\t')))
        {
            n++;
        }

        return n;
    }

    // `part` as rich text's plain text ("[[" a "["), appended to `markup`.
    private static void AppendEscaped(System.Text.StringBuilder markup, ReadOnlySpan<char> part)
    {
        for (int i = 0; i < part.Length; i++)
        {
            _ = (part[i] == '[') ? markup.Append("[[") : markup.Append(part[i]);
        }
    }

    private static uint ShownColumn(LineView view, uint column)
    {
        if (view.ShownAt.Count == 0)
        {
            return System.Math.Min(column, (uint)view.Shown.Length);
        }

        return view.ShownAt[System.Math.Min((int)column, view.ShownAt.Count - 1)];
    }

    private static uint ColumnOfShown(LineView view, uint shown)
    {
        if (view.ShownAt.Count == 0)
        {
            return shown;
        }

        // The column whose place is nearest (inside a tab's spaces: the nearer side).
        uint column = 0;
        while (((int)column + 1 < view.ShownAt.Count)
            && (view.ShownAt[(int)column + 1] <= shown))
        {
            column++;
        }

        if (((int)column + 1 < view.ShownAt.Count)
            && (shown - view.ShownAt[(int)column] > view.ShownAt[(int)column + 1] - shown))
        {
            column++;
        }

        return column;
    }

    // === The document's changes ===

    private void Attach(CodeDocument document)
    {
        m_doc = document;
        m_views.Clear();
        m_foldRangesVersion = ulong.MaxValue;
        m_rowsVersion = ulong.MaxValue;
        m_widestVersion = ulong.MaxValue;
        m_widest = 0.0f;
        m_listener = m_doc.AddChangeListener(DocumentChanged);
    }

    private void Detach()
    {
        m_doc.RemoveChangeListener(m_listener);

        // Its marks are the document's places: they go with it.
        ClearDiagnosticAnchors();
        foreach (Marker marker in m_markers)
        {
            m_doc.RemoveAnchor(marker.Anchor);
        }

        m_markers.Clear();
        foreach (CodeAnchorId anchor in m_folded)
        {
            m_doc.RemoveAnchor(anchor);
        }

        m_folded.Clear();
    }

    private void DocumentChanged(CodeChange change)
    {
        // The tokens of the lines below move with them; the changed lines' go; what follows a
        // change is checked again from there (its state may differ now).
        int lexFirst = System.Math.Min((int)change.FirstLine, m_lex.Count);
        int lexRemoved = System.Math.Min((int)change.RemovedLines, m_lex.Count - lexFirst);
        for (int i = 0; i < lexRemoved; i++)
        {
            m_lex.RemoveAt(lexFirst);
        }

        for (uint i = 0; (i < change.InsertedLines) && (lexFirst <= m_lex.Count); i++)
        {
            m_lex.Insert(lexFirst, new LineLex());
        }

        m_cleanTo = System.Math.Min(m_cleanTo, change.FirstLine);

        // The host's fold ranges go with their lines.
        for (int i = m_hostRanges.Count - 1; i >= 0; i--)
        {
            CodeFoldRange r = m_hostRanges[i];
            r.First = CodeDocument.Moved(
                new CodePosition(r.First, 0),
                CodeBias.Right,
                change.Replaced,
                change.End).Line;
            r.Last = CodeDocument.Moved(
                new CodePosition(r.Last, 0),
                CodeBias.Right,
                change.Replaced,
                change.End).Line;
            if (r.Last <= r.First)
            {
                m_hostRanges.RemoveAt(i);
            }
            else
            {
                m_hostRanges[i] = r;
            }
        }

        // Its selections go through the edit (one another view made; its own edits set them
        // after).
        for (int i = 0; i < m_selections.Count; i++)
        {
            CodeSelection sel = m_selections[i];
            m_selections[i] = new CodeSelection(
                CodeDocument.Moved(
                    sel.Anchor, CodeBias.Right, change.Replaced, change.End),
                CodeDocument.Moved(sel.Head, CodeBias.Right, change.Replaced, change.End));
        }

        // The views below the change move with their lines; the changed ones go.
        int first = System.Math.Min((int)change.FirstLine, m_views.Count);
        int removed = System.Math.Min((int)change.RemovedLines, m_views.Count - first);
        for (int i = 0; i < removed; i++)
        {
            m_views.RemoveAt(first);
        }

        for (uint i = 0; (i < change.InsertedLines) && (first <= m_views.Count); i++)
        {
            m_views.Insert(first, null);
        }

        RequestLayout();
        Invalidate();
    }

    // === Lines laid out ===

    // A line's view, laid out (made, or remade when its text changed).
    private LineView View(uint line)
    {
        while (m_views.Count < (int)m_doc.LineCount)
        {
            m_views.Add(null);
        }

        LineView? found = m_views[(int)line];
        if (found == null)
        {
            found = new LineView();
            m_views[(int)line] = found;
        }

        LineView view = found;
        ulong hash = m_doc.LineHash(line);
        ulong stamp = 0;
        if (m_language != null)
        {
            EnsureLexed(line);
            stamp = m_lex[(int)line].Stamp;
        }

        if (view.Laid && (view.Hash == hash) && (view.TabSize == m_tabSize)
            && (view.LexStamp == stamp))
        {
            return view;
        }

        view.LexStamp = stamp;
        view.Laid = true;
        view.Hash = hash;
        view.TabSize = m_tabSize;
        view.ShownAt.Clear();
        string text = m_doc.LineText(line);
        bool tabs = false;
        for (int i = 0; (i < text.Length) && !tabs; i++)
        {
            tabs = text[i] == '\t';
        }

        int cut = System.Math.Min(text.Length, (int)LongestLaidOut);
        if (!tabs)
        {
            view.Shown = text[..cut];
        }
        else
        {
            System.Text.StringBuilder shown = new System.Text.StringBuilder();

            // Characters before, for the tab stops.
            uint visual = 0;
            for (int i = 0; i < cut; i++)
            {
                view.ShownAt.Add((uint)shown.Length);
                char c = text[i];
                if (c == '\t')
                {
                    uint spaces = m_tabSize - (visual % m_tabSize);
                    _ = shown.Append(' ', (int)spaces);
                    visual += spaces;
                    continue;
                }

                _ = shown.Append(c);
                if (!char.IsLowSurrogate(c))
                {
                    visual++;
                }
            }

            view.Shown = shown.ToString();
            for (int i = cut; i <= text.Length; i++)
            {
                view.ShownAt.Add((uint)view.Shown.Length);
            }
        }

        m_styleText?.Invoke(view.Glyphs);
        if (m_wrap)
        {
            view.Glyphs.WhiteSpace = TextWhiteSpace.PreWrap;
            view.Glyphs.BreakWords = true;
        }

        if (m_language == null)
        {
            view.Glyphs.SetString(view.Shown);
        }
        else
        {
            // Its tokens as the core's rich text: each run in its token's colour ("[[" a "[").
            System.Text.StringBuilder markup = new System.Text.StringBuilder();
            string shown = view.Shown;
            uint done = 0;
            foreach (CodeSpan span in m_lex[(int)line].Spans)
            {
                uint from = ShownColumn(view, span.Start);
                uint to = ShownColumn(view, span.End);
                if ((int)from >= shown.Length)
                {
                    break;
                }

                if (from > done)
                {
                    AppendEscaped(markup, shown.AsSpan((int)done, (int)(from - done)));
                }

                ReadOnlySpan<char> part = shown.AsSpan(
                    (int)from, System.Math.Min((int)to, shown.Length) - (int)from);
                if (span.Token == CodeToken.Text)
                {
                    AppendEscaped(markup, part);
                }
                else
                {
                    Color c = TokenColor(span.Token);
                    const string hex = "0123456789abcdef";
                    float[] channels = [c.R, c.G, c.B, c.A];
                    _ = markup.Append("[color=#");
                    for (int k = 0; k < 4; k++)
                    {
                        uint v = (uint)((CoreMath.Clamp(channels[k], 0.0f, 1.0f) * 255.0f)
                            + 0.5f);
                        _ = markup.Append(hex[(int)(v >> 4)]);
                        _ = markup.Append(hex[(int)(v & 15)]);
                    }

                    _ = markup.Append(']');
                    AppendEscaped(markup, part);
                    _ = markup.Append("[/color]");
                }

                done = System.Math.Min(to, (uint)shown.Length);
            }

            if ((int)done < shown.Length)
            {
                AppendEscaped(markup, shown.AsSpan((int)done));
            }

            view.Glyphs.SetMarkup(markup.ToString());
        }

        m_widest = CoreMath.Max(m_widest, view.Glyphs.LayoutFor(default).Width);
        return view;
    }

    private float DigitWidth()
    {
        float width = m_measure.LayoutFor(default).Width / 10.0f;
        return (width > 0.0f) ? width : 8.0f;
    }

    // A line laid out: at the wrap width while wrapping, else unbounded.
    private TextLayout LayoutOf(LineView view) =>
        view.Glyphs.LayoutFor(new Rect(0.0f, 0.0f, m_wrap ? m_wrapWidth : 0.0f, 0.0f));

    // How many rows a line shown takes: one, or its wrapped lines.
    private uint RowsOf(uint line)
    {
        if (!m_wrap)
        {
            return 1;
        }

        return System.Math.Max(1u, (uint)LayoutOf(View(line)).Lines.Count);
    }

    private Place PlaceOf(CodePosition at)
    {
        LineView view = View(at.Line);
        TextLayout layout = LayoutOf(view);
        uint shown = ShownColumn(view, at.Column);
        if (layout.Lines.Count == 0)
        {
            return new Place(0.0f, RowOfLine(at.Line));
        }

        int sub = layout.LineOf((int)shown);
        float x = layout.CaretXOnLine((int)shown, sub);
        return new Place(
            x, RowOfLine(at.Line) + (IsLineHidden(at.Line) ? 0u : (uint)sub));
    }

    private float XOf(CodePosition at) => PlaceOf(at).X;

    // The column nearest `x` across on row `sub` of `line`.
    private uint ColumnAt(uint line, uint sub, float x)
    {
        LineView view = View(line);
        TextLayout layout = LayoutOf(view);
        if (layout.Lines.Count == 0)
        {
            return 0;
        }

        int shown = layout.OffsetOnLine(
            System.Math.Min((int)sub, layout.Lines.Count - 1), x);
        return m_doc.Clamp(
            new CodePosition(line, ColumnOfShown(view, (uint)shown))).Column;
    }

    private uint ColumnAtX(uint line, float x) => ColumnAt(line, 0, x);

    // Each row a run of `line` covers, from column `from` to `to`: across from x0 to x1, on its
    // row. A run going on past a row's end to the next fills to the row's end; `toEnd` (a
    // selection going on to the next line) carries the last on a little past the text.
    private void ForEachRun(uint line, uint from, uint to, bool toEnd,
        System.Action<float, float, uint> fn)
    {
        LineView view = View(line);
        TextLayout layout = LayoutOf(view);
        int a = (int)ShownColumn(view, from);
        int b = (int)ShownColumn(view, to);
        uint row = RowOfLine(line);
        if (layout.Lines.Count == 0)
        {
            fn(0.0f, toEnd ? (DigitWidth() * 0.5f) : 0.0f, row);
            return;
        }

        for (int i = 0; i < layout.Lines.Count; i++)
        {
            LaidOutLine l = layout.Lines[i];
            bool last = i + 1 == layout.Lines.Count;
            if ((b < l.Start) || (a > l.End))
            {
                // Wholly on another row.
                continue;
            }

            if (!last && (a == l.End) && (b > a) && (layout.Lines[i + 1].Start == l.End))
            {
                // Starts where a word broke: on the next row.
                continue;
            }

            if ((i > 0) && (b == l.Start) && (a < l.Start) && !(last && toEnd))
            {
                // Ends where this row starts.
                continue;
            }

            int s = System.Math.Max(a, l.Start);
            int e = System.Math.Min(b, l.End);
            float x0 = layout.CaretXOnLine(s, i);
            float x1 = layout.CaretXOnLine(System.Math.Max(s, e), i);
            if ((b > l.End) && !last)
            {
                // On to the next row.
                x1 = CoreMath.Max(x1, l.Left + l.Width);
            }

            if (last && toEnd)
            {
                x1 += DigitWidth() * 0.5f;
            }

            fn(x0, x1, row + (uint)i);
        }
    }

    private float ComposedWidth() =>
        (m_composition.Length == 0) ? 0.0f : m_compositionText.LayoutFor(default).Width;

    private uint LineEnd(uint line) => (uint)m_doc.LineText(line).Length;

    // A folded line's placeholder, after its text (local space).
    private Rect PlaceholderRect(uint line)
    {
        Rect end = CaretRect(
            new CodePosition(line, (uint)m_doc.LineText(line).Length));
        float width = m_foldText.LayoutFor(default).Width + 8.0f;
        return new Rect(
            end.X + (DigitWidth() * 0.5f), end.Y + 1.0f, width, end.Height - 2.0f);
    }

    // === Tokens ===

    // Tokenizes from the first line not known to agree with the one before, up to `line`: a line
    // is tokenized again where its text changed or its entry state did; the rest keep their
    // tokens.
    private void EnsureLexed(uint line)
    {
        if (m_language == null)
        {
            return;
        }

        while (m_lex.Count < (int)m_doc.LineCount)
        {
            m_lex.Add(new LineLex());
        }

        for (uint i = m_cleanTo; (i <= line) && (i < m_doc.LineCount); i++)
        {
            CodeLexState entry = (i == 0) ? default : m_lex[(int)i - 1].Exit;
            LineLex lex = m_lex[(int)i];
            ulong hash = m_doc.LineHash(i);
            if (lex.Valid && (lex.Hash == hash) && (lex.Entry == entry))
            {
                continue;
            }

            lex.Valid = true;
            lex.Hash = hash;
            lex.Entry = entry;
            CodeLexState state = entry;
            m_language.Tokenize(m_doc.LineText(i), ref state, lex.Spans);
            lex.Exit = state;
            lex.Stamp++;
            m_tokenized++;
        }

        m_cleanTo = System.Math.Max(
            m_cleanTo, System.Math.Min(line + 1, m_doc.LineCount));
    }

    // A token's colour: its part's, else the text's.
    private Color TokenColor(CodeToken token)
    {
        if (token == CodeToken.Text)
        {
            return TextColor;
        }

        PartStyle part = GetPartStyle(Coding.CodeTokenName(token));
        return part.HasColor ? part.TextColor : TextColor;
    }

    // The token of the character before `at` on its line (what a caret is "in").
    private CodeToken TokenBefore(CodePosition at)
    {
        if ((m_language == null) || (at.Column == 0))
        {
            return CodeToken.Text;
        }

        foreach (CodeSpan span in TokensOf(at.Line))
        {
            if ((span.Start < at.Column) && (at.Column <= span.End))
            {
                return span.Token;
            }
        }

        return CodeToken.Text;
    }

    private CodeToken TokenAtColumn(uint line, uint column)
    {
        if (m_language == null)
        {
            return CodeToken.Text;
        }

        foreach (CodeSpan span in TokensOf(line))
        {
            if ((span.Start <= column) && (column < span.End))
            {
                return span.Token;
            }
        }

        return CodeToken.Text;
    }

    private int PageLines() =>
        System.Math.Max(1, (int)(ContentBounds.Height / LineHeight) - 1);
}
