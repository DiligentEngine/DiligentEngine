using System;
using System.Text;
using Diligent.Fonts;

namespace Diligent.GUI;

// The editing model: a text with a caret and an anchor, edited by named commands. Offsets are code
// units kept on grapheme boundaries, so a caret never splits an e with a combining acute or an
// emoji's parts; words come from TextSegmentation. Keys reach the model through the keymap: a field
// declares the "textinput" key context, the GUI binds the editing keys to the commands' names
// there, and the field handles each name by running it here, so the keys are rebindable and a menu
// can show and run them like any other command.
//
// Vertical movement and a visual line's ends ask a view's lines, a wrapped text area knowing them;
// with none, lines are the text's own, between line breaks. Undo keeps whole snapshots and folds a
// run of typing, or of deleting one way, into one step while it goes on within a second, the host
// advancing the model's clock; moving the caret, or any other edit, ends the run.
//
// OFFSETS ARE CODE UNITS where the Beef said bytes, which is the module's UTF-16 rule. Snap reads
// the same way it always did, backing off what cannot begin a grapheme: a UTF-8 continuation byte
// there, the low half of a surrogate pair here.

public enum TextEditCommand : byte
{
    MoveLeft,
    MoveRight,
    MoveWordLeft,
    MoveWordRight,
    MoveLineStart,
    MoveLineEnd,
    MoveUp,
    MoveDown,
    MovePageUp,
    MovePageDown,
    MoveDocumentStart,
    MoveDocumentEnd,
    SelectLeft,
    SelectRight,
    SelectWordLeft,
    SelectWordRight,
    SelectLineStart,
    SelectLineEnd,
    SelectUp,
    SelectDown,
    SelectPageUp,
    SelectPageDown,
    SelectDocumentStart,
    SelectDocumentEnd,
    SelectAll,
    DeleteBackward,
    DeleteForward,
    DeleteWordBackward,
    DeleteWordForward,
    DeleteToLineStart,
    DeleteToLineEnd,
    InsertNewline,
    Undo,
    Redo,
    Cut,
    Copy,
    Paste,
    Count,
}

/// The names TextEditModel keeps out of the public surface, one per command.
///
/// The Beef sized this array by Count, so ITS COMPILER refused a command without a name. A C#
/// collection expression carries no such bound, and a command added without a name would instead
/// read past the end when something asked for it. EveryCommandHasAName in the suite is that check,
/// moved from the compiler to the tests, as the style slot table's was.
internal static partial class TextEditModelDetail
{
    public static readonly string[] TextEditCommandNames =
    [
        "text.move-left", "text.move-right", "text.move-word-left", "text.move-word-right",
        "text.move-line-start", "text.move-line-end", "text.move-up", "text.move-down",
        "text.move-page-up", "text.move-page-down", "text.move-document-start",
        "text.move-document-end", "text.select-left", "text.select-right",
        "text.select-word-left", "text.select-word-right", "text.select-line-start",
        "text.select-line-end", "text.select-up", "text.select-down", "text.select-page-up",
        "text.select-page-down", "text.select-document-start", "text.select-document-end",
        "text.select-all", "text.delete-backward", "text.delete-forward",
        "text.delete-word-backward", "text.delete-word-forward", "text.delete-to-line-start",
        "text.delete-to-line-end", "text.newline", "text.undo", "text.redo", "text.cut",
        "text.copy", "text.paste",
    ];
}

/// What a view knows of the lines it shows the text in; wrapped, they are not the text's own.
public interface ITextLines
{
    /// How many lines a page moves.
    int LinesPerPage { get; }

    /// The line holding the caret at `offset`; its ends are where Home and End go.
    TextRange LineAt(int offset);

    /// The offset `lines` lines above (negative) or below `offset`, nearest `goalX` across; the
    /// text's start or end past the first or last line. A `goalX` below 0 means from the offset's
    /// own x, which it then sets.
    int OffsetByLines(int offset, int lines, ref float goalX);
}

