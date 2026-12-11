using System;
using System.Collections.Generic;
using Diligent.Core;
using GuiText = Diligent.GUI.Text;

namespace Diligent.GUI;

// The code editor's view over a CodeDocument (its own, or one its host shares). Each line in view
// is shaped with the GUI's text and kept until its text changes; tabs go to tab stops in what is
// shown, and the caret and the mouse go by the shaped places, so any font serves. Code runs left
// to right in every language, a string's Arabic still shaped. Only the rows in view are drawn; the
// editor is a scroll container over its lines, the core's bars and wheel scrolling it.
//
// Several selections from the start, sorted and apart (zed's): a click places one caret, Shift
// extends it, Alt adds one; a double click selects a word, a triple a line, a drag extends by what
// the press selected. The keys are the keymap's text commands (the arrows, Home and End, the word
// and page moves, deleting, undo, the clipboard), bound in its own "codeeditor" context by
// BindCodeEditorKeys, each run at every caret; typing goes in at each, one undo step that puts
// every caret back; Return keeps the line's indent; Tab indents; Escape leaves one caret. The
// gutter numbers the lines.
//
// Given a language, each line's tokens are kept with the state it began in and its hash, and a
// line is tokenized again only where it changed or the line before now ends otherwise; tokenizing
// runs to the last line in view. Each token draws in its part's colour (`codeeditor::keyword {
// color: ... }`), so a theme restyles code.
//
// Given its host's language service, a name typed (or a trigger, or Ctrl+Space) opens the
// completion list below the word, a popup that leaves it the focus; while it shows, the editor
// declares "completing" beside "codeeditor", so the list's keys win; the service's word under the
// pointer joins the tooltip after the diagnostics.
//
// Folding: ranges from the language's brackets, its indentation or its regions, or the host's; a
// folded range's lines hide. Soft wrap breaks long lines at the view's width. One map from lines to
// rows serves the carets, the pointer, the scroll and the drawing, so a fold is one row and a
// wrapped line several. Whitespace is drawn by VS Code's choices (none, boundary, selection,
// trailing, all).
//
// WHAT THE PORT CHANGED. Columns are UTF-16 code units, as the document's are. FoldRanges is a
// read-only list with SetFoldRanges beside it, where the Beef had one property whose getter and
// setter were both `Span`, which C# cannot write. The delegates EditEach and MoveEach take are
// named types here, and the Beef's comment about passing the selection `in` to work around its own
// codegen goes with them: C# needs no such care, and they take it by value.

/// Which whitespace is drawn (VS Code's choices): a dot for a space, an arrow for a tab.
public enum CodeWhitespace : byte
{
    None,

    /// All but a single space between words.
    Boundary,

    /// What the selections hold.
    Selection,

    /// What ends a line.
    Trailing,

    All,
}

/// A fold: its first line stays in view; folded, the lines after it to its last hide.
public struct CodeFoldRange : IEquatable<CodeFoldRange>
{
    public uint First;
    public uint Last;

    public CodeFoldRange(uint first, uint last)
    {
        First = first;
        Last = last;
    }

    public static bool operator ==(CodeFoldRange a, CodeFoldRange o) =>
        (a.First == o.First) && (a.Last == o.Last);

    public static bool operator !=(CodeFoldRange a, CodeFoldRange o) => !(a == o);

    public bool Equals(CodeFoldRange other) => this == other;

    public override bool Equals(object? obj) => (obj is CodeFoldRange other) && Equals(other);

    public override int GetHashCode() => HashCode.Combine(First, Last);
}

/// How bad a diagnostic is: each draws in its part's colour (`codeeditor::error`).
public enum CodeSeverity : byte
{
    Hint,
    Info,
    Warning,
    Error,
}

/// What a host says of a run of the code: a compiler's error, a warning. A class: it owns its
/// message; Set copies another.
public sealed class CodeDiagnostic
{
    public CodeDiagnostic()
    {
    }

    public CodeDiagnostic(CodeRange range, CodeSeverity severity, string message)
    {
        Range = range;
        Severity = severity;
        Message = message;
    }

    public CodeRange Range { get; set; }

    public CodeSeverity Severity { get; set; } = CodeSeverity.Error;

    public string Message { get; set; } = string.Empty;

