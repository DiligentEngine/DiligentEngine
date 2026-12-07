using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Run;

namespace Diligent.Scenes;

/// A GROUP of scenes, as a first class object.
///
/// It owns its scenes, a current scene and the group's time scale; it ticks its own variable and
/// fixed lanes; and it assembles and tears down each scene through hooks a driver wires. It stays
/// composition agnostic and runtime agnostic itself.
///
/// That agnosticism is the point. An application run, up in the runtime layer, OWNS a scene
/// manager, so the dependency points DOWN and the scene library never learns about the runtime. A
/// manager reads only its own group's configuration and never reaches up to its owner; the
/// context's time scale and fixed step are handed IN.
///
/// DISPOSE IT (decision 14). The Beef cancelled its queued scene destroys in a destructor; the
/// manager also OWNS its scenes, which are themselves disposable now, so the teardown has real
/// work to do and a finalizer may not touch another managed object to do it.
public sealed class SceneManager : IDisposable
{
    private readonly List<Scene> m_scenes = [];

    /// Non owning.
    private readonly List<Scene> m_active = [];
    private readonly List<Scene> m_pendingRemove = [];

    /// Assembles a scene's systems. Set by the driver; the caller owns whatever the delegate
    /// closes over.
    private Action<Scene>? m_installer;

    /// The teardown notification, run on destroy and on clear.
    private Action<Scene>? m_uninstaller;

    /// BORROWED: the run every created scene belongs to.
    private IRun? m_sceneRun;

    /// The group term of the chain.
    private float m_timeScale = 1.0f;

    private bool m_updating;

    /// Scene destroys waiting in the run's mutations.
    private int m_runDestroysQueued;

    private bool m_disposed;

    /// The GROUP term of host by context by GROUP by scene.
    ///
    /// Clamped at zero like every other term: a negative delta would run time backwards, which
    /// nothing downstream is written to survive.
    public float TimeScale
    {
        get => m_timeScale;
        set => m_timeScale = System.Math.Max(value, 0.0f);
    }

    /// The group's current scene: what a transition repoints and what a spawn targets. The first
    /// scene created becomes current.
    public Scene? CurrentScene { get; set; }

    public ReadOnlySpan<Scene> ActiveScenes => CollectionsMarshal.AsSpan(m_active);

    public int SceneCount => m_scenes.Count;

    public void Dispose()
    {
        if (m_disposed)
        {
            return;
        }

        m_disposed = true;

        // A scene destroy it queued goes with it. Only then is the run asked: a manager may
        // outlive the run it was given, and has nothing queued on it by then.
        if ((m_runDestroysQueued > 0) && (m_sceneRun != null))
        {
            m_sceneRun.Mutations.Cancel(this);
        }

        Clear();
    }

    /// Sets the assembler. While one is set it is the ONLY assembly path: there is no fallback
    /// that quietly builds something else.
    public void SetSceneInstaller(Action<Scene>? installer) => m_installer = installer;

    public void ClearSceneInstaller() => m_installer = null;

    public void SetSceneUninstaller(Action<Scene>? uninstaller) => m_uninstaller = uninstaller;

    public void ClearSceneUninstaller() => m_uninstaller = null;

    /// The run every scene created here belongs to (Scene.SetRun), set by the owning run: its bus
    /// is the scenes' bus. Applied BEFORE assembly, so a system binding at creation sees it. Null
    /// leaves scenes outside every run, with no bus.
    public void SetSceneRun(IRun? run)
    {
        if ((m_runDestroysQueued > 0) && (m_sceneRun != null) && !ReferenceEquals(m_sceneRun, run))
        {
            m_sceneRun.Mutations.Cancel(this);
            m_runDestroysQueued = 0;
        }

        m_sceneRun = run;
    }

    // ---- scene lifecycle ----

    /// Creates a scene.
    ///
    /// activate false leaves it OWNED but inactive: not ticked, not rendered, not a spawn target.
    /// An asynchronous level load creates it that way and activates it only once its resources
    /// have finalised, so a half resolved scene never ticks. Assembly happens either way, so an
    /// inactive scene can be populated before it goes live.
    public Scene CreateScene(string name = "Scene", bool activate = true)
    {
        Scene scene = new Scene(name);
        m_scenes.Add(scene);

        if (activate)
        {
            m_active.Add(scene);
            CurrentScene ??= scene;
        }

        // The run before assembly, so a system binding at OnSceneCreate sees its run and the bus
        // its emits land on (the run's).
        scene.SetRun(m_sceneRun);

        m_installer?.Invoke(scene);
        return scene;
    }

    /// Adds an owned but inactive scene to the active set. A no op when it is already active, or
    /// not this manager's.
    public void ActivateScene(Scene? scene)
    {
        if ((scene == null) || !Owns(scene) || IsActive(scene))
        {
            return;
        }

        m_active.Add(scene);
        CurrentScene ??= scene;
    }

