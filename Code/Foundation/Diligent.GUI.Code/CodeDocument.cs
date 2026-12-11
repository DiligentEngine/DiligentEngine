using System;
using System.Collections.Generic;
using Diligent.Core;

namespace Diligent.GUI;

// A code editor's document: an array of lines, as every editor surveyed keeps (none but zed, whose
// rope serves collaboration, a gap buffer or a rope), each line its text and a hash (what a
// tokenizer caches its tokens by, eepp's key). Positions are (line, column), a column on a
// character's boundary. Anchors are positions the document moves through each edit, biased left or
// right (zed's, without its collaboration): selections, diagnostics, markers and search hits keep
// their places while text changes round them. Undo is transactions of edits (the range replaced,
// the text it held, the text put there) with the selections before and after (zed's
// SelectionHistory, Godot's and Lumix's carets kept with each step), so multi-cursor undo puts
// every cursor back; transactions of typing (or of deleting) within 300 ms of each other merge
// into one step on the document's clock, which its host advances.
//
// COLUMNS ARE UTF-16 CODE UNITS, not the Beef's UTF-8 bytes, which is the rule Fonts set for the
// whole GUI and TextSegmentation already works in. Every place the Beef stepped off a continuation
// byte (`(b & 0xC0) == 0x80`) steps off the low half of a surrogate pair instead, which is the
// same statement about the same boundary in the encoding this port uses.

/// A place in a document: a line, and a column in it on a character's boundary.
public struct CodePosition : IEquatable<CodePosition>
{
    public uint Line;
    public uint Column;

    public CodePosition(uint line, uint column)
    {
        Line = line;
        Column = column;
    }

    public static bool operator ==(CodePosition a, CodePosition o) =>
        (a.Line == o.Line) && (a.Column == o.Column);

    public static bool operator !=(CodePosition a, CodePosition o) => !(a == o);

    public static bool operator <(CodePosition a, CodePosition o) =>
        (a.Line < o.Line) || ((a.Line == o.Line) && (a.Column < o.Column));

    public static bool operator <=(CodePosition a, CodePosition o) => !(o < a);

    public static bool operator >(CodePosition a, CodePosition o) => o < a;

    public static bool operator >=(CodePosition a, CodePosition o) => !(a < o);

    public bool Equals(CodePosition other) => this == other;

    public override bool Equals(object? obj) => (obj is CodePosition other) && Equals(other);

    public override int GetHashCode() => HashCode.Combine(Line, Column);
}

/// A run of a document, start to end (end not included); empty where they meet.
public struct CodeRange : IEquatable<CodeRange>
{
    public CodePosition Start;
    public CodePosition End;

    public CodeRange(CodePosition start, CodePosition end)
    {
        Start = start;
        End = end;
    }

    public bool IsEmpty => Start == End;

    /// Start before end, whichever way it was given.
    public static CodeRange Ordered(CodePosition a, CodePosition b) =>
        (b < a) ? new CodeRange(b, a) : new CodeRange(a, b);

    public static bool operator ==(CodeRange a, CodeRange o) =>
        (a.Start == o.Start) && (a.End == o.End);

    public static bool operator !=(CodeRange a, CodeRange o) => !(a == o);

    public bool Equals(CodeRange other) => this == other;

    public override bool Equals(object? obj) => (obj is CodeRange other) && Equals(other);

    public override int GetHashCode() => HashCode.Combine(Start, End);
}

/// A selection: where it was begun (its anchor) and where its caret is (its head).
public struct CodeSelection : IEquatable<CodeSelection>
{
    public CodePosition Anchor;
    public CodePosition Head;

    public CodeSelection(CodePosition anchor, CodePosition head)
    {
        Anchor = anchor;
        Head = head;
    }

    public bool IsEmpty => Anchor == Head;

    public CodeRange Range => CodeRange.Ordered(Anchor, Head);

    public static bool operator ==(CodeSelection a, CodeSelection o) =>
        (a.Anchor == o.Anchor) && (a.Head == o.Head);

    public static bool operator !=(CodeSelection a, CodeSelection o) => !(a == o);

    public bool Equals(CodeSelection other) => this == other;

    public override bool Equals(object? obj) => (obj is CodeSelection other) && Equals(other);

    public override int GetHashCode() => HashCode.Combine(Anchor, Head);
}

/// Which way an anchor goes when text is put where it stands: before it (it stays) or after.
public enum CodeBias : byte
{
    /// Text put at it goes after it (a selection's start, a diagnostic's start).
    Left,