    /// Makes this a copy of `other`.
    public void Set(CodeDiagnostic other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(other, this))
        {
            return;
        }

        Range = other.Range;
        Severity = other.Severity;
        Message = other.Message;
    }
}

public static partial class Coding
{
    // The code editor's own commands, bound in its "codeeditor" key context.
    public const string CodeToggleComment = "code.toggle-comment";
    public const string CodeIndentLines = "code.indent-lines";
    public const string CodeOutdentLines = "code.outdent-lines";
    public const string CodeMoveLinesUp = "code.move-lines-up";
    public const string CodeMoveLinesDown = "code.move-lines-down";
    public const string CodeDuplicateLinesUp = "code.duplicate-lines-up";
    public const string CodeDuplicateLinesDown = "code.duplicate-lines-down";
    public const string CodeDeleteLines = "code.delete-lines";
    public const string CodeAddNextOccurrence = "code.add-next-occurrence";
    public const string CodeSelectAllOccurrences = "code.select-all-occurrences";
    public const string CodeAddCursorAbove = "code.add-cursor-above";
    public const string CodeAddCursorBelow = "code.add-cursor-below";
    public const string CodeFind = "code.find";
    public const string CodeReplace = "code.replace";
    public const string CodeGoToLine = "code.go-to-line";
    public const string CodeFindNext = "code.find-next";
    public const string CodeFindPrevious = "code.find-previous";
    public const string CodeComplete = "code.complete";
    public const string CodeToggleSoftWrap = "code.toggle-soft-wrap";
    public const string CodeToggleWhitespace = "code.toggle-whitespace";
    public const string CodeFold = "code.fold";
    public const string CodeUnfold = "code.unfold";
    public const string CodeFoldAll = "code.fold-all";
    public const string CodeUnfoldAll = "code.unfold-all";
    public const string CodeCompletionNext = "code.completion-next";
    public const string CodeCompletionPrevious = "code.completion-previous";
    public const string CodeCompletionPageDown = "code.completion-page-down";
    public const string CodeCompletionPageUp = "code.completion-page-up";
    public const string CodeCompletionAccept = "code.completion-accept";
    public const string CodeCompletionClose = "code.completion-close";

    /// Binds the code editor's keys (VS Code's), rebindable as any: a host calls it once for a
    /// GUI's keymap, after the GUI's own bindings (which then win a tie). The text editing keys and
    /// its own commands where the editor has the focus (not a field inside it); finding from its
    /// find bar's fields too.
    public static void BindCodeEditorKeys(Keymap keymap)
    {
        ArgumentNullException.ThrowIfNull(keymap);

        const string itself = "codeeditor && !textinput";
        TextEditingKeys.BindTextEditingKeys(keymap, itself);
        foreach (CodeEditorDetail.Binding b in CodeEditorDetail.Bindings)
        {
            string command = b.Command;
            bool finding = (command == CodeFind) || (command == CodeReplace)
                || (command == CodeGoToLine) || (command == CodeFindNext)
                || (command == CodeFindPrevious);
            keymap.Bind(b.Keys, command, finding ? "codeeditor" : itself);
        }

        // The completion list's keys, in the context the editor declares while it shows; bound
        // after the editing keys, at the same depth they win. Tab accepts too (the editor's own
        // key).
        foreach (CodeEditorDetail.Binding b in CodeEditorDetail.ListBindings)
        {
            keymap.Bind(b.Keys, b.Command, "codeeditor && completing && !textinput");
        }
    }

    public static string CodeSeverityName(CodeSeverity severity) => severity switch
    {
        CodeSeverity.Error => "error",
        CodeSeverity.Warning => "warning",
        CodeSeverity.Info => "info",
        _ => "hint",
    };
}

[GuiReflect(true)]
public partial class CodeEditor : UIWidget
{
    public const float BlinkSeconds = 0.5f;

    /// A longer line is cut where it is laid out.
    public const uint LongestLaidOut = 4096;

    private const float GutterPad = 6.0f;

    /// The gutter's start: markers and diagnostics' icons.
    private const float MarkerColumn = 16.0f;

    private const float TextGap = 8.0f;

    /// The gutter's end: a fold's chevron.
    private const float FoldColumn = 14.0f;

