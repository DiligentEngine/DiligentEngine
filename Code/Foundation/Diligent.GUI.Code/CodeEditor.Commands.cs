using System;
using System.Collections.Generic;
using Diligent.Core;

namespace Diligent.GUI;

// The code editor's commands: the keymap's text commands run at every caret, typing, and its own
// (comment, indent, move, duplicate, delete, the occurrences, the cursors, the brackets).
public partial class CodeEditor
{
    /// Runs a text command at every caret (what its keys do); false when it did nothing.
    public bool Run(TextEditCommand command)
    {
        bool extend = (command == TextEditCommand.SelectLeft)
            || (command == TextEditCommand.SelectRight)
            || (command == TextEditCommand.SelectWordLeft)
            || (command == TextEditCommand.SelectWordRight)
            || (command == TextEditCommand.SelectLineStart)
            || (command == TextEditCommand.SelectLineEnd)
            || (command == TextEditCommand.SelectUp)
            || (command == TextEditCommand.SelectDown)
            || (command == TextEditCommand.SelectPageUp)
            || (command == TextEditCommand.SelectPageDown)
            || (command == TextEditCommand.SelectDocumentStart)
            || (command == TextEditCommand.SelectDocumentEnd);
        CodeDocument doc = m_doc;
        switch (command)
        {
            case TextEditCommand.MoveLeft:
            case TextEditCommand.SelectLeft:
                MoveEach(extend, (CodeSelection s, ref float goal) =>
                {
                    goal = -1.0f;
                    return (!extend && !s.IsEmpty)
                        ? s.Range.Start
                        : doc.PreviousCharacter(s.Head);
                });

                return true;

            case TextEditCommand.MoveRight:
            case TextEditCommand.SelectRight:
                MoveEach(extend, (CodeSelection s, ref float goal) =>
                {
                    goal = -1.0f;
                    return (!extend && !s.IsEmpty) ? s.Range.End : doc.NextCharacter(s.Head);
                });

                return true;

            case TextEditCommand.MoveWordLeft:
            case TextEditCommand.SelectWordLeft:
                MoveEach(extend, (CodeSelection s, ref float goal) =>
                {
                    goal = -1.0f;
                    return WordLeft(s.Head);
                });

                return true;

            case TextEditCommand.MoveWordRight:
            case TextEditCommand.SelectWordRight:
                MoveEach(extend, (CodeSelection s, ref float goal) =>
                {
                    goal = -1.0f;
                    return WordRight(s.Head);
                });

                return true;

            case TextEditCommand.MoveLineStart:
            case TextEditCommand.SelectLineStart:
                MoveEach(extend, (CodeSelection s, ref float goal) =>
                {
                    goal = -1.0f;
                    return LineHome(s.Head);
                });

                return true;

            case TextEditCommand.MoveLineEnd:
            case TextEditCommand.SelectLineEnd:
                MoveEach(extend, (CodeSelection s, ref float goal) =>
                {
                    goal = -1.0f;
                    return new CodePosition(
                        s.Head.Line, (uint)doc.LineText(s.Head.Line).Length);
                });

                return true;

            case TextEditCommand.MoveUp:
            case TextEditCommand.SelectUp:
            case TextEditCommand.MoveDown:
            case TextEditCommand.SelectDown:
            case TextEditCommand.MovePageUp:
            case TextEditCommand.SelectPageUp:
            case TextEditCommand.MovePageDown:
            case TextEditCommand.SelectPageDown:
                {
                    bool up = (command == TextEditCommand.MoveUp)
                        || (command == TextEditCommand.SelectUp)
                        || (command == TextEditCommand.MovePageUp)
                        || (command == TextEditCommand.SelectPageUp);
                    bool page = (command == TextEditCommand.MovePageUp)
                        || (command == TextEditCommand.SelectPageUp)
                        || (command == TextEditCommand.MovePageDown)
                        || (command == TextEditCommand.SelectPageDown);
                    int lines = (page ? PageLines() : 1) * (up ? -1 : 1);
                    MoveEach(
                        extend,
                        (CodeSelection s, ref float goal) => Vertical(s.Head, lines, ref goal));
                    if (page)
                    {
                        Float2 offset = ScrollOffset;
                        offset.Y += lines * LineHeight;
                        ScrollOffset = offset;
                        ScrollToCaret();
                    }

                    return true;
                }

            case TextEditCommand.MoveDocumentStart:
            case TextEditCommand.SelectDocumentStart:
                MoveEach(extend, (CodeSelection s, ref float goal) =>
                {
                    goal = -1.0f;
                    return new CodePosition(0, 0);
                });

                return true;

            case TextEditCommand.MoveDocumentEnd:
            case TextEditCommand.SelectDocumentEnd:
                MoveEach(extend, (CodeSelection s, ref float goal) =>
                {
                    goal = -1.0f;
                    return doc.End();
                });

                return true;

            case TextEditCommand.SelectAll:
                SetOnly(new CodeSelection(new CodePosition(0, 0), doc.End()));
                return true;

            case TextEditCommand.DeleteBackward:
            case TextEditCommand.DeleteForward:
            case TextEditCommand.DeleteWordBackward:
            case TextEditCommand.DeleteWordForward:
            case TextEditCommand.DeleteToLineStart:
            case TextEditCommand.DeleteToLineEnd:
                EditEach(
                    CodeEditKind.Deleting,
                    (CodeSelection s, ref CodeRange replaced, ref string put, ref uint back) =>
                    {
                        if (!s.IsEmpty)
                        {
                            replaced = s.Range;
                        }
                        else if ((command == TextEditCommand.DeleteBackward)
                            && DeleteBackwardSpecial(s.Head, out replaced))
                        {
                            return true;
                        }
                        else
                        {
                            CodePosition at = s.Head;
                            CodePosition other = command switch
                            {
                                TextEditCommand.DeleteBackward => doc.PreviousCharacter(at),
                                TextEditCommand.DeleteForward => doc.NextCharacter(at),
                                TextEditCommand.DeleteWordBackward => WordLeft(at),
                                TextEditCommand.DeleteWordForward => WordRight(at),
                                TextEditCommand.DeleteToLineStart =>
                                    new CodePosition(at.Line, 0),
                                _ => new CodePosition(
                                    at.Line, (uint)doc.LineText(at.Line).Length),
                            };

                            replaced = CodeRange.Ordered(at, other);
                        }

                        return !replaced.IsEmpty;
                    });

                return true;

            case TextEditCommand.InsertNewline:
                Newline();
                return true;

            case TextEditCommand.Undo:
            case TextEditCommand.Redo:
                {
                    if (m_readOnly)
                    {
                        // Undoing is editing the text: a read-only editor shows, never changes.
                        return false;
                    }

                    List<CodeSelection> selections = [];
                    bool done = (command == TextEditCommand.Undo)
                        ? doc.Undo(selections)
                        : doc.Redo(selections);
                    if (done)
                    {
                        SetSelections(
                            System.Runtime.InteropServices.CollectionsMarshal.AsSpan(
                                selections));
                    }

                    return done;
                }

            case TextEditCommand.Cut:
                Copy(true);
                return true;

            case TextEditCommand.Copy:
                Copy(false);
                return true;

            case TextEditCommand.Paste:
                Paste();
                return true;

            default:
                return false;
        }
    }

