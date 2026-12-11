using System;
using Diligent.Pipeline.Core;

namespace Diligent.Input.Pipeline;

/// The input domain's New Asset creators: an input map seeded with the default sets.
public static class InputCreators
{
    public static void Register(AssetCreatorRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);

        _ = registry.Register(new AssetCreator("Input Map", string.Empty, typeof(InputMapAsset),
            context =>
            {
                InputMapAsset asset = new InputMapAsset();
                asset.SeedDefaultContent();
                return AssetCreator.CreateWritten(context.Target, context.NameOr("InputMap"),
                    typeof(InputMapAsset), asset);
            }));
    }
}
