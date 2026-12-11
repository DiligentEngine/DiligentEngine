using System;
using System.Collections.Generic;

namespace Diligent.GUI;

// How the code editor edits: every caret's edit as one undo step, the selections carried through
// each, and the rules a language adds to typing.
public partial class CodeEditor
{
    private void SetOnly(CodeSelection selection)
    {
        CodeSelection[] one = [selection];
        SetSelections(one);
    }

    // Sorted by start; those that overlap (or start at one place: two carets) as one, the primary
    // kept.
    private void Normalize()
    {
        CodeSelection primary = m_selections[m_primary];

        // Insertion sort: few, and nearly sorted.
        for (int i = 1; i < m_selections.Count; i++)
        {
            for (int j = i;
                (j > 0) && (m_selections[j].Range.Start < m_selections[j - 1].Range.Start);
                j--)
            {
                (m_selections[j], m_selections[j - 1]) =
                    (m_selections[j - 1], m_selections[j]);
            }
        }

        List<CodeSelection> merged = [];
        foreach (CodeSelection s in m_selections)
        {
            if (merged.Count != 0)
            {
                CodeRange a = merged[^1].Range;
                CodeRange b = s.Range;

                // Overlapping, or starting at one place.
                if ((b.Start < a.End) || (b.Start == a.Start))
                {
                    CodePosition end = (a.End < b.End) ? b.End : a.End;
                    bool forward = !(s.Head < s.Anchor);
                    merged[^1] = forward
                        ? new CodeSelection(a.Start, end)
                        : new CodeSelection(end, a.Start);
                    continue;
                }
            }

            merged.Add(s);
        }

        m_selections.Clear();
        m_selections.AddRange(merged);
        m_primary = 0;
        for (int i = 0; i < m_selections.Count; i++)
        {
            CodeRange r = m_selections[i].Range;
            if ((r.Start <= primary.Head) && (primary.Head <= r.End))
            {
                m_primary = i;
            }
        }
    }

    private void ResetGoals()
    {
        m_goals.Clear();
        for (int i = 0; i < m_selections.Count; i++)
        {
            m_goals.Add(-1.0f);
        }
    }

    private void SelectionsChanged()
    {
        RevealCarets();
        ResetBlink();
        ScrollToCaret();
        Invalidate();
        if (m_completing)
        {
            UpdateCompletion();
        }
    }

    // Each selection's edit, from the last to the first (an edit moves only what follows it), as
    // one undo step; the carets after them where `edit` says (`back` units before the end of what
    // it put, 0: its end), moved by the later edits.
    private void EditEach(CodeEditKind kind, EditAt edit)
    {
        if (m_readOnly)
        {
            return;
        }

        List<CodeSelection> before = [..m_selections];
        List<CodeSelection> after = [..m_selections];
        m_doc.Begin(
            System.Runtime.InteropServices.CollectionsMarshal.AsSpan(before), kind);
        for (int i = m_selections.Count - 1; i >= 0; i--)
        {
            CodeRange replaced = default;
            string text = string.Empty;

            // The caret this many units before the end of what it put.
            uint back = 0;

            // A selection that makes no edit keeps where it is now: the document's change listener
            // has carried it through the edits already made (one reaching back over it, a word
            // deleted backward, moved it), and its copy from before them is stale.
            if (!edit(m_selections[i], ref replaced, ref text, ref back))
            {
                after[i] = m_selections[i];
                continue;
            }

            CodeRange put = m_doc.Replace(replaced, text, kind);

            // `back` units before the end of what it put (across its line breaks too).
            CodePosition caret = put.Start;
            int upTo = (text.Length >= (int)back) ? (text.Length - (int)back) : 0;
            for (int k = 0; k < upTo; k++)
            {
                caret = (text[k] == '\n')
                    ? new CodePosition(caret.Line + 1, 0)
                    : new CodePosition(caret.Line, caret.Column + 1);
            }

            if (back == 0)
            {
                caret = put.End;
            }

            after[i] = new CodeSelection(caret, caret);
            for (int j = i + 1; j < after.Count; j++)
            {
                after[j] = new CodeSelection(
                    CodeDocument.Moved(
                        after[j].Anchor, CodeBias.Right, replaced, put.End),
                    CodeDocument.Moved(after[j].Head, CodeBias.Right, replaced, put.End));
            }
        }

        m_doc.End(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(after));
        int primary = m_primary;
        m_selections.Clear();
        m_selections.AddRange(after);
        m_primary = System.Math.Min(primary, m_selections.Count - 1);
        Normalize();
        ResetGoals();
        SelectionsChanged();
    }