    /// Types `text` at every caret, replacing what each selects (one undo step while typing goes
    /// on). One character in a language: auto-closed brackets and quotes (typing a close over the
    /// one put skips it), a selection surrounded, a closing word or mark first on its line
    /// outdenting it.
    public void Type(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        // One character, in a language that pairs or outdents: its own rules.
        if ((m_language != null) && (text.Length >= 1) && (text.Length <= 4)
            && (TextSegmentation.NextGrapheme(text, 0) == text.Length) && (text[0] != '\n'))
        {
            TypeCharacter(text);
        }
        else
        {
            EditEach(
                CodeEditKind.Typing,
                (CodeSelection s, ref CodeRange replaced, ref string put, ref uint back) =>
                {
                    replaced = s.Range;
                    put = text;
                    return true;
                });
        }

        CompleteAfterTyping(text);
    }

    /// Comments the lines the selections cover, or uncomments them when all are (a block comment
    /// round each selection where the language has no line comment).
    public void ToggleComment()
    {
        if (m_language == null)
        {
            return;
        }

        CodeLanguage lang = m_language;
        List<Planned> edits = [];
        if (lang.LineComment.Length == 0)
        {
            // Only block comments (markup's): round each selection, or its caret's line; off again
            // where a selection is one already.
            string open = lang.BlockComment.Open;
            string close = lang.BlockComment.Close;
            if (open.Length == 0)
            {
                return;
            }

            foreach (CodeSelection sel in m_selections)
            {
                CodeRange r = sel.Range;
                if (r.IsEmpty)
                {
                    string lineText = m_doc.LineText(r.Start.Line);
                    r = new CodeRange(
                        new CodePosition(r.Start.Line, IndentOf(lineText)),
                        new CodePosition(r.Start.Line, (uint)lineText.Length));
                }

                string inside = m_doc.TextIn(r);
                if ((inside.Length >= open.Length + close.Length)
                    && inside.StartsWith(open, StringComparison.Ordinal)
                    && inside.EndsWith(close, StringComparison.Ordinal))
                {
                    string body = inside[open.Length..(inside.Length - close.Length)];
                    if ((body.Length >= 2) && (body[0] == ' ') && (body[^1] == ' '))
                    {
                        body = body[1..^1];
                    }

                    edits.Add(new Planned(r, body));
                }
                else
                {
                    edits.Add(new Planned(r, open + " " + inside + " " + close));
                }
            }

            ApplyPlanned(edits);
            return;
        }

        string mark = lang.LineComment;
        List<uint> firsts = [];
        List<uint> lasts = [];
        LineBlocks(firsts, lasts);

        // Off when every line with text is commented; else on, at the least indent.
        bool all = true;
        uint least = uint.MaxValue;
        for (int b = 0; b < firsts.Count; b++)
        {
            for (uint line = firsts[b]; line <= lasts[b]; line++)
            {
                string text = m_doc.LineText(line);
                uint indent = IndentOf(text);
                if (indent == (uint)text.Length)
                {
                    continue;
                }

                least = System.Math.Min(least, indent);
                all = all && text.AsSpan((int)indent).StartsWith(mark, StringComparison.Ordinal);
            }
        }

        if (least == uint.MaxValue)
        {
            // Only blank lines.
            return;
        }

        for (int b = 0; b < firsts.Count; b++)
        {
            for (uint line = firsts[b]; line <= lasts[b]; line++)
            {
                string text = m_doc.LineText(line);
                uint indent = IndentOf(text);
                if (indent == (uint)text.Length)
                {
                    continue;
                }

                if (all)
                {
                    uint cut = (uint)mark.Length;
                    if (((int)(indent + cut) < text.Length)
                        && (text[(int)(indent + cut)] == ' '))
                    {
                        cut++;
                    }

                    edits.Add(new Planned(
                        new CodeRange(
                            new CodePosition(line, indent),
                            new CodePosition(line, indent + cut)),
                        string.Empty));
                }
                else
                {
                    edits.Add(new Planned(
                        new CodeRange(
                            new CodePosition(line, least), new CodePosition(line, least)),
                        mark + " "));
                }
            }
        }

        ApplyPlanned(edits);
    }

