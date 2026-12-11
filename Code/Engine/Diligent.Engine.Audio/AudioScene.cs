using Diligent.Scenes;

namespace Diligent.Engine.Audio;

/// THE audio manager set for a scene.
///
/// Injected by the subsystem at runtime AND by a headless consumer that never has one. The runtime
/// only wiring, handing the scene system its engine, stays with the subsystem: the system is engine
/// less, and silent, until it arrives.
public static class AudioScene
{
    public static void AddAudioSceneManagers(Scene scene)
    {
        System.ArgumentNullException.ThrowIfNull(scene);

        _ = scene.AddSystem<AudioSourceComponentManager>();
        _ = scene.AddSystem<AudioListenerComponentManager>();
        _ = scene.AddSystem<AudioReverbZoneComponentManager>();
        _ = scene.AddSystem<AudioSceneSystem>();
    }
}