/// What a view knows of where carets stand: Left and Right move across what it shows, which in
/// mixed-direction text is not the order the text is stored in.
public interface ITextCaretPlaces
{
    /// The caret one place left (`step` below 0) or right of (`offset`, `upstream`); false when
    /// there is none that way, and it stays.
    bool OffsetVisually(int offset, bool upstream, int step, out int outOffset,
        out bool outUpstream);

    /// Whether the paragraph holding `offset` runs right to left: there a word to the left is the
    /// next one, and a selection's left end its logical end.
    bool IsRightToLeftAt(int offset);
}

public partial class TextEditModel
{
    /// How long a run of typing, or of deleting, folds into one undo step.
    public const double CoalesceSeconds = 1.0;

    private readonly UndoStack m_undo = new UndoStack();

    private string m_text = string.Empty;
    private int m_caret;
    private int m_anchor;
    private ulong m_version;
    private InputFilter m_filter = new InputFilter();

    private ITextLines? m_lines;
    private ITextCaretPlaces? m_places;

    /// The caret's affinity.
    private bool m_upstream;

    private int m_maxLength;

    /// Where vertical movement aims across; -1 means from the caret.
    private float m_goalX = -1.0f;

    private double m_now;
    private double m_runTime;
    private RunKind m_run = RunKind.None;
    private bool m_multiline;
    private bool m_readOnly;
    private bool m_copyAllowed = true;

    private enum RunKind : byte
    {
        None,
        Typing,
        DeletingBack,
        DeletingForward,
        Other,
    }

    /// The text. Set from outside an edit, the caret goes to its end and the history goes.
    public string Text
    {
        get => m_text;
        set
        {
            ArgumentNullException.ThrowIfNull(value);

            m_text = value;
            m_caret = m_text.Length;
            m_anchor = m_caret;
            m_upstream = false;
            m_undo.Clear();
            EndRun();
            m_goalX = -1.0f;
            Changed();
        }
    }

    /// How many times the text has changed; a view redraws and notifies on a new count.
    public ulong Version => m_version;

    public int Caret => m_caret;

    /// Whether the caret stands after the text before it rather than before the text after it,
    /// where the two differ, at a direction's boundary.
    public bool IsCaretUpstream => m_upstream;

    public int Anchor => m_anchor;

    public bool HasSelection => m_caret != m_anchor;

    public TextRange Selection =>
        new TextRange(System.Math.Min(m_caret, m_anchor), System.Math.Max(m_caret, m_anchor));

    public string SelectedText
    {
        get
        {
            TextRange s = Selection;
            return m_text[s.Start..s.End];
        }
    }

    public bool Multiline
    {
        get => m_multiline;
        set => m_multiline = value;
    }

    public bool ReadOnly
    {
        get => m_readOnly;
        set => m_readOnly = value;
    }

    /// The most graphemes the text may hold; 0 is no limit, and what does not fit is cut.
    public int MaxLength
    {
        get => m_maxLength;
        set => m_maxLength = value;
    }

    /// What it lets in. Never null to read: a model always has a filter, and setting null gives
    /// it a fresh permissive one, so `Filter.Mode` needs no null check.
    ///
    /// SETTABLE FROM NULL BUT NOT NULLABLE TO READ, which one C# type cannot say, so null goes
    /// through SetFilter instead. Annotating the property nullable, as this did at first, made
    /// every reader test for a null the getter can never return.
    ///
    /// The Beef said the model TAKES AND OWNS the filter, deleting the one it had. Nothing is
    /// owned here: the old filter is simply let go of.
    public InputFilter Filter
    {
        get => m_filter;
        set => SetFilter(value);
    }

    /// The filter it uses, or a fresh permissive one for null.
    public void SetFilter(InputFilter? filter)
    {
        if (ReferenceEquals(filter, m_filter))
        {
            return;
        }

        m_filter = filter ?? new InputFilter();
    }

    /// Whether the text may leave through copy and cut; a password's may not.
    public bool CopyAllowed
    {
        get => m_copyAllowed;
        set => m_copyAllowed = value;
    }

