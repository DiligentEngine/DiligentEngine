using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Resource;
using Diligent.Scenes;
using static Diligent.Core.Serialization.Serializing;

namespace Terrain;

/// The one list layout of data version 1, until the two lists landed: every layer carried
/// every field, and a placement of three, the retired Scattered, made it a prop layer.
///
/// READ ONLY, and never written. Delete it once every scene has been re-saved.
public static class VegetationLayerV1
{
    /// The retired Scattered enumerator's value, which is what marked a prop layer.
    public const byte PlacementScattered = 3;

    /// One version 1 layer, read into whichever of the two kinds its placement names.
    ///
    /// The field order is version 1's, which is the base's prefix INTERLEAVED with the
    /// procedural fields rather than split: a binary read is positional, so this walks the
    /// old order exactly and sorts the values afterwards.
    public static void Read(ISerializer ar, VegetationLayerBase outBase, ref byte outPlacement,
        ref uint outSplatLayer, ref float outSplatThreshold, ref uint outMaskPlane,
        ref float outDensity, List<Float4x4> outInstances)
    {
        ArgumentNullException.ThrowIfNull(ar);
        ArgumentNullException.ThrowIfNull(outBase);

        Serializing.Serialize(ar, "name", ref outBase.Name);
        SerializeValue(ar, "mesh", ref outBase.Mesh.Id);
        VegetationLayerBase.ReadSingleMaterial(ar, outBase.Materials);
        SerializeValue(ar, "placement", ref outPlacement);
        SerializeValue(ar, "splatLayer", ref outSplatLayer);
        SerializeValue(ar, "splatThreshold", ref outSplatThreshold);
        SerializeValue(ar, "maskPlane", ref outMaskPlane);
        SerializeValue(ar, "density", ref outDensity);
        ar.Key("scaleRange");
        Serializing.Serialize(ar, ref outBase.ScaleRange);
        SerializeValue(ar, "maxSlopeDegrees", ref outBase.MaxSlopeDegrees);
        ar.Key("heightRange");
        Serializing.Serialize(ar, ref outBase.HeightRange);
        SerializeValue(ar, "alignToNormal", ref outBase.AlignToNormal);
        SerializeValue(ar, "fadeStart", ref outBase.FadeStart);
        SerializeValue(ar, "fadeEnd", ref outBase.FadeEnd);
        SerializeValue(ar, "castShadows", ref outBase.CastShadows);
        SerializeValue(ar, "maxInstancesPerChunk", ref outBase.MaxInstancesPerChunk);
        SerializeValue(ar, "visible", ref outBase.Visible);
        ar.Key("instances");
        SerializeList(ar, outInstances);
    }

    /// Copies the shared fields across, the two kinds sharing a base rather than a layout.
    public static void CopyBase(VegetationLayerBase from, VegetationLayerBase to)
    {
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(to);

        to.Name = from.Name;
        to.Mesh = from.Mesh;
        to.Materials.Clear();
        to.Materials.AddRange(from.Materials);
        to.ScaleRange = from.ScaleRange;
        to.MaxSlopeDegrees = from.MaxSlopeDegrees;
        to.HeightRange = from.HeightRange;
        to.AlignToNormal = from.AlignToNormal;
        to.FadeStart = from.FadeStart;
        to.FadeEnd = from.FadeEnd;
        to.CastShadows = from.CastShadows;
        to.MaxInstancesPerChunk = from.MaxInstancesPerChunk;
        to.Visible = from.Visible;
    }
}

/// The vegetation over one terrain: its layers, on the terrain component's entity, or on a
/// child of it since the manager walks the ancestry.
///
/// TWO layer lists rather than one. A procedural layer is grown from a source and a prop
/// layer is placed by hand, and one list carrying both meant a procedural layer dragged an
/// empty instance array while a prop layer carried a density and a splat threshold that
/// meant nothing, with nothing saying which entries a brush owned.
[SerializableComponent("terrainVegetation", 4, 1)]
[DisplayName("Terrain Vegetation")]
[Category("Terrain")]
[Description("Scatters grass, plants and props over the terrain on the same entity, by layer and painted mask.")]
public struct TerrainVegetationComponent : ISerializable, IComponentResources
{
    /// Grown from a source. OWNED, but created and freed by the manager: a struct component
    /// cannot carry a field destructor.
    [DisplayName("Procedural Layers")]
    public List<ProceduralVegetationLayer>? ProceduralLayers;

