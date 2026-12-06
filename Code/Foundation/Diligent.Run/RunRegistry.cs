using System;
using System.Collections.Generic;

namespace Diligent.Run;

/// IRunManager implemented once: the runs added to it, the focus, the subscribers. Each run added
/// announces its transitions here, and they go to every subscriber in subscription order; a run's
/// destruction removes it, clearing the focus when it held it. Owned by whatever owns the runs
/// (the engine's DefaultApplication); the runs and listeners are the caller's.
///
/// The Beef's destructor detached every run still registered, so a run outliving the registry
/// stopped announcing to it. That is what Dispose does here, and why this is IDisposable.
public sealed class RunRegistry : IRunManager, IRunListener, IDisposable
{
    private readonly List<RunBase> m_runs = [];
    private readonly List<IRunListener> m_listeners = [];
    private IRun? m_focused;

    public int Count => m_runs.Count;

    public IRun? Focused => m_focused;

    /// <paramref name="run"/> joins the live runs (announced as created, and started when it is);
    /// it leaves when it is disposed.
    public void Add(RunBase run)
    {
        ArgumentNullException.ThrowIfNull(run);

        if (m_runs.Contains(run))
        {
            return;
        }

        m_runs.Add(run);
        run.SetLifecycleListener(this);

        Announce(l => l.OnRunCreated(run));

        if (run.State is RunState.Running or RunState.Paused)
        {
            Announce(l => l.OnRunStarted(run));
        }
    }

    public void ForEachRun(Action<IRun> visit)
    {
        ArgumentNullException.ThrowIfNull(visit);

        // A visit may dispose one.
        foreach (RunBase run in new List<RunBase>(m_runs))
        {
            visit(run);
        }
    }

    public IRun? Find(RunId id)
    {
        foreach (RunBase run in m_runs)
        {
            if (run.Id == id)
            {
                return run;
            }
        }

        return null;
    }

    public void SetFocused(IRun? run)
    {
        if (ReferenceEquals(run, m_focused))
        {
            return;
        }

        m_focused = run;
        Announce(l => l.OnFocusChanged(run));
    }

    public void Subscribe(IRunListener listener)
    {
        if (!m_listeners.Contains(listener))
        {
            m_listeners.Add(listener);
        }
    }

    public void Unsubscribe(IRunListener listener) => m_listeners.Remove(listener);

    public void OnRunStarted(IRun run) => Announce(l => l.OnRunStarted(run));

    public void OnRunPaused(IRun run, bool paused) => Announce(l => l.OnRunPaused(run, paused));

    public void OnRunStopping(IRun run) => Announce(l => l.OnRunStopping(run));

    public void OnRunDestroyed(IRun run)
    {
        if (ReferenceEquals(m_focused, run))
        {
            SetFocused(null);
        }

        Announce(l => l.OnRunDestroyed(run));

        for (int i = 0; i < m_runs.Count; i++)
        {
            if (ReferenceEquals(m_runs[i], run))
            {
                m_runs.RemoveAt(i);
                return;
            }
        }
    }

    /// Runs still here outlive the registry: they stop telling it anything.
    public void Dispose()
    {
        foreach (RunBase run in m_runs)
        {
            run.SetLifecycleListener(null);
        }

        m_runs.Clear();
    }

    /// To the listeners as they are now: one may unsubscribe while it is being told.
    private void Announce(Action<IRunListener> tell)
    {
        foreach (IRunListener listener in new List<IRunListener>(m_listeners))
        {
            tell(listener);
        }
    }
}
