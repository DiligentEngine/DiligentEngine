using System;
using Diligent.Scenes;

namespace Diligent.Engine.Render;

/// THE render manager set for a scene.
///
/// Injected by the subsystem at runtime AND by a headless consumer that never has one, so a
/// manager added here reaches both rather than only the path someone remembered.
public static class RenderScene
{
    public static void AddRenderSceneManagers(Scene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);

        _ = scene.AddSystem<MeshComponentManager>();
        _ = scene.AddSystem<InstancedMeshComponentManager>();
        _ = scene.AddSystem<InstanceMemberComponentManager>();
        _ = scene.AddSystem<SpriteComponentManager>();
        _ = scene.AddSystem<SpriteAnimatorComponentManager>();
        _ = scene.AddSystem<DecalComponentManager>();
        _ = scene.AddSystem<CameraComponentManager>();
        _ = scene.AddSystem<LightComponentManager>();
        _ = scene.AddSystem<ReflectionProbeComponentManager>();
        _ = scene.AddSystem<EnvironmentSystem>();
        _ = scene.AddSystem<PostProcessSystem>();
    }
}
