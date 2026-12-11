using System;
using System.Collections.Generic;

namespace Diligent.GUI;

// The code editor's folds and the map from lines to rows: the ranges (the host's or the
// language's), which are folded, and which row each line starts on.
public partial class CodeEditor
{
    /// The ranges that fold, by first line (one per line, the widest): the host's when it set
    /// them, else from the language: its brackets (outside strings and comments), or by
    /// indentation (a language that folds so, or none), and its regions.
    ///
    /// The Beef wrote this as one `Span` property with a setter; here the list is read-only and
    /// SetFoldRanges puts the host's in place of the language's.
    public IReadOnlyList<CodeFoldRange> FoldRanges
    {
        get
        {
            EnsureFoldRanges();
            return m_foldRanges;
        }
    }

    /// The rows shown (each line in view one, with none hidden).
    public uint RowCount
    {
        get
        {
            EnsureRows();
            return m_rowStart[^1];
        }
    }

    /// The host's ranges in place of the language's (carried through edits until set again).
    public void SetFoldRanges(ReadOnlySpan<CodeFoldRange> ranges)
    {
        m_hostFolds = true;
        m_hostRanges.Clear();
        foreach (CodeFoldRange r in ranges)
        {
            m_hostRanges.Add(r);
        }

        m_foldRangesVersion = ulong.MaxValue;
        FoldsChanged();
    }

    /// Back to the language's ranges.
    public void UseLanguageFolds()
    {
        m_hostFolds = false;
        m_hostRanges.Clear();
        m_foldRangesVersion = ulong.MaxValue;
        FoldsChanged();
    }

    /// Folds the innermost open range at `line` (starting on it, or holding it), its carets moved
    /// out to its first line. False when none is open there.
    public bool Fold(uint line)
    {
        EnsureFoldRanges();
        CodeFoldRange? best = null;
        foreach (CodeFoldRange r in m_foldRanges)
        {
            if ((r.First <= line) && (line <= r.Last) && !IsFolded(r.First)
                && ((best == null) || (r.Last - r.First < best.Value.Last - best.Value.First)))
            {
                best = r;
            }
        }

        if (best == null)
        {
            return false;
        }

        FoldRange(best.Value);
        return true;
    }

    /// Unfolds every folded range holding `line` (or starting on it).
    public bool Unfold(uint line)
    {
        EnsureFoldRanges();
        bool any = false;
        for (int i = m_folded.Count - 1; i >= 0; i--)
        {
            CodeFoldRange? r = RangeStarting(m_doc.GetAnchor(m_folded[i]).Line);
            if ((r != null) && (r.Value.First <= line) && (line <= r.Value.Last))
            {
                m_doc.RemoveAnchor(m_folded[i]);
                m_folded.RemoveAt(i);
                any = true;
            }
        }

        if (any)
        {
            FoldsChanged();
        }

        return any;
    }

    /// Folds or unfolds the range starting on `line` (the gutter's click).
    public bool ToggleFold(uint line)
    {
        CodeFoldRange? r = RangeStarting(line);
        if (r == null)
        {
            return false;
        }

        if (!IsFolded(line))
        {
            FoldRange(r.Value);
            return true;
        }

        for (int i = m_folded.Count - 1; i >= 0; i--)
        {
            if (m_doc.GetAnchor(m_folded[i]).Line == line)
            {
                m_doc.RemoveAnchor(m_folded[i]);
                m_folded.RemoveAt(i);
            }
        }

        FoldsChanged();
        return true;
    }

    public void FoldAll()
    {
        EnsureFoldRanges();
        foreach (CodeFoldRange r in m_foldRanges)
        {
            if (!IsFolded(r.First))
            {
                m_folded.Add(m_doc.AddAnchor(new CodePosition(r.First, 0), CodeBias.Right));
            }
        }

        FoldsChanged();
        CaretsOutOfFolds();
    }

    public void UnfoldAll()
    {
        foreach (CodeAnchorId anchor in m_folded)
        {
            m_doc.RemoveAnchor(anchor);
        }

        m_folded.Clear();
        FoldsChanged();
    }

    public bool IsFolded(uint firstLine)
    {
        foreach (CodeAnchorId anchor in m_folded)
        {
            if (m_doc.GetAnchor(anchor).Line == firstLine)
            {
                return RangeStarting(firstLine) != null;
            }
        }

        return false;
    }

    /// Inside a folded range, out of view.
    public bool IsLineHidden(uint line)
    {
        EnsureRows();
        return (line < m_doc.LineCount)
            && (m_rowStart[(int)line + 1] == m_rowStart[(int)line]);
    }

