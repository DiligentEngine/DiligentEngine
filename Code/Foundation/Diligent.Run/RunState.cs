namespace Diligent.Run;

public enum RunState : byte
{
    /// Made, or between sessions.
    Idle,

    /// A session is playing.
    Running,

    /// The host paused it (the toolbar, a debugger break): not the game's own pause.
    Paused,

    /// A session is ending: its services' and listeners' stop hooks are running.
    Stopping,

    /// Gone; nothing reaches it after its destruction is announced.
    Disposed,
}
