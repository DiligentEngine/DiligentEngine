using System;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Resource;
using Diligent.Scenes;
using static Diligent.Core.Serialization.Serializing;

namespace Terrain;

/// A terrain on an entity.
///
/// The cooked product carries the heightfield, the painted weights and the layers. That
/// heightfield is the SHARED source of truth with the collider, so what is drawn and what is
/// walked on cannot drift apart.
///
/// The Beef marked this and its fields [Scriptable]; the attribute went with the scripting.
[SerializableComponent("terrain")]
[DisplayName("Terrain")]
[Category("Terrain")]
[Description("Draws a terrain asset, its heights and painted layers, as ground that navigation can walk.")]
public struct TerrainComponent : ISerializable, IComponentResources
{
    public Ref<TerrainResource> Terrain = new Ref<TerrainResource>(Guid.Empty);

    /// Terrain casts into the shadow cascades by default, being the thing most shadows land
    /// on.
    public bool CastShadows = true;
    public bool Visible = true;

    /// Positive drops to a coarser level sooner, negative holds detail further out.
    public float LodBias;

    public TerrainComponent()
    {
    }

    public void ResolveResources(ResourceManager manager) => Terrain.Bind(manager);

    public void Serialize(ISerializer ar)
    {
        SerializeValue(ar, "terrain", ref Terrain.Id);
        SerializeValue(ar, "castShadows", ref CastShadows);
        SerializeValue(ar, "visible", ref Visible);
        SerializeValue(ar, "lodBias", ref LodBias);
    }
}
