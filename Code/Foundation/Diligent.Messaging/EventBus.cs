using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Core.Logging;

namespace Diligent.Messaging;

/// A name keyed event bus, and nothing else.
///
/// A RUN SCOPE facility: a scene's, or a whole run's. It knows nothing of scenes and nothing of
/// scripting. Native systems publish and subscribe directly, so a game written entirely in
/// native code is a first class participant; a script layer reaches it through a bridge, never
/// the other way round.
///
/// Delivery is DEFERRED. Publish enqueues, and Drain, called at the top level of a scope's tick
/// with no script call in flight, delivers everything queued to its subscribers in SUBSCRIPTION
/// ORDER. A handler may publish again and those cascade in the same drain, bounded so a runaway
/// emit cannot spin forever. A handler may also subscribe and unsubscribe (itself included): the
/// list changes only between events, so no running handler is skipped.
///
/// The Beef's `deleteCallback` argument to Unsubscribe is gone, with the ownership it carried.
/// There, an owner that freed its handlers mid drain handed them to the bus to delete once they
/// had returned. Here a delegate is collected when nothing holds it, so there is nothing to hand
/// over and nothing to time.
public sealed class EventBus
{
    /// The cascade bound: a handler that keeps emitting cannot spin the drain.
    public const uint MaxDrainPasses = 8;

    private readonly List<EventSubscriber> m_subscribers = [];

    /// Subscribed during a drain, joining the list at the next Settle.
    private readonly List<EventSubscriber> m_added = [];

    private readonly List<PendingEvent> m_queue = [];

    /// The batch one pass delivers. The Beef scoped this inside Drain, which cost it nothing
    /// because a Beef `scope` list dies with the call. A C# list is a heap object, so it is held
    /// here and cleared per pass instead of allocating one per drain, which is per frame. Safe to
    /// share, since a drain cannot reenter.
    private readonly List<PendingEvent> m_batch = [];

    private bool m_draining;
    private bool m_hasDead;
    private uint m_nextHandle = 1;

    /// Queues `payload` under `name`, for the next drain.
    ///
    /// The Beef said the bus OWNED the payload from here on and disposed it once delivered. The
    /// collector owns it now, so a payload outlives the call because something still refers to
    /// it, and a drained or dropped queue frees nothing.
    public void Publish(StringHash name, object? payload)
    {
        m_queue.Add(new PendingEvent(name, payload));
    }

    /// Subscribes a callback to `name`, returning the handle that unsubscribes it. Made from a
    /// handler during a drain, it joins after the event being delivered, so it hears the ones
    /// after.
    public uint Subscribe(StringHash name, Action<object?> callback)
    {
        ArgumentNullException.ThrowIfNull(callback);

        uint handle = m_nextHandle++;

        // The list may not change under a running handler.
        if (m_draining)
        {
            m_added.Add(new EventSubscriber(name, handle, callback));
        }
        else
        {
            m_subscribers.Add(new EventSubscriber(name, handle, callback));
        }

        return handle;
    }

    /// Removes a subscription. Safe when it is already gone, and from a handler during a drain
    /// (its own included): it stops hearing at once and leaves the list between events.
    public void Unsubscribe(uint handle)
    {
        for (int i = 0; i < m_added.Count; i++)
        {
            if (m_added[i].Handle == handle)
            {
                m_added.RemoveAt(i);
                return;
            }
        }

        Span<EventSubscriber> subscribers = CollectionsMarshal.AsSpan(m_subscribers);
        for (int i = 0; i < subscribers.Length; i++)
        {
            if (subscribers[i].Handle != handle)
            {
                continue;
            }

            if (m_draining)
            {
                // Through the span, because a List indexer hands back a COPY: the Beef's
                // `mSubscribers[i].Dead = true` would have edited a temporary and done nothing.
                subscribers[i].Dead = true;
                m_hasDead = true;
            }
            else
            {
                m_subscribers.RemoveAt(i);
            }

            return;
        }
    }

    /// Delivers everything queued.
    ///
    /// A handler's own publish is delivered in this SAME call, up to the pass cap; within one
    /// event subscribers fire in subscription order. A drain asked for from a handler does
    /// nothing: the one running delivers what was published.
    public void Drain()
    {
        if (m_draining)
        {
            return;
        }

        m_draining = true;
        uint pass = 0;

        while (m_queue.Count > 0)
        {
            if (++pass > MaxDrainPasses)
            {
                // The rest is dropped. The message is one interpolated string and not a
                // concatenation, because Log takes a handler: a concatenation is a string, and
                // the conversion does not apply to one.
                GlobalLogger.Log(LogLevel.Warning,
                    $"EventBus: the drain hit its {MaxDrainPasses} pass cap. A runaway emit?");
                m_queue.Clear();
                break;
            }

            // Take the current batch; a handler's publish appends to the now empty queue and is
            // delivered on the next pass rather than inside this loop.
            m_batch.Clear();
            m_batch.AddRange(m_queue);
            m_queue.Clear();

            foreach (PendingEvent pending in m_batch)
            {
                // The list does not change size while handlers run (Subscribe and Unsubscribe
                // wait for Settle), so no handler is moved or skipped under it.
                for (int i = 0; i < m_subscribers.Count; i++)
                {
                    EventSubscriber subscriber = m_subscribers[i];
                    if (!subscriber.Dead && subscriber.Name == pending.Name)
                    {
                        subscriber.Callback(pending.Payload);
                    }
                }

                Settle();
            }
        }

        m_draining = false;
        Settle();
    }

    /// Drops the events posted and not yet delivered, keeping the subscribers (a run's stop: what
    /// its session posted must not reach the next session's handlers).
    public void DropPending() => m_queue.Clear();

    /// Drops every subscriber and everything queued, for a scope's teardown. From a handler
    /// during a drain, every subscription stops hearing at once and leaves when no handler runs.
    public void Clear()
    {
        m_queue.Clear();
        m_added.Clear();

        if (!m_draining)
        {
            m_subscribers.Clear();
            return;
        }

        Span<EventSubscriber> subscribers = CollectionsMarshal.AsSpan(m_subscribers);
        for (int i = 0; i < subscribers.Length; i++)
        {
            subscribers[i].Dead = true;
        }

        m_hasDead = subscribers.Length > 0;
    }

    /// The live subscriptions: those joining after the drain count, the unsubscribed do not.
    public int SubscriberCount
    {
        get
        {
            int live = m_added.Count;
            foreach (EventSubscriber subscriber in m_subscribers)
            {
                if (!subscriber.Dead)
                {
                    live++;
                }
            }

            return live;
        }
    }

    public int PendingCount => m_queue.Count;

    /// Between events, with no handler running: the unsubscribed leave, the subscribed join.
    private void Settle()
    {
        if (m_hasDead)
        {
            for (int i = m_subscribers.Count - 1; i >= 0; i--)
            {
                if (m_subscribers[i].Dead)
                {
                    m_subscribers.RemoveAt(i);
                }
            }

            m_hasDead = false;
        }

        m_subscribers.AddRange(m_added);
        m_added.Clear();
    }
}
