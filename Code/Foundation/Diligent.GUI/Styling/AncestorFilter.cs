using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Diligent.Core;

namespace Diligent.GUI;

// The names of the widgets above the one being styled, kept while a restyle walks the tree, so a
// rule that needs an ancestor none of them has is turned away without walking up.
//
// IT MAY SAY "MAYBE" WRONGLY BUT NEVER "NO" WRONGLY, which is the only property that matters: a
// false maybe costs one full match that then fails, while a false no would silently drop a rule
// that should have applied. Two counters per name make the false maybes rare without changing that
// guarantee.
//
// A FULL COUNTER STAYS FULL. Once a slot reaches 255 it can no longer know when to empty, so it
// stops counting down as well as up. The filter then only ever over-reports that name, which is
// the safe direction.
//
// COUNTING, NOT A PLAIN BITSET, because the walk pops as well as pushes: a plain bit could not
// tell whether the name it marks is still carried by some other ancestor still on the stack.
//
// A POP TAKES AWAY EXACTLY WHAT ITS PUSH ADDED, which is why the keys are kept in a stack with a
// frame marker per push rather than recomputed from the widget: a widget whose classes changed
// while it was on the stack would otherwise leave counts behind for ever.

public partial class AncestorFilter
{
    private const int Bits = 12;
    private const int Slots = 1 << Bits;

    private CountBuffer m_counts;

    /// What each push added, so a pop takes away exactly that.
    private readonly List<ulong> m_keys = [];

    /// Where each push's keys start.
    private readonly List<int> m_frames = [];

    /// `widget`'s names join: it is now above what is styled next.
    public void Push(UIWidget widget)
    {
        ArgumentNullException.ThrowIfNull(widget);

        m_frames.Add(m_keys.Count);
        Add(widget.Id);
        foreach (string cls in widget.Classes)
        {
            Add(cls);
        }

        Add(widget.Tag);
    }

    /// The last pushed widget's names leave: those it had when pushed. See the file comment.
    public void Pop()
    {
        int from = m_frames[^1];
        m_frames.RemoveAt(m_frames.Count - 1);
        while (m_keys.Count > from)
        {
            ulong key = m_keys[^1];
            m_keys.RemoveAt(m_keys.Count - 1);
            Count(key, -1);
        }
    }

    public void Clear()
    {
        m_keys.Clear();
        m_frames.Clear();
        for (int i = 0; i < Slots; i++)
        {
            m_counts[i] = 0;
        }
    }

    /// False when some ancestor `selector` needs is certainly missing.
    public bool MayMatch(StyleSelector selector)
    {
        ArgumentNullException.ThrowIfNull(selector);

        foreach (ulong key in selector.AncestorKeys)
        {
            if ((m_counts[Slot(key, 0)] == 0) || (m_counts[Slot(key, 1)] == 0))
            {
                return false;
            }
        }

        return true;
    }

    private static int Slot(ulong key, int which) =>
        (int)((key >> (which * 32)) & (Slots - 1));

    private void Add(ReadOnlySpan<char> name)
    {
        if (name.Length == 0)
        {
            return;
        }

        ulong key = Hashing.HashText(name);
        m_keys.Add(key);
        Count(key, 1);
    }

    private void Count(ulong key, int delta)
    {
        for (int which = 0; which < 2; which++)
        {
            int slot = Slot(key, which);
            byte c = m_counts[slot];

            // A full counter stays full. See the file comment.
            if (c != 255)
            {
                m_counts[slot] = (byte)(c + delta);
            }
        }
    }

    /// The counters, in the filter rather than on the heap.
    [InlineArray(Slots)]
    private struct CountBuffer
    {
        private byte m_element;
    }
}
