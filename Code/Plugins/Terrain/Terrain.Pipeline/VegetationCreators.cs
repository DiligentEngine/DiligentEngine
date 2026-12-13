using System;
using Diligent.Content;
using Diligent.Pipeline.Core;
using Diligent.Pipeline.Importer;

namespace Terrain;

/// The vegetation domain's New Asset creator: an empty mask for the Paint Vegetation brush to
/// fill; its page raises the plane count when a second layer wants one.
public static class VegetationCreators
{
    public static void Register(AssetCreatorRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);

        _ = registry.Register(Make());
    }

    /// File > New's mask, added through the plugin's pipeline services: recorded against the
    /// plugin, and taken out again as it unloads.
    public static void AddCreators(PipelinePluginServices services)
    {
        ArgumentNullException.ThrowIfNull(services);

        _ = services.AddCreator(Make());
    }

    private static AssetCreator Make() =>
        new AssetCreator("Vegetation Mask", "Terrain", typeof(VegetationMaskAsset), context =>
        {
            VegetationMaskAsset asset = new VegetationMaskAsset
            {
                Width = 1024,
                Height = 1024,
                PlaneCount = 1,
            };

            return AssetCreator.CreateWritten(context.Target, context.NameOr("VegetationMask"),
                typeof(VegetationMaskAsset), asset);
        });
}