    /// Stops ticking and rendering a scene WITHOUT destroying it.
    public void DeactivateScene(Scene scene)
    {
        if (ReferenceEquals(CurrentScene, scene))
        {
            CurrentScene = null;
        }

        _ = m_active.Remove(scene);
    }

    public bool IsActive(Scene scene) => m_active.Contains(scene);

    /// Destroys a scene, DEFERRED to the end of the tick (either lane) when called during one, and
    /// to the run's flush while the run defers (a script asked from a handler or the fixed step:
    /// the scene may be the one it runs in). Asked twice, it is destroyed once.
    public void DestroyScene(Scene? scene)
    {
        if (scene == null)
        {
            return;
        }

        if (m_updating)
        {
            m_pendingRemove.Add(scene);
            return;
        }

        if ((m_sceneRun != null) && m_sceneRun.Mutations.IsDeferring)
        {
            m_runDestroysQueued++;
            m_sceneRun.Mutations.Enqueue(this, () =>
            {
                m_runDestroysQueued--;

                // Destroyed meanwhile: nothing.
                if (Owns(scene))
                {
                    DestroyImmediate(scene);
                }
            });
            return;
        }

        DestroyImmediate(scene);
    }

    /// The first ACTIVE scene with this name, or null.
    public Scene? GetScene(string name)
    {
        foreach (Scene scene in m_active)
        {
            if (string.Equals(scene.Name, name, StringComparison.Ordinal))
            {
                return scene;
            }
        }

        return null;
    }

    /// Every scene, active or not.
    public void ForEachScene(Action<Scene> fn)
    {
        ArgumentNullException.ThrowIfNull(fn);

        foreach (Scene scene in m_scenes)
        {
            fn(scene);
        }
    }

    // ---- ticking ----

    /// The fixed lane: seed each active scene's step from the lane's configuration, then advance
    /// its fixed time on the FULL chain.
    ///
    /// time carries host by context, built by the driver; this manager contributes the group term
    /// and each scene its own. THE one place the chain is composed, which is why the terms cannot
    /// drift apart.
    public void BeginFrame(FrameTime time)
    {
        // Scripts run in the fixed step: what they destroy waits for the end of the lane, and what
        // they ask of the run for its flush.
        IRun? run = m_sceneRun;
        run?.Mutations.Enter();
        m_updating = true;
        foreach (Scene scene in m_active)
        {
            if ((time.FixedStep > 0.0f)
                && ((scene.FixedTimeStep != time.FixedStep)
                    || (scene.MaxFixedSteps != time.MaxFixedSteps)))
            {
                scene.SetFixedTiming(time.FixedStep, time.MaxFixedSteps);
            }

            _ = scene.AdvanceTime(time.ContextDelta * m_timeScale * scene.TimeScale);
        }

        m_updating = false;
        ProcessPendingRemoves();
        if (run != null)
        {
            run.Mutations.Leave();
            run.Mutations.Flush();
        }
    }

    /// The variable lane: the same chain, composed the same one place.
    public void Update(FrameTime time)
    {
        IRun? run = m_sceneRun;
        run?.Mutations.Enter();
        m_updating = true;
        foreach (Scene scene in m_active)
        {
            scene.Update(time.ContextDelta * m_timeScale * scene.TimeScale);
        }

        m_updating = false;

        ProcessPendingRemoves();
        if (run != null)
        {
            run.Mutations.Leave();
            run.Mutations.Flush();
        }
    }

    /// Destroys every scene in the group, notifying for each: the group's teardown.
    public void Clear()
    {
        // Running scenes stop first, as one destroyed alone does.
        for (int i = m_scenes.Count - 1; i >= 0; i--)
        {
            m_scenes[i].Stop();
        }

        for (int i = m_scenes.Count - 1; i >= 0; i--)
        {
            NotifyDestroyed(m_scenes[i]);
        }

        m_active.Clear();
        m_pendingRemove.Clear();
        CurrentScene = null;
        foreach (Scene scene in m_scenes)
        {
            scene.Dispose();
        }

        m_scenes.Clear();
    }

    // ---- internals ----

    private void NotifyDestroyed(Scene scene) => m_uninstaller?.Invoke(scene);

    private void DestroyImmediate(Scene scene)
    {
        // A running scene stops before it goes: its systems' stop hooks are what unhook them from
        // whatever outlives the scene (a script system's handlers on a run's event bus, a Level's
        // onStop). A run loading the scene it is already in destroyed it unstopped, and the next
        // event drained into the freed system. A no-op for a scene that is not running.
        scene.Stop();
        NotifyDestroyed(scene);
        if (ReferenceEquals(CurrentScene, scene))
        {
            CurrentScene = null;
        }

        _ = m_active.Remove(scene);

        if (m_scenes.Remove(scene))
        {
            scene.Dispose();
        }
    }

