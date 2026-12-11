using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Core;
using Diligent.VG;
using CoreMath = Diligent.Core.Math;

namespace Diligent.GUI;

// What the code editor measures, places and draws: its scroll extent and find bar, the lines in
// view with their selections, matches, brackets, diagnostics, carets and whitespace, and the
// gutter's numbers, markers and chevrons.
public partial class CodeEditor
{
    public override void CollectStyleParts(List<string> outParts)
    {
        ArgumentNullException.ThrowIfNull(outParts);

        outParts.Add("gutter");
        outParts.Add("line-number");
        outParts.Add("current-line-number");
        outParts.Add("current-line");
        outParts.Add("selection");
        outParts.Add("caret");
        outParts.Add("composition");
        outParts.Add("bracket-match");
        outParts.Add("find-match");
        outParts.Add("find-current");
        outParts.Add("fold");
        outParts.Add("fold-placeholder");
        outParts.Add("whitespace");
        foreach (string part in CodeEditorDetail.Marks)
        {
            outParts.Add(part);
        }

        for (int i = 1; i < (int)CodeToken.Count; i++)
        {
            outParts.Add(Coding.CodeTokenName((CodeToken)i));
        }
    }

    public override void OnLayout()
    {
        // Not the base's: it places its one child (the find bar) itself, and its children's extent
        // is not what it scrolls over (laying them out would clamp the scroll to it). What it
        // scrolls over: every line down; across, the widest line laid out yet, else each line's
        // length at the width of a digit (an estimate a wider line laid out corrects).
        float digit = DigitWidth();
        if (m_widestVersion != m_doc.Version)
        {
            m_widestVersion = m_doc.Version;
            m_estimated = 0.0f;
            for (uint line = 0; line < m_doc.LineCount; line++)
            {
                m_estimated = CoreMath.Max(
                    m_estimated,
                    System.Math.Min(m_doc.LineText(line).Length, (int)LongestLaidOut)
                        * digit);
            }
        }

        Rect content = ContentBounds;

        // Wrapping: at the text's width (a digit short of the edge), nothing to scroll across.
        if (m_wrap)
        {
            float wrap = CoreMath.Max(
                digit * 8.0f, content.Width - GutterWidth - digit);
            if (wrap != m_wrapWidth)
            {
                m_wrapWidth = wrap;
                Invalidate();
            }
        }

        float width = m_wrap
            ? content.Width
            : (GutterWidth + CoreMath.Max(m_estimated, m_widest) + (digit * 2.0f));
        float height = (RowCount * LineHeight)
            + CoreMath.Max(0.0f, content.Height - LineHeight);
        SetScrollExtent(new Float2(width, height));

        // The find bar over the top end corner, still as the code scrolls under it.
        if (m_findBar.Displayed)
        {
            LayoutConstraints constraints = new LayoutConstraints
            {
                Max = new Float2(content.Width, content.Height),
            };

            Float2 size = m_findBar.Measure(constraints);
            Float2 shift = ScrollShift;
            float x = IsRightToLeft
                ? (content.X + 8.0f)
                : (content.Right - size.X - 16.0f);
            m_findBar.Arrange(new Rect(
                x + shift.X, content.Y + 2.0f + shift.Y, size.X, size.Y));
        }
    }

    protected override void OnTextStyleChange()
    {
        m_styleText = text =>
        {
            text.Font = Font;
            text.SetFontSelection(
                FontService, GetTextStyle().FontFamily, GetTextStyle().Selection);
            text.Color = TextColor;
            text.WhiteSpace = TextWhiteSpace.Pre;
            text.Direction = new ParagraphDirection(
                Diligent.Fonts.TextDirection.LeftToRight, false);
        };

        m_styleText(m_measure);
        m_measure.SetString("0000000000");
        m_styleText(m_foldText);
        m_foldText.SetString("...");
        m_views.Clear();
        RequestLayout();
        Invalidate();
    }

    // A token's colour changed: its lines are coloured again.
    protected override void OnPartStyleChange(ReadOnlySpan<char> part)
    {
        base.OnPartStyleChange(part);
        m_views.Clear();
        Invalidate();
    }

