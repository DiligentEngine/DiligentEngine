using System;
using System.Collections.Generic;
using Diligent.Behavior;
using Diligent.Behavior.Resource;
using Diligent.Core.Serialization;
using Diligent.Resource;
using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Engine.Behavior;

/// One authored value that differs from the class's own default, keyed by the property's name hash
/// so a rename is detectable rather than silently orphaning it.
public sealed class BehaviorPropertyOverride : ISerializable
{
    public ulong Hash;

    public BehaviorValue Value = BehaviorValue.None;

    public void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);
        SerializeValue(ar, "nameHash", ref Hash);
        ar.Key("value");
        BehaviorValueIo.Serialize(ar, ref Value);
    }

    /// The assets `overrides` name, appended once each: a nil one names nothing, and an entity
    /// reference is a guid of the scene's, not an asset.
    public static void CollectAssetIds(List<BehaviorPropertyOverride> overrides, List<Guid> outIds)
    {
        ArgumentNullException.ThrowIfNull(overrides);
        ArgumentNullException.ThrowIfNull(outIds);

        foreach (BehaviorPropertyOverride entry in overrides)
        {
            if ((entry.Value.Kind == BehaviorValueKind.Asset) && (entry.Value.AsAsset() != Guid.Empty)
                && !outIds.Contains(entry.Value.AsAsset()))
            {
                outIds.Add(entry.Value.AsAsset());
            }
        }
    }
}

/// One behaviour attached to an entity: its class, whether it runs, how often, and the property
/// values the author changed from the class's defaults. The runtime state (the live object and
/// where it is in its lifecycle) is transient and never serialized.
///
/// Because the overrides live in the component's payload, the prefab delta machinery covers them
/// with no new code: an override is data like any other field.
public sealed class AttachedBehavior : ISerializable
{
    // ---- authored ----

    /// The behaviour's class, a cooked asset naming a class in the game's assembly.
    public Ref<BehaviorClass> BehaviorClass = new Ref<BehaviorClass>(Guid.Empty);

    public bool Enabled = true;

    /// Seconds between updates; zero or less is every tick. The delivered deltaTime is the
    /// ACCUMULATED time, so movement integrates correctly at the lower rate.
    public float UpdateInterval;

    public List<BehaviorPropertyOverride> Overrides = [];

    // ---- runtime, transient ----

    /// The live object; null until the first simulated tick builds it.
    public Diligent.Behavior.Behavior? Instance;

    /// The product the instance was built from, BORROWED: a reload swaps the product and the
    /// instance is rebuilt.
    public BehaviorClass? BoundClass;

    /// Keeps BoundClass's resource loaded while the instance lives; null with no instance.
    public ResourceHold? BoundHold;

    /// OnStart delivered.
    public bool Started;

    /// The last delivered enable state: the OnEnable and OnDisable edges.
    public bool Active;

    /// Frozen by an inactive entity.
    public bool EntitySuspended;

    /// A fault disabled this one behaviour, until a reload.
    public bool Faulted;

    /// Time banked toward the next throttled update.
    public float UpdateAccumulator;

    public BehaviorPropertyOverride? FindOverride(ulong hash)
    {
        foreach (BehaviorPropertyOverride entry in Overrides)
        {
            if (entry.Hash == hash)
            {
                return entry;
            }
        }

        return null;
    }

    public void SetOverride(ulong hash, BehaviorValue value)
    {
        BehaviorPropertyOverride? existing = FindOverride(hash);
        if (existing == null)
        {
            existing = new BehaviorPropertyOverride { Hash = hash };
            Overrides.Add(existing);
        }

        existing.Value = value;
    }

    public void RemoveOverride(ulong hash)
    {
        for (int i = 0; i < Overrides.Count; i++)
        {
            if (Overrides[i].Hash == hash)
            {
                Overrides.RemoveAt(i);
                return;
            }
        }
    }

    public void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        SerializeValue(ar, "class", ref BehaviorClass.Id);
        SerializeValue(ar, "enabled", ref Enabled);
        SerializeValue(ar, "updateInterval", ref UpdateInterval);
        ar.Key("overrides");
        BehaviorSerialize.Objects(ar, Overrides);
    }
}