    public UndoStack UndoStack => m_undo;

    /// The model's clock, in seconds, which undo folding reads.
    public double Time
    {
        get => m_now;
        set => m_now = value;
    }

    /// The command's name, as the keymap binds it ("text.move-word-left").
    public static string CommandName(TextEditCommand command) =>
        TextEditModelDetail.TextEditCommandNames[(int)command];

    /// The command a name names, as the keymap binds it; false for a name that is not the model's.
    public static bool FindCommand(ReadOnlySpan<char> name, out TextEditCommand outCommand)
    {
        outCommand = default;
        for (int i = 0; i < (int)TextEditCommand.Count; i++)
        {
            if (name.Equals(TextEditModelDetail.TextEditCommandNames[i], StringComparison.Ordinal))
            {
                outCommand = (TextEditCommand)i;
                return true;
            }
        }

        return false;
    }

    /// Puts the caret at `offset`, snapped back to a grapheme boundary; `extend` keeps the anchor,
    /// so the selection grows to it.
    public void SetCaret(int offset, bool extend = false, bool upstream = false)
    {
        m_caret = Snap(offset);
        m_upstream = upstream && (m_caret == offset);
        if (!extend)
        {
            m_anchor = m_caret;
        }

        EndRun();
        m_goalX = -1.0f;
    }

    public void Select(TextRange range)
    {
        m_anchor = Snap(range.Start);
        m_caret = Snap(range.End);
        m_upstream = false;
        EndRun();
        m_goalX = -1.0f;
    }

    public void SelectAll() => Select(new TextRange(0, m_text.Length));

    /// Selects the word, spaces or punctuation at `offset`, which is what a double click does.
    public void SelectWordAt(int offset) =>
        Select(TextSegmentation.WordRangeAt(m_text, Snap(offset)));

    /// The lines vertical movement and Home and End follow; null leaves the text's own. Borrowed.
    public void SetLines(ITextLines? lines) => m_lines = lines;

    /// Where carets stand in the view; null leaves Left and Right moving by graphemes, as the text
    /// is stored. Borrowed.
    public void SetCaretPlaces(ITextCaretPlaces? places) => m_places = places;

    /// Types `text` at the caret, over the selection: what the filter lets in, line breaks only in
    /// a multiline text, as much as the length limit leaves room for. True when it changed.
    public bool Insert(ReadOnlySpan<char> text) => InsertText(text, RunKind.Typing);

