using System;
using System.Collections.Generic;

namespace Diligent.Core.Reflection;

/// What the program knows about its own reflected types, assembled at compile time.
///
/// The engine's answer to "describe this type" without runtime reflection. An agent asks for the
/// authored surface so it can write a correct script or scene edit; the inspector asks for the
/// same thing to lay out a component. Both get it from here, and the player can be NativeAOT.
///
/// An INSTANCE, with a global one for the ordinary case (<see cref="GlobalTypeCatalog"/>), as
/// SerializableRegistry is: a tool inspecting one plugin's types alone, or a test wanting a
/// catalog with exactly three types in it and no interference from whatever else the process
/// registered, takes its own.
///
/// Core owns the table and not the entries: a catalog generated here could enumerate the types of
/// the projects that depend on Core but could not name them, so population belongs where the
/// types are.
public sealed class TypeCatalog
{
    private readonly List<TypeDescriptor> m_types = [];
    private readonly Dictionary<string, TypeDescriptor> m_byFullName = [];

    private Action<string>? m_observer;

    /// The types, in the order they were registered.
    public IReadOnlyList<TypeDescriptor> Types => m_types;

    public int Count => m_types.Count;

    /// Adds a description. A full name already held keeps the description it holds, as a
    /// registered type id does and for the same reason: a project registered twice changes
    /// nothing.
    public void Add(TypeDescriptor type)
    {
        ArgumentNullException.ThrowIfNull(type);

        if (!m_byFullName.TryAdd(type.FullName, type))
        {
            return;
        }

        m_types.Add(type);

        // ONLY ON A REAL INSERT, which is what makes the observer usable for reversal: a name
        // the catalog already held is still owned by whoever put it there first.
        m_observer?.Invoke(type.FullName);
    }

    /// Watches registrations as they happen. ONE at a time, replacing any previous.
    ///
    /// The plugin host's recording hook, and the same one SerializableRegistry offers for the
    /// same reason: the loader needs what a plugin's load added in order to take it back, and
    /// comparing snapshots either side of the load cannot tell a name the plugin added from one
    /// that was already there. Pass null to stop watching.
    public void SetRegistrationObserver(Action<string>? observer) => m_observer = observer;

    /// Takes a description back out, true if it was there.
    ///
    /// EXISTS FOR PLUGINS, and for nothing else: an engine module's catalog is registered for the
    /// life of the process, but a plugin's goes with the plugin, and a tool that still answers
    /// type_info about a disabled plugin's types is lying about the surface. The engine
    /// composition removes what a plugin's domain added as that domain goes.
    public bool Remove(string fullName)
    {
        if (!m_byFullName.Remove(fullName))
        {
            return false;
        }

        for (int i = 0; i < m_types.Count; i++)
        {
            if (string.Equals(m_types[i].FullName, fullName, StringComparison.Ordinal))
            {
                m_types.RemoveAt(i);
                break;
            }
        }

        return true;
    }

    /// The type with this fully qualified name, or null.
    public TypeDescriptor? Find(string fullName) =>
        m_byFullName.TryGetValue(fullName, out TypeDescriptor? type) ? type : null;

    /// The first type with this unqualified name, optionally in this exact namespace.
    ///
    /// An empty namespace takes the FIRST match, which is why the argument exists: a name
    /// appearing in two namespaces needs it to pick one.
    public TypeDescriptor? FindByName(string name, string namespaceName = "")
    {
        foreach (TypeDescriptor type in m_types)
        {
            if (!string.Equals(type.Name, name, StringComparison.Ordinal))
            {
                continue;
            }

            if ((namespaceName.Length != 0)
                && !string.Equals(type.Namespace, namespaceName, StringComparison.Ordinal))
            {
                continue;
            }

            return type;
        }

        return null;
    }
}