    public override void OnDraw(DrawContext ctx, Rect localBounds)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        base.OnDraw(ctx, localBounds);
        Rect content = ContentBounds;
        Float2 shift = ScrollShift;
        float lh = LineHeight;
        float gutter = GutterWidth;
        Rect textArea = new Rect(
            content.X + gutter,
            content.Y,
            CoreMath.Max(0.0f, content.Width - gutter),
            content.Height);
        Color gutterColor = PartColor("gutter", new Color(0.0f, 0.0f, 0.0f, 0.0f));
        Color numberColor = PartTextColor(
            "line-number", new Color(0.5f, 0.53f, 0.6f, 1.0f));
        Color currentNumber = PartTextColor("current-line-number", TextColor);

        // The sheet's (none by default).
        Color currentLine = PartColor("current-line", new Color(0.0f, 0.0f, 0.0f, 0.0f));
        Color selectionColor = PartColor(
            "selection", new Color(0.25f, 0.45f, 0.8f, 0.45f));
        Color caretColor = PartColor("caret", TextColor);

        VisibleLines(out uint first, out uint last);
        CodePosition primary = m_doc.Clamp(Primary.Head);
        float RowTop(uint line) => content.Y + (RowOfLine(line) * lh) - shift.Y;
        float textX = textArea.X - shift.X;

        ctx.PushClip(content);

        // The primary caret's line, across the whole view.
        if (Primary.IsEmpty && (primary.Line >= first) && (primary.Line <= last)
            && (currentLine.A > 0.0f))
        {
            ctx.VG.FillRect(
                new Rectangle(
                    content.X, RowTop(primary.Line), content.Width,
                    lh * RowsOf(primary.Line)),
                currentLine);
        }

        // The line the debugger stands on, across the view.
        foreach (Marker marker in m_markers)
        {
            if (string.Equals(marker.Kind, "execution", StringComparison.Ordinal))
            {
                uint line = m_doc.GetAnchor(marker.Anchor).Line;
                if ((line >= first) && (line <= last) && !IsLineHidden(line))
                {
                    ctx.VG.FillRect(
                        new Rectangle(
                            content.X, RowTop(line), content.Width, lh * RowsOf(line)),
                        PartColor(
                            "execution-line", new Color(0.9f, 0.75f, 0.2f, 0.15f)));
                }
            }
        }

        ctx.PushClip(textArea);
        DrawMatches(ctx, first, last, content, shift, lh, textX);
        DrawSelections(ctx, first, last, content, shift, lh, textX, selectionColor);
        DrawBrackets(ctx, primary, first, last, content, shift, lh, textX);
        DrawLines(ctx, first, last, lh, textX, numberColor, RowTop);
        DrawDiagnostics(ctx, first, last, content, shift, lh, textX);
        DrawComposition(ctx, primary, lh);
        DrawCarets(ctx, primary, first, last, content, shift, lh, textX, caretColor);
        ctx.PopClip();

        // The gutter: still across, the numbers right aligned.
        if (gutterColor.A > 0.0f)
        {
            ctx.VG.FillRect(
                new Rectangle(content.X, content.Y, gutter, content.Height), gutterColor);
        }

