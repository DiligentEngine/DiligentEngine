namespace Diligent.Scenes.Resource;

/// The scene module of what is spawned at runtime: the spawn system, inert until a host gives it a
/// source, and the transient entities that remove themselves once they have played out (a hit's
/// effect).
public static class PrefabSpawnScene
{
    public static void AddPrefabSpawnSceneManagers(Scene scene)
    {
        System.ArgumentNullException.ThrowIfNull(scene);
        _ = scene.AddSystem<PrefabSpawnSystem>();
        _ = scene.AddSystem<TransientComponentManager>();
    }
}