    // What it shows when no host shares one.
    private readonly CodeDocument m_own = new CodeDocument();
    private readonly List<Marker> m_markers = [];
    private readonly List<Diagnostic> m_diagnostics = [];

    // Folding: the ranges (the host's or computed), the folded (anchors on their first lines), and
    // each line's first row.
    private readonly List<CodeFoldRange> m_foldRanges = [];
    private readonly List<CodeFoldRange> m_hostRanges = [];
    private readonly List<CodeAnchorId> m_folded = [];
    private readonly List<uint> m_rowStart = [];

    // A folded line's placeholder.
    private readonly GuiText m_foldText = new GuiText();

    private readonly List<CodeRange> m_matches = [];

    // By line, tokenized up to the last line asked for.
    private readonly List<LineLex> m_lex = [];
    private readonly List<CodeSelection> m_selections = [];

    // Each selection's goal across, for Up and Down (below 0: none).
    private readonly List<float> m_goals = [];

    // By line, made as lines come into view (null until then).
    private readonly List<LineView?> m_views = [];

    // Ten digits: the gutter's width.
    private readonly GuiText m_measure = new GuiText();
    private readonly GuiText m_compositionText = new GuiText();
    private readonly CodeFindBar m_findBar;
    private readonly CodeCompletionList m_completion;

    private CodeDocument m_doc;
    private uint m_lastMarker;
    private System.Action<uint>? m_onGutterClick;
    private System.Action<Menu, uint>? m_onContextMenu;

    // Made on the first right click, filled again on each.
    private Menu? m_contextMenu;

    // The diagnostics under the pointer, and what the service says there.
    private string m_hoverTip = string.Empty;
    private ICodeLanguageService? m_service;
    private bool m_completing;

    // Where the word the list completes begins.
    private CodePosition m_wordStart;

    private ulong m_foldRangesVersion = ulong.MaxValue;
    private bool m_hostFolds;
    private ulong m_foldStamp;
    private ulong m_rowsVersion = ulong.MaxValue;
    private ulong m_rowsStamp = ulong.MaxValue;
    private float m_rowsWrap = -1.0f;
    private uint m_rowsTabSize;
    private bool m_wrap;
    private CodeWhitespace m_whitespace = CodeWhitespace.None;

    // The text's width, while wrapping.
    private float m_wrapWidth;
    private bool m_gutterHover;

    // It opened on no word (a trigger): an empty word keeps it.
    private bool m_completedEmpty;

    // The word the service last spoke of.
    private CodeRange m_hoverWord;
    private ulong m_hoverVersion = ulong.MaxValue;
    private string m_hoverInfo = string.Empty;

    // Its change listener's token on m_doc.
    private uint m_listener;
    private int m_highlightedMatchLimit = 100000;
    private string m_matchesQuery = string.Empty;
    private ulong m_matchesVersion = ulong.MaxValue;

    // Its owner's; not owned.
    private CodeLanguage? m_language;

    // Lines before it agree with the lines before them.
    private uint m_cleanTo;
    private ulong m_tokenized;
    private int m_primary;

    // The widest line laid out.
    private float m_widest;
    private float m_estimated;
    private ulong m_widestVersion = ulong.MaxValue;
    private System.Action<GuiText>? m_styleText;
    private string m_composition = string.Empty;
    private uint m_tabSize = 4;
    private bool m_insertSpaces = true;
    private bool m_readOnly;
    private bool m_caretShown = true;
    private float m_blink;
    private bool m_ticking;

    // A press's drag: what it began on and by what (1 a character, 2 a word, 3 a line).
    private bool m_dragging;
    private uint m_dragUnit = 1;
    private CodeRange m_dragOrigin;
    private bool m_dragAdds;

    // Where across it began (the text's own space).
    private float m_columnX;
    private uint m_columnLine;