    /// Indents (or outdents) the lines the selections cover by a tab stop.
    public void IndentLines(bool outdent)
    {
        List<uint> firsts = [];
        List<uint> lasts = [];
        LineBlocks(firsts, lasts);
        List<Planned> edits = [];
        for (int b = 0; b < firsts.Count; b++)
        {
            for (uint line = firsts[b]; line <= lasts[b]; line++)
            {
                string text = m_doc.LineText(line);
                uint indent = IndentOf(text);
                if (!outdent)
                {
                    // A blank line keeps no indent.
                    if (indent < (uint)text.Length)
                    {
                        edits.Add(new Planned(
                            new CodeRange(
                                new CodePosition(line, 0), new CodePosition(line, 0)),
                            IndentText(m_tabSize)));
                    }

                    continue;
                }

                // Up to a stop's worth of what indents it.
                uint columns = 0;
                uint units = 0;
                while ((units < indent) && (columns < m_tabSize))
                {
                    columns = (text[(int)units] == '\t') ? m_tabSize : (columns + 1);
                    units++;
                }

                if (units > 0)
                {
                    edits.Add(new Planned(
                        new CodeRange(
                            new CodePosition(line, 0), new CodePosition(line, units)),
                        string.Empty));
                }
            }
        }

        ApplyPlanned(edits);
    }

