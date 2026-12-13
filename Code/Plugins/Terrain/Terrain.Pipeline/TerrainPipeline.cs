using Diligent.Core.Serialization;

namespace Terrain;

/// Registration for the terrain authoring types.
public static class TerrainPipeline
{
    /// Registers the terrain and splatmap assets into the global registry unless another is
    /// given, which is how a caller runs two tables with different registrations in one process.
    /// Named here, not generated: the plugin's parts share one namespace, so a namespace-wide
    /// registry would reach the other parts' types.
    public static void RegisterAll(SerializableRegistry? registry = null)
    {
        SerializableRegistry target = registry ?? GlobalSerializableRegistry.Current;
        target.Register(TerrainAsset.StableTypeId, () => new TerrainAsset());
        target.Register(SplatmapAsset.StableTypeId, () => new SplatmapAsset());
    }
}
