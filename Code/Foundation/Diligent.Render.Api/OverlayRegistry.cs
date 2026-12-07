using System;
using System.Collections.Generic;

namespace Diligent.Render;

/// A registry of overlay sources, kept sorted by their order.
///
/// NON OWNING: a caller registers and unregisters, and must do the second before it drops the
/// source. Insertion sorted, and STABLE on ties, so two overlays at the same order keep
/// the order they registered in rather than shuffling between frames.
public sealed class OverlayRegistry<TOverlay>
    where TOverlay : class, IOverlay
{
    private readonly List<TOverlay> m_items = [];

    public bool IsEmpty => m_items.Count == 0;

    public int Count => m_items.Count;

    /// In order. BORROWED: the registry owns nothing here.
    public ReadOnlySpan<TOverlay> Items =>
        System.Runtime.InteropServices.CollectionsMarshal.AsSpan(m_items);

    /// The live list, BORROWED, for a consumer that holds it across a frame rather than
    /// reading it once. A span would go stale the moment the registry grew.
    public IReadOnlyList<TOverlay> LiveItems => m_items;

    /// IDEMPOTENT: registering something twice is not registering it twice.
    public void Add(TOverlay? overlay)
    {
        if ((overlay == null) || Contains(overlay))
        {
            return;
        }

        int index = 0;
        while ((index < m_items.Count)
            && (m_items[index].OverlayOrder <= overlay.OverlayOrder))
        {
            index++;
        }

        m_items.Insert(index, overlay);
    }

    public void Remove(TOverlay overlay)
    {
        for (int i = 0; i < m_items.Count; i++)
        {
            if (ReferenceEquals(m_items[i], overlay))
            {
                m_items.RemoveAt(i);
                return;
            }
        }
    }

    public bool Contains(TOverlay overlay)
    {
        foreach (TOverlay item in m_items)
        {
            if (ReferenceEquals(item, overlay))
            {
                return true;
            }
        }

        return false;
    }
}
