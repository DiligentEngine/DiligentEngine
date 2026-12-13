using Diligent.Scenes;

namespace Particles;

/// THE particle manager set for a scene.
///
/// Injected by the subsystem at runtime AND by a headless consumer that never has one. The
/// renderer wiring, the dispatch id and the provider registration, stays with the subsystem.
public static class ParticleScene
{
    public static void AddParticleSceneManagers(Scene scene)
    {
        System.ArgumentNullException.ThrowIfNull(scene);

        _ = scene.AddSystem<ParticleEffectComponentManager>();
    }
}