    // The fold ranges, computed again when the text changed.
    private void EnsureFoldRanges()
    {
        if (m_foldRangesVersion == m_doc.Version)
        {
            return;
        }

        m_foldRangesVersion = m_doc.Version;
        m_foldRanges.Clear();
        uint count = m_doc.LineCount;
        if (m_hostFolds)
        {
            foreach (CodeFoldRange r in m_hostRanges)
            {
                if ((r.First < r.Last) && (r.Last < count))
                {
                    m_foldRanges.Add(r);
                }
            }
        }
        else if ((m_language != null) && !m_language.FoldByIndent
            && (m_language.Brackets.Count != 0))
        {
            BracketFolds();
        }
        else
        {
            IndentFolds();
        }

        if ((m_language != null) && (m_language.RegionStart.Length != 0)
            && (m_language.RegionEnd.Length != 0))
        {
            // A region from its start's line through its end's.
            List<uint> open = [];
            for (uint line = 0; line < count; line++)
            {
                string text = m_doc.LineText(line);
                ReadOnlySpan<char> trimmed = text.AsSpan((int)IndentOf(text));
                if (trimmed.StartsWith(m_language.RegionStart, StringComparison.Ordinal))
                {
                    open.Add(line);
                }
                else if (trimmed.StartsWith(m_language.RegionEnd, StringComparison.Ordinal)
                    && (open.Count != 0))
                {
                    if (line > open[^1])
                    {
                        m_foldRanges.Add(new CodeFoldRange(open[^1], line));
                    }

                    open.RemoveAt(open.Count - 1);
                }
            }
        }

        // By first line, the widest of those starting on one line (stable, as the order found).
        for (int i = 1; i < m_foldRanges.Count; i++)
        {
            CodeFoldRange key = m_foldRanges[i];
            int j = i;
            while ((j > 0)
                && ((key.First != m_foldRanges[j - 1].First)
                    ? (key.First < m_foldRanges[j - 1].First)
                    : (key.Last > m_foldRanges[j - 1].Last)))
            {
                m_foldRanges[j] = m_foldRanges[j - 1];
                j--;
            }

            m_foldRanges[j] = key;
        }

        for (int i = m_foldRanges.Count - 1; i >= 1; i--)
        {
            if (m_foldRanges[i].First == m_foldRanges[i - 1].First)
            {
                m_foldRanges.RemoveAt(i);
            }
        }
    }

    // From each bracket's line to the line before its close's (its close's own when something
    // comes before it there), past strings and comments.
    private void BracketFolds()
    {
        uint count = m_doc.LineCount;
        EnsureLexed(count - 1);
        List<OpenBracket> stack = [];
        for (uint line = 0; line < count; line++)
        {
            string text = m_doc.LineText(line);
            uint indent = IndentOf(text);
            foreach (CodeSpan span in m_lex[(int)line].Spans)
            {
                if ((span.Token == CodeToken.String) || (span.Token == CodeToken.Comment)
                    || (span.Token == CodeToken.Escape))
                {
                    continue;
                }

                for (uint i = span.Start; (i < span.End) && ((int)i < text.Length); i++)
                {
                    foreach (CodePair pair in m_language!.Brackets)
                    {
                        if ((pair.Open.Length != 1) || (pair.Close.Length != 1))
                        {
                            continue;
                        }

                        if (text[(int)i] == pair.Open[0])
                        {
                            stack.Add(new OpenBracket(pair.Close[0], line));
                        }
                        else if (text[(int)i] == pair.Close[0])
                        {
                            while ((stack.Count != 0) && (stack[^1].Close != text[(int)i]))
                            {
                                // An unclosed one inside: dropped.
                                stack.RemoveAt(stack.Count - 1);
                            }

                            if (stack.Count == 0)
                            {
                                break;
                            }

                            uint first = stack[^1].Line;
                            stack.RemoveAt(stack.Count - 1);
                            uint last = (i == indent)
                                ? (line - ((line > 0) ? 1u : 0u))
                                : line;
                            if (last > first)
                            {
                                m_foldRanges.Add(new CodeFoldRange(first, last));
                            }
                        }
                    }
                }
            }
        }
    }

    // From a line to the last after it indented further (blank lines between kept, those after the
    // last left out).
    private void IndentFolds()
    {
        List<OpenIndent> stack = [];
        uint count = m_doc.LineCount;
        uint lastText = 0;

        // The open lines indented `indent` or more, each to the last line with text (`last`).
        void CloseOpen(uint indent, uint last)
        {
            while ((stack.Count != 0) && (stack[^1].Indent >= indent))
            {
                if (last > stack[^1].Line)
                {
                    m_foldRanges.Add(new CodeFoldRange(stack[^1].Line, last));
                }

                stack.RemoveAt(stack.Count - 1);
            }
        }

        for (uint line = 0; line < count; line++)
        {
            string text = m_doc.LineText(line);
            uint units = IndentOf(text);
            if (units == (uint)text.Length)
            {
                // Blank.
                continue;
            }

            uint indent = IndentColumns(text.AsSpan(0, (int)units));
            CloseOpen(indent, lastText);
            stack.Add(new OpenIndent(indent, line));
            lastText = line;
        }

        CloseOpen(0, lastText);
    }

