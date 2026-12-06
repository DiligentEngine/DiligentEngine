using System;
using Diligent.Messaging;

namespace Diligent.Run;

/// What a run's lifecycle is told to: a subsystem keeping per-run state (through the run manager),
/// and the run manager itself (from each run).
public interface IRunListener
{
    void OnRunCreated(IRun run)
    {
    }

    void OnRunStarted(IRun run)
    {
    }

    void OnRunPaused(IRun run, bool paused)
    {
    }

    void OnRunStopping(IRun run)
    {
    }

    void OnRunDestroyed(IRun run)
    {
    }

    void OnFocusChanged(IRun? focused)
    {
    }
}

/// A service a run holds may implement this to hear its run pause and stop (in reverse order of
/// registration), and to be stepped with the run's frame.
public interface IRunService
{
    void OnRunPaused(IRun run, bool paused)
    {
    }

    void OnRunStopping(IRun run)
    {
    }

    /// The run's frame, <paramref name="deltaTime"/> seconds of its gameplay time (its scene's
    /// time scale applied), before its behavior's update. Not while the run is paused.
    void OnRunUpdate(IRun run, float deltaTime)
    {
    }
}

/// A running game, however it is implemented: a player's game, each editor Game tab's game, an
/// in-editor dedicated server. Its id, name, state, event bus, and the services it holds by type.
///
/// A run is not a scheduler: it holds services and runs their lifecycle hooks; its owner ticks
/// what it ticks. Plays are sessions inside a run: Idle, Running and Paused, Stopping, Idle again,
/// as many times as the host plays, then Disposed.
public interface IRun
{
    RunId Id { get; }

    string Name { get; }

    RunState State { get; }

    /// The run's event bus: its scenes' and its scripts'. The run holds it.
    EventBus Events { get; }

    /// What waits while its scripts run (RunMutations). The run holds it.
    RunMutations Mutations { get; }

    /// The service of exactly <paramref name="type"/> the run holds, or null.
    object? FindService(Type type);
}

/// The live runs, the focused one, and every run's lifecycle announced.
public interface IRunManager
{
    void ForEachRun(Action<IRun> visit);

    IRun? Find(RunId id);

    /// The run the user is playing; null is no preference.
    IRun? Focused { get; }

    void SetFocused(IRun? run);

    /// A listener subscribing after runs exist finds them with ForEachRun. The caller keeps it.
    void Subscribe(IRunListener listener);

    void Unsubscribe(IRunListener listener);
}

/// The typed lookups over IRun.FindService.
///
/// The Beef put these on a static class of the same shape; a caller can bring the bare names in
/// with `using static`.
public static class RunServices
{
    /// The service of type <typeparamref name="T"/> the run holds, or null.
    public static T? Get<T>(IRun? run)
        where T : class => run?.FindService(typeof(T)) as T;

    public static bool Has<T>(IRun? run)
        where T : class => run?.FindService(typeof(T)) is not null;
}