    public CodeEditor()
    {
        Tag = "codeeditor";

        // What a screen reader takes it for.
        AccessRoleName = "textarea";
        TabFocusable = true;

        // Tab indents.
        TabCaptures = true;

        // Its own context, not "textinput": a field inside it (the find bar's) is a text input
        // alone, its Return its own; BindCodeEditorKeys binds the editing keys here.
        KeyContext = "codeeditor";
        ClipChildren = true;

        // The arrows and pages move its carets, through the keymap.
        ScrollsByKeys = false;
        using (new StyleWriteScope(this))
        {
            EditLayoutStyle(s =>
            {
                s.OverflowX = Overflow.Auto;
                s.OverflowY = Overflow.Auto;
            });

            Cursor = Cursor.Text;
        }

        for (int i = 0; i < (int)TextEditCommand.Count; i++)
        {
            TextEditCommand command = (TextEditCommand)i;
            _ = OnCommand(
                TextEditModel.CommandName(command),
                (ref CommandEvent e) => _ = Run(command));
        }

        _ = OnCommand(Coding.CodeToggleComment, (ref CommandEvent e) => ToggleComment());
        _ = OnCommand(Coding.CodeIndentLines, (ref CommandEvent e) => IndentLines(false));
        _ = OnCommand(Coding.CodeOutdentLines, (ref CommandEvent e) => IndentLines(true));
        _ = OnCommand(Coding.CodeMoveLinesUp, (ref CommandEvent e) => MoveLines(true));
        _ = OnCommand(Coding.CodeMoveLinesDown, (ref CommandEvent e) => MoveLines(false));
        _ = OnCommand(
            Coding.CodeDuplicateLinesUp, (ref CommandEvent e) => DuplicateLines(true));
        _ = OnCommand(
            Coding.CodeDuplicateLinesDown, (ref CommandEvent e) => DuplicateLines(false));
        _ = OnCommand(Coding.CodeDeleteLines, (ref CommandEvent e) => DeleteLines());
        _ = OnCommand(
            Coding.CodeAddNextOccurrence, (ref CommandEvent e) => _ = AddNextOccurrence());
        _ = OnCommand(
            Coding.CodeSelectAllOccurrences, (ref CommandEvent e) => SelectAllOccurrences());
        _ = OnCommand(
            Coding.CodeAddCursorAbove, (ref CommandEvent e) => AddCursorVertically(true));
        _ = OnCommand(
            Coding.CodeAddCursorBelow, (ref CommandEvent e) => AddCursorVertically(false));
        _ = OnCommand(Coding.CodeFind, (ref CommandEvent e) => OpenFind(false));
        _ = OnCommand(Coding.CodeReplace, (ref CommandEvent e) => OpenFind(true));
        _ = OnCommand(Coding.CodeGoToLine, (ref CommandEvent e) => OpenGoToLine());
        _ = OnCommand(Coding.CodeFindNext, (ref CommandEvent e) => _ = FindNext(false));
        _ = OnCommand(Coding.CodeFindPrevious, (ref CommandEvent e) => _ = FindNext(true));
        _ = OnCommand(
            Coding.CodeComplete, (ref CommandEvent e) => _ = TriggerCompletion(true));
        _ = OnCommand(Coding.CodeFold, (ref CommandEvent e) =>
        {
            List<CodeSelection> at = [..m_selections];
            foreach (CodeSelection sel in at)
            {
                _ = Fold(sel.Head.Line);
            }
        });

        _ = OnCommand(Coding.CodeUnfold, (ref CommandEvent e) =>
        {
            List<CodeSelection> at = [..m_selections];
            foreach (CodeSelection sel in at)
            {
                _ = Unfold(sel.Head.Line);
            }
        });

        _ = OnCommand(Coding.CodeToggleSoftWrap, (ref CommandEvent e) => SoftWrap = !m_wrap);
        _ = OnCommand(
            Coding.CodeToggleWhitespace,
            (ref CommandEvent e) => ShowWhitespace = (m_whitespace == CodeWhitespace.None)
                ? CodeWhitespace.All
                : CodeWhitespace.None);
        _ = OnCommand(Coding.CodeFoldAll, (ref CommandEvent e) => FoldAll());
        _ = OnCommand(Coding.CodeUnfoldAll, (ref CommandEvent e) => UnfoldAll());
        _ = OnCommand(
            Coding.CodeCompletionNext,
            (ref CommandEvent e) => m_completion!.MoveSelection(1, true));
        _ = OnCommand(
            Coding.CodeCompletionPrevious,
            (ref CommandEvent e) => m_completion!.MoveSelection(-1, true));
        _ = OnCommand(
            Coding.CodeCompletionPageDown,
            (ref CommandEvent e) => m_completion!.MoveSelection(
                CodeCompletionList.PageRows, false));
        _ = OnCommand(
            Coding.CodeCompletionPageUp,
            (ref CommandEvent e) => m_completion!.MoveSelection(
                -CodeCompletionList.PageRows, false));
        _ = OnCommand(
            Coding.CodeCompletionAccept, (ref CommandEvent e) => _ = AcceptCompletion());
        _ = OnCommand(Coding.CodeCompletionClose, (ref CommandEvent e) => CloseCompletion());

        m_findBar = new CodeFindBar();
        m_findBar.SetOnChanged(FindChanged);
        m_findBar.SetOnNext(backwards => _ = FindNext(backwards));
        m_findBar.SetOnReplace(all =>
        {
            if (all)
            {
                ReplaceAll();
            }
            else
            {
                ReplaceCurrent();
            }
        });

        m_findBar.SetOnGoTo(GoToLine);
        m_findBar.SetOnClose(() =>
        {
            RequestFocus();
            Invalidate();
        });

        AddChild(m_findBar);
        m_completion = new CodeCompletionList();
        m_completion.SetOnPicked(index => _ = AcceptCompletion());
        m_doc = m_own;
        Attach(m_own);
        m_selections.Add(default);
        m_goals.Add(-1.0f);
    }