    // Each selection's head moved (`extend`: its anchor kept, else collapsed onto it).
    private void MoveEach(bool extend, MoveAt move)
    {
        for (int i = 0; i < m_selections.Count; i++)
        {
            CodeSelection s = m_selections[i];
            float goal = m_goals[i];
            CodePosition head = move(s, ref goal);
            m_goals[i] = goal;
            m_selections[i] = extend
                ? new CodeSelection(s.Anchor, head)
                : new CodeSelection(head, head);
        }

        m_doc.BreakMerge();
        List<float> goals = [..m_goals];
        Normalize();
        if (m_goals.Count != m_selections.Count)
        {
            ResetGoals();
        }
        else
        {
            m_goals.Clear();
            m_goals.AddRange(goals);
        }

        SelectionsChanged();
    }

    // Edits planned against the text as it is (each a range and its new text, none overlapping),
    // applied from the last as one undo step, every selection carried through each: a range's
    // start keeps left, its end and a caret go right.
    private void ApplyPlanned(List<Planned> edits, CodeEditKind kind = CodeEditKind.Other)
    {
        if (m_readOnly || (edits.Count == 0))
        {
            return;
        }

        // Last first, so each edit leaves the ranges before it where they are; edits at one place
        // keep their order. An insertion sort here was quadratic in the edits, and Replace All's
        // come in ascending order, its worst case (100,000 matches took minutes).
        for (int i = 0; i < edits.Count; i++)
        {
            edits[i].Order = i;
        }

        edits.Sort((a, b) =>
        {
            if (b.Range.Start < a.Range.Start)
            {
                return -1;
            }

            if (a.Range.Start < b.Range.Start)
            {
                return 1;
            }

            return a.Order.CompareTo(b.Order);
        });

        List<CodeSelection> before = [..m_selections];
        List<CodeSelection> after = [..m_selections];
        m_doc.Begin(
            System.Runtime.InteropServices.CollectionsMarshal.AsSpan(before), kind);
        foreach (Planned edit in edits)
        {
            CodeRange put = m_doc.Replace(edit.Range, edit.Text, kind);
            for (int i = 0; i < after.Count; i++)
            {
                CodeSelection sel = after[i];
                bool forward = sel.Anchor <= sel.Head;
                CodeBias anchorBias = sel.IsEmpty
                    ? CodeBias.Right
                    : (forward ? CodeBias.Left : CodeBias.Right);
                CodeBias headBias = sel.IsEmpty
                    ? CodeBias.Right
                    : (forward ? CodeBias.Right : CodeBias.Left);
                after[i] = new CodeSelection(
                    CodeDocument.Moved(sel.Anchor, anchorBias, edit.Range, put.End),
                    CodeDocument.Moved(sel.Head, headBias, edit.Range, put.End));
            }
        }

        m_doc.End(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(after));
        m_selections.Clear();
        m_selections.AddRange(after);
        Normalize();
        ResetGoals();
        SelectionsChanged();
    }

    // The lines the selections cover, as runs [first, last], in order (a selection ending at a
    // line's start leaves that line out).
    private void LineBlocks(List<uint> firsts, List<uint> lasts)
    {
        foreach (CodeSelection sel in m_selections)
        {
            CodeRange r = sel.Range;
            uint first = r.Start.Line;
            uint last = ((r.End.Line > r.Start.Line) && (r.End.Column == 0))
                ? (r.End.Line - 1)
                : r.End.Line;
            if ((lasts.Count != 0) && (first <= lasts[^1] + 1))
            {
                lasts[^1] = System.Math.Max(lasts[^1], last);
                continue;
            }

            firsts.Add(first);
            lasts.Add(last);
        }
    }

