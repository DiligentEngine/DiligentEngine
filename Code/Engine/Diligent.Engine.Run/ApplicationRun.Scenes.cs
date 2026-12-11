using System;
using Diligent.Content;
using Diligent.Resource;
using Diligent.Scenes;
using Diligent.Scenes.Resource;

namespace Diligent.Engine.Run;

// The run's scenes: made in its own group, loaded synchronously or asynchronously, and the tracked
// loads a game polls by ticket.

public sealed partial class ApplicationRun
{
    /// Creates a scene in this instance's group: it belongs to this run, so its behaviours run on
    /// this run's host, one gameplay context per run.
    ///
    /// `activate` false leaves it out of the ticking and drawing sets, which is what an async load
    /// wants: a scene being streamed must not be seen until it is whole.
    public Scene CreateScene(string name, bool activate = true) =>
        m_sceneManager.CreateScene(name, activate);

    /// Destroys a scene in this instance's group.
    ///
    /// Any tracked load whose pending target IS this scene is dropped FIRST: the handle holds a
    /// borrowed scene, and pumping could otherwise activate one that had just been freed. A dropped
    /// ticket then reads terminal safe through the unknown ticket fallback.
    public void DestroyScene(Scene? scene)
    {
        for (int i = m_loads.Count - 1; i >= 0; i--)
        {
            if (ReferenceEquals(m_loads[i].Handle.Scene, scene))
            {
                m_loads.RemoveAt(i);
            }
        }

        // If this IS the replicated scene, the endpoint is unwired before it goes, so a later
        // connect never finds a dead scene and the live one stops replicating it.
        if (ReferenceEquals(scene, m_scene))
        {
            SetScene(null);
        }

        m_sceneManager.DestroyScene(scene);
    }

    /// Tears down ALL of this instance's scenes for a stop that KEEPS the instance, which is what
    /// an editor does between plays.
    ///
    /// Every load in flight is dropped first, for the reason above, then the current scene is
    /// cleared and the group destroyed.
    public void ClearScenes()
    {
        m_loads.Clear();
        SetScene(null);
        m_sceneManager.Clear();

        // The group's time scale is RUN scoped, and the group survives a stop, so a game paused at
        // the stop must not leave the next play frozen.
        m_sceneManager.TimeScale = 1.0f;
    }

    /// Loads a cooked scene into this group and resolves its resources SYNCHRONOUSLY.
    ///
    /// The scene comes back active and fully resolved but NOT started: what happens to it next is
    /// the app's policy. Null if the load itself failed. The prefabs it places come from
    /// `resources`, each read once however many times it is placed.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "A scene's resolve and its prefabs walk components by reflection; see open question 6.")]
    public Scene? LoadScene(Instance sceneInstance, ResourceManager resources)
    {
        ArgumentNullException.ThrowIfNull(sceneInstance);

        Scene? scene = CreateScene(sceneInstance.Name);
        if ((scene == null) || SceneStorage.LoadScene(sceneInstance, scene).IsError)
        {
            if (scene != null)
            {
                DestroyScene(scene);
            }

            return null;
        }

        SceneResolve.ResolveSceneResources(scene, resources);

        if (scene.PendingPrefabInstanceCount > 0)
        {
            ScenePrefabs.ResolveScenePrefabs(scene, resources);

            // And bind what the prefabs brought with them.
            SceneResolve.ResolveSceneResources(scene, resources);
        }

        return scene;
    }