    /// The document it edits: one shared with its host (which outlives it here), or its own; set to
    /// null, its own again.
    public CodeDocument? Document
    {
        get => m_doc;
        set
        {
            Detach();
            Attach(value ?? m_own);
            SetSelections(default);
        }
    }

    /// How many lines have been tokenized since it began (each time a line was), for a test.
    public ulong TokenizedCount => m_tokenized;

    /// Whether it edits (or only shows, selects and copies).
    [GuiProperty("read-only")]
    public bool IsReadOnly
    {
        get => m_readOnly;
        set => m_readOnly = value;
    }

    /// Columns between tab stops (4).
    [GuiProperty("tab-size")]
    public uint TabSize
    {
        get => m_tabSize;
        set
        {
            m_tabSize = System.Math.Max(1u, value);
            m_views.Clear();
            RequestLayout();
            Invalidate();
        }
    }

    /// Long lines wrap at the view's width, a word too long for a row broken where it runs out; a
    /// wrapped line's rows are rows of the map, so Up and Down go by them.
    [GuiProperty("soft-wrap")]
    public bool SoftWrap
    {
        get => m_wrap;
        set
        {
            if (value == m_wrap)
            {
                return;
            }

            m_wrap = value;
            m_views.Clear();
            if (value)
            {
                ScrollOffset = new Float2(0.0f, ScrollOffset.Y);
            }

            RequestLayout();
            Invalidate();
        }
    }

    /// Which whitespace it draws (none by default); its colour the `whitespace` part's.
    public CodeWhitespace ShowWhitespace
    {
        get => m_whitespace;
        set
        {
            m_whitespace = value;
            Invalidate();
        }
    }

    /// The selections, in the document's order, none overlapping.
    public IReadOnlyList<CodeSelection> Selections => m_selections;

    /// The one the keys and the view follow (the last added).
    public CodeSelection Primary => m_selections[m_primary];

    /// Replaces the text (undo starts again), one caret at the start.
    public void SetText(ReadOnlySpan<char> text)
    {
        m_doc.SetText(text);
        SetSelections(default);
    }

    /// Its text.
    public string GetText() => m_doc.GetText();

    /// The language its code is in (its owner keeps it, Prepared); null: plain text.
    public void SetLanguage(CodeLanguage? language)
    {
        m_foldRangesVersion = ulong.MaxValue;
        m_foldStamp++;
        m_language = language;
        m_lex.Clear();
        m_cleanTo = 0;
        m_views.Clear();
        Invalidate();
    }

    public CodeLanguage? GetLanguage() => m_language;

    /// Line `line`'s tokens (tokenizing up to it).
    public ReadOnlySpan<CodeSpan> TokensOf(uint line)
    {
        if ((m_language == null) || (line >= m_doc.LineCount))
        {
            return default;
        }

        EnsureLexed(line);
        return System.Runtime.InteropServices.CollectionsMarshal.AsSpan(m_lex[(int)line].Spans);
    }

