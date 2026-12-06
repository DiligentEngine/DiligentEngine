using System;
using System.Collections.Generic;
using Diligent.Core.Serialization;
using Diligent.Run;

namespace Diligent.Runtime;

/// Owns the engine's subsystems, finds them by type, and drives their lifecycle and frame phases
/// in UpdateOrder.
///
/// Subsystems are keyed by the STABLE type id hashed from the qualified name, not by a runtime
/// type handle. A plugin in a separate library asking for a subsystem by type has its own copy of
/// that type's runtime identity, so handles diverge across a library boundary where a name hash
/// does not.
///
/// The Beef's destructor called Dispose; C# has none to lean on, so this is IDisposable and its
/// owner disposes it. Everything Dispose does is the Beef's, in the Beef's order.
public sealed class SubsystemManager : IDisposable
{
    private readonly Dictionary<ulong, Subsystem> m_byType = [];

    /// Non owning, kept in UpdateOrder.
    private readonly List<Subsystem> m_sorted = [];

    /// The subset this manager created and must dispose.
    private readonly List<Subsystem> m_owned = [];

    /// The application's services by exact type (RegisterService). The owner keeps each alive.
    private readonly Dictionary<Type, object> m_services = [];

    private bool m_running;
    private bool m_disposed;
    private float m_fixedStep = 1.0f / 60.0f;
    private uint m_maxFixedSteps = 4;
    private float m_timeScale = 1.0f;

    /// The live runs (SetRunManager); null is none.
    private IRunManager? m_runs;

    public bool IsRunning => m_running;

    public int SubsystemCount => m_sorted.Count;

    /// The live runs: whoever owns them (DefaultApplication) sets their manager here, so every
    /// subsystem, an engine one or a game plugin's, registered whenever, finds them through
    /// Manager.RunManager. Null: no game here (a tool, a test, the editor's outer runtime), so no
    /// runs.
    public void SetRunManager(IRunManager? runs) => m_runs = runs;

    public IRunManager? RunManager => m_runs;