    // An indent of `columns`, in tabs and spaces as it inserts.
    private string IndentText(uint columns)
    {
        System.Text.StringBuilder outText = new System.Text.StringBuilder();
        if (!m_insertSpaces)
        {
            for (; columns >= m_tabSize; columns -= m_tabSize)
            {
                _ = outText.Append('\t');
            }
        }

        for (; columns > 0; columns--)
        {
            _ = outText.Append(' ');
        }

        return outText.ToString();
    }

    // A line's indent in columns (its tabs to their stops).
    private uint IndentColumns(ReadOnlySpan<char> text)
    {
        uint columns = 0;
        for (int i = 0; (i < text.Length) && ((text[i] == ' ') || (text[i] == '\t')); i++)
        {
            columns = (text[i] == '\t')
                ? (((columns / m_tabSize) + 1) * m_tabSize)
                : (columns + 1);
        }

        return columns;
    }

    // Whether `text` (a line's text before the caret) ends with one of `list`'s (space-separated)
    // words or marks: a word only where a name does not run on before it.
    private static bool EndsWithAny(ReadOnlySpan<char> text, ReadOnlySpan<char> list)
    {
        int end = text.Length;
        while ((end > 0) && ((text[end - 1] == ' ') || (text[end - 1] == '\t')))
        {
            end--;
        }

        text = text[..end];
        int at = 0;
        while (at < list.Length)
        {
            while ((at < list.Length) && (list[at] == ' '))
            {
                at++;
            }

            int stop = at;
            while ((stop < list.Length) && (list[stop] != ' '))
            {
                stop++;
            }

            ReadOnlySpan<char> item = list[at..stop];
            at = stop;
            if ((item.Length == 0) || (item.Length > text.Length)
                || !text[^item.Length..].Equals(item, StringComparison.Ordinal))
            {
                continue;
            }

            bool word = IsNameChar(item[0]);
            if (word && (text.Length > item.Length)
                && IsNameChar(text[text.Length - item.Length - 1]))
            {
                continue;
            }

            return true;
        }

        return false;
    }

    private static bool IsListed(ReadOnlySpan<char> item, ReadOnlySpan<char> list)
    {
        int at = 0;
        while (at < list.Length)
        {
            while ((at < list.Length) && (list[at] == ' '))
            {
                at++;
            }

            int stop = at;
            while ((stop < list.Length) && (list[stop] != ' '))
            {
                stop++;
            }

            if ((stop > at) && list[at..stop].Equals(item, StringComparison.Ordinal))
            {
                return true;
            }

            at = stop;
        }

        return false;
    }