    /// Whether Tab puts spaces (true) or a tab.
    public void SetInsertSpaces(bool spaces) => m_insertSpaces = spaces;

    /// Whether the space or tab at `at` is drawn, by the choice.
    public bool ShowsWhitespaceAt(CodePosition at)
    {
        if ((m_whitespace == CodeWhitespace.None) || (at.Line >= m_doc.LineCount))
        {
            return false;
        }

        string text = m_doc.LineText(at.Line);
        int column = (int)at.Column;
        if ((column >= text.Length) || ((text[column] != ' ') && (text[column] != '\t')))
        {
            return false;
        }

        switch (m_whitespace)
        {
            case CodeWhitespace.All:
                return true;

            case CodeWhitespace.Trailing:
                {
                    for (int i = column; i < text.Length; i++)
                    {
                        if (!Blank(text[i]))
                        {
                            return false;
                        }
                    }

                    return true;
                }

            case CodeWhitespace.Boundary:
                {
                    // A lone space with text either side is not drawn; a tab, a run, an indent or
                    // the end's are.
                    if (text[column] == '\t')
                    {
                        return true;
                    }

                    bool before = (column > 0) && !Blank(text[column - 1]);
                    bool after = (column + 1 < text.Length) && !Blank(text[column + 1]);
                    return !(before && after);
                }

            case CodeWhitespace.Selection:
                {
                    foreach (CodeSelection sel in m_selections)
                    {
                        CodeRange r = sel.Range;
                        if (!sel.IsEmpty && (r.Start <= at) && (at < r.End))
                        {
                            return true;
                        }
                    }

                    return false;
                }

            default:
                return false;
        }
    }

    /// Sets them (clamped, sorted, those that touch merged); none: one caret at the start.
    /// `primary`: the one the keys follow (out of range: the last).
    public void SetSelections(ReadOnlySpan<CodeSelection> selections, int primary = -1)
    {
        m_selections.Clear();
        foreach (CodeSelection s in selections)
        {
            m_selections.Add(
                new CodeSelection(m_doc.Clamp(s.Anchor), m_doc.Clamp(s.Head)));
        }

        if (m_selections.Count == 0)
        {
            m_selections.Add(default);
        }

        m_primary = ((primary >= 0) && (primary < m_selections.Count))
            ? primary
            : m_selections.Count - 1;
        Normalize();
        ResetGoals();
        SelectionsChanged();
    }

    public void SetCaret(CodePosition at) => SetOnly(new CodeSelection(at, at));

    /// Adds a caret (Alt+click's); it becomes the primary.
    public void AddCaret(CodePosition at)
    {
        CodePosition clamped = m_doc.Clamp(at);
        m_selections.Add(new CodeSelection(clamped, clamped));
        m_primary = m_selections.Count - 1;
        Normalize();
        ResetGoals();
        SelectionsChanged();
    }

    private static bool Blank(char c) => (c == ' ') || (c == '\t');

    // Each selection's edit: what it replaces, what goes there, and how far back from the end of
    // what it put its caret stands (0: the end). False leaves that selection where it is.
    private delegate bool EditAt(CodeSelection s, ref CodeRange replaced,
        ref string put, ref uint back);

    // Each selection's head moved, its goal across carried.
    private delegate CodePosition MoveAt(CodeSelection s, ref float goal);

    // Where a position is: across (the text's own space) and its row.
    private readonly struct Place
    {
        public Place(float x, uint row)
        {
            X = x;
            Row = row;
        }

        public float X { get; }

        public uint Row { get; }
    }

    private sealed class LineLex
    {
        public ulong Hash { get; set; }

        public CodeLexState Entry { get; set; }

        public CodeLexState Exit { get; set; }

        public List<CodeSpan> Spans { get; } = [];

        /// Raised each time it is tokenized.
        public ulong Stamp { get; set; }

        public bool Valid { get; set; }
    }

    private sealed class LineView
    {
        public ulong Hash { get; set; }

        public uint TabSize { get; set; }

        public ulong LexStamp { get; set; } = ulong.MaxValue;

        public bool Laid { get; set; }

        /// The line with its tabs to their stops (cut when very long).
        public string Shown { get; set; } = string.Empty;

