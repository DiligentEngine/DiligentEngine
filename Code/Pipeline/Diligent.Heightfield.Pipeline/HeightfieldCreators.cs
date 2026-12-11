using System;
using Diligent.Pipeline.Core;

namespace Diligent.Heightfield.Pipeline;

/// The heightfield domain's New Asset creator: a blank heightfield at its defaults.
public static class HeightfieldCreators
{
    public static void Register(AssetCreatorRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);

        _ = registry.Register(new AssetCreator("Heightfield", "Terrain", typeof(HeightfieldAsset),
            context => AssetCreator.CreateWritten(context.Target,
                context.NameOr("Heightfield"), typeof(HeightfieldAsset), new HeightfieldAsset())));
    }
}