    /// Loads a cooked scene INACTIVE and puts its resource binds on the workers.
    ///
    /// The handle is polled for progress, which is what a loading screen reads, and the scene is
    /// activated once it completes. It never ticks or draws while it loads. The prefabs it places
    /// bind at once, as a spawn's do, since placing one needs its payload now.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "A scene's resolve and its prefabs walk components by reflection; see open question 6.")]
    public SceneLoadHandle LoadSceneAsync(Instance sceneInstance, ResourceManager resources)
    {
        ArgumentNullException.ThrowIfNull(sceneInstance);
        ArgumentNullException.ThrowIfNull(resources);

        SceneLoadHandle handle = new SceneLoadHandle { Resources = resources };

        Scene? scene = CreateScene(sceneInstance.Name, false);
        if ((scene == null) || SceneStorage.LoadScene(sceneInstance, scene).IsError)
        {
            if (scene != null)
            {
                DestroyScene(scene);
            }

            handle.Failed = true;
            return handle;
        }

        {
            // Under the scope the scene's references bind through the async path, so the whole set
            // decodes on workers rather than one blocking build after another.
            using AsyncBindScope binds = new AsyncBindScope(resources);
            SceneResolve.ResolveSceneResources(scene, resources);
        }

        if (scene.PendingPrefabInstanceCount > 0)
        {
            // The spawn itself binds nothing, so it runs outside the scope and what it brought
            // binds inside a second one.
            ScenePrefabs.ResolveScenePrefabs(scene, resources);

            using AsyncBindScope binds = new AsyncBindScope(resources);
            SceneResolve.ResolveSceneResources(scene, resources);
        }

        handle.Scene = scene;

        // Snapshotted AFTER every bind has been issued, or the denominator would be a number the
        // load had already passed.
        handle.Total = resources.PendingCount;
        return handle;
    }

    /// Activates a COMPLETED load: into the ticking and drawing sets.
    ///
    /// Null when the handle failed or has not finished. The caller then runs the same policy the
    /// synchronous path gets.
    public Scene? ActivateLoadedScene(ref SceneLoadHandle handle)
    {
        if (handle.Failed || (handle.Scene == null) || !handle.IsComplete)
        {
            return null;
        }

        m_sceneManager.ActivateScene(handle.Scene);
        return handle.Scene;
    }

    /// What the APP does to a scene once one of its tracked loads completes.
    public void SetSceneActivationPolicy(Action<Scene>? policy) => m_activationPolicy = policy;

    /// What the APP does to turn a scene id into a load on this instance: the content database
    /// lookup and the prefab resolver are its.
    public void SetSceneLoader(Func<Guid, SceneLoadHandle>? loader) => m_sceneLoader = loader;

    /// Where a request to exit goes: the host's loop, or the editor's Game tab session.
    public void SetExitRequest(Action<int>? request) => m_exitRequest = request;

    /// The app's profiler overlay, behind SetProfilerOverlay and ProfilerAvailable. Either may be
    /// null, and unwired nothing shows and the profiler reads unavailable.
    public void SetProfilerOverlay(Action<bool>? request, Func<bool>? available)
    {
        m_profilerOverlay = request;
        m_profilerAvailable = available;
    }

    /// Registers a load in flight under a fresh ticket.
    ///
    /// The ticket is one based, so nought is never issued and doubles as "did not start".
    public int TrackLoad(SceneLoadHandle handle)
    {
        m_nextTicket++;
        m_loads.Add(new TrackedLoad { Ticket = m_nextTicket, Handle = handle });
        return m_nextTicket;
    }

    /// Drives the tracked loads: any whose resources finished is activated, paired in, and handed
    /// to the app's policy, EXACTLY ONCE. Cheap with nothing in flight.
    public void PumpLoads()
    {
        // An index walk rather than a range one: a successful activation retires its entry in
        // place, so the list shrinks under the loop. A failed or still streaming entry stays and
        // the walk steps past it.
        int i = 0;
        while (i < m_loads.Count)
        {
            TrackedLoad load = m_loads[i];
            if (load.Handle.Failed || !load.Handle.IsComplete)
            {
                i++;
                continue;
            }

            Scene? activated = ActivateLoadedScene(ref load.Handle);
            if (activated == null)
            {
                // Complete but unactivatable, which nothing produces today: terminal.
                load.Handle.Failed = true;
                m_loads[i] = load;
                i++;
                continue;
            }

            // The instance's own bookkeeping first, then the app's policy.
            Scene? previous = m_scene;
            SetScene(activated);
            m_sceneManager.CurrentScene = activated;
            m_activationPolicy?.Invoke(activated);

            // A level load REPLACES the level it lands over. Left alone, the old one kept ticking
            // unseen beside the new: its player still read the input, its falls still reached the
            // run bus, and every restart stacked one more.
            if ((previous != null) && !ReferenceEquals(previous, activated))
            {
                DestroyScene(previous);
            }

            // Retired: the ticket now reads terminal safe through the fallback.
            m_loads.RemoveAt(i);
        }
    }