    /// Text put at it goes before it, it moving on (a caret after typing).
    Right,
}

/// What an edit is, for merging undo steps: typing merges with typing, deleting with deleting.
public enum CodeEditKind : byte
{
    Other,
    Typing,
    Deleting,
}

/// An edit: from `FirstLine`, `RemovedLines` lines gave way to `InsertedLines`; exactly, the range
/// `Replaced` (as it was) by text now ending at `End` (what another view sharing the document
/// moves its own positions through).
public struct CodeChange : IEquatable<CodeChange>
{
    public uint FirstLine;
    public uint RemovedLines;
    public uint InsertedLines;
    public CodeRange Replaced;
    public CodePosition End;

    public CodeChange(uint firstLine, uint removedLines, uint insertedLines, CodeRange replaced,
        CodePosition end)
    {
        FirstLine = firstLine;
        RemovedLines = removedLines;
        InsertedLines = insertedLines;
        Replaced = replaced;
        End = end;
    }

    public static bool operator ==(CodeChange a, CodeChange o) => a.Equals(o);

    public static bool operator !=(CodeChange a, CodeChange o) => !a.Equals(o);

    public bool Equals(CodeChange other) =>
        (FirstLine == other.FirstLine) && (RemovedLines == other.RemovedLines)
            && (InsertedLines == other.InsertedLines) && (Replaced == other.Replaced)
            && (End == other.End);

    public override bool Equals(object? obj) => (obj is CodeChange other) && Equals(other);

    public override int GetHashCode() =>
        HashCode.Combine(FirstLine, RemovedLines, InsertedLines, Replaced, End);
}

public sealed partial class CodeDocument
{
    /// Seconds within which a transaction of typing (or of deleting) merges with the last.
    public const float MergeSeconds = 0.3f;

    // Never empty: an empty document is one empty line.
    private readonly List<Line> m_lines = [];
    private readonly List<Anchor> m_anchors = [];
    private readonly List<Transaction> m_undo = [];
    private readonly List<Transaction> m_redo = [];
    private readonly List<Listener> m_listeners = [];

    private bool m_open;

    // Begin calls inside the open transaction.
    private uint m_depth;
    private bool m_breakNext;
    private float m_clock;
    private int m_undoLimit = 1000;
    private ulong m_version;
    private uint m_lastListener;

    public CodeDocument() => m_lines.Add(new Line
    {
        Text = string.Empty,
        Hash = Hash(default),
    });

    public uint LineCount => (uint)m_lines.Count;

    /// Raised by every change: what a view compares against what it drew.
    public ulong Version => m_version;

    public bool CanUndo => (m_undo.Count != 0) && !m_open;

    public bool CanRedo => (m_redo.Count != 0) && !m_open;

    public int UndoCount => m_undo.Count;

    /// Where `position` goes through an edit that put a range ending at `after` in place of
    /// `before` (what anchors do; a view moves what it keeps outside the document the same).
    public static CodePosition Moved(CodePosition position, CodeBias bias, CodeRange before,
        CodePosition after)
    {
        if (position < before.Start)
        {
            // Before the edit.
            return position;
        }

        if ((position == before.Start) && (bias == CodeBias.Left))
        {
            // At its start keeping left: text put there goes after it.
            return position;
        }

        if ((position < before.End) || ((position == before.Start) && before.IsEmpty))
        {
            // Inside what was replaced, or text put at it.
            return (bias == CodeBias.Left) ? before.Start : after;
        }

        // At or after its end: carried along with the text after it.
        if (position.Line == before.End.Line)
        {
            return new CodePosition(
                after.Line, after.Column + (position.Column - before.End.Column));
        }

        return new CodePosition(position.Line - before.End.Line + after.Line, position.Column);
    }

    // === The text ===

    /// Replaces the whole text (lines split at line feeds, a carriage return before one dropped);
    /// undo starts again, anchors go to the start.
    public void SetText(ReadOnlySpan<char> text)
    {
        uint removed = (uint)m_lines.Count;
        m_lines.Clear();
        SplitInto(text, m_lines);
        for (int i = 0; i < m_anchors.Count; i++)
        {
            Anchor anchor = m_anchors[i];
            anchor.Position = default;
            m_anchors[i] = anchor;
        }

        m_undo.Clear();
        m_redo.Clear();
        m_open = false;
        m_version++;
        Changed(new CodeChange(0, removed, (uint)m_lines.Count, default, End()));
    }