    /// The application's services, by exact type: what its subsystems offer beyond themselves
    /// (the facades a script reaches, through its run host's lookup). A subsystem registers its
    /// own when it is registered and removes them when it leaves; a run's own services come first
    /// for that run's scripts. The owner keeps each alive while registered. One per type; a
    /// second replaces.
    public void RegisterService<T>(T service)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(service);
        m_services[typeof(T)] = service;
    }

    public void UnregisterService<T>()
        where T : class => m_services.Remove(typeof(T));

    public T? GetService<T>()
        where T : class => FindService(typeof(T)) as T;

    /// The application's service of exactly <paramref name="type"/>, or null.
    public object? FindService(Type type) =>
        m_services.TryGetValue(type, out object? found) ? found : null;

    /// Engine time scale: one is realtime, zero is paused, a half is slow motion.
    ///
    /// Clamped at zero rather than allowing a negative, which would run accumulators backwards
    /// and is never what a caller means by pausing.
    public float TimeScale
    {
        get => m_timeScale;
        set => m_timeScale = value < 0.0f ? 0.0f : value;
    }

    /// The most fixed steps a frame runs to catch up (the app's MaxFixedStepsPerFrame); the time
    /// past them is dropped.
    public uint MaxFixedSteps
    {
        get => m_maxFixedSteps;
        set => m_maxFixedSteps = value;
    }

    /// The application's configured fixed step. Plain configuration, not an execution lane:
    /// nothing here drives a fixed update, and a scene reads this to seed its own stepper.
    public float FixedTimeStep
    {
        get => m_fixedStep;
        set => m_fixedStep = value;
    }

    /// Creates and registers a subsystem, one per type. THIS MANAGER OWNS what it returns. A
    /// manager that is already running brings it up immediately.
    public T AddSubsystem<T>()
        where T : Subsystem, new()
    {
        T subsystem = new T();
        m_owned.Add(subsystem);
        RegisterInternal(TypeKey<T>(), subsystem);
        return subsystem;
    }

    /// Registers a subsystem the CALLER owns, which is how a plugin registers its own. The
    /// manager drives it and looks it up but never disposes it.
    public T RegisterSubsystem<T>(T subsystem)
        where T : Subsystem
    {
        ArgumentNullException.ThrowIfNull(subsystem);
        RegisterInternal(TypeKey<T>(), subsystem);
        return subsystem;
    }

    /// Removes the subsystem of this type, shutting it down first, and disposes it if this
    /// manager owns it. Does nothing when there is none.
    public void RemoveSubsystem<T>()
        where T : Subsystem => RemoveByKey(TypeKey<T>());

    public T? GetSubsystem<T>()
        where T : Subsystem =>
        m_byType.TryGetValue(TypeKey<T>(), out Subsystem? found) ? (T)found : null;

    public bool HasSubsystem<T>()
        where T : Subsystem => m_byType.ContainsKey(TypeKey<T>());

    /// Init then Ready, both in UpdateOrder, and the manager is running afterwards.
    ///
    /// Two passes rather than one: every subsystem exists and is initialised before any of them
    /// starts looking for its peers in Ready.
    public void Startup()
    {
        foreach (Subsystem subsystem in m_sorted)
        {
            subsystem.Init();
        }

        foreach (Subsystem subsystem in m_sorted)
        {
            subsystem.Ready();
        }

        m_running = true;
    }

    public void BeginFrame(float deltaTime)
    {
        foreach (Subsystem subsystem in m_sorted)
        {
            subsystem.BeginFrame(deltaTime);
        }
    }

    public void Update(float deltaTime)
    {
        foreach (Subsystem subsystem in m_sorted)
        {
            subsystem.Update(deltaTime);
        }
    }

    public void PostUpdate(float deltaTime)
    {
        foreach (Subsystem subsystem in m_sorted)
        {
            subsystem.PostUpdate(deltaTime);
        }
    }

    public void EndFrame()
    {
        foreach (Subsystem subsystem in m_sorted)
        {
            subsystem.EndFrame();
        }
    }

    /// The app goes to the background, in reverse UpdateOrder (as shutdown runs: what depends on
    /// others lets go first).
    public void EnterBackground()
    {
        for (int i = m_sorted.Count - 1; i >= 0; i--)
        {
            m_sorted[i].OnEnterBackground();
        }
    }

    /// And comes back, in UpdateOrder.
    public void EnterForeground()
    {
        foreach (Subsystem subsystem in m_sorted)
        {
            subsystem.OnEnterForeground();
        }
    }

    /// PrepareShutdown then Shutdown, both in REVERSE UpdateOrder, so a subsystem is torn down
    /// before whatever it was built on top of.
    public void Shutdown()
    {
        m_running = false;

        for (int i = m_sorted.Count - 1; i >= 0; i--)
        {
            m_sorted[i].PrepareShutdown();
        }

        for (int i = m_sorted.Count - 1; i >= 0; i--)
        {
            m_sorted[i].Shutdown();
        }
    }

    /// Shuts down if running and disposes everything this manager owns. Idempotent.
    public void Dispose()
    {
        if (m_disposed)
        {
            return;
        }

        m_disposed = true;

        if (m_running)
        {
            Shutdown();
        }

        // Unregistered as RemoveSubsystem does, in reverse UpdateOrder, so what a subsystem
        // installed outside itself on registration (its services, a sink it hooked) is taken out
        // before it is disposed, by the subsystem that installed it, while what it was built on
        // is still registered.
        for (int i = m_sorted.Count - 1; i >= 0; i--)
        {
            m_sorted[i].OnUnregister();
        }

        m_services.Clear();
        m_sorted.Clear();
        m_byType.Clear();

        foreach (Subsystem subsystem in m_owned)
        {
            if (subsystem is IDisposable disposable)
            {
                disposable.Dispose();
            }
        }

        m_owned.Clear();
    }

    private static ulong TypeKey<T>() => TypeId.Of(typeof(T).FullName ?? typeof(T).Name);

    private void RegisterInternal(ulong key, Subsystem subsystem)
    {
        m_byType[key] = subsystem;
        InsertSorted(subsystem);
        subsystem.OnRegister(this);

        // Added to a manager that is already running, so it joins mid flight rather than sitting
        // uninitialised until a Startup that has already happened.
        if (m_running)
        {
            subsystem.Init();
            subsystem.Ready();
        }
    }

    private void RemoveByKey(ulong key)
    {
        if (!m_byType.TryGetValue(key, out Subsystem? subsystem))
        {
            return;
        }

        if (m_running)
        {
            subsystem.PrepareShutdown();
        }

        subsystem.Shutdown();
        subsystem.OnUnregister();
        _ = m_sorted.Remove(subsystem);
        _ = m_byType.Remove(key);

        if (m_owned.Remove(subsystem) && subsystem is IDisposable disposable)
        {
            disposable.Dispose();
        }
    }

    /// Insertion sort, ascending by UpdateOrder and STABLE, so two subsystems sharing an order
    /// keep the sequence they were registered in rather than depending on the sort.
    private void InsertSorted(Subsystem subsystem)
    {
        m_sorted.Add(subsystem);

        int i = m_sorted.Count - 1;
        while (i > 0 && m_sorted[i - 1].UpdateOrder > subsystem.UpdateOrder)
        {
            (m_sorted[i - 1], m_sorted[i]) = (m_sorted[i], m_sorted[i - 1]);
            i--;
        }
    }
}
