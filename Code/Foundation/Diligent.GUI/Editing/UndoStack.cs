using System;
using System.Collections.Generic;

namespace Diligent.GUI;

// A bounded undo and redo stack for text editing: each entry is the whole text with its caret and
// anchor, a snapshot rather than a delta, which keeps undo exact for any edit.
//
// OFFSETS ARE CODE UNITS, where the Beef said bytes, which is the UTF-16 rule the module keeps
// throughout: a caret and an anchor index the text the way a C# string is indexed.
//
// An entry is still a class with a deep Set, because it is copied onto the other stack and the two
// must not share one; what has gone is the ownership, the Beef having deleted the entry it popped
// and the oldest one it dropped.

/// The text, caret and anchor at one point of an edit's history.
public partial class UndoEntry
{
    public UndoEntry()
    {
    }

    public UndoEntry(ReadOnlySpan<char> text, int caret, int anchor)
    {
        Text = new string(text);
        Caret = caret;
        Anchor = anchor;
    }

    public string Text { get; set; } = string.Empty;

    public int Caret { get; set; }

    public int Anchor { get; set; }

    /// Makes this a copy of `other`.
    public void Set(UndoEntry other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(other, this))
        {
            return;
        }

        Text = other.Text;
        Caret = other.Caret;
        Anchor = other.Anchor;
    }
}

public partial class UndoStack
{
    private readonly List<UndoEntry> m_undo = [];
    private readonly List<UndoEntry> m_redo = [];
    private int m_maxEntries = 100;

    public bool CanUndo => m_undo.Count != 0;

    public bool CanRedo => m_redo.Count != 0;

    public int UndoCount => m_undo.Count;

    public int RedoCount => m_redo.Count;

    /// The most entries each stack keeps, one at the least: past it, the oldest goes.
    public int MaxEntries
    {
        get => m_maxEntries;
        set => m_maxEntries = System.Math.Max(1, value);
    }

    /// Remembers the state before an edit; what was undone can no longer be redone.
    public void Push(ReadOnlySpan<char> text, int caret, int anchor)
    {
        m_redo.Clear();
        PushBounded(m_undo, new UndoEntry(text, caret, anchor));
    }

    /// Steps back: `current`, copied, goes onto the redo stack and the state before it comes out
    /// in `outEntry`.
    public bool Undo(UndoEntry current, UndoEntry outEntry) =>
        Step(m_undo, m_redo, current, outEntry);

    /// Steps forward again: `current`, copied, goes back onto the undo stack.
    public bool Redo(UndoEntry current, UndoEntry outEntry) =>
        Step(m_redo, m_undo, current, outEntry);

    public void Clear()
    {
        m_undo.Clear();
        m_redo.Clear();
    }

    private void PushBounded(List<UndoEntry> stack, UndoEntry entry)
    {
        if (stack.Count >= m_maxEntries)
        {
            // The oldest goes.
            stack.RemoveAt(0);
        }

        stack.Add(entry);
    }

    private bool Step(List<UndoEntry> from, List<UndoEntry> to, UndoEntry current,
        UndoEntry outEntry)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(outEntry);

        if (from.Count == 0)
        {
            return false;
        }

        UndoEntry saved = new UndoEntry();
        saved.Set(current);
        PushBounded(to, saved);

        UndoEntry restored = from[^1];
        from.RemoveAt(from.Count - 1);
        outEntry.Set(restored);
        return true;
    }
}
