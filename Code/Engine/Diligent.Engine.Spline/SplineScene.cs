using System;

using Diligent.Scenes;

namespace Diligent.Engine.Spline;

/// The domain's scene composition install.
public static class SplineScene
{
    public static void AddSplineSceneManagers(Scene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        _ = scene.AddSystem<SplineComponentManager>();
        _ = scene.AddSystem<PathFollowComponentManager>();
    }
}
