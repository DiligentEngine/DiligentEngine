using Diligent.Scenes;

namespace Diligent.Engine.Scenes.Tests;

/// The per scene system the "render" module installs, standing in for a real domain's.
internal sealed class RenderSceneSystem : SceneSystem
{
    public int Ticks { get; private set; }

    public override void OnUpdate(ScenePhase phase, float deltaTime)
    {
        if (phase == ScenePhase.PostTransform)
        {
            Ticks++;
        }
    }
}
