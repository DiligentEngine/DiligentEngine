using System;
using Diligent.Scenes;

namespace Navigation;

/// THE navigation manager set for a scene.
///
/// Injected by the subsystem at runtime AND by a headless consumer that never has one, so a
/// manager added here reaches both rather than only the path someone remembered.
public static class NavigationScene
{
    public static void AddNavigationSceneManagers(Scene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);

        _ = scene.AddSystem<NavMeshZoneComponentManager>();
        _ = scene.AddSystem<NavAgentComponentManager>();
        _ = scene.AddSystem<NavigationSceneSystem>();
    }
}
