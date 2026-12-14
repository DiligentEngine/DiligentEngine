using System;
using Diligent.Pipeline.Core;
using Diligent.Pipeline.Importer;

namespace Diligent.Physics.Pipeline;

/// The physics plugin's New Asset creators: a physical material and a collision shape, each at its
/// defaults.
public static class PhysicsCreators
{
    public static void AddCreators(PipelinePluginServices services)
    {
        ArgumentNullException.ThrowIfNull(services);

        _ = services.AddCreator(new AssetCreator("Physical Material", "Physics",
            typeof(PhysicalMaterialAsset),
            context => AssetCreator.CreateWritten(context.Target,
                context.NameOr("PhysicalMaterial"), typeof(PhysicalMaterialAsset),
                new PhysicalMaterialAsset())));
        _ = services.AddCreator(new AssetCreator("Collision Shape", "Physics",
            typeof(CollisionShapeAsset),
            context => AssetCreator.CreateWritten(context.Target,
                context.NameOr("CollisionShape"), typeof(CollisionShapeAsset),
                new CollisionShapeAsset())));
    }
}