    private bool Owns(Scene scene) => m_scenes.Contains(scene);

    private void ProcessPendingRemoves()
    {
        if (m_pendingRemove.Count == 0)
        {
            return;
        }

        // A snapshot: a destroy's stop hooks may ask again.
        Scene[] batch = [.. m_pendingRemove];
        m_pendingRemove.Clear();
        foreach (Scene scene in batch)
        {
            // Asked twice: destroyed once.
            if (Owns(scene))
            {
                DestroyImmediate(scene);
            }
        }
    }
}

/// The pure scene state: the composition, the observers, the registered managers, and the sweeps
/// across all of them.
///
/// No subsystem, no context, nothing from the runtime layer. A thin driver owns one of these and
/// fans its frame lanes over it, which is what makes the whole arrangement testable with nothing
/// but scenes.
public sealed class SceneRegistry
{
    /// BORROWED: a page or an instance owns its manager.
    private readonly List<SceneManager> m_managers = [];

    /// Sorted by Order within a stage.
    private readonly List<SceneObserverEntry> m_observers = [];

    /// The composition this registry builds scenes from.
    ///
    /// The Beef OWNED it and deleted the one it replaced. A composition is an ordinary object
    /// here, so setting another simply drops the reference to the old one.
    public SceneComposition? Composition { get; private set; }

    public int ObserverCount => m_observers.Count;

    public int ManagerCount => m_managers.Count;

    public void SetComposition(SceneComposition? composition) => Composition = composition;

    public void RegisterReflection() => Composition?.RegisterReflection();

    // ---- observers ----

    /// Registers observer for one stage. IDEMPOTENT per observer and stage: registering the same
    /// pair twice does not deliver twice.
    public void AddObserver(ISceneObserver? observer, SceneLifecycleStage stage)
    {
        if (observer == null)
        {
            return;
        }

        foreach (SceneObserverEntry entry in m_observers)
        {
            if (ReferenceEquals(entry.Observer, observer) && (entry.Stage == stage))
            {
                return;
            }
        }

        m_observers.Add(new SceneObserverEntry(observer, stage));

        // Stable insertion sort by Order, lower first, so peers in a stage run in the order they
        // declared rather than the order they happened to register.
        int i = m_observers.Count - 1;
        while ((i > 0) && (m_observers[i - 1].Observer.Order > observer.Order))
        {
            (m_observers[i - 1], m_observers[i]) = (m_observers[i], m_observers[i - 1]);
            i--;
        }
    }

    /// Removes EVERY registration for observer, across all stages.
    public void RemoveObserver(ISceneObserver observer)
    {
        for (int i = m_observers.Count - 1; i >= 0; i--)
        {
            if (ReferenceEquals(m_observers[i].Observer, observer))
            {
                m_observers.RemoveAt(i);
            }
        }
    }

    /// Fires stage to every observer registered for it, in Order.
    public void Notify(SceneLifecycleStage stage, Scene scene)
    {
        foreach (SceneObserverEntry entry in m_observers)
        {
            if (entry.Stage != stage)
            {
                continue;
            }

            switch (stage)
            {
                case SceneLifecycleStage.Composing:
                    entry.Observer.OnComposing(scene);
                    break;
                case SceneLifecycleStage.SystemsReady:
                    entry.Observer.OnSystemsReady(scene);
                    break;
                case SceneLifecycleStage.Destroying:
                    entry.Observer.OnDestroying(scene);
                    break;
                default:
                    break;
            }
        }
    }

    // ---- managers ----

    public void RegisterManager(SceneManager? manager)
    {
        if ((manager == null) || m_managers.Contains(manager))
        {
            return;
        }

        m_managers.Add(manager);
    }

    public void UnregisterManager(SceneManager manager) => m_managers.Remove(manager);

    public void ForEachManager(Action<SceneManager> fn)
    {
        ArgumentNullException.ThrowIfNull(fn);

        foreach (SceneManager manager in m_managers)
        {
            fn(manager);
        }
    }

    /// A sweep across every live scene in every manager, for a prefab rebuild or an export.
    public void ForEachScene(Action<Scene> fn)
    {
        foreach (SceneManager manager in m_managers)
        {
            manager.ForEachScene(fn);
        }
    }

    // ---- the lane drive ----

    /// The bridge builds ONE FrameTime; each manager folds in its group term and each scene its
    /// own.
    public void BeginFrame(FrameTime time)
    {
        foreach (SceneManager manager in m_managers)
        {
            manager.BeginFrame(time);
        }
    }

    public void Update(FrameTime time)
    {
        foreach (SceneManager manager in m_managers)
        {
            manager.Update(time);
        }
    }
}
