namespace Diligent.Scenes.Resource;

/// The scene module: the spawn system, inert until a host gives it a source.
public static class PrefabSpawnScene
{
    public static void AddPrefabSpawnSceneManagers(Scene scene)
    {
        System.ArgumentNullException.ThrowIfNull(scene);
        _ = scene.AddSystem<PrefabSpawnSystem>();
    }
}