    private void TypeCharacter(string text)
    {
        CodeLanguage lang = m_language!;
        CodePair? opens = null;
        CodePair? closes = null;
        foreach (CodePair pair in lang.AutoClose)
        {
            if ((opens == null) && string.Equals(pair.Open, text, StringComparison.Ordinal))
            {
                opens = pair;
            }

            if ((closes == null) && string.Equals(pair.Close, text, StringComparison.Ordinal))
            {
                closes = pair;
            }
        }

        EditEach(
            CodeEditKind.Typing,
            (CodeSelection s, ref CodeRange replaced, ref string put, ref uint back) =>
            {
                replaced = s.Range;
                CodePosition at = replaced.Start;
                string line = m_doc.LineText(at.Line);
                int afterAt = (replaced.End.Line == at.Line)
                    ? (int)replaced.End.Column
                    : line.Length;
                string after = line[afterAt..];
                CodeToken inToken = TokenBefore(at);
                bool inText = (inToken == CodeToken.String) || (inToken == CodeToken.Comment)
                    || (inToken == CodeToken.Escape);

                // Typing the close the pair put: over it.
                if (s.IsEmpty && (closes != null) && (after.Length >= text.Length)
                    && after.AsSpan(0, text.Length).Equals(text, StringComparison.Ordinal)
                    && !((opens != null)
                        && string.Equals(opens.Open, opens.Close, StringComparison.Ordinal)
                        && inText && (inToken != CodeToken.String)))
                {
                    replaced = new CodeRange(
                        at, new CodePosition(at.Line, at.Column + (uint)text.Length));
                    put = text;
                    return true;
                }

                // A selection and an open: round it.
                if (!s.IsEmpty && (opens != null))
                {
                    put = opens.Open + m_doc.TextIn(replaced) + opens.Close;
                    back = (uint)opens.Close.Length;
                    return true;
                }

                // An open where its close may follow: the pair, the caret between. Not in a string
                // or a comment; a quote not after a name (it's'), nor before one.
                if (s.IsEmpty && (opens != null) && !inText)
                {
                    bool quote = string.Equals(
                        opens.Open, opens.Close, StringComparison.Ordinal);
                    bool nextFree = (after.Length == 0) || (after[0] == ' ')
                        || (after[0] == '\t') || (after[0] == ')') || (after[0] == ']')
                        || (after[0] == '}') || (after[0] == ',') || (after[0] == ';');
                    bool afterName = (at.Column > 0) && IsNameChar(line[(int)at.Column - 1]);
                    if (nextFree && !(quote && afterName))
                    {
                        put = opens.Open + opens.Close;
                        back = (uint)opens.Close.Length;
                        return true;
                    }
                }

                // A closing word or mark first on its line: the line outdented to its block's
                // opener.
                string beforeText = line[..(int)at.Column] + text;
                uint indent = IndentOf(beforeText);
                string first = beforeText[(int)indent..];
                if (s.IsEmpty && (lang.OutdentFirst.Length != 0)
                    && IsListed(first, lang.OutdentFirst)
                    && ((after.Length == 0) || !IsNameChar(after[0])))
                {
                    // The nearest line above with text: its indent, less a stop unless it opens
                    // the block.
                    uint target = IndentColumns(beforeText);
                    for (uint up = at.Line; up-- > 0;)
                    {
                        string above = m_doc.LineText(up);
                        if (IndentOf(above) == (uint)above.Length)
                        {
                            continue;
                        }

                        uint aboveIndent = IndentColumns(above);
                        target = EndsWithAny(above, lang.IndentAfter)
                            ? aboveIndent
                            : ((aboveIndent >= m_tabSize) ? (aboveIndent - m_tabSize) : 0u);
                        break;
                    }

                    if (target < IndentColumns(beforeText))
                    {
                        replaced = new CodeRange(new CodePosition(at.Line, 0), at);
                        put = IndentText(target) + first;
                        return true;
                    }
                }

                put = text;
                return true;
            });
    }

    // Backspace between a pair it would have put (both go), or in an indent of spaces (back to the
    // stop before).
    private bool DeleteBackwardSpecial(CodePosition at, out CodeRange replaced)
    {
        replaced = default;
        string line = m_doc.LineText(at.Line);
        int column = (int)at.Column;
        if (m_language != null)
        {
            foreach (CodePair pair in m_language.AutoClose)
            {
                string open = pair.Open;
                string close = pair.Close;
                if ((column >= open.Length) && (column + close.Length <= line.Length)
                    && line.AsSpan(column - open.Length, open.Length).Equals(
                        open, StringComparison.Ordinal)
                    && line.AsSpan(column, close.Length).Equals(
                        close, StringComparison.Ordinal))
                {
                    replaced = new CodeRange(
                        new CodePosition(at.Line, (uint)(column - open.Length)),
                        new CodePosition(at.Line, (uint)(column + close.Length)));
                    return true;
                }
            }
        }

        if (m_insertSpaces && (at.Column > 0) && (at.Column <= IndentOf(line)))
        {
            bool spaces = true;
            for (int i = 0; i < column; i++)
            {
                spaces = spaces && (line[i] == ' ');
            }

            if (spaces)
            {
                uint stop = (at.Column - 1) / m_tabSize * m_tabSize;
                replaced = new CodeRange(new CodePosition(at.Line, stop), at);
                return true;
            }
        }

        return false;
    }

    private CodePosition WordLeft(CodePosition at)
    {
        if (at.Column == 0)
        {
            return m_doc.PreviousCharacter(at);
        }

        return new CodePosition(
            at.Line,
            (uint)TextSegmentation.PrevWordBoundary(
                m_doc.LineText(at.Line), (int)at.Column));
    }