        /// A column's place in Shown (empty: the same).
        public List<uint> ShownAt { get; } = [];

        public GuiText Glyphs { get; } = new GuiText();

        public GuiText Number { get; } = new GuiText();

        public uint NumberOf { get; set; } = uint.MaxValue;
    }

    // An edit planned against the text as it is.
    private sealed class Planned
    {
        public Planned(CodeRange range, string text)
        {
            Range = range;
            Text = text;
        }

        public CodeRange Range { get; set; }

        public string Text { get; set; }

        /// Its place among the edits as planned, which the sort keeps for edits at one place.
        public int Order { get; set; }
    }

    private sealed class Marker
    {
        public uint Id { get; set; }

        public CodeAnchorId Anchor { get; set; }

        public string Kind { get; set; } = string.Empty;
    }

    private sealed class Diagnostic
    {
        public CodeAnchorId Start { get; set; }

        public CodeAnchorId End { get; set; }

        public CodeSeverity Severity { get; set; } = CodeSeverity.Error;

        public string Message { get; set; } = string.Empty;
    }

    private readonly struct OpenBracket
    {
        public OpenBracket(char close, uint line)
        {
            Close = close;
            Line = line;
        }

        public char Close { get; }

        public uint Line { get; }
    }

    private readonly struct OpenIndent
    {
        public OpenIndent(uint indent, uint line)
        {
            Indent = indent;
            Line = line;
        }

        public uint Indent { get; }

        public uint Line { get; }
    }
}

/// What CodeEditor keeps out of the public surface: its key bindings and its marks' parts.
internal static class CodeEditorDetail
{
    public static readonly Binding[] Bindings =
    [
        new Binding("ctrl-slash", Coding.CodeToggleComment),
        new Binding("ctrl-rightbracket", Coding.CodeIndentLines),
        new Binding("ctrl-leftbracket", Coding.CodeOutdentLines),
        new Binding("alt-up", Coding.CodeMoveLinesUp),
        new Binding("alt-down", Coding.CodeMoveLinesDown),
        new Binding("shift-alt-up", Coding.CodeDuplicateLinesUp),
        new Binding("shift-alt-down", Coding.CodeDuplicateLinesDown),
        new Binding("ctrl-shift-k", Coding.CodeDeleteLines),
        new Binding("ctrl-d", Coding.CodeAddNextOccurrence),
        new Binding("ctrl-shift-l", Coding.CodeSelectAllOccurrences),
        new Binding("ctrl-alt-up", Coding.CodeAddCursorAbove),
        new Binding("ctrl-alt-down", Coding.CodeAddCursorBelow),
        new Binding("ctrl-f", Coding.CodeFind),
        new Binding("ctrl-h", Coding.CodeReplace),
        new Binding("ctrl-g", Coding.CodeGoToLine),
        new Binding("f3", Coding.CodeFindNext),
        new Binding("shift-f3", Coding.CodeFindPrevious),
        new Binding("ctrl-space", Coding.CodeComplete),
        new Binding("alt-z", Coding.CodeToggleSoftWrap),
        new Binding("ctrl-shift-leftbracket", Coding.CodeFold),
        new Binding("ctrl-shift-rightbracket", Coding.CodeUnfold),
        new Binding("ctrl-k ctrl-0", Coding.CodeFoldAll),
        new Binding("ctrl-k ctrl-j", Coding.CodeUnfoldAll),
    ];

    public static readonly Binding[] ListBindings =
    [
        new Binding("down", Coding.CodeCompletionNext),
        new Binding("up", Coding.CodeCompletionPrevious),
        new Binding("pagedown", Coding.CodeCompletionPageDown),
        new Binding("pageup", Coding.CodeCompletionPageUp),
        new Binding("enter", Coding.CodeCompletionAccept),
        new Binding("escape", Coding.CodeCompletionClose),
    ];

    public static readonly string[] Marks =
    [
        "marker", "breakpoint", "execution", "execution-line", "bookmark", "error", "warning",
        "info", "hint",
    ];

    public readonly struct Binding
    {
        public Binding(string keys, string command)
        {
            Keys = keys;
            Command = command;
        }

        public string Keys { get; }

        public string Command { get; }
    }
}
