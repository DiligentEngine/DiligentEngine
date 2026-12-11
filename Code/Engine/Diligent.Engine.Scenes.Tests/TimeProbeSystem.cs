using Diligent.Scenes;

namespace Diligent.Engine.Scenes.Tests;

/// Counts fixed steps and captures the variable delta a scene's systems actually see.
internal sealed class TimeProbeSystem : SceneSystem
{
    public uint FixedSteps { get; private set; }

    public float LastUpdateDelta { get; private set; }

    public float AccumulatedUpdate { get; private set; }

    public override void OnFixedUpdate(float fixedDeltaTime) => FixedSteps++;

    public override void OnUpdate(ScenePhase phase, float deltaTime)
    {
        if (phase != ScenePhase.Update)
        {
            return;
        }

        LastUpdateDelta = deltaTime;
        AccumulatedUpdate += deltaTime;
    }
}
