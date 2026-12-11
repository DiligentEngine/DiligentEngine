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
[SerializableComponent("behavior")]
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

    public void ResolveResources(ResourceManager manager)
    {
        if (Behaviors == null)
        {
            return;
        }

        foreach (AttachedBehavior behavior in Behaviors)
        {
            behavior.BehaviorClass.Bind(manager);
        }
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

    /// Adds a behaviour to the entity's component, adding the component when it has none. The
    /// behaviour's class is bound through the manager the scene was resolved with.
    public bool AddBehavior(EntityHandle entity, Guid behaviorClass)
    {
        // No class names nothing to run: refused, rather than an empty behaviour (and a component
        // the entity did not have).
        if (behaviorClass == Guid.Empty)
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

        ref BehaviorComponent component = ref Get(entity);
        component.Behaviors ??= [];
        AttachedBehavior behavior = new AttachedBehavior();
        behavior.BehaviorClass.SetId(behaviorClass);
        behavior.BehaviorClass.Rebind(Resources);
        component.Behaviors.Add(behavior);
        return true;
    }

    /// Every behaviour's asset-valued overrides: a behaviour binds an asset itself when it uses
    /// it, so the post load pass leaves it unbound.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "Matches the base, which walks a settings block's fields by reflection.")]
    public override void CollectUnboundReferences(List<Guid> outIds)
    {
        ArgumentNullException.ThrowIfNull(outIds);

        ForEach((ref BehaviorComponent component, EntityHandle owner) =>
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

    /// Every behaviour's class, and the assets its overrides name: the behaviours are a list the
    /// reflection walk does not follow, so they are reported here. An asset an override names
    /// stays loaded while the scene is, so a behaviour that binds it when it uses it finds it so.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "Matches the base, which walks a settings block's fields by reflection.")]
    public override void CollectResourceIds(HashSet<Guid> outIds)
    {
        ArgumentNullException.ThrowIfNull(outIds);

        base.CollectResourceIds(outIds);
        List<Guid> assets = [];
        ForEach((ref BehaviorComponent component, EntityHandle owner) =>
        {
            if (component.Behaviors == null)
            {
                return;
            }

            foreach (AttachedBehavior behavior in component.Behaviors)
            {
                if (behavior.BehaviorClass.Id != Guid.Empty)
                {
                    _ = outIds.Add(behavior.BehaviorClass.Id);
                }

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
