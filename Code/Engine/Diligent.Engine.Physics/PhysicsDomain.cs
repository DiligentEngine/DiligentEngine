using Diligent.Engine.Domain;
using Diligent.Heightfield.Resource;
using Diligent.Physics.Resource;

namespace Diligent.Engine.Physics;

/// The physics domain's declaration for the engine composition: its scene content, the resource
/// libraries it brings, and the catalog that describes its types. Built on first use, so no static
/// initialisation order matters.
public static class PhysicsDomain
{
    private static DomainModule? s_module;

    public static DomainModule Module => s_module ??= new DomainModule(
        "physics",
        PhysicsScene.AddPhysicsSceneManagers,
        [
            PhysicsResources.Module,

            // A heightfield collider's surface; physics owns it so it loads without terrain.
            HeightfieldResources.Module,
        ],
        PhysicsReflection.RegisterAll);
}