    /// Runs `command`; `clipboard`, borrowed, serves cut, copy and paste, and null leaves them
    /// doing nothing. True when it applies to this text: a read-only text takes moves and copies,
    /// not edits.
    public bool Run(TextEditCommand command, IClipboard? clipboard = null)
    {
        string text = m_text;
        switch (command)
        {
            // Across what the view shows; a selection collapses to its end on that side, and in a
            // right-to-left paragraph Left goes to its logical end.
            case TextEditCommand.MoveLeft:
                return HasSelection
                    ? MoveCaret(RightToLeftHere() ? Selection.End : Selection.Start, false)
                    : MoveAcross(-1, false);

            case TextEditCommand.MoveRight:
                return HasSelection
                    ? MoveCaret(RightToLeftHere() ? Selection.Start : Selection.End, false)
                    : MoveAcross(1, false);

            case TextEditCommand.SelectLeft:
                return MoveAcross(-1, true);

            case TextEditCommand.SelectRight:
                return MoveAcross(1, true);

            // A word on that side, by the text's own order in the caret's paragraph: to the left
            // of a right-to-left one is the next word.
            case TextEditCommand.MoveWordLeft:
            case TextEditCommand.SelectWordLeft:
                return MoveCaret(
                    RightToLeftHere()
                        ? TextSegmentation.NextWordBoundary(text, m_caret)
                        : TextSegmentation.PrevWordBoundary(text, m_caret),
                    command == TextEditCommand.SelectWordLeft);

            case TextEditCommand.MoveWordRight:
            case TextEditCommand.SelectWordRight:
                return MoveCaret(
                    RightToLeftHere()
                        ? TextSegmentation.PrevWordBoundary(text, m_caret)
                        : TextSegmentation.NextWordBoundary(text, m_caret),
                    command == TextEditCommand.SelectWordRight);

            case TextEditCommand.MoveLineStart:
            case TextEditCommand.SelectLineStart:
                return MoveCaret(LineAt(m_caret).Start,
                    command == TextEditCommand.SelectLineStart);

            case TextEditCommand.MoveLineEnd:
            case TextEditCommand.SelectLineEnd:
                return MoveCaret(LineAt(m_caret).End, command == TextEditCommand.SelectLineEnd);

            case TextEditCommand.MoveDocumentStart:
            case TextEditCommand.SelectDocumentStart:
                return MoveCaret(0, command == TextEditCommand.SelectDocumentStart);

            case TextEditCommand.MoveDocumentEnd:
            case TextEditCommand.SelectDocumentEnd:
                return MoveCaret(text.Length, command == TextEditCommand.SelectDocumentEnd);

            case TextEditCommand.MoveUp:
            case TextEditCommand.SelectUp:
                return MoveLines(-1, command == TextEditCommand.SelectUp);

            case TextEditCommand.MoveDown:
            case TextEditCommand.SelectDown:
                return MoveLines(1, command == TextEditCommand.SelectDown);

            case TextEditCommand.MovePageUp:
            case TextEditCommand.SelectPageUp:
                return MoveLines(-PageLines(), command == TextEditCommand.SelectPageUp);

            case TextEditCommand.MovePageDown:
            case TextEditCommand.SelectPageDown:
                return MoveLines(PageLines(), command == TextEditCommand.SelectPageDown);

            case TextEditCommand.SelectAll:
                SelectAll();
                return true;

            case TextEditCommand.DeleteBackward:
                return DeleteTo(
                    HasSelection ? m_caret : TextSegmentation.PrevGrapheme(text, m_caret),
                    RunKind.DeletingBack);

            case TextEditCommand.DeleteForward:
                return DeleteTo(
                    HasSelection ? m_caret : TextSegmentation.NextGrapheme(text, m_caret),
                    RunKind.DeletingForward);

            case TextEditCommand.DeleteWordBackward:
                return DeleteTo(
                    HasSelection ? m_caret : TextSegmentation.PrevWordBoundary(text, m_caret),
                    RunKind.Other);

            case TextEditCommand.DeleteWordForward:
                return DeleteTo(
                    HasSelection ? m_caret : TextSegmentation.NextWordBoundary(text, m_caret),
                    RunKind.Other);

            case TextEditCommand.DeleteToLineStart:
                return DeleteTo(HasSelection ? m_caret : LineAt(m_caret).Start, RunKind.Other);

            case TextEditCommand.DeleteToLineEnd:
                return DeleteTo(HasSelection ? m_caret : LineAt(m_caret).End, RunKind.Other);

            case TextEditCommand.InsertNewline:
                return m_multiline && InsertText("\n", RunKind.Other);

            case TextEditCommand.Undo:
                return StepHistory(true);

            case TextEditCommand.Redo:
                return StepHistory(false);

            case TextEditCommand.Copy:
                if ((clipboard != null) && HasSelection && m_copyAllowed)
                {
                    clipboard.SetText(SelectedText);
                }

                return true;

            case TextEditCommand.Cut:
                if (!m_copyAllowed)
                {
                    // Nothing leaves a password, and nothing goes.
                    return true;
                }

                if ((clipboard != null) && HasSelection)
                {
                    clipboard.SetText(SelectedText);
                }

                if (m_readOnly)
                {
                    // A read-only cut is a copy.
                    return true;
                }

                return DeleteTo(m_caret, RunKind.Other);

            case TextEditCommand.Paste:
                if (m_readOnly)
                {
                    return false;
                }

                if ((clipboard != null) && clipboard.HasText)
                {
                    StringBuilder pasted = new StringBuilder();
                    clipboard.GetText(pasted);
                    InsertText(pasted.ToString(), RunKind.Other);
                }

                return true;

            default:
                return false;
        }
    }