    private CodePosition WordRight(CodePosition at)
    {
        string text = m_doc.LineText(at.Line);
        if ((int)at.Column >= text.Length)
        {
            return m_doc.NextCharacter(at);
        }

        return new CodePosition(
            at.Line, (uint)TextSegmentation.NextWordBoundary(text, (int)at.Column));
    }

    // Smart Home: the line's first character past its indent, or its start when there already.
    private CodePosition LineHome(CodePosition at)
    {
        uint indent = IndentOf(m_doc.LineText(at.Line));
        return new CodePosition(at.Line, (at.Column == indent) ? 0u : indent);
    }

    // A line up or down (`lines` of them), at the goal across (set from the caret when unset).
    private CodePosition Vertical(CodePosition at, int lines, ref float goal)
    {
        Place place = PlaceOf(at);
        if (goal < 0.0f)
        {
            goal = place.X;
        }

        // By rows: a fold is one, a wrapped line several.
        long target = place.Row + lines;
        if (target < 0)
        {
            return new CodePosition(0, 0);
        }

        if (target >= RowCount)
        {
            return m_doc.End();
        }

        uint line = LineOfRow((uint)target, out uint sub);
        return new CodePosition(line, ColumnAt(line, sub, goal));
    }

    // The dispatcher's clipboard (null: no clipboard configured).
    private IClipboard? Clipboard => EventDispatcher?.Clipboard;

    private void Copy(bool cut)
    {
        IClipboard? clipboard = Clipboard;
        bool any = false;
        foreach (CodeSelection s in m_selections)
        {
            any = any || !s.IsEmpty;
        }

        // With no selection each caret takes its whole line, once: a caret on a line an earlier
        // caret took does nothing. Decided before any edit, which moves the carets (two on one
        // line cut that line and then the one after it, the first caret having moved onto it).
        List<bool> repeated = [];
        System.Runtime.InteropServices.CollectionsMarshal.SetCount(
            repeated, m_selections.Count);
        for (int i = 0; i < m_selections.Count; i++)
        {
            for (int j = 0; !any && (j < i); j++)
            {
                repeated[i] = repeated[i]
                    || (m_selections[j].Head.Line == m_selections[i].Head.Line);
            }
        }

        System.Text.StringBuilder text = new System.Text.StringBuilder();
        for (int i = 0; i < m_selections.Count; i++)
        {
            CodeSelection s = m_selections[i];
            if ((any && s.IsEmpty) || repeated[i])
            {
                continue;
            }

            if (any)
            {
                if (text.Length != 0)
                {
                    _ = text.Append('\n');
                }

                _ = text.Append(m_doc.TextIn(s.Range));
            }
            else
            {
                // No selection: the caret's whole line, with its line feed (VS Code's).
                _ = text.Append(m_doc.LineText(s.Head.Line)).Append('\n');
            }
        }

        clipboard?.SetText(text.ToString());
        if (!cut || m_readOnly)
        {
            return;
        }

        int index = m_selections.Count;
        EditEach(
            CodeEditKind.Other,
            (CodeSelection s, ref CodeRange replaced, ref string put, ref uint back) =>
            {
                // EditEach goes from the last selection.
                index--;
                if (repeated[index])
                {
                    return false;
                }

                if (any)
                {
                    replaced = s.Range;
                }
                else if (s.Head.Line + 1 < m_doc.LineCount)
                {
                    replaced = new CodeRange(
                        new CodePosition(s.Head.Line, 0),
                        new CodePosition(s.Head.Line + 1, 0));
                }
                else
                {
                    replaced = new CodeRange(
                        new CodePosition(s.Head.Line, 0),
                        new CodePosition(
                            s.Head.Line, (uint)m_doc.LineText(s.Head.Line).Length));
                }

                return !replaced.IsEmpty;
            });
    }