    // Each line's first row, a line in a folded range none (its next line's); the total last.
    private void EnsureRows()
    {
        float wrap = m_wrap ? m_wrapWidth : 0.0f;
        if ((m_rowsVersion == m_doc.Version) && (m_rowsStamp == m_foldStamp)
            && (m_rowsWrap == wrap) && (m_rowsTabSize == m_tabSize))
        {
            return;
        }

        m_rowsVersion = m_doc.Version;
        m_rowsStamp = m_foldStamp;
        m_rowsWrap = wrap;
        m_rowsTabSize = m_tabSize;
        uint count = m_doc.LineCount;
        m_rowStart.Clear();
        List<CodeFoldRange> folded = [];
        if (m_folded.Count != 0)
        {
            EnsureFoldRanges();

            // A fold whose range is gone (its bracket deleted) is forgotten.
            for (int i = m_folded.Count - 1; i >= 0; i--)
            {
                CodeFoldRange? r = RangeStarting(m_doc.GetAnchor(m_folded[i]).Line);
                if (r == null)
                {
                    m_doc.RemoveAnchor(m_folded[i]);
                    m_folded.RemoveAt(i);
                }
                else
                {
                    folded.Add(r.Value);
                }
            }

            // Stable, by first line.
            for (int i = 1; i < folded.Count; i++)
            {
                CodeFoldRange key = folded[i];
                int j = i;
                while ((j > 0) && (key.First < folded[j - 1].First))
                {
                    folded[j] = folded[j - 1];
                    j--;
                }

                folded[j] = key;
            }
        }

        uint row = 0;
        long hiddenTo = -1;
        int next = 0;
        for (uint line = 0; line < count; line++)
        {
            m_rowStart.Add(row);
            if (line <= hiddenTo)
            {
                continue;
            }

            row += RowsOf(line);
            for (; (next < folded.Count) && (folded[next].First <= line); next++)
            {
                if (folded[next].First == line)
                {
                    hiddenTo = System.Math.Max(hiddenTo, folded[next].Last);
                }
            }
        }

        m_rowStart.Add(row);
    }

    private CodeFoldRange? RangeStarting(uint line)
    {
        EnsureFoldRanges();
        foreach (CodeFoldRange r in m_foldRanges)
        {
            if (r.First == line)
            {
                return r;
            }
        }

        return null;
    }

    // A line's first row; a hidden line's, its fold's.
    private uint RowOfLine(uint line)
    {
        EnsureRows();
        int clamped = (int)System.Math.Min(line, m_doc.LineCount - 1);
        uint row = m_rowStart[clamped];
        if ((m_rowStart[clamped + 1] != row) || (row == 0))
        {
            return row;
        }

        // Hidden: its fold's first row (the line it folds onto may wrap).
        int shown = clamped;
        while ((shown > 0) && (m_rowStart[shown + 1] == m_rowStart[shown]))
        {
            shown--;
        }

        return m_rowStart[shown];
    }

    // The line shown on `row` (the last line starting at or before it: a hidden one starts where
    // the line after its fold does, so this is that line).
    private uint LineOfRow(uint row) => LineOfRow(row, out _);

    private uint LineOfRow(uint row, out uint sub)
    {
        EnsureRows();
        int low = 0;

        // The first line starting after the row.
        int high = (int)m_doc.LineCount;
        while (low < high)
        {
            int mid = (low + high) / 2;
            if (m_rowStart[mid] <= row)
            {
                low = mid + 1;
            }
            else
            {
                high = mid;
            }
        }

        int line = (low == 0) ? 0 : (low - 1);
        while ((line > 0) && (m_rowStart[line + 1] == m_rowStart[line]))
        {
            // Past the end, in a fold: its first line.
            line--;
        }

        sub = (row >= m_rowStart[line])
            ? System.Math.Min(
                row - m_rowStart[line], m_rowStart[line + 1] - m_rowStart[line] - 1)
            : 0;
        return (uint)line;
    }

    private void FoldsChanged()
    {
        m_foldStamp++;
        RequestLayout();
        Invalidate();
    }

    // Folds `range` (not folded yet), its carets out to the line it stays on.
    private void FoldRange(CodeFoldRange range)
    {
        m_folded.Add(m_doc.AddAnchor(new CodePosition(range.First, 0), CodeBias.Right));
        FoldsChanged();
        CaretsOutOfFolds();
    }

    // Each caret in a folded range to the end of the line its fold stays on.
    private void CaretsOutOfFolds()
    {
        bool moved = false;
        for (int i = 0; i < m_selections.Count; i++)
        {
            if (IsLineHidden(m_selections[i].Head.Line))
            {
                uint line = LineOfRow(RowOfLine(m_selections[i].Head.Line));
                CodePosition end = new CodePosition(
                    line, (uint)m_doc.LineText(line).Length);
                m_selections[i] = new CodeSelection(end, end);
                moved = true;
            }
        }

        if (!moved)
        {
            return;
        }

        Normalize();
        ResetGoals();
        SelectionsChanged();
    }

    // A caret in a folded range unfolds it (a match found, a line gone to, a step into it).
    private void RevealCarets()
    {
        if (m_folded.Count == 0)
        {
            return;
        }

        foreach (CodeSelection sel in m_selections)
        {
            while (IsLineHidden(sel.Head.Line) && Unfold(sel.Head.Line))
            {
            }
        }
    }
}