    /// Moves the lines the selections cover up or down past their neighbour.
    public void MoveLines(bool up)
    {
        if (m_readOnly)
        {
            // Edits the document directly, not through ApplyPlanned's read-only check.
            return;
        }

        List<uint> firsts = [];
        List<uint> lasts = [];
        LineBlocks(firsts, lasts);
        if ((firsts.Count == 0) || (up && (firsts[0] == 0))
            || (!up && (lasts[^1] + 1 >= m_doc.LineCount)))
        {
            return;
        }

        // Each block and the line it passes, swapped as one edit; the selections a line along.
        CodePosition Shifted(CodePosition p) =>
            new CodePosition(up ? (p.Line - 1) : (p.Line + 1), p.Column);

        List<CodeSelection> before = [..m_selections];
        List<CodeSelection> after = [..m_selections];
        m_doc.Begin(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(before));
        for (int k = 0; k < firsts.Count; k++)
        {
            int b = up ? k : (firsts.Count - 1 - k);
            uint first = firsts[b];
            uint last = lasts[b];
            uint neighbour = up ? (first - 1) : (last + 1);
            CodeRange span = new CodeRange(
                new CodePosition(up ? neighbour : first, 0),
                new CodePosition(
                    up ? last : neighbour,
                    (uint)m_doc.LineText(up ? last : neighbour).Length));
            string block = m_doc.TextIn(new CodeRange(
                new CodePosition(first, 0),
                new CodePosition(last, (uint)m_doc.LineText(last).Length)));
            string other = m_doc.LineText(neighbour);
            string put = (up ? block : other) + "\n" + (up ? other : block);
            _ = m_doc.Replace(span, put);
            for (int i = 0; i < after.Count; i++)
            {
                CodeSelection sel = after[i];
                if ((sel.Range.Start.Line >= first) && (sel.Range.End.Line <= last + 1))
                {
                    after[i] = new CodeSelection(Shifted(sel.Anchor), Shifted(sel.Head));
                }
            }
        }

        m_doc.End(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(after));
        SetSelections(
            System.Runtime.InteropServices.CollectionsMarshal.AsSpan(after), m_primary);
    }

    /// Copies the lines the selections cover below (or above) them, the selections going with the
    /// copy.
    public void DuplicateLines(bool up)
    {
        if (m_readOnly)
        {
            // Edits the document directly, not through ApplyPlanned's read-only check.
            return;
        }

        List<uint> firsts = [];
        List<uint> lasts = [];
        LineBlocks(firsts, lasts);
        List<CodeSelection> before = [..m_selections];
        List<CodeSelection> after = [..m_selections];
        m_doc.Begin(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(before));
        for (int k = firsts.Count - 1; k >= 0; k--)
        {
            uint first = firsts[k];
            uint last = lasts[k];
            uint count = last - first + 1;
            string block = m_doc.TextIn(new CodeRange(
                new CodePosition(first, 0),
                new CodePosition(last, (uint)m_doc.LineText(last).Length)));

            // The copy after the block's end: the selections go to it (down) or stay on the first
            // (up).
            _ = m_doc.Insert(
                new CodePosition(last, (uint)m_doc.LineText(last).Length), "\n" + block);
            for (int i = 0; i < after.Count; i++)
            {
                CodeSelection sel = after[i];
                bool inside = (sel.Range.Start.Line >= first) && (sel.Range.End.Line <= last);
                if (inside && !up)
                {
                    after[i] = new CodeSelection(
                        new CodePosition(sel.Anchor.Line + count, sel.Anchor.Column),
                        new CodePosition(sel.Head.Line + count, sel.Head.Column));
                }
                else if (!inside && (sel.Range.Start.Line > last))
                {
                    after[i] = new CodeSelection(
                        new CodePosition(sel.Anchor.Line + count, sel.Anchor.Column),
                        new CodePosition(sel.Head.Line + count, sel.Head.Column));
                }
            }
        }

        m_doc.End(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(after));
        SetSelections(
            System.Runtime.InteropServices.CollectionsMarshal.AsSpan(after), m_primary);
    }

