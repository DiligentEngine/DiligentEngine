namespace Diligent.Engine.Scenes.Tests;

using Diligent.Scenes;

/// The install side of the test's "render" module, as a function the module can point at.
internal static class CompositionProbes
{
    public static void InstallRenderManagers(Scene scene) => scene.AddSystem<RenderSceneSystem>();
}
