using Diligent.Behavior;
using Diligent.Core.Logging;

/// Showcase: the scene's own behaviour. It says what the scene shows as it starts, and keeps how
/// long it has run.
public sealed class Showcase : SceneBehavior
{
    private string m_title = "Spinners";

    public Showcase()
    {
        Properties.Bind("title", () => m_title, v => m_title = v);
    }

    /// Seconds since the scene started.
    public float Seconds { get; private set; }

    public override void OnStart()
    {
        GlobalLogger.Log(LogLevel.Information, $"{m_title}: the scene starts (the game's scene behaviour)");
    }

    public override void OnUpdate(float deltaTime)
    {
        Seconds += deltaTime;
    }
}
