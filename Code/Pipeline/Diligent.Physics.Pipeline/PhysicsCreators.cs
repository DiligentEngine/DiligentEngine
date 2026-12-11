using System;
using Diligent.Pipeline.Core;

namespace Diligent.Physics.Pipeline;

/// The physics domain's New Asset creators: a physical material and a collision shape, each at its
/// defaults.
public static class PhysicsCreators
{
    public static void Register(AssetCreatorRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);

        _ = registry.Register(new AssetCreator("Physical Material", "Physics",
            typeof(PhysicalMaterialAsset),
            context => AssetCreator.CreateWritten(context.Target,
                context.NameOr("PhysicalMaterial"), typeof(PhysicalMaterialAsset),
                new PhysicalMaterialAsset())));
        _ = registry.Register(new AssetCreator("Collision Shape", "Physics",
            typeof(CollisionShapeAsset),
            context => AssetCreator.CreateWritten(context.Target,
                context.NameOr("CollisionShape"), typeof(CollisionShapeAsset),
                new CollisionShapeAsset())));
    }
}
