using System;
using System.Collections.Generic;
using Diligent.Core.Reflection;

namespace Diligent.Resource;

/// The resource ids a value names: every Ref&lt;T&gt; it holds, whatever T, in its fields, its
/// nested structs and its lists' elements, read by the value's generated walk (ReferenceWalk).
/// What a holder answers the manager with before it releases anything (a scene: its components and
/// settings), so a reference re-pointed by any path (a script, an agent's component_set, the
/// inspector, an undo) is seen without being told.
///
/// GENERATED RATHER THAN REFLECTED: the player is NativeAOT, where a reflected walk found no fields
/// once the trimmer had stripped them, so a scene in an exported game held none of its resources.
public static class ReferenceIds
{
    /// Adds the ids an object names to the set (nil ids left out): by what it is, a boxed struct
    /// in its box, a lone Ref&lt;T&gt; as itself.
    public static void Collect(object? value, HashSet<Guid> outIds)
    {
        ArgumentNullException.ThrowIfNull(outIds);
        if ((value is IReferenceId reference) && ReferenceShape.IsBound(value.GetType()))
        {
            Add(reference.ReferenceId, outIds);
            return;
        }

        ReferenceWalk.WalkObject(value, new Collector(outIds));
    }

    /// Adds the ids a value of T names, walked as T where it is, with no copy.
    public static void Collect<T>(ref T value, HashSet<Guid> outIds)
    {
        ArgumentNullException.ThrowIfNull(outIds);
        ReferenceWalk.Walk(ref value, new Collector(outIds));
    }

    private static void Add(Guid id, HashSet<Guid> outIds)
    {
        if (id != Guid.Empty)
        {
            _ = outIds.Add(id);
        }
    }

    /// Takes each resource id it is shown; entity references are not resources.
    private sealed class Collector : IReferenceVisitor
    {
        private readonly HashSet<Guid> m_ids;

        public Collector(HashSet<Guid> ids) => m_ids = ids;

        public void Resource(ref Guid id) => Add(id, m_ids);

        public void Entity(ref Guid id)
        {
        }

        public void IdReference(ref Guid id)
        {
        }
    }
}
