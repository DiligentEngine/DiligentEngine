using System;
using System.Collections.Generic;

namespace Diligent.Behavior;

/// What one behaviour listens for: the messages sent to its entity and the events published on its
/// scene's bus, each by name, with the method that handles it.
///
/// THE BEEF HARVESTED THIS AT COOK TIME. Its cook read the class's source, recorded every
/// `on&lt;Name&gt;` it declared, and the engine gated delivery on that list and subscribed the scene's
/// bus to those names. The host language being the script language, there is no source to read, and
/// the alternative the Beef's native path used, matching method names by reflection, is what the
/// player cannot do: `GetMethod` by name does not survive trimming.
///
/// So a behaviour SAYS what it listens for, in its start, and the engine knows exactly as much as
/// the Beef knew, by construction rather than by harvest: delivery is gated on the same set, and
/// the scene subscribes to an event while at least one behaviour listens for it. It also costs a
/// game nothing it was not already writing, since the handler has to exist either way.
public sealed class BehaviorMessages
{
    private readonly Dictionary<string, Action<BehaviorValue>> m_handlers =
        new Dictionary<string, Action<BehaviorValue>>(StringComparer.Ordinal);

    /// The names this behaviour listens for. Used by the scene's system to decide what to
    /// subscribe to, so the order is the order they were declared in.
    private readonly List<string> m_names = [];

    public IReadOnlyList<string> Names => m_names;

    public int Count => m_names.Count;

    /// Listens for `name`, replacing whatever listened for it before. A behaviour calls this in
    /// its start (or its constructor), not mid handler: the engine reads the set while it
    /// dispatches.
    public void Subscribe(string name, Action<BehaviorValue> handler)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(handler);

        if (!m_handlers.ContainsKey(name))
        {
            m_names.Add(name);
        }

        m_handlers[name] = handler;
    }

    /// For a message whose payload the handler does not want.
    public void Subscribe(string name, Action handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        Subscribe(name, _ => handler());
    }

    public void Unsubscribe(string name)
    {
        if (m_handlers.Remove(name))
        {
            _ = m_names.Remove(name);
        }
    }

    public bool Handles(string name) => m_handlers.ContainsKey(name);

    /// Runs the handler for `name`, if there is one. The caller owns the gating decisions (an
    /// inactive entity hears nothing, a faulted behaviour hears nothing); this only dispatches.
    public bool Deliver(string name, BehaviorValue payload)
    {
        if (!m_handlers.TryGetValue(name, out Action<BehaviorValue>? handler))
        {
            return false;
        }

        handler(payload);
        return true;
    }

    public void Clear()
    {
        m_handlers.Clear();
        m_names.Clear();
    }
}
