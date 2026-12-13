using System;
using Diligent.Content;
using Diligent.Pipeline.Core;
using Diligent.Pipeline.Importer;

namespace Terrain;

/// The terrain domain's New Asset creators: a terrain and a splatmap (1024 square by default).
public static class TerrainCreators
{
    public static void Register(AssetCreatorRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);

        _ = registry.Register(MakeTerrain());
        _ = registry.Register(MakeSplatmap());
    }

    /// File > New's terrain and splatmap, added through the plugin's pipeline services: recorded
    /// against the plugin, and taken out again as it unloads.
    public static void AddCreators(PipelinePluginServices services)
    {
        ArgumentNullException.ThrowIfNull(services);

        _ = services.AddCreator(MakeTerrain());
        _ = services.AddCreator(MakeSplatmap());
    }

    private static AssetCreator MakeTerrain() =>
        new AssetCreator("Terrain", "Terrain", typeof(TerrainAsset), context =>
            AssetCreator.CreateWritten(context.Target, context.NameOr("Terrain"),
                typeof(TerrainAsset), new TerrainAsset()));

    private static AssetCreator MakeSplatmap() =>
        new AssetCreator("Splatmap", "Terrain", typeof(SplatmapAsset), context =>
            AssetCreator.CreateWritten(context.Target, context.NameOr("Splatmap"),
                typeof(SplatmapAsset), new SplatmapAsset()));
}
