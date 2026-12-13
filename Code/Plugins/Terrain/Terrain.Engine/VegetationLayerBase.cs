using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.Reflection;
using Diligent.Core.Serialization;
using Diligent.Geometry;
using Diligent.Materials;
using Diligent.Resource;
using static Diligent.Core.Serialization.Serializing;

namespace Terrain;

/// What EVERY layer has, grown or placed: the mesh, how an instance stands, how it fades,
/// what it costs.
///
/// Mirrors Terrain's ScatterLayer FLAT, the inspector editing leaf fields;
/// FillScatterLayer is the bridge to the pure scatter's per instance rules.
[Reflect]
public class VegetationLayerBase : ISerializable
{
    /// The inspector's slot label.
    public string Name = "Layer";

    /// The instanced mesh: a grass card, a tuft, a rock.
    [Description("The instanced mesh: a grass card, a tuft, a rock.")]
    public Ref<StaticMesh> Mesh = new Ref<StaticMesh>(Guid.Empty);

    /// One material per mesh slot, as a mesh component's: a pine's bark, needles and snow each
    /// their own. None draws the default material: a layer has no "the mesh's own" to fall
    /// back to.
    [Description("One material per mesh slot, as on a mesh component; none draws the default material.")]
    public List<Ref<Material>> Materials = [];

    [DisplayName("Scale Range")]
    public Float2 ScaleRange = new Float2(0.8f, 1.2f);

    [DisplayName("Max Slope")]
    [Description("Degrees from flat above which nothing grows.")]
    public float MaxSlopeDegrees = 35.0f;

    [DisplayName("Height Range")]
    [Description("The terrain local Y window the layer grows in.")]
    public Float2 HeightRange = new Float2(-1.0e6f, 1.0e6f);

    [DisplayName("Align To Normal")]
    public bool AlignToNormal;

    [DisplayName("Fade Start")]
    [Description("Metres from the camera: full density inside.")]
    public float FadeStart = 40.0f;

    [DisplayName("Fade End")]
    [Description("Metres from the camera: nothing beyond.")]
    public float FadeEnd = 80.0f;

    [DisplayName("Cast Shadows")]
    [Description("Off for grass, the single most expensive thing a grass layer can do; on for rocks and props.")]
    public bool CastShadows;

    [DisplayName("Max Per Chunk")]
    [Description("What one chunk may hold; placing stops there rather than the density scaling down.")]
    public uint MaxInstancesPerChunk = 4096;

    public bool Visible = true;

    // What of an instance is solid (vegetation colliders): an upright trunk this radius round
    // and this tall from its foot, both scaled with the instance, in this physics collision
    // group. Radius 0 is scenery only (the default). The view toggles (Visible, the
    // component's) do not change it.
    [DisplayName("Collision Radius")]
    [Description("A solid trunk this radius round (metres, scaled with each instance); 0 is scenery only.")]
    public float CollisionRadius;

    [DisplayName("Collision Height")]
    [Description("The trunk's height from its foot to its top (metres, scaled with each instance).")]
    public float CollisionHeight;

    [DisplayName("Collision Group")]
    [Description("The physics collision group of the trunks (0 to 31): the scene's group matrix decides what they stop, and a query finds them by it.")]
    public byte CollisionGroup;

    public VegetationLayerBase()
    {
    }

    /// The single "material" of versions 1 and 2, as the list's one entry; nil, as no entry.
    public static void ReadSingleMaterial(ISerializer ar, List<Ref<Material>> outMaterials)
    {
        ArgumentNullException.ThrowIfNull(outMaterials);

        Guid id = Guid.Empty;
        SerializeValue(ar, "material", ref id);
        outMaterials.Clear();
        if (id != Guid.Empty)
        {
            outMaterials.Add(new Ref<Material>(id));
        }
    }

    /// The rules every layer shares, written into a scatter layer the caller then completes.
    public void FillScatterLayer(ref ScatterLayer layer)
    {
        layer.ScaleRange = ScaleRange;
        layer.MaxSlopeDegrees = MaxSlopeDegrees;
        layer.HeightRange = HeightRange;
        layer.AlignToNormal = AlignToNormal;
        layer.FadeStart = FadeStart;
        layer.FadeEnd = FadeEnd;
        layer.CastShadows = CastShadows;
        layer.MaxInstancesPerChunk = MaxInstancesPerChunk;
    }

    public void ResolveResources(ResourceManager manager)
    {
        Mesh.Bind(manager);
        for (int i = 0; i < Materials.Count; i++)
        {
            Ref<Material> reference = Materials[i];
            reference.Bind(manager);
            Materials[i] = reference;
        }
    }

    /// The shared prefix of both layer kinds' payloads, so the two stay in step.
    public void SerializeBase(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        Serializing.Serialize(ar, "name", ref Name);
        SerializeValue(ar, "mesh", ref Mesh.Id);

        // Version 2 carried one optional material. Tested as EXACTLY 2, not as below 3: a
        // payload with no version scope reads as nought and is the current layout.
        if ((ar.Mode == SerializeMode.Read) && (ar.Version == 2))
        {
            ReadSingleMaterial(ar, Materials);
        }
        else
        {
            SerializeMaterials(ar);
        }

        ar.Key("scaleRange");
        Serializing.Serialize(ar, ref ScaleRange);
        SerializeValue(ar, "maxSlopeDegrees", ref MaxSlopeDegrees);
        ar.Key("heightRange");
        Serializing.Serialize(ar, ref HeightRange);
        SerializeValue(ar, "alignToNormal", ref AlignToNormal);
        SerializeValue(ar, "fadeStart", ref FadeStart);
        SerializeValue(ar, "fadeEnd", ref FadeEnd);
        SerializeValue(ar, "castShadows", ref CastShadows);
        SerializeValue(ar, "maxInstancesPerChunk", ref MaxInstancesPerChunk);
        SerializeValue(ar, "visible", ref Visible);

        // Data version 4 added the collision. Version 0 is no version scope (a bare round
        // trip), which this type never stores, its versions starting at 1: the current layout.
        if ((ar.Mode == SerializeMode.Write) || (ar.Version == 0) || (ar.Version >= 4))
        {
            SerializeValue(ar, "collisionRadius", ref CollisionRadius);
            SerializeValue(ar, "collisionHeight", ref CollisionHeight);
            SerializeValue(ar, "collisionGroup", ref CollisionGroup);
        }
    }

    public virtual void Serialize(ISerializer ar) => SerializeBase(ar);

    /// The material list, one id per slot.
    private void SerializeMaterials(ISerializer ar)
    {
        ar.Key("materials");
        uint count = (uint)Materials.Count;
        ar.BeginArray(ref count);
        if (ar.Mode == SerializeMode.Read)
        {
            Materials.Clear();
            Materials.Capacity = (int)count;
            for (uint i = 0; i < count; i++)
            {
                Ref<Material> reference = new Ref<Material>(Guid.Empty);
                Guid id = reference.Id;
                SerializeValue(ar, ref id);
                reference.SetId(id);
                Materials.Add(reference);
            }
        }
        else
        {
            for (int i = 0; i < Materials.Count; i++)
            {
                Guid id = Materials[i].Id;
                SerializeValue(ar, ref id);
            }
        }

        ar.EndArray();
    }
}
