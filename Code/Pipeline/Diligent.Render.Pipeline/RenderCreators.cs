using System;
using Diligent.Pipeline.Core;

namespace Diligent.Render.Pipeline;

/// The render domain's New Asset creators: the render profiles at the engine's defaults, under
/// Profiles/, and a quality level at the engine's highest, under Quality/, unless a group was
/// picked.
public static class RenderCreators
{
    public static void Register(AssetCreatorRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);

        _ = registry.Register(new AssetCreator("Environment Profile", "Rendering",
            typeof(EnvironmentProfileAsset),
            context => AssetCreator.CreateWritten(context.Target,
                context.NameOr("EnvironmentProfile"), typeof(EnvironmentProfileAsset),
                new EnvironmentProfileAsset())).Under("Profiles"));
        _ = registry.Register(new AssetCreator("Post Process Profile", "Rendering",
            typeof(PostProcessProfileAsset),
            context => AssetCreator.CreateWritten(context.Target,
                context.NameOr("PostProcessProfile"), typeof(PostProcessProfileAsset),
                new PostProcessProfileAsset())).Under("Profiles"));
        _ = registry.Register(new AssetCreator("Render Quality", "Rendering",
            typeof(RenderQualityAsset),
            context => AssetCreator.CreateWritten(context.Target,
                context.NameOr("RenderQuality"), typeof(RenderQualityAsset),
                new RenderQualityAsset())).Under("Quality"));
    }
}
