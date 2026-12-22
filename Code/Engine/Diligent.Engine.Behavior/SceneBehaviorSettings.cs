using System;
using System.Collections.Generic;
using Diligent.Behavior;
using Diligent.Core;
using Diligent.Core.Reflection;
using Diligent.Core.Serialization;
using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Engine.Behavior;

/// The scene's own behaviour: one Level class per scene, an enable flag, and the property values
/// the author changed from the class's defaults. Serialized with the scene through the system
/// settings seam.
///
/// A CLASS, by decision 32: a settings block is a class in the port, so the system holds the one
/// instance and the inspector writes through it.
[Reflect]
[DisplayName("Scene Behavior")]
public sealed class SceneBehaviorSettings : ISerializable
{
    /// The scene's Level, by the name of its class (a SceneBehavior); empty is none. A guid here
    /// is a reference from before classes were named (BehaviorClassNames.IsFormerAssetId). The
    /// editor offers it as a picker of the game's classes, with the Level's properties.
    [Hidden]
    public string BehaviorClass = string.Empty;

    public bool Enabled = true;

    [Hidden]
    public List<BehaviorPropertyOverride> Overrides = [];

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

        BehaviorClassNames.Serialize(ar, ref BehaviorClass);
        SerializeValue(ar, "enabled", ref Enabled);
        ar.Key("overrides");
        BehaviorSerialize.Objects(ar, Overrides);
    }
}
