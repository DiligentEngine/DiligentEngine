using Diligent.Physics;
using Diligent.Scenes;

namespace Diligent.Engine.Physics;

/// THE physics manager set for a scene.
///
/// Injected by the subsystem at runtime AND by a headless consumer that never has one. The runtime
/// wiring, the contact listeners, stays with the subsystem.
public static class PhysicsScene
{
    public static void AddPhysicsSceneManagers(Scene scene)
    {
        System.ArgumentNullException.ThrowIfNull(scene);

        _ = scene.AddSystem<RigidBodyComponentManager>();
        _ = scene.AddSystem<ColliderComponentManager>();
        _ = scene.AddSystem<JointComponentManager>();
        _ = scene.AddSystem<CharacterComponentManager>();

        // Carries the per scene settings block.
        _ = scene.AddSystem<PhysicsSceneSystem>();
    }

    /// The backend a scene's world comes from: the active one (a backend plugin registers itself as
    /// the host loads it), or null when none is.
    public static IPhysicsBackend? ActiveBackend() => PhysicsBackends.Active;
}
