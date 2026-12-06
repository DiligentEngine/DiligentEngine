using System;
using System.Collections.Generic;
using System.Threading;
using Diligent.Messaging;

namespace Diligent.Run;

/// IRun implemented once: the id, name, state machine, event bus and service table. A run derives
/// from it (the engine's ApplicationRun does).
///
/// The Beef's destructor called Dispose, so a run going out of scope stopped its session and ran
/// its services' stop hooks. C# has no destructor to lean on, so this is IDisposable and its owner
/// disposes it; everything Dispose does is the Beef's, in the Beef's order.
public class RunBase : IRun, IDisposable
{
    /// Never reused in the process.
    private static int s_lastRunId;

    private readonly EventBus m_events = new EventBus();
    private readonly RunMutations m_mutations = new RunMutations();

    /// In registration order.
    private readonly List<Entry> m_services = [];

    private readonly RunId m_id;
    private string m_name;
    private RunState m_state = RunState.Idle;

    /// Who hears this run's transitions (its manager); null for none. The caller keeps it.
    private IRunListener? m_listener;

    public RunBase(string name)
    {
        m_id = (RunId)Interlocked.Increment(ref s_lastRunId);
        m_name = name ?? string.Empty;
    }

    public RunId Id => m_id;

    public string Name => m_name;

    public RunState State => m_state;

    public EventBus Events => m_events;

    public RunMutations Mutations => m_mutations;

    public void SetName(string name) => m_name = name ?? string.Empty;

    /// Delivers the run bus's events with its mutations deferred, then flushes them: a handler's
    /// destroy waits until no handler runs.
    public void DrainEvents()
    {
        m_mutations.Enter();
        m_events.Drain();
        m_mutations.Leave();
        m_mutations.Flush();
    }

    /// The service of type <typeparamref name="T"/> this run holds, or null.
    public T? Get<T>()
        where T : class => FindService(typeof(T)) as T;

    public bool Has<T>()
        where T : class => FindService(typeof(T)) is not null;

    public object? FindService(Type type)
    {
        foreach (Entry entry in m_services)
        {
            if (entry.Type == type)
            {
                return entry.Object;
            }
        }

        return null;
    }

    /// Holds <paramref name="service"/> for the run's life, taking OWNERSHIP: the run disposes it
    /// if it is disposable, where the Beef deleted it. A type held already is replaced (an owned
    /// predecessor disposed).
    public T Add<T>(T service)
        where T : class => Insert(service, true, false);

    /// As Add, for this session only: removed (and disposed) at Stop.
    public T AddForSession<T>(T service)
        where T : class => Insert(service, true, true);

    /// Holds a service someone else owns, never disposed by the run.
    public T Register<T>(T service)
        where T : class => Insert(service, false, false);

    public void Remove<T>()
        where T : class => RemoveType(typeof(T));

    /// Remove for a type known only at run time (a plugin's service, removed as it unloads).
    public void RemoveService(Type type) => RemoveType(type);

    /// Steps every service that hears the run's frame (IRunService.OnRunUpdate), in order of
    /// registration.
    public void UpdateServices(float deltaTime)
    {
        // A service may add or remove another as it steps: walk by index, to the end as it is now.
        for (int i = 0; i < m_services.Count; i++)
        {
            m_services[i].Hooks?.OnRunUpdate(this, deltaTime);
        }
    }

    /// Who hears this run's transitions (its manager); null for none.
    public void SetLifecycleListener(IRunListener? listener) => m_listener = listener;

    /// A session starts (Idle to Running). Nothing when one is under way.
    public void Start()
    {
        if (m_state != RunState.Idle)
        {
            return;
        }

        m_state = RunState.Running;
        m_listener?.OnRunStarted(this);
    }

    /// The host's pause (Running and Paused); repeating the same value does nothing.
    public void SetPaused(bool paused)
    {
        bool now = m_state == RunState.Paused;
        if ((m_state != RunState.Running && m_state != RunState.Paused) || now == paused)
        {
            return;
        }

        m_state = paused ? RunState.Paused : RunState.Running;

        for (int i = m_services.Count - 1; i >= 0; i--)
        {
            m_services[i].Hooks?.OnRunPaused(this, paused);
        }

        m_listener?.OnRunPaused(this, paused);
    }

    /// The session ends: the services' stop hooks (reverse order), then the listener's, then the
    /// per-session services go. Back to Idle. Nothing when no session is under way.
    public void Stop()
    {
        if (m_state != RunState.Running && m_state != RunState.Paused)
        {
            return;
        }

        m_state = RunState.Stopping;

        for (int i = m_services.Count - 1; i >= 0; i--)
        {
            m_services[i].Hooks?.OnRunStopping(this);
        }

        m_listener?.OnRunStopping(this);

        // This session's services go, last added first.
        for (int i = m_services.Count - 1; i >= 0; i--)
        {
            if (m_services[i].Session)
            {
                Destroy(m_services[i]);
                m_services.RemoveAt(i);
            }
        }

        // What the session posted and nobody drained goes with it: delivered at the next session's
        // first drain, it would reach handlers about a game that is over. The subscribers stay;
        // each owner unsubscribes as it stops.
        m_events.DropPending();
        m_state = RunState.Idle;
    }

    /// Stops a session under way, disposes the owned services, announces the destruction.
    /// Idempotent.
    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    protected virtual void Dispose(bool disposing)
    {
        if (!disposing || m_state == RunState.Disposed)
        {
            return;
        }

        Stop();

        for (int i = m_services.Count - 1; i >= 0; i--)
        {
            Destroy(m_services[i]);
        }

        m_services.Clear();
        m_state = RunState.Disposed;

        IRunListener? listener = m_listener;
        if (listener is not null)
        {
            m_listener = null;
            listener.OnRunDestroyed(this);
        }
    }

    private T Insert<T>(T service, bool owned, bool session)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(service);

        // One per type: the new one replaces.
        RemoveType(typeof(T));

        m_services.Add(new Entry
        {
            Type = typeof(T),
            Object = service,
            Hooks = service as IRunService,
            Owned = owned,
            Session = session,
        });

        return service;
    }

    private void RemoveType(Type type)
    {
        for (int i = 0; i < m_services.Count; i++)
        {
            if (m_services[i].Type == type)
            {
                Destroy(m_services[i]);
                m_services.RemoveAt(i);
                return;
            }
        }
    }

    private static void Destroy(Entry entry)
    {
        if (entry.Owned && entry.Object is IDisposable disposable)
        {
            disposable.Dispose();
        }
    }

    private struct Entry
    {
        public Type Type;
        public object Object;
        public IRunService? Hooks;

        /// The run disposes it when it goes; false for a borrowed one.
        public bool Owned;

        /// Removed (and, owned, disposed) when the session ends.
        public bool Session;
    }
}
