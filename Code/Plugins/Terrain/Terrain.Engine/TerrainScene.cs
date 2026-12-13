using System;
using Diligent.Scenes;

namespace Terrain;

/// THE terrain manager set for a scene.
///
/// Injected by the subsystem at runtime AND by a headless consumer that never has one. The
/// renderer wiring, the dispatch id and the provider registration, stays with the subsystem.
public static class TerrainScene
{
    public static void AddTerrainSceneManagers(Scene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);

        _ = scene.AddSystem<TerrainComponentManager>();
    }
}