    /// The whole text, its lines joined by line feeds.
    public string GetText() => string.Join('\n', m_lines.ConvertAll(line => line.Text));

    public string LineText(uint line) => m_lines[(int)line].Text;

    /// A line's text's hash: what a tokenizer keeps its tokens by.
    public ulong LineHash(uint line) => m_lines[(int)line].Hash;

    /// The text in `range`, lines joined by line feeds.
    public string TextIn(CodeRange range)
    {
        range = new CodeRange(Clamp(range.Start), Clamp(range.End));
        if (range.End < range.Start)
        {
            range = new CodeRange(range.End, range.Start);
        }

        System.Text.StringBuilder outText = new System.Text.StringBuilder();
        for (uint line = range.Start.Line; line <= range.End.Line; line++)
        {
            string text = LineText(line);
            uint from = (line == range.Start.Line) ? range.Start.Column : 0u;
            uint to = (line == range.End.Line) ? range.End.Column : (uint)text.Length;
            if (line > range.Start.Line)
            {
                _ = outText.Append('\n');
            }

            _ = outText.Append(text, (int)from, (int)to - (int)from);
        }

        return outText.ToString();
    }

    /// The end of the text.
    public CodePosition End() =>
        new CodePosition(LineCount - 1, (uint)m_lines[^1].Text.Length);

    // === Positions ===

    /// `position` within the text, its column back on a character's boundary.
    public CodePosition Clamp(CodePosition position)
    {
        if (position.Line >= LineCount)
        {
            return End();
        }

        string text = LineText(position.Line);
        uint column = System.Math.Min(position.Column, (uint)text.Length);
        while ((column > 0) && (column < (uint)text.Length)
            && char.IsLowSurrogate(text[(int)column]))
        {
            // Inside a character's code units: back to its start.
            column--;
        }

        return new CodePosition(position.Line, column);
    }

    /// The next character's place (a grapheme: "é" as e and its accent, an emoji's parts, one),
    /// the next line's start from a line's end; the end stays.
    public CodePosition NextCharacter(CodePosition position)
    {
        CodePosition at = Clamp(position);
        string text = LineText(at.Line);
        if (at.Column < (uint)text.Length)
        {
            return new CodePosition(
                at.Line, (uint)TextSegmentation.NextGrapheme(text, (int)at.Column));
        }

        return (at.Line + 1 < LineCount) ? new CodePosition(at.Line + 1, 0) : at;
    }

    /// The character before's place, the last line's end from a line's start; the start stays.
    public CodePosition PreviousCharacter(CodePosition position)
    {
        CodePosition at = Clamp(position);
        if (at.Column > 0)
        {
            return new CodePosition(
                at.Line,
                (uint)TextSegmentation.PrevGrapheme(LineText(at.Line), (int)at.Column));
        }

        return (at.Line > 0)
            ? new CodePosition(at.Line - 1, (uint)LineText(at.Line - 1).Length)
            : at;
    }

    // === Edits ===

    /// Puts `text` in place of `range` (line feeds in it make lines), as one edit of the open
    /// transaction (or a transaction of its own); the range `text` now takes.
    public CodeRange Replace(CodeRange range, ReadOnlySpan<char> text,
        CodeEditKind kind = CodeEditKind.Other)
    {
        range = CodeRange.Ordered(Clamp(range.Start), Clamp(range.End));
        bool own = !m_open;
        if (own)
        {
            Begin(default, kind);
        }

        Edit edit = new Edit
        {
            Before = range,
            Removed = TextIn(range),
            Inserted = Normalized(text),
        };

        edit.After = Apply(range, edit.Inserted);
        m_undo[^1].Edits.Add(edit);
        m_redo.Clear();
        if (own)
        {
            End(default);
        }

        return edit.After;
    }

    public CodeRange Insert(CodePosition at, ReadOnlySpan<char> text,
        CodeEditKind kind = CodeEditKind.Other) =>
        Replace(new CodeRange(at, at), text, kind);

    public void Erase(CodeRange range, CodeEditKind kind = CodeEditKind.Deleting) =>
        Replace(range, default, kind);

    // === Undo ===

