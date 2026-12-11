using Diligent.Runtime;
using Diligent.Scenes;

namespace Diligent.Engine.Scenes.Tests;

/// An application level subsystem that REACTS to the scene lifecycle and leaves assembly to the
/// composition, which is the split a real domain has.
internal sealed class FakeRenderSubsystem : Subsystem, ISceneObserver
{
    /// READYCOUNT, not the Beef's `Ready`: Subsystem.Ready() is the method that calls OnReady,
    /// and a field of that name would hide it (CS0108). Destroyed follows it for symmetry.
    public int ReadyCount { get; private set; }

    public int DestroyedCount { get; private set; }

    public void OnSystemsReady(Scene scene) => ReadyCount++;

    public void OnDestroying(Scene scene) => DestroyedCount++;

    protected override void OnReady()
    {
        SceneSubsystem? scenes = Manager?.GetSubsystem<SceneSubsystem>();
        if (scenes != null)
        {
            scenes.RegisterObserver(this, SceneLifecycleStage.SystemsReady);
            scenes.RegisterObserver(this, SceneLifecycleStage.Destroying);
        }
    }
}