    public void DeleteLines()
    {
        List<uint> firsts = [];
        List<uint> lasts = [];
        LineBlocks(firsts, lasts);
        List<Planned> edits = [];
        for (int b = 0; b < firsts.Count; b++)
        {
            uint first = firsts[b];
            uint last = lasts[b];
            if (last + 1 < m_doc.LineCount)
            {
                edits.Add(new Planned(
                    new CodeRange(
                        new CodePosition(first, 0), new CodePosition(last + 1, 0)),
                    string.Empty));
            }
            else if (first > 0)
            {
                edits.Add(new Planned(
                    new CodeRange(
                        new CodePosition(
                            first - 1, (uint)m_doc.LineText(first - 1).Length),
                        new CodePosition(last, (uint)m_doc.LineText(last).Length)),
                    string.Empty));
            }
            else
            {
                edits.Add(new Planned(
                    new CodeRange(new CodePosition(0, 0), m_doc.End()), string.Empty));
            }
        }

        ApplyPlanned(edits);
    }

    /// Selects the primary caret's word, or adds a selection at the next match of the primary's
    /// text (Ctrl+D); false when there is none further.
    public bool AddNextOccurrence()
    {
        CodeSelection primary = Primary;
        if (primary.IsEmpty)
        {
            // First, the word at the caret.
            TextRange word = TextSegmentation.WordRangeAt(
                m_doc.LineText(primary.Head.Line), (int)primary.Head.Column);
            if (word.Start == word.End)
            {
                return false;
            }

            CodeSelection one = new CodeSelection(
                new CodePosition(primary.Head.Line, (uint)word.Start),
                new CodePosition(primary.Head.Line, (uint)word.End));
            List<CodeSelection> next = [..m_selections];
            next[m_primary] = one;
            SetSelections(
                System.Runtime.InteropServices.CollectionsMarshal.AsSpan(next), m_primary);
            return true;
        }

        string needle = m_doc.TextIn(primary.Range);

        // From the last selection's end, round to the start; one already selected is skipped.
        CodePosition from = m_selections[^1].Range.End;
        for (int tries = 0; tries <= m_selections.Count; tries++)
        {
            if (!m_doc.Find(needle, from, true, false, true, out CodeRange found))
            {
                return false;
            }

            bool taken = false;
            foreach (CodeSelection sel in m_selections)
            {
                taken = taken || (sel.Range == found);
            }

            if (!taken)
            {
                m_selections.Add(new CodeSelection(found.Start, found.End));
                m_primary = m_selections.Count - 1;
                Normalize();
                ResetGoals();
                SelectionsChanged();
                return true;
            }

            from = found.End;
        }

        return false;
    }

    /// Selects every match of the primary selection's text (Ctrl+Shift+L).
    public void SelectAllOccurrences()
    {
        if (Primary.IsEmpty && !AddNextOccurrence())
        {
            return;
        }

        string needle = m_doc.TextIn(Primary.Range);
        List<CodeSelection> all = [];
        CodePosition from = new CodePosition(0, 0);
        while (m_doc.Find(needle, from, true, false, false, out CodeRange found))
        {
            all.Add(new CodeSelection(found.Start, found.End));
            from = (found.End == found.Start) ? m_doc.NextCharacter(found.End) : found.End;
            if (found.End == m_doc.End())
            {
                break;
            }
        }

        if (all.Count != 0)
        {
            SetSelections(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(all));
        }
    }

