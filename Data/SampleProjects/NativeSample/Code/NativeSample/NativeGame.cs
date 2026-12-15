using Diligent.Behavior;
using Diligent.Core.Logging;

/// NativeGame: the game's own object, for the whole run. It counts the frames it has seen.
public sealed class NativeGame : RunBehavior
{
    /// Frames since the run started.
    public int Frames { get; private set; }

    public override void OnStart()
    {
        GlobalLogger.Log(LogLevel.Information, $"NativeSample: the game starts (the game's run behaviour)");
    }

    public override void OnUpdate(float deltaTime)
    {
        Frames++;
    }
}
