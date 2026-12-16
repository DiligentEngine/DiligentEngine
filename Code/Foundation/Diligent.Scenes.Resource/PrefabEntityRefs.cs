using System;
using System.Collections.Generic;
using Diligent.Core.Reflection;

namespace Diligent.Scenes.Resource;

/// Rewriting the entity references INSIDE a component when a prefab is spawned.
///
/// An owner remaps through the source to live map, but a component can also point at
/// entities through its own EntityRef fields: an animator's meshes, a spawner's target.
/// Those have to become the instance's copies, or every instance of a prefab would point
/// back at the template's entities.
///
/// A reference that resolves OUTSIDE the prefab is left alone. It points at the wider
/// scene rather than at the template, and rewriting it would silently redirect it to
/// whichever member happened to share a guid.
///
/// Driven by the component type's GENERATED walk (ReferenceWalk), in the pool, so a component with
/// a reference field is covered without a line of per type code and nothing is boxed. It was a
/// reflected walk, which under NativeAOT found no fields once the trimmer had stripped them: an
/// exported game's prefab instances kept pointing at their templates, and no animator posed its
/// mesh.
public static class PrefabEntityRefs
{
    /// Remaps every reference in <paramref name="owner"/>'s component of this manager's type.
    ///
    /// Run after the component is read and BEFORE its baseline is captured, so the
    /// baseline records the remapped value and a save does not then see a difference that
    /// spawning itself introduced.
    public static void Remap(ComponentManagerBase manager, EntityHandle owner,
        Dictionary<Guid, Guid> liveBySource)
    {
        ArgumentNullException.ThrowIfNull(manager);
        ArgumentNullException.ThrowIfNull(liveBySource);
        _ = manager.VisitReferences(owner, new Remapper(liveBySource));
    }

    /// Points each entity reference into the map at its live copy.
    private sealed class Remapper : IReferenceVisitor
    {
        private readonly Dictionary<Guid, Guid> m_liveBySource;

        public Remapper(Dictionary<Guid, Guid> liveBySource) => m_liveBySource = liveBySource;

        public void Resource(ref Guid id)
        {
        }

        public void IdReference(ref Guid id)
        {
        }

        public void Entity(ref Guid id)
        {
            if ((id != Guid.Empty) && m_liveBySource.TryGetValue(id, out Guid live))
            {
                id = live;
            }
        }
    }
}