    private int Snap(int offset)
    {
        string text = m_text;
        offset = System.Math.Min(offset, text.Length);

        // Back off the low half of a surrogate pair, then off a mark that belongs to the grapheme
        // before. The Beef backed off a UTF-8 continuation byte here, which is the same rule in
        // the other encoding: never stop where a character cannot begin.
        while ((offset > 0) && (offset < text.Length)
            && (char.IsLowSurrogate(text[offset])
                || !TextSegmentation.IsGraphemeBoundary(text, offset)))
        {
            offset--;
        }

        return offset;
    }

    /// Whether the caret's paragraph runs right to left, as the view says; with no view, left to
    /// right.
    private bool RightToLeftHere() => (m_places != null) && m_places.IsRightToLeftAt(m_caret);

    /// One place left or right: across the view where it says where carets stand, else by a
    /// grapheme as the text is stored.
    private bool MoveAcross(int step, bool extend)
    {
        string text = m_text;
        if (m_places == null)
        {
            return MoveCaret(
                (step < 0)
                    ? TextSegmentation.PrevGrapheme(text, m_caret)
                    : TextSegmentation.NextGrapheme(text, m_caret),
                extend);
        }

        if (!m_places.OffsetVisually(m_caret, m_upstream, step, out int to, out bool upstream))
        {
            return MoveCaret(m_caret, extend, m_upstream);
        }

        int snapped = Snap(System.Math.Min(to, text.Length));
        return MoveCaret(snapped, extend, upstream && (snapped == to));
    }

    private bool MoveCaret(int to, bool extend, bool upstream = false)
    {
        m_upstream = upstream;
        m_caret = to;
        if (!extend)
        {
            m_anchor = to;
        }

        EndRun();
        m_goalX = -1.0f;
        return true;
    }

    private TextRange LineAt(int offset) => (m_lines != null)
        ? m_lines.LineAt(offset)
        : TextSegmentation.LineRangeAt(m_text, offset);

    private int PageLines() => (m_lines != null) ? System.Math.Max(1, m_lines.LinesPerPage) : 1;

    private bool MoveLines(int lines, bool extend)
    {
        if (!m_multiline)
        {
            return false;
        }

        int to;
        if (m_lines != null)
        {
            float x = m_goalX;
            to = m_lines.OffsetByLines(m_caret, lines, ref x);
            m_goalX = x;
        }
        else
        {
            to = OffsetByTextLines(lines);
        }

        // The goal stays for the next vertical move.
        m_caret = to;
        m_upstream = false;
        if (!extend)
        {
            m_anchor = to;
        }

        EndRun();
        return true;
    }

    /// The text's own lines, the column counted in graphemes.
    private int OffsetByTextLines(int lines)
    {
        string text = m_text;
        TextRange line = TextSegmentation.LineRangeAt(text, m_caret);
        if (m_goalX < 0.0f)
        {
            m_goalX = TextSegmentation.GraphemeCount(text.AsSpan()[line.Start..m_caret]);
        }

        for (; lines < 0; lines++)
        {
            if (line.Start == 0)
            {
                return 0;
            }

            line = TextSegmentation.LineRangeAt(text, line.Start - 1);
        }

        for (; lines > 0; lines--)
        {
            int next = line.End;
            while ((next < text.Length) && (text[next] != '\n'))
            {
                next++;
            }

            if (next >= text.Length)
            {
                return text.Length;
            }

            line = TextSegmentation.LineRangeAt(text, next + 1);
        }

        int at = line.Start;
        for (int column = 0; (column < (int)m_goalX) && (at < line.End); column++)
        {
            at = TextSegmentation.NextGrapheme(text, at);
        }

        return System.Math.Min(at, line.End);
    }

