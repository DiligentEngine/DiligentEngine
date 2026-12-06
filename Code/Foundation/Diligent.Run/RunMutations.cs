using System;
using System.Collections.Generic;

namespace Diligent.Run;

/// What a run defers while its scripts run. A script may destroy an entity, destroy or replace a
/// scene, or stop its networking from anywhere it runs: an update, the fixed step, an event
/// handler, a network message, a destroy hook. Done at once, that frees what the code that called
/// the script is still walking. So whoever runs a run's scripts calls Enter first and Leave after,
/// and what is asked for meanwhile waits here until Flush, which the same caller runs once it has
/// left, between the frame's phases.
///
/// Each piece of work names its owner (the scene, the manager it acts on); an owner that goes away
/// first cancels its work (Cancel), so the queue never reaches a freed owner.
public sealed class RunMutations
{
    private readonly List<Item> m_items = [];
    private int m_depth;
    private bool m_flushing;

    /// Work asked for from here until the matching Leave waits for Flush. Pairs nest.
    public void Enter() => m_depth++;

    public void Leave()
    {
        // The Beef asserted this with Runtime.Assert. An unbalanced Leave means the next Flush
        // runs work inside the walk it was deferred out of, which is the very thing this type
        // exists to prevent, so it is an exception rather than something a release build drops.
        if (m_depth <= 0)
        {
            throw new InvalidOperationException("Leave without a matching Enter.");
        }

        m_depth--;
    }

    /// Whether work asked for now must wait for Flush.
    public bool IsDeferring => m_depth > 0;

    /// Queues <paramref name="work"/> for <paramref name="owner"/> until the next Flush.
    public void Enqueue(object owner, Action work)
    {
        ArgumentNullException.ThrowIfNull(work);
        m_items.Add(new Item { Owner = owner, Work = work });
    }

    /// Drops what <paramref name="owner"/> queued: it is going away. Safe during Flush.
    public void Cancel(object? owner)
    {
        if (owner is null)
        {
            return;
        }

        for (int i = 0; i < m_items.Count; i++)
        {
            if (ReferenceEquals(m_items[i].Owner, owner))
            {
                m_items[i] = default;
            }
        }
    }

    /// Runs what was queued, in order, once no Enter is open; work queued by work runs in the same
    /// flush. Nothing while one is open, or from inside a flush.
    public void Flush()
    {
        if (m_depth > 0 || m_flushing)
        {
            return;
        }

        m_flushing = true;

        // By index: the list may grow while an item runs.
        for (int i = 0; i < m_items.Count; i++)
        {
            Action? work = m_items[i].Work;
            if (m_items[i].Owner is null || work is null)
            {
                continue;
            }

            m_items[i] = default;
            work();
        }

        m_items.Clear();
        m_flushing = false;
    }

    /// The work still waiting.
    public int PendingCount
    {
        get
        {
            int count = 0;
            foreach (Item item in m_items)
            {
                if (item.Owner is not null)
                {
                    count++;
                }
            }

            return count;
        }
    }

    private struct Item
    {
        /// Compared by reference; null once done or cancelled.
        public object? Owner;

        /// Beef OWNED the delegate and deleted it once it had run or been cancelled; a C#
        /// delegate is collected, so clearing the slot is the whole of it.
        public Action? Work;
    }
}