    private void Paste()
    {
        IClipboard? clipboard = Clipboard;
        if ((clipboard == null) || !clipboard.HasText || m_readOnly)
        {
            return;
        }

        System.Text.StringBuilder clip = new System.Text.StringBuilder();
        clipboard.GetText(clip);
        string text = clip.ToString();

        // As many lines as carets: one to each, in order (several copied, as many pasted).
        List<string> parts = [];
        {
            int start = 0;
            for (int i = 0; i <= text.Length; i++)
            {
                if ((i == text.Length) || (text[i] == '\n'))
                {
                    parts.Add(text[start..i]);
                    start = i + 1;
                }
            }
        }

        bool spread = (m_selections.Count > 1) && (parts.Count == m_selections.Count);
        int index = m_selections.Count;
        EditEach(
            CodeEditKind.Other,
            (CodeSelection s, ref CodeRange replaced, ref string put, ref uint back) =>
            {
                // EditEach goes from the last.
                index--;
                replaced = s.Range;
                put = spread ? parts[index] : text;
                return true;
            });
    }

    private void Newline()
    {
        // Each new line as indented as the one it breaks, a stop more after what opens a block;
        // between a bracket pair, the close on a line of its own below.
        EditEach(
            CodeEditKind.Other,
            (CodeSelection s, ref CodeRange replaced, ref string put, ref uint back) =>
            {
                replaced = s.Range;
                string line = m_doc.LineText(replaced.Start.Line);
                string before = line[..(int)replaced.Start.Column];
                int afterAt = (replaced.End.Line == replaced.Start.Line)
                    ? (int)replaced.End.Column
                    : line.Length;
                string after = line[afterAt..];
                string indent = line[..(int)System.Math.Min(
                    IndentOf(line), replaced.Start.Column)];
                put = "\n" + indent;
                if (m_language == null)
                {
                    return true;
                }

                bool opens = EndsWithAny(before, m_language.IndentAfter);
                if (!opens)
                {
                    return true;
                }

                put += IndentText(m_tabSize);
                foreach (CodePair pair in m_language.Brackets)
                {
                    int end = before.Length;
                    while ((end > 0)
                        && ((before[end - 1] == ' ') || (before[end - 1] == '\t')))
                    {
                        end--;
                    }

                    bool open = (end >= pair.Open.Length)
                        && before.AsSpan(end - pair.Open.Length, pair.Open.Length).Equals(
                            pair.Open, StringComparison.Ordinal);
                    if (open && (after.Length >= pair.Close.Length)
                        && after.AsSpan(0, pair.Close.Length).Equals(
                            pair.Close, StringComparison.Ordinal))
                    {
                        put += "\n" + indent;
                        back = (uint)(indent.Length + 1);
                        break;
                    }
                }

                return true;
            });
    }

    private void Indent()
    {
        // A selection across lines indents them; else to the next tab stop at each caret.
        bool lines = false;
        foreach (CodeSelection sel in m_selections)
        {
            lines = lines || (sel.Range.Start.Line != sel.Range.End.Line);
        }

        if (lines)
        {
            IndentLines(false);
            return;
        }

        EditEach(
            CodeEditKind.Typing,
            (CodeSelection s, ref CodeRange replaced, ref string put, ref uint back) =>
            {
                replaced = s.Range;
                if (!m_insertSpaces)
                {
                    put = "\t";
                    return true;
                }

                LineView view = View(replaced.Start.Line);
                uint column = ShownColumn(view, replaced.Start.Column);
                put = new string(' ', (int)(m_tabSize - (column % m_tabSize)));
                return true;
            });
    }

    private void ResetBlink()
    {
        m_caretShown = true;
        m_blink = 0.0f;
        Invalidate();
    }

    private void KeepTicking()
    {
        if (m_ticking || (ActionManager == null))
        {
            return;
        }

        m_ticking = true;
        TickAction tick = new TickAction(elapsed =>
        {
            float seconds = (float)elapsed.TotalSeconds;
            m_doc.AdvanceClock(seconds);
            if (!IsFocused)
            {
                m_ticking = false;
                return false;
            }

            m_blink += seconds;
            if (m_blink >= BlinkSeconds)
            {
                m_blink -= BlinkSeconds;
                m_caretShown = !m_caretShown;
                Invalidate();
            }

            return true;
        });

        RunAction(tick);
    }
}
