using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.Reflection;
using Diligent.Core.Serialization;
using static Diligent.Core.Serialization.Serializing;

namespace Terrain;

/// A layer of PLACED instances, which the Paint Props brush stamps and the manager buckets
/// per chunk.
///
/// The instances are TERRAIN LOCAL, like the procedural scatter's, so the whole set follows
/// the terrain's transform without being rewritten.
[Reflect]
public sealed class PropVegetationLayer : VegetationLayerBase
{
    /// The placed instances.
    ///
    /// NOT an inspector row: a list of matrices has no editor, and the brush IS the editor.
    [Hidden]
    public List<Float4x4> Instances = [];

    public PropVegetationLayer()
    {
    }

    /// The rules a STAMP applies, which is the shared set: slope, height, scale, alignment
    /// and the fade. There is no source, so the placement never grows anything on its own.
    public ScatterLayer ToScatterLayer()
    {
        ScatterLayer layer = new ScatterLayer();
        FillScatterLayer(ref layer);
        layer.Placement = VegetationPlacement.Uniform;
        layer.Density = 0.0f;
        return layer;
    }

    public override void Serialize(ISerializer ar)
    {
        System.ArgumentNullException.ThrowIfNull(ar);

        SerializeBase(ar);
        ar.Key("instances");
        SerializeList(ar, Instances);
    }
}