    /// Opens a transaction: the edits until End are one undo step, which puts `before` back. Of a
    /// kind (typing, deleting) and within MergeSeconds of the last of that kind, it continues that
    /// step.
    public void Begin(ReadOnlySpan<CodeSelection> before, CodeEditKind kind = CodeEditKind.Other)
    {
        if (m_open)
        {
            m_depth++;
            return;
        }

        m_open = true;
        m_depth = 0;
        bool merges = (kind != CodeEditKind.Other) && (m_undo.Count != 0)
            && (m_undo[^1].Kind == kind) && !m_breakNext
            && (m_clock - m_undo[^1].At <= MergeSeconds) && (m_redo.Count == 0);
        m_breakNext = false;
        if (!merges)
        {
            Transaction transaction = new Transaction
            {
                Kind = kind,
            };

            foreach (CodeSelection selection in before)
            {
                transaction.Before.Add(selection);
            }

            m_undo.Add(transaction);
            if (m_undo.Count > m_undoLimit)
            {
                m_undo.RemoveAt(0);
            }
        }
    }

    /// Closes it: undoing it, then redoing it, puts `after` back.
    public void End(ReadOnlySpan<CodeSelection> after)
    {
        if (!m_open)
        {
            return;
        }

        if (m_depth > 0)
        {
            m_depth--;
            return;
        }

        m_open = false;
        Transaction transaction = m_undo[^1];
        transaction.At = m_clock;
        transaction.After.Clear();
        foreach (CodeSelection selection in after)
        {
            transaction.After.Add(selection);
        }

        if (transaction.Edits.Count == 0)
        {
            // Nothing changed: no step.
            m_undo.RemoveAt(m_undo.Count - 1);
        }
    }

    /// The next transaction starts a step of its own (a caret moved between two runs of typing).
    public void BreakMerge() => m_breakNext = true;

    /// Advances the clock merging counts on (the host's frame).
    public void AdvanceClock(float seconds) => m_clock += seconds;

    /// Steps back; the selections as they were before the step (empty when it kept none) in
    /// `selections`. False when there is nothing to undo.
    public bool Undo(List<CodeSelection> selections)
    {
        ArgumentNullException.ThrowIfNull(selections);

        if (!CanUndo)
        {
            return false;
        }

        Transaction transaction = m_undo[^1];
        m_undo.RemoveAt(m_undo.Count - 1);
        for (int i = transaction.Edits.Count - 1; i >= 0; i--)
        {
            Edit edit = transaction.Edits[i];
            _ = Apply(edit.After, edit.Removed);
        }

        selections.Clear();
        selections.AddRange(transaction.Before);
        m_redo.Add(transaction);
        m_breakNext = true;
        return true;
    }

    /// Steps forward again; the selections as they were after the step.
    public bool Redo(List<CodeSelection> selections)
    {
        ArgumentNullException.ThrowIfNull(selections);

        if (!CanRedo)
        {
            return false;
        }

        Transaction transaction = m_redo[^1];
        m_redo.RemoveAt(m_redo.Count - 1);
        foreach (Edit edit in transaction.Edits)
        {
            _ = Apply(edit.Before, edit.Inserted);
        }

        selections.Clear();
        selections.AddRange(transaction.After);
        m_undo.Add(transaction);
        m_breakNext = true;
        return true;
    }

    /// How many steps undo keeps (1000).
    public void SetUndoLimit(int steps) => m_undoLimit = System.Math.Max(1, steps);

    // === Anchors ===

    /// A position the document keeps through edits.
    public CodeAnchorId AddAnchor(CodePosition position, CodeBias bias = CodeBias.Left)
    {
        Anchor anchor = new Anchor(Clamp(position), bias, true);
        for (int i = 0; i < m_anchors.Count; i++)
        {
            if (!m_anchors[i].Live)
            {
                m_anchors[i] = anchor;
                return (CodeAnchorId)i;
            }
        }

        m_anchors.Add(anchor);
        return (CodeAnchorId)(m_anchors.Count - 1);
    }

    public void RemoveAnchor(CodeAnchorId id)
    {
        if ((int)id < m_anchors.Count)
        {
            Anchor anchor = m_anchors[(int)id];
            anchor.Live = false;
            m_anchors[(int)id] = anchor;
        }
    }

    public CodePosition GetAnchor(CodeAnchorId id) =>
        ((int)id < m_anchors.Count) ? m_anchors[(int)id].Position : default;

    public void SetAnchor(CodeAnchorId id, CodePosition position)
    {
        if ((int)id < m_anchors.Count)
        {
            Anchor anchor = m_anchors[(int)id];
            anchor.Position = Clamp(position);
            m_anchors[(int)id] = anchor;
        }
    }