    /// Adds a caret a line above (or below) the primary, at its goal across.
    public void AddCursorVertically(bool up)
    {
        float goal = m_goals[m_primary];
        CodePosition from = Primary.Head;
        if ((up && (from.Line == 0)) || (!up && (from.Line + 1 >= m_doc.LineCount)))
        {
            return;
        }

        CodePosition at = Vertical(from, up ? -1 : 1, ref goal);
        m_selections.Add(new CodeSelection(at, at));
        m_primary = m_selections.Count - 1;
        Normalize();
        ResetGoals();
        m_goals[m_primary] = goal;
        SelectionsChanged();
    }

    /// The bracket at or before `at` (not in a string or comment) and the one matching it.
    public bool FindMatchingBracket(CodePosition at, out CodeRange bracket, out CodeRange match)
    {
        bracket = default;
        match = default;
        if ((m_language == null) || (m_language.Brackets.Count == 0))
        {
            return false;
        }

        CodePosition place = m_doc.Clamp(at);

        // The bracket after the caret, else the one before it.
        for (int side = 0; side < 2; side++)
        {
            string line = m_doc.LineText(place.Line);
            if ((side == 1) && (place.Column == 0))
            {
                break;
            }

            foreach (CodePair pair in m_language.Brackets)
            {
                for (int which = 0; which < 2; which++)
                {
                    string mark = (which == 0) ? pair.Open : pair.Close;
                    uint column = (side == 0)
                        ? place.Column
                        : (place.Column
                            - (uint)System.Math.Min(mark.Length, (int)place.Column));
                    if ((mark.Length == 0) || ((int)column + mark.Length > line.Length)
                        || !line.AsSpan((int)column, mark.Length).Equals(
                            mark, StringComparison.Ordinal)
                        || SkipToken(TokenAtColumn(place.Line, column)))
                    {
                        continue;
                    }

                    bracket = new CodeRange(
                        new CodePosition(place.Line, column),
                        new CodePosition(place.Line, column + (uint)mark.Length));

                    // Out from it, its kind counted, past strings and comments, a few thousand
                    // lines at most.
                    if (MatchFrom(pair, which == 0, place.Line, column, out match))
                    {
                        return true;
                    }

                    return false;
                }
            }
        }

        return false;
    }

    private static bool SkipToken(CodeToken t) =>
        (t == CodeToken.String) || (t == CodeToken.Comment) || (t == CodeToken.Escape);

    // The bracket matching `pair`'s side, counted out from `line` and `column`.
    private bool MatchFrom(CodePair pair, bool forward, uint line, uint column,
        out CodeRange match)
    {
        match = default;
        string open = pair.Open;
        string close = pair.Close;
        int depth = 0;
        uint l = line;
        long c = column;
        for (uint seen = 0; seen < 4000; seen++)
        {
            string text = m_doc.LineText(l);
            while (forward ? (c < text.Length) : (c >= 0))
            {
                uint col = (uint)c;
                bool isOpen = ((int)col + open.Length <= text.Length)
                    && text.AsSpan((int)col, open.Length).Equals(
                        open, StringComparison.Ordinal);
                bool isClose = ((int)col + close.Length <= text.Length)
                    && text.AsSpan((int)col, close.Length).Equals(
                        close, StringComparison.Ordinal);
                if ((isOpen || isClose) && !SkipToken(TokenAtColumn(l, col)))
                {
                    depth += (isOpen == forward) ? 1 : -1;
                    if (depth == 0)
                    {
                        uint size = (uint)(isOpen ? open.Length : close.Length);
                        match = new CodeRange(
                            new CodePosition(l, col), new CodePosition(l, col + size));
                        return true;
                    }
                }

                c += forward ? 1 : -1;
            }

            if (forward ? (l + 1 >= m_doc.LineCount) : (l == 0))
            {
                return false;
            }

            l = forward ? (l + 1) : (l - 1);
            c = forward ? 0 : (m_doc.LineText(l).Length - 1);
        }

        return false;
    }
}
