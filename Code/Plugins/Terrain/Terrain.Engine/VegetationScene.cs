using System;
using Diligent.Scenes;

namespace Terrain;

/// THE vegetation manager set for a scene.
///
/// Injected by the subsystem at runtime AND by a headless consumer that never has one. The
/// provider registration stays with the subsystem.
public static class VegetationScene
{
    public static void AddVegetationSceneManagers(Scene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);

        _ = scene.AddSystem<TerrainVegetationComponentManager>();
    }
}
