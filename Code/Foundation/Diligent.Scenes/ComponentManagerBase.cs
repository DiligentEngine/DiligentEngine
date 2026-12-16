using System;
using Diligent.Core.Reflection;
using Diligent.Core.Serialization;

namespace Diligent.Scenes;

/// The non generic face of a component manager, which is what lets a scene hold managers of every
/// type together and route to them by type.
public abstract class ComponentManagerBase : SceneSystem
{
    public override ComponentManagerBase AsComponentManager => this;

    public abstract uint ComponentCount { get; }

    /// The component type this manager stores, for routing on load.
    public abstract Type ComponentType { get; }

    /// The owning entity of each stored component, parallel to the pool.
    public abstract ReadOnlySpan<EntityHandle> OwnerHandles { get; }

    public virtual bool IsMarking => false;

    // ---- serialization, opted into by SerializableComponentManager ----

    /// Whether these components persist, and the stable id on disk that routes a record back to
    /// this manager. The runtime type is not stable across builds, so the id is stated rather than
    /// derived.
    public virtual bool IsSerializable => false;

    public virtual string SerializationTypeId => string.Empty;

    public abstract bool HasComponent(EntityHandle entity);

    public abstract void RemoveComponent(EntityHandle entity);

    /// Marks entity's component as leaving (Scene.RemoveComponent, while the scene steps): from
    /// now every lookup (Has, Get, ForEach) passes it by, while its storage stays where it is for
    /// whatever walks the pool; RemoveLeaving takes it out. False when it has none.
    public abstract bool MarkLeaving(EntityHandle entity);

    /// Removes the components marked leaving, each told as RemoveComponent tells it.
    public abstract void RemoveLeaving();

    public virtual void InitializePendingComponents()
    {
    }

    /// Adds a default constructed component, false when the entity already has one. The generic
    /// face of Add, for tools that only know the type.
    public virtual bool AddDefaultComponent(EntityHandle entity) => false;

    /// A COPY of the live component, boxed, or null when it is absent or the handle is stale.
    ///
    /// The generic face of Get, for code that has the type only as a Type: reflection needs
    /// something to read the fields from. The Beef handed out a `void*` into the pool; a C# pool
    /// is a managed array the collector may move, so there is no address to hand out, and a box is
    /// what a reflected read wants anyway. It does not mark, as the Beef's read face did not.
    public abstract object? GetComponentBoxed(EntityHandle entity);

    /// Stores a boxed component back over entity's, and MARKS it: the generic face of Edit. False
    /// when the component is absent, the handle is stale, or the box is not of this manager's
    /// type.
    ///
    /// The Beef handed out a writable address and trusted the caller to say it was writing by
    /// asking the Edit form. Taking the value back is the same bargain without an address: the
    /// manager sees every write it hands out.
    public abstract bool SetComponentBoxed(EntityHandle entity, object value);

    /// Walks entity's component's references in place (its generated walk, ReferenceWalk), and
    /// MARKS it, as a write it hands out: a visitor may change an id. False when it has none.
    public abstract bool VisitReferences(EntityHandle entity, IReferenceVisitor visitor);

    // ---- marking: which components were written, for one consumer that mirrors them ----
    // Off by default: a manager nobody reads marks from keeps no list. On, every write the manager
    // hands out (Edit, ForEachEdit, SetComponentBoxed, Add, ReadComponent) lists the component
    // once until ClearMarked; a writer that holds no typed manager calls Mark.

    public virtual void SetMarking(bool marking)
    {
    }

    public virtual void Mark(EntityHandle entity)
    {
    }

    /// The entities whose component was written since the last ClearMarked, each once; one removed
    /// since is left out. BORROWED until the next write or clear.
    public virtual ReadOnlySpan<EntityHandle> Marked() => default;

    /// The entities whose component was removed since the last ClearMarked (with marking on): a
    /// consumer drops what it holds for them. One removed and added again is in both lists.
    /// BORROWED until the next removal or clear.
    public virtual ReadOnlySpan<EntityHandle> Removed() => default;

    public virtual void ClearMarked()
    {
    }

    public virtual void WriteComponent(ISerializer ar, EntityHandle entity)
    {
    }

    /// Reads one component for entity, ADDING it first when it is not there.
    public virtual void ReadComponent(ISerializer ar, EntityHandle entity)
    {
    }

    /// Destroying an entity destroys its component here. Every manager wants this, so it is the
    /// base's behaviour rather than each manager's to remember.
    public override void OnEntityDestroyed(EntityHandle entity) => RemoveComponent(entity);
}