    /// Placed by the Paint Props brush. Owned the same way.
    [DisplayName("Prop Layers")]
    public List<PropVegetationLayer>? PropLayers;

    /// The painted mask, density planes over the footprint; none means no Mask placement
    /// grows. A procedural layer with Mask or SplatTimesMask placement names its plane.
    [Description("The painted vegetation mask, one density plane per layer that uses Mask placement; the Paint Vegetation brush paints it.")]
    public Ref<VegetationMask> Mask = new Ref<VegetationMask>(Guid.Empty);

    public bool Visible = true;

    public TerrainVegetationComponent()
    {
    }

    public void ResolveResources(ResourceManager manager)
    {
        Mask.Bind(manager);
        if (ProceduralLayers != null)
        {
            foreach (ProceduralVegetationLayer layer in ProceduralLayers)
            {
                layer.ResolveResources(manager);
            }
        }

        if (PropLayers != null)
        {
            foreach (PropVegetationLayer layer in PropLayers)
            {
                layer.ResolveResources(manager);
            }
        }
    }

    public void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        // The legacy reader: version 1's single list, split by the placement it carried. The
        // component's declared floor is what lets the payload in at all, and the scene
        // re-saves as the current version. Version 2's single material per layer is read by
        // the layers themselves.
        if ((ar.Mode == SerializeMode.Read) && (ar.Version == 1))
        {
            ReadVersionOne(ar);
            return;
        }

        SerializeValue(ar, "mask", ref Mask.Id);
        ar.Key("proceduralLayers");
        ProceduralLayers ??= [];
        SerializeObjectList(ar, ProceduralLayers);
        ar.Key("propLayers");
        PropLayers ??= [];
        SerializeObjectList(ar, PropLayers);
        SerializeValue(ar, "visible", ref Visible);
    }

    private void ReadVersionOne(ISerializer ar)
    {
        SerializeValue(ar, "mask", ref Mask.Id);
        ProceduralLayers ??= [];
        PropLayers ??= [];

        uint count = 0;
        ar.Key("layers");
        ar.BeginArray(ref count);
        for (uint i = 0; i < count; i++)
        {
            VegetationLayerBase staging = new VegetationLayerBase();
            List<Float4x4> instances = [];
            byte placement = VegetationLayerV1.PlacementScattered;
            uint splatLayer = 0;
            float splatThreshold = 0.25f;
            uint maskPlane = 0;
            float density = 2.0f;
            VegetationLayerV1.Read(ar, staging, ref placement, ref splatLayer,
                ref splatThreshold, ref maskPlane, ref density, instances);

            if (placement == VegetationLayerV1.PlacementScattered)
            {
                PropVegetationLayer prop = new PropVegetationLayer();
                VegetationLayerV1.CopyBase(staging, prop);
                prop.Instances.AddRange(instances);
                PropLayers.Add(prop);
            }
            else
            {
                // The retired enumerator's NEIGHBOURS keep their values, so the stored number
                // still names the placement it always did.
                ProceduralVegetationLayer grown = new ProceduralVegetationLayer();
                VegetationLayerV1.CopyBase(staging, grown);
                grown.Placement = (VegetationPlacement)placement;
                grown.SplatLayer = splatLayer;
                grown.SplatThreshold = splatThreshold;
                grown.MaskPlane = maskPlane;
                grown.Density = density;
                ProceduralLayers.Add(grown);
            }
        }

        ar.EndArray();

        SerializeValue(ar, "visible", ref Visible);
    }
}