    /// Deletes from the caret to `to`, or the selection when there is one.
    private bool DeleteTo(int to, RunKind kind)
    {
        if (m_readOnly)
        {
            return false;
        }

        TextRange range = HasSelection
            ? Selection
            : new TextRange(System.Math.Min(m_caret, to), System.Math.Max(m_caret, to));
        if (range.IsEmpty)
        {
            EndRun();
            return true;
        }

        Remember(HasSelection ? RunKind.Other : kind);
        m_text = m_text.Remove(range.Start, range.End - range.Start);
        m_caret = range.Start;
        m_anchor = range.Start;
        m_upstream = false;
        m_goalX = -1.0f;
        Changed();
        return true;
    }

    private bool InsertText(ReadOnlySpan<char> text, RunKind kind)
    {
        if (m_readOnly)
        {
            return false;
        }

        // What the filter lets in; a single-line text takes a line break as a space.
        StringBuilder accepted = new StringBuilder();
        int i = 0;
        while (i < text.Length)
        {
            uint c = TextUtil.DecodeCodepoint(text, ref i);
            if (c == '\r')
            {
                if ((i < text.Length) && (text[i] == '\n'))
                {
                    // CR LF: the LF follows.
                    continue;
                }

                c = '\n';
            }

            if ((c == '\n') && !m_multiline)
            {
                c = ' ';
            }

            if ((c != '\n') && (c != '\t') && (c < 0x20))
            {
                // Other controls are not text.
                continue;
            }

            if ((c != '\n') && !m_filter.Accept((int)c))
            {
                continue;
            }

            accepted.Append(char.ConvertFromUtf32((int)c));
        }

        // As many graphemes as the limit leaves room for.
        TextRange selection = Selection;
        if (m_maxLength > 0)
        {
            string whole = m_text;
            int kept = TextSegmentation.GraphemeCount(whole)
                - TextSegmentation.GraphemeCount(whole.AsSpan()[selection.Start..selection.End]);
            int room = (kept >= m_maxLength) ? 0 : (m_maxLength - kept);
            string typed = accepted.ToString();
            int end = 0;
            for (int n = 0; (n < room) && (end < typed.Length); n++)
            {
                end = TextSegmentation.NextGrapheme(typed, end);
            }

            accepted.Length = end;
        }

        // Nothing of what was typed is let in: nothing changes, and the selection it would have
        // replaced stays rather than being deleted for nothing.
        if ((accepted.Length == 0) && (selection.IsEmpty || (text.Length != 0)))
        {
            return false;
        }

        Remember(selection.IsEmpty ? kind : RunKind.Other);
        string insert = accepted.ToString();
        m_text = m_text.Remove(selection.Start, selection.End - selection.Start)
            .Insert(selection.Start, insert);
        m_caret = selection.Start + insert.Length;
        m_anchor = m_caret;
        m_upstream = false;
        m_goalX = -1.0f;
        Changed();
        return true;
    }

    /// Before an edit: a new undo step, unless it goes on the run before it.
    private void Remember(RunKind kind)
    {
        bool folds = (kind != RunKind.Other) && (kind == m_run)
            && ((m_now - m_runTime) <= CoalesceSeconds);
        if (!folds)
        {
            m_undo.Push(m_text, m_caret, m_anchor);
        }

        m_run = kind;
        m_runTime = m_now;
    }

    private void EndRun() => m_run = RunKind.None;

    private bool StepHistory(bool back)
    {
        if (m_readOnly)
        {
            return false;
        }

        UndoEntry current = new UndoEntry(m_text, m_caret, m_anchor);
        UndoEntry restored = new UndoEntry();
        if (!(back ? m_undo.Undo(current, restored) : m_undo.Redo(current, restored)))
        {
            return true;
        }

        m_text = restored.Text;
        m_caret = System.Math.Min(restored.Caret, m_text.Length);
        m_upstream = false;
        m_anchor = System.Math.Min(restored.Anchor, m_text.Length);
        EndRun();
        m_goalX = -1.0f;
        Changed();
        return true;
    }

    private void Changed() => m_version++;
}