    /// An unknown or expired ticket reads complete rather than pending, so a caller polling one in
    /// a loop can never hang on it.
    public float LoadProgress(int ticket)
    {
        foreach (TrackedLoad load in m_loads)
        {
            if (load.Ticket == ticket)
            {
                return load.Handle.Progress;
            }
        }

        return 1.0f;
    }

    /// True once terminal, whether the load landed or failed. A retained entry is terminal only
    /// when it FAILED, every successful one having been retired.
    public bool LoadComplete(int ticket)
    {
        foreach (TrackedLoad load in m_loads)
        {
            if (load.Ticket == ticket)
            {
                return load.Handle.Failed;
            }
        }

        return true;
    }

    public bool LoadFailed(int ticket)
    {
        foreach (TrackedLoad load in m_loads)
        {
            if (load.Ticket == ticket)
            {
                return load.Handle.Failed;
            }
        }

        return false;
    }

    /// Starts a level load by id: the ticket to poll, or nought when the load could not start, a
    /// wrong id or no loader. The scene activates through the app's policy once its resources land,
    /// on the pump, and replaces the current one then.
    public int LoadSceneAsync(Guid sceneId)
    {
        if ((m_sceneLoader == null) || (sceneId == Guid.Empty))
        {
            return 0;
        }

        SceneLoadHandle handle = m_sceneLoader(sceneId);
        if (handle.Failed || (handle.Scene == null))
        {
            return 0;
        }

        return TrackLoad(handle);
    }

    /// Loads a level now, its resources bound before the call returns; it becomes the level at the
    /// next frame's top, where PumpLoads adopts it as it does an async load (the app's policy
    /// applied, the current one destroyed). Adopted where it was asked (a level's fixed step, an
    /// event handler), it grew the scene list being ticked, started the new scene there and
    /// destroyed the level the caller was running in. False when it could not, and the current one
    /// stays.
    public bool LoadScene(Guid sceneId)
    {
        int ticket = LoadSceneAsync(sceneId);
        if (ticket == 0)
        {
            return false;
        }

        // The load's resources bind on workers; pumping them out here makes the call the
        // synchronous convenience it claims to be.
        foreach (TrackedLoad load in m_loads)
        {
            if (load.Ticket != ticket)
            {
                continue;
            }

            SceneLoadHandle handle = load.Handle;
            while (!handle.IsComplete)
            {
                handle.Resources!.Pump(0.010);
            }
        }

        return !LoadFailed(ticket);
    }

    /// LoadSceneAsync for the scene a field names (a level's exit): its ticket, or nought.
    public int LoadSceneAsync(SceneRef scene) => LoadSceneAsync(scene.Id);

    /// LoadScene for the scene a field names: false, the current one kept, when it names none or
    /// the load fails.
    public bool LoadScene(SceneRef scene) => LoadScene(scene.Id);

    /// Ends the run with an exit code: the standalone host stops its loop, an editor stops the Game
    /// tab's session. Nothing wired is a no-op.
    public void RequestExit(int code = 0) => m_exitRequest?.Invoke(code);

    /// Shows or hides the app's profiler overlay (frame times, the longest scopes and GPU passes,
    /// the counters), for a game's debug menu. The app decides what that means; in a shipping build
    /// nothing shows. Bound in every build, so a game compiles the same in the shipped build;
    /// unwired, a no-op.
    public void SetProfilerOverlay(bool shown) => m_profilerOverlay?.Invoke(shown);

    /// Whether SetProfilerOverlay can show anything here: false in a shipping build and where the
    /// app has no overlay, so a debug menu can hide its entry; false unwired.
    public bool ProfilerAvailable() => (m_profilerAvailable != null) && m_profilerAvailable();
}