    /// Tells `callback` each change's lines (a tokenizer's cache, a view's layouts; each editor
    /// sharing the document its own); a token for RemoveChangeListener.
    public uint AddChangeListener(System.Action<CodeChange> callback)
    {
        m_listeners.Add(new Listener
        {
            Token = ++m_lastListener,
            Callback = callback,
        });

        return m_lastListener;
    }

    public void RemoveChangeListener(uint token)
    {
        for (int i = 0; i < m_listeners.Count; i++)
        {
            if (m_listeners[i].Token == token)
            {
                m_listeners.RemoveAt(i);
                return;
            }
        }
    }

    private static ulong Hash(ReadOnlySpan<char> text) => Hashing.HashText(text);

    // Its lines' feeds as line feeds alone.
    private static string Normalized(ReadOnlySpan<char> text)
    {
        System.Text.StringBuilder outText = new System.Text.StringBuilder(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            if (!((text[i] == '\r') && (i + 1 < text.Length) && (text[i + 1] == '\n')))
            {
                _ = outText.Append(text[i]);
            }
        }

        return outText.ToString();
    }

    private static void SplitInto(ReadOnlySpan<char> text, List<Line> outLines)
    {
        int start = 0;
        for (int i = 0; i <= text.Length; i++)
        {
            if ((i == text.Length) || (text[i] == '\n'))
            {
                int end = i;
                if ((end > start) && (text[end - 1] == '\r'))
                {
                    end--;
                }

                ReadOnlySpan<char> line = text[start..end];
                outLines.Add(new Line
                {
                    Text = new string(line),
                    Hash = Hash(line),
                });

                start = i + 1;
            }
        }
    }

    // The edit itself: lines replaced, anchors moved, listeners told; where the text now lies.
    private CodeRange Apply(CodeRange range, string text)
    {
        string prefix = LineText(range.Start.Line)[..(int)range.Start.Column];
        string endLine = LineText(range.End.Line);
        string suffix = endLine[(int)range.End.Column..];
        List<Line> made = [];
        SplitInto(text, made);
        CodePosition after = new CodePosition(
            range.Start.Line + (uint)made.Count - 1,
            (uint)(((made.Count == 1) ? prefix.Length : 0) + made[^1].Text.Length));
        made[0].Text = prefix + made[0].Text;
        made[^1].Text += suffix;
        foreach (Line line in made)
        {
            line.Hash = Hash(line.Text);
        }

        uint removed = range.End.Line - range.Start.Line + 1;
        for (uint i = 0; i < removed; i++)
        {
            m_lines.RemoveAt((int)range.Start.Line);
        }

        for (int i = 0; i < made.Count; i++)
        {
            m_lines.Insert((int)range.Start.Line + i, made[i]);
        }

        for (int i = 0; i < m_anchors.Count; i++)
        {
            if (m_anchors[i].Live)
            {
                Anchor anchor = m_anchors[i];
                anchor.Position = Moved(anchor.Position, anchor.Bias, range, after);
                m_anchors[i] = anchor;
            }
        }

        m_version++;
        Changed(new CodeChange(
            range.Start.Line, removed, (uint)made.Count, range, after));
        return new CodeRange(range.Start, after);
    }

    private void Changed(CodeChange change)
    {
        for (int i = 0; i < m_listeners.Count; i++)
        {
            m_listeners[i].Callback?.Invoke(change);
        }
    }

    private sealed class Line
    {
        public string Text { get; set; } = string.Empty;

        public ulong Hash { get; set; }
    }

    private struct Anchor
    {
        public Anchor(CodePosition position, CodeBias bias, bool live)
        {
            Position = position;
            Bias = bias;
            Live = live;
        }

        public CodePosition Position { get; set; }

        public CodeBias Bias { get; set; }

        public bool Live { get; set; }
    }

    private sealed class Edit
    {
        /// What was replaced.
        public CodeRange Before { get; set; }

        /// The text it held.
        public string Removed { get; set; } = string.Empty;

        /// The text put there.
        public string Inserted { get; set; } = string.Empty;

        /// Where that text lies.
        public CodeRange After { get; set; }
    }

    private sealed class Transaction
    {
        public List<Edit> Edits { get; } = [];

        public List<CodeSelection> Before { get; } = [];

        public List<CodeSelection> After { get; } = [];

        public CodeEditKind Kind { get; set; } = CodeEditKind.Other;

        /// The clock when it last closed.
        public float At { get; set; }
    }

    private sealed class Listener
    {
        public uint Token { get; set; }

        public System.Action<CodeChange>? Callback { get; set; }
    }
}
