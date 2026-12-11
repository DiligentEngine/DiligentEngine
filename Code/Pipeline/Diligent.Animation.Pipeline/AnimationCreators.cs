using System;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.Pipeline.Core;

namespace Diligent.Animation.Pipeline;

/// The animation domain's New Asset creator: an animation graph from the default seed, under
/// Animation/ unless a group was picked.
public static class AnimationCreators
{
    public static void Register(AssetCreatorRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);

        _ = registry.Register(new AssetCreator("Animation Graph", "Animation",
            typeof(AnimationGraphAsset),
            context =>
            {
                AnimationGraphAsset asset = new AnimationGraphAsset();
                SeedDefaultGraph(asset);
                Instance? instance = AssetCreator.CreateWritten(context.Target,
                    context.NameOr("AnimationGraph"), typeof(AnimationGraphAsset), asset);
                if (instance != null)
                {
                    string path = instance.GetPath();
                    GlobalLogger.Log(LogLevel.Information,
                        $"Pipeline: created animation graph '{path}'");
                }

                return instance;
            }).Under("Animation"));
    }

    /// A new graph: one Base layer whose default state is an unassigned Idle clip, a Speed
    /// parameter, and the canvas layout placing them.
    public static void SeedDefaultGraph(AnimationGraphAsset asset)
    {
        ArgumentNullException.ThrowIfNull(asset);

        GraphDocument doc = new GraphDocument();
        _ = doc.AddParam("Speed", 0);
        GraphLayer layer = doc.AddLayer("Base");

        // A clip, unassigned: pick in the inspector.
        _ = layer.AddState("Idle", 0);
        layer.DefaultState = 0;
        doc.Store(asset.Source);

        asset.LayerLayouts.Clear();
        AnimationGraphLayerLayout layout = new AnimationGraphLayerLayout
        {
            AnyStatePosition = new Float2(60.0f, 40.0f),
        };
        layout.StatePositions.Add(new Float2(280.0f, 120.0f));
        asset.LayerLayouts.Add(layout);
    }
}
