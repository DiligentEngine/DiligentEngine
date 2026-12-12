using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;

namespace Diligent.Core.Serialization;

/// Turns the type id stored in a stream back into an object.
///
/// This is what makes polymorphic loading possible: a payload records which type wrote it, and
/// the reader has to construct that type without knowing it at the call site.
///
/// An INSTANCE, with a global one for the ordinary case
/// (<see cref="GlobalSerializableRegistry"/>). Everything that loads polymorphic data takes a
/// registry and defaults to the global, so two databases in one process can carry different
/// registrations: a tool inspecting content built by another build, a test that needs a table
/// with exactly two types in it and no interference from whatever else the process registered.
///
/// Core owns the table; it does not own the entries. A registry generated HERE could enumerate
/// the types in the projects that depend on Core, but it could not name them: they are invisible
/// to the code being compiled. So population belongs where the types are.
///
/// THREAD SAFE, because the global one cannot be anything else: a module's generated RegisterAll
/// runs wherever that module is first needed, so two of them can land at once (a loader thread
/// and the main thread, or two test classes a runner starts in parallel), and a plain dictionary
/// taking two inserts at once corrupts its buckets rather than losing one. The table is
/// concurrent, so a read costs no lock on the deserialization path; the mutators take a gate as
/// well, which puts the observer's calls in insert order and keeps a Clear from interleaving with
/// a registration.
public sealed class SerializableRegistry
{
    private readonly ConcurrentDictionary<ulong, Func<ISerializable>> m_factories =
        new ConcurrentDictionary<ulong, Func<ISerializable>>();

    /// Serializes the mutators and the observer they call. The table does not need it; the
    /// observer does.
    private readonly Lock m_gate = new Lock();

    private Action<ulong>? m_observer;

    public bool IsRegistered(ulong typeId) => m_factories.ContainsKey(typeId);

    public int Count => m_factories.Count;

    /// Registers a constructor for a type id. A held id keeps the constructor it holds: the same
    /// type registered again, from another library whose constructor is its own copy, changes
    /// nothing. Replacing it would leave the id pointing into that library once it unloads, since
    /// its unload reverses only what it added.
    public void Register(ulong typeId, Func<ISerializable> factory)
    {
        ArgumentNullException.ThrowIfNull(factory);

        lock (m_gate)
        {
            if (!m_factories.TryAdd(typeId, factory))
            {
                return;
            }

            // Only a REAL insert is reported, so a module re-registering what it already owns
            // does not look to a recorder like a second acquisition it must later reverse. Said
            // under the gate, so a recorder's own list needs no lock: what it must not do is
            // block in there on a thread that is registering.
            m_observer?.Invoke(typeId);
        }
    }

    /// Constructs the type with this id, or null when no such type is registered.
    ///
    /// Null is the ordinary answer for a payload written by a build that had a type this one does
    /// not, which is what framed regions exist to carry past.
    public ISerializable? Create(ulong typeId) =>
        m_factories.TryGetValue(typeId, out Func<ISerializable>? factory) ? factory() : null;

    /// Forgets one type.
    ///
    /// The Beef's factory was a FUNCTION POINTER, so one registered by a shared library outlived
    /// the library unless something removed it, and the next Create for that id jumped into
    /// unmapped memory. A delegate cannot do that: it keeps its assembly alive instead, so a
    /// registration left behind is a load context that will not unload. The remedy is the same
    /// either way, which is why a plugin host has to be able to take a registration back rather
    /// than only add one.
    public bool Unregister(ulong typeId)
    {
        lock (m_gate)
        {
            return m_factories.TryRemove(typeId, out _);
        }
    }

    /// The ids currently registered, appended to the list.
    ///
    /// For a host that needs to know what a module added: snapshot before, snapshot after, and
    /// the difference is what that module owns.
    public void CopyIds(List<ulong> outIds)
    {
        ArgumentNullException.ThrowIfNull(outIds);

        // The dictionary itself rather than its Keys: enumerating it takes no lock, where Keys
        // builds a second list behind the one being filled.
        foreach (KeyValuePair<ulong, Func<ISerializable>> entry in m_factories)
        {
            outIds.Add(entry.Key);
        }
    }

    /// Forgets everything. For tests, and for a host that tears a module back down.
    public void Clear()
    {
        lock (m_gate)
        {
            m_factories.Clear();
        }
    }

    /// Watches registrations as they happen. ONE at a time, replacing any previous.
    ///
    /// The plugin host's recording hook: it needs what a library added in order to reverse it
    /// before the library closes, and comparing snapshots cannot tell an id the plugin added from
    /// one that was already there. Pass null to stop watching.
    public void SetRegistrationObserver(Action<ulong>? observer)
    {
        lock (m_gate)
        {
            m_observer = observer;
        }
    }
}