        DrawGutterMarks(ctx, first, last, content, lh, RowTop);
        DrawChevrons(ctx, first, last, content, gutter, lh, numberColor, RowTop);
        DrawNumbers(
            ctx, first, last, content, gutter, lh, primary, numberColor, currentNumber,
            RowTop);
        ctx.PopClip();
    }

    private Color PartColor(ReadOnlySpan<char> name, Color fallback)
    {
        PartStyle part = GetPartStyle(name);
        Color color = part.HasBackground ? part.Box.BackgroundColor : fallback;
        color.A *= part.Opacity;
        return color;
    }

    private Color PartTextColor(ReadOnlySpan<char> name, Color fallback)
    {
        PartStyle part = GetPartStyle(name);
        return part.HasColor ? part.TextColor : fallback;
    }

    // The find bar's matches in view, the current one stronger.
    private void DrawMatches(DrawContext ctx, uint first, uint last, Rect content, Float2 shift,
        float lh, float textX)
    {
        if (!m_findBar.Displayed || (m_findBar.GetMode() == CodeFindBar.FindMode.GoToLine))
        {
            return;
        }

        RefreshMatches();
        Color matchColor = PartColor("find-match", new Color(0.85f, 0.65f, 0.2f, 0.3f));
        Color currentColor = PartColor(
            "find-current", new Color(0.95f, 0.7f, 0.2f, 0.6f));
        CodeRange current = Primary.Range;
        foreach (CodeRange r in m_matches)
        {
            if (r.End.Line < first)
            {
                continue;
            }

            if (r.Start.Line > last)
            {
                break;
            }

            for (uint line = System.Math.Max(r.Start.Line, first);
                line <= System.Math.Min(r.End.Line, last);
                line++)
            {
                if (IsLineHidden(line))
                {
                    continue;
                }

                Color fill = (r == current) ? currentColor : matchColor;
                ForEachRun(
                    line,
                    (line == r.Start.Line) ? r.Start.Column : 0,
                    (line == r.End.Line) ? r.End.Column : LineEnd(line),
                    false,
                    (x0, x1, row) => ctx.VG.FillRect(
                        new Rectangle(
                            textX + x0,
                            content.Y + (row * lh) - shift.Y,
                            CoreMath.Max(1.0f, x1 - x0),
                            lh),
                        fill));
            }
        }
    }

    private void DrawSelections(DrawContext ctx, uint first, uint last, Rect content,
        Float2 shift, float lh, float textX, Color selectionColor)
    {
        foreach (CodeSelection s in m_selections)
        {
            if (s.IsEmpty)
            {
                continue;
            }

            CodeRange r = s.Range;
            for (uint line = System.Math.Max(r.Start.Line, first);
                line <= System.Math.Min(r.End.Line, last);
                line++)
            {
                if (IsLineHidden(line))
                {
                    continue;
                }

                ForEachRun(
                    line,
                    (line == r.Start.Line) ? r.Start.Column : 0,
                    (line == r.End.Line) ? r.End.Column : LineEnd(line),
                    line != r.End.Line,
                    (x0, x1, row) => ctx.VG.FillRect(
                        new Rectangle(
                            textX + x0,
                            content.Y + (row * lh) - shift.Y,
                            CoreMath.Max(0.0f, x1 - x0),
                            lh),
                        selectionColor));
            }
        }
    }

    // The bracket by the primary caret and its match, marked.
    private void DrawBrackets(DrawContext ctx, CodePosition primary, uint first, uint last,
        Rect content, Float2 shift, float lh, float textX)
    {
        if (!Primary.IsEmpty
            || !FindMatchingBracket(primary, out CodeRange bracket, out CodeRange match))
        {
            return;
        }

        Color mark = PartColor("bracket-match", new Color(0.5f, 0.6f, 0.75f, 0.35f));
        CodeRange[] both = [bracket, match];
        foreach (CodeRange r in both)
        {
            if ((r.Start.Line >= first) && (r.Start.Line <= last)
                && !IsLineHidden(r.Start.Line))
            {
                ForEachRun(
                    r.Start.Line,
                    r.Start.Column,
                    r.End.Column,
                    false,
                    (x0, x1, row) => ctx.VG.FillRect(
                        new Rectangle(
                            textX + x0, content.Y + (row * lh) - shift.Y, x1 - x0, lh),
                        mark));
            }
        }
    }

    private void DrawLines(DrawContext ctx, uint first, uint last, float lh, float textX,
        Color numberColor, System.Func<uint, float> rowTop)
    {
        for (uint line = first; line <= last; line++)
        {
            if (IsLineHidden(line))
            {
                continue;
            }

            LineView view = View(line);
            TextLayout layout = LayoutOf(view);
            if (m_whitespace != CodeWhitespace.None)
            {
                DrawWhitespace(
                    ctx, line, view, layout, textX, rowTop(line),
                    PartTextColor("whitespace", numberColor));
            }

            // Its rows from its first (each a line height: the layout's own, the same font's).
            float lead = (layout.Lines.Count == 0)
                ? 0.0f
                : ((lh - layout.Lines[0].Height) * 0.5f);
            view.Glyphs.DrawLayout(ctx, layout, new Float2(textX, rowTop(line) + lead));

            // A folded line's placeholder after its text.
            if (IsFolded(line))
            {
                Rect box = PlaceholderRect(line);
                ctx.VG.FillRoundedRect(
                    new Rectangle(box.X, box.Y, box.Width, box.Height),
                    3.0f,
                    PartColor("fold-placeholder", new Color(0.5f, 0.55f, 0.65f, 0.25f)));
                m_foldText.Color = numberColor;
                TextLayout dots = m_foldText.LayoutFor(default);
                m_foldText.DrawLayout(
                    ctx,
                    dots,
                    new Float2(
                        box.X + ((box.Width - dots.Width) * 0.5f),
                        box.Y + ((box.Height - dots.Height) * 0.5f)));
            }
        }
    }

    // The diagnostics: a wave under each run, the worse over the lesser.
    private void DrawDiagnostics(DrawContext ctx, uint first, uint last, Rect content,
        Float2 shift, float lh, float textX)
    {
        for (uint pass = 0; pass < 4; pass++)
        {
            foreach (Diagnostic d in m_diagnostics)
            {
                if ((uint)d.Severity != pass)
                {
                    continue;
                }

                CodeRange r = MarkedRange(d);
                if ((r.End.Line < first) || (r.Start.Line > last))
                {
                    continue;
                }

                Color color = PartColor(
                    Coding.CodeSeverityName(d.Severity),
                    (d.Severity == CodeSeverity.Error)
                        ? new Color(0.95f, 0.33f, 0.4f, 1.0f)
                        : new Color(0.95f, 0.8f, 0.4f, 1.0f));
                for (uint line = System.Math.Max(r.Start.Line, first);
                    line <= System.Math.Min(r.End.Line, last);
                    line++)
                {
                    if (IsLineHidden(line))
                    {
                        continue;
                    }

                    ForEachRun(
                        line,
                        (line == r.Start.Line) ? r.Start.Column : 0,
                        (line == r.End.Line) ? r.End.Column : LineEnd(line),
                        false,
                        (left, right, row) =>
                        {
                            float x0 = textX + left;
                            float x1 = textX + right;
                            float y = content.Y + (row * lh) - shift.Y + lh - 2.0f;
                            PathBuilder wave = new PathBuilder();
                            wave.MoveTo(x0, y);
                            bool up = true;
                            float x = x0 + 2.0f;
                            while (x <= CoreMath.Max(x1, x0 + 4.0f))
                            {
                                wave.LineTo(x, up ? (y - 1.5f) : y);
                                x += 2.0f;
                                up = !up;
                            }

                            ctx.VG.StrokePath(
                                wave.ToPath(),
                                color,
                                new StrokeStyle(1.0f, VGLineCap.Round, VGLineJoin.Round));
                        });
                }
            }
        }
    }

    // An IME's composition at the primary caret, underlined.
    private void DrawComposition(DrawContext ctx, CodePosition primary, float lh)
    {
        if ((m_composition.Length == 0) || !IsFocused)
        {
            return;
        }

        Rect caret = CaretRect(primary);
        float width = ComposedWidth();
        ctx.VG.FillRect(
            new Rectangle(caret.X, caret.Y, width, lh),
            PartColor("composition", new Color(0.15f, 0.17f, 0.22f, 1.0f)));
        m_compositionText.DrawLayout(
            ctx, m_compositionText.LayoutFor(default), new Float2(caret.X, caret.Y));
        ctx.VG.FillRect(
            new Rectangle(caret.X, caret.Y + lh - 1.5f, width, 1.0f), TextColor);
    }

    private void DrawCarets(DrawContext ctx, CodePosition primary, uint first, uint last,
        Rect content, Float2 shift, float lh, float textX, Color caretColor)
    {
        if (!IsFocused || !m_caretShown)
        {
            return;
        }

        foreach (CodeSelection s in m_selections)
        {
            CodePosition at = m_doc.Clamp(s.Head);
            if ((at.Line < first) || (at.Line > last) || IsLineHidden(at.Line))
            {
                continue;
            }

            Place place = PlaceOf(at);
            ctx.VG.FillRect(
                new Rectangle(
                    textX + place.X + ((at == primary) ? ComposedWidth() : 0.0f),
                    content.Y + (place.Row * lh) - shift.Y,
                    1.5f,
                    lh),
                caretColor);
        }
    }

    // The marker column: a line's worst diagnostic, then its marks over it (an execution arrow
    // last).
    private void DrawGutterMarks(DrawContext ctx, uint first, uint last, Rect content, float lh,
        System.Func<uint, float> rowTop)
    {
        for (uint line = first; line <= last; line++)
        {
            if (IsLineHidden(line))
            {
                continue;
            }

            float cx = content.X + (MarkerColumn * 0.5f);
            float cy = rowTop(line) + (lh * 0.5f);
            float radius = CoreMath.Min(lh, MarkerColumn) * 0.28f;
            if (WorstOn(line, out CodeSeverity worst) && (worst >= CodeSeverity.Info))
            {
                ctx.VG.FillCircle(
                    new Float2(cx, cy),
                    radius * 0.75f,
                    PartColor(
                        Coding.CodeSeverityName(worst),
                        new Color(0.95f, 0.33f, 0.4f, 1.0f)));
            }

            for (int layer = 0; layer < 2; layer++)
            {
                foreach (Marker marker in m_markers)
                {
                    if (m_doc.GetAnchor(marker.Anchor).Line != line)
                    {
                        continue;
                    }

                    string kind = marker.Kind;
                    bool execution = string.Equals(
                        kind, "execution", StringComparison.Ordinal);
                    if (execution != (layer == 1))
                    {
                        continue;
                    }

                    if (string.Equals(kind, "breakpoint", StringComparison.Ordinal))
                    {
                        ctx.VG.FillCircle(
                            new Float2(cx, cy),
                            radius,
                            PartColor(
                                "breakpoint", new Color(0.9f, 0.33f, 0.3f, 1.0f)));
                    }
                    else if (execution)
                    {
                        PathBuilder arrow = new PathBuilder();
                        arrow.MoveTo(cx - radius, cy - radius);
                        arrow.LineTo(cx + radius, cy);
                        arrow.LineTo(cx - radius, cy + radius);
                        arrow.Close();
                        ctx.VG.FillPath(
                            arrow.ToPath(),
                            PartColor("execution", new Color(0.95f, 0.8f, 0.3f, 1.0f)));
                    }
                    else if (string.Equals(kind, "bookmark", StringComparison.Ordinal))
                    {
                        ctx.VG.FillRect(
                            new Rectangle(
                                cx - (radius * 0.6f), cy - radius, radius * 1.2f,
                                radius * 2.0f),
                            PartColor("bookmark", new Color(0.5f, 0.67f, 1.0f, 1.0f)));
                    }
                    else
                    {
                        ctx.VG.FillRect(
                            new Rectangle(
                                cx - (radius * 0.7f),
                                cy - (radius * 0.7f),
                                radius * 1.4f,
                                radius * 1.4f),
                            PartColor("marker", new Color(0.6f, 0.65f, 0.75f, 1.0f)));
                    }
                }
            }
        }
    }

    // The fold column: a folded range's chevron always, an open one's while the pointer is over
    // the gutter (VS Code's), worked out only then.
    private void DrawChevrons(DrawContext ctx, uint first, uint last, Rect content, float gutter,
        float lh, Color numberColor, System.Func<uint, float> rowTop)
    {
        bool chevrons = m_gutterHover || (m_folded.Count != 0);
        Color foldColor = PartTextColor("fold", numberColor);
        for (uint line = first; (line <= last) && chevrons; line++)
        {
            if (IsLineHidden(line) || (RangeStarting(line) == null))
            {
                continue;
            }

            bool folded = IsFolded(line);
            if (!folded && !m_gutterHover)
            {
                continue;
            }

            float cx = content.X + gutter - TextGap - (FoldColumn * 0.5f);
            float cy = rowTop(line) + (lh * 0.5f);
            float r = CoreMath.Min(lh, FoldColumn) * 0.2f;
            PathBuilder chevron = new PathBuilder();
            if (folded)
            {
                chevron.MoveTo(cx - (r * 0.5f), cy - r);
                chevron.LineTo(cx + (r * 0.5f), cy);
                chevron.LineTo(cx - (r * 0.5f), cy + r);
            }
            else
            {
                chevron.MoveTo(cx - r, cy - (r * 0.5f));
                chevron.LineTo(cx, cy + (r * 0.5f));
                chevron.LineTo(cx + r, cy - (r * 0.5f));
            }

            ctx.VG.StrokePath(
                chevron.ToPath(),
                foldColor,
                new StrokeStyle(1.25f, VGLineCap.Round, VGLineJoin.Round));
        }
    }

    private void DrawNumbers(DrawContext ctx, uint first, uint last, Rect content, float gutter,
        float lh, CodePosition primary, Color numberColor, Color currentNumber,
        System.Func<uint, float> rowTop)
    {
        for (uint line = first; line <= last; line++)
        {
            if (IsLineHidden(line))
            {
                continue;
            }

            LineView view = View(line);
            if (view.NumberOf != line)
            {
                view.NumberOf = line;
                m_styleText?.Invoke(view.Number);
                view.Number.SetString(
                    string.Create(CultureInfo.InvariantCulture, $"{line + 1}"));
            }

            view.Number.Color = (line == primary.Line) ? currentNumber : numberColor;
            TextLayout layout = view.Number.LayoutFor(default);
            view.Number.DrawLayout(
                ctx,
                layout,
                new Float2(
                    content.X + gutter - TextGap - FoldColumn - GutterPad - layout.Width,
                    rowTop(line) + ((lh - layout.Height) * 0.5f)));
        }
    }

    // A line's whitespace as the choice says: a dot mid-space, an arrow across a tab.
    private void DrawWhitespace(DrawContext ctx, uint line, LineView view, TextLayout layout,
        float textX, float top, Color color)
    {
        if (layout.Lines.Count == 0)
        {
            return;
        }

        string text = m_doc.LineText(line);
        float lh = LineHeight;
        int upTo = System.Math.Min(text.Length, (int)LongestLaidOut);
        for (uint column = 0; (int)column < upTo; column++)
        {
            if (((text[(int)column] != ' ') && (text[(int)column] != '\t'))
                || !ShowsWhitespaceAt(new CodePosition(line, column)))
            {
                continue;
            }

            int from = (int)ShownColumn(view, column);
            int to = (int)ShownColumn(view, column + 1);
            int sub = layout.LineOf(from);
            float x0 = textX + layout.CaretXOnLine(from, sub);
            float x1 = textX + layout.CaretXOnLine(to, sub);
            float y = top + (sub * lh) + (lh * 0.5f);
            if (text[(int)column] == ' ')
            {
                ctx.VG.FillCircle(
                    new Float2((x0 + x1) * 0.5f, y),
                    CoreMath.Max(1.0f, lh * 0.07f),
                    color);
            }
            else
            {
                float head = CoreMath.Min(lh * 0.2f, (x1 - x0) * 0.4f);
                PathBuilder arrow = new PathBuilder();
                arrow.MoveTo(x0 + 2.0f, y);
                arrow.LineTo(x1 - 2.0f, y);
                arrow.MoveTo(x1 - 2.0f - head, y - head);
                arrow.LineTo(x1 - 2.0f, y);
                arrow.LineTo(x1 - 2.0f - head, y + head);
                ctx.VG.StrokePath(
                    arrow.ToPath(),
                    color,
                    new StrokeStyle(1.0f, VGLineCap.Round, VGLineJoin.Round));
            }
        }
    }
}
