using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Resource;
using Diligent.Scenes;

namespace Diligent.Engine.Behavior;

/// The behaviours on an entity: an ORDERED list, run in that order.
///
/// The list is the MANAGER'S to make, as the Beef's was, because a component is a struct in a
/// packed pool; it is a managed list here, so the manager makes it and lets it go rather than
/// owning its memory.
[SerializableComponent(BehaviorClassNames.ComponentTypeId, BehaviorClassNames.NamedVersion, 1)]
[DisplayName("Behavior")]
[Category("Behavior")]
[Description("Runs behaviors on the entity, in order, each with its own property values.")]
public struct BehaviorComponent : ISerializable, IComponentResources
{
    [Hidden]
    public List<AttachedBehavior>? Behaviors;

    public BehaviorComponent()
    {
    }

    /// How many behaviours the entity carries.
    public int Count => Behaviors?.Count ?? 0;

    /// A behaviour's class is code, found by its name when it runs, and the assets its overrides
    /// name are bound by the behaviour as it uses them: nothing to bind here.
    public void ResolveResources(ResourceManager manager)
    {
    }

    public void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);
        Behaviors ??= [];
        ar.Key("behaviors");
        BehaviorSerialize.Objects(ar, Behaviors);
    }
}

/// The pool of behaviour components. Entity and component destruction route the destroy hooks
/// through the scene's behaviour system, which the system wires when the scene composes.
public sealed class BehaviorComponentManager : ResourceBindingComponentManager<BehaviorComponent>,
    IReplicatedStateSource
{
    /// Its behaviours' replicated properties travel with a networked entity
    /// (BehaviorReplication).
    public override IReplicatedStateSource AsReplicatedStateSource => this;

    /// BORROWED: the system of the same scene.
    public BehaviorSystem? System { get; private set; }

    public void SetBehaviorSystem(BehaviorSystem? system) => System = system;

    /// Adds a behaviour of the class `behaviorClass` (its registered name) to the entity's
    /// component, adding the component when it has none.
    public bool AddBehavior(EntityHandle entity, string behaviorClass)
    {
        ArgumentNullException.ThrowIfNull(behaviorClass);

        // No class names nothing to run: refused, rather than an empty behaviour (and a component
        // the entity did not have).
        if (behaviorClass.Length == 0)
        {
            return false;
        }

        if (!Has(entity))
        {
            if ((Scene == null) || !Scene.IsValid(entity))
            {
                return false;
            }

            _ = Add(entity);
        }

        ref BehaviorComponent component = ref Edit(entity);
        component.Behaviors ??= [];
        component.Behaviors.Add(new AttachedBehavior { BehaviorClass = behaviorClass });
        return true;
    }

    /// Every behaviour's asset-valued overrides: a behaviour binds an asset itself when it uses
    /// it, so the post load pass leaves it unbound.
    public override void CollectUnboundReferences(List<Guid> outIds)
    {
        ArgumentNullException.ThrowIfNull(outIds);

        ForEach((in BehaviorComponent component, EntityHandle owner) =>
        {
            if (component.Behaviors == null)
            {
                return;
            }

            foreach (AttachedBehavior behavior in component.Behaviors)
            {
                BehaviorPropertyOverride.CollectAssetIds(behavior.Overrides, outIds);
            }
        });
    }

    /// The assets every behaviour's overrides name: the behaviours are a list the reference walk
    /// does not follow, so they are reported here. An asset an override names stays loaded while
    /// the scene is, so a behaviour that binds it when it uses it finds it so. A class is code, no
    /// asset.
    public override void CollectResourceIds(HashSet<Guid> outIds)
    {
        ArgumentNullException.ThrowIfNull(outIds);

        base.CollectResourceIds(outIds);
        List<Guid> assets = [];
        ForEach((in BehaviorComponent component, EntityHandle owner) =>
        {
            if (component.Behaviors == null)
            {
                return;
            }

            foreach (AttachedBehavior behavior in component.Behaviors)
            {
                BehaviorPropertyOverride.CollectAssetIds(behavior.Overrides, assets);
            }
        });

        foreach (Guid id in assets)
        {
            if (id != Guid.Empty)
            {
                _ = outIds.Add(id);
            }
        }
    }

    public bool WriteReplicatedState(EntityHandle entity, List<byte> outState) =>
        BehaviorReplication.Write(this, entity, outState);

    public void ReadReplicatedState(EntityHandle entity, ReadOnlySpan<byte> state) =>
        BehaviorReplication.Read(this, entity, state);

    protected override void OnComponentCreated(ref BehaviorComponent component,
        EntityHandle entity) => component.Behaviors = [];

    protected override void OnComponentDestroyed(ref BehaviorComponent component,
        EntityHandle entity)
    {
        System?.ReleaseComponentInstances(ref component, entity);
        component.Behaviors = null;
    }
}
