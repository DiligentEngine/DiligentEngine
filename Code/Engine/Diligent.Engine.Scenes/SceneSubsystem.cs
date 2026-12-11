using System;
using Diligent.Runtime;
using Diligent.Scenes;

namespace Diligent.Engine.Scenes;

/// The application level scene driver: it owns the registry and ticks every manager in it.
///
/// It owns NO scenes. There is no implicit default group: every owner of scenes, a game instance
/// or an editor page, creates its OWN manager and registers it here. The lifecycle and the tick
/// live in SceneManager; this only fans the subsystem manager's time scale and fixed step down to
/// them, which is what keeps Scenes free of Runtime.
///
/// Assembly is declarative. Each registered manager gets an installer that builds new scenes from
/// the registry's composition, the single source of truth, and the observer stages are the only
/// injection path for cross subsystem per scene state.
///
/// A headless consumer that never ticks on this lane builds its scene from the full composition
/// directly rather than going through here.
public sealed class SceneSubsystem : Subsystem
{
    private readonly SceneRegistry m_scenes = new SceneRegistry();

    /// ONE pair serves every manager: the bodies close over this subsystem and nothing per
    /// manager. A manager borrows what it is given, and a closure is the collector's, so the
    /// Beef's four owned delegate fields are four closures here.
    private readonly Action<Scene> m_installer;

    private readonly Action<Scene> m_uninstaller;

    /// The host's live install hook, carried down to the contribution registry while registered.
    private Action<Scene>? m_liveInstallHook;

    /// Built in BeginFrame and reused by Update, so both lanes see one chain per frame.
    ///
    /// `new`, never `default`: FrameTime sets its scales and its fixed step in a constructor, and
    /// a default struct runs no field initialiser, so a defaulted one would freeze every scene at
    /// a zero scale with no step.
    private FrameTime m_frameTime = new FrameTime();

    public SceneSubsystem()
    {
        // Composing fires BEFORE assembly and SystemsReady after every module installed.
        //
        // NO composition set is a scene with no modules, not a fault: the registry starts null
        // and says so by guarding its own RegisterReflection the same way. An empty composition
        // installs nothing either.
        m_installer = scene =>
        {
            m_scenes.Notify(SceneLifecycleStage.Composing, scene);
            m_scenes.Composition?.Instantiate(scene);
            m_scenes.Notify(SceneLifecycleStage.SystemsReady, scene);
        };

        m_uninstaller = scene => m_scenes.Notify(SceneLifecycleStage.Destroying, scene);
    }

    /// Scenes tick early, before anything that reads them draws.
    public override int UpdateOrder => -500;

    /// The declarative assignment every registered manager assembles a new scene from.
    ///
    /// A manager registered BEFORE this reads the LIVE composition when it creates a scene, so
    /// the order of the two calls does not matter. Scenes created earlier are NOT rebuilt.
    public SceneComposition? Composition => m_scenes.Composition;

    /// The registry behind this subsystem, for an owner or a tool that needs the composition or
    /// the observer state.
    public SceneRegistry Registry => m_scenes;

    /// What runs after a contribution installs into a scene that ALREADY exists: in the engine,
    /// resolving the records preserved for that manager.
    ///
    /// THE HOST SUPPLIES IT, where the Beef wired SceneResolve.ResolveAllUnresolvedRecords in
    /// here itself. That resolve remaps a prefab override's entity references by reflection and
    /// so carries [RequiresUnreferencedCode], which cannot be propagated onto OnRegister because
    /// OnRegister is an override; and this tree holds every library the NativeAOT player can
    /// reach to the trim analyzer (Code/Directory.Build.props). So the reflecting call belongs to
    /// the composition root, which is outside that set, and this subsystem only carries it down.
    /// A host that leaves it null gets no record resolution for a contribution installed into a
    /// live scene. The user's call, 2026-12-11; PORT_STATUS records it.
    ///
    /// Set it before or after registering: either order works, as with the composition.
    public Action<Scene>? LiveInstallHook
    {
        get => m_liveInstallHook;

        set
        {
            m_liveInstallHook = value;
            if (Manager != null)
            {
                SceneModuleContributions.Global.SetLiveInstallHook(value);
            }
        }
    }

    /// While registered, this is where a contribution reaches scenes that ALREADY exist: a
    /// manager a plugin adds after the fact is installed into every live scene, and the records
    /// preserved for it resolve into it there, through the hook the host supplied.
    public override void OnRegister(SubsystemManager manager)
    {
        base.OnRegister(manager);

        SceneModuleContributions.Global.SetLiveSceneSink(visit => m_scenes.ForEachScene(visit));
        SceneModuleContributions.Global.SetLiveInstallHook(m_liveInstallHook);
    }

    public override void OnUnregister()
    {
        SceneModuleContributions.Global.SetLiveSceneSink(null);
        SceneModuleContributions.Global.SetLiveInstallHook(null);
        base.OnUnregister();
    }

    // ---- observers -------------------------------------------------------------------------

    public void RegisterObserver(ISceneObserver observer, SceneLifecycleStage stage) =>
        m_scenes.AddObserver(observer, stage);

    public void UnregisterObserver(ISceneObserver observer) => m_scenes.RemoveObserver(observer);

    // ---- composition -----------------------------------------------------------------------

    public void SetComposition(SceneComposition? composition) => m_scenes.SetComposition(composition);

    // ---- managers --------------------------------------------------------------------------

    /// Registers a BORROWED manager so it ticks on this lane, and wires its install hooks.
    ///
    /// The subsystem never learns who owns the manager, which is what keeps the dependency
    /// pointing down. The owner unregisters before destroying it.
    public void RegisterManager(SceneManager? manager)
    {
        if (manager == null)
        {
            return;
        }

        m_scenes.RegisterManager(manager);
        manager.SetSceneInstaller(m_installer);
        manager.SetSceneUninstaller(m_uninstaller);
    }

    /// Takes the hooks back off the manager as well: they belong to this subsystem, and an
    /// unregistered manager must not be left holding a pointer into it.
    public void UnregisterManager(SceneManager? manager)
    {
        if (manager != null)
        {
            manager.ClearSceneInstaller();
            manager.ClearSceneUninstaller();
            m_scenes.UnregisterManager(manager);
        }
    }

    /// Every registered manager. For a sweep that has to reach all of them.
    public void ForEachManager(Action<SceneManager> fn) => m_scenes.ForEachManager(fn);

    /// Every live scene across every manager. A READ ONLY sweep, not ownership: a prefab rebuild
    /// after a template save, an export scan. Each owner still owns its own scenes.
    public void ForEachScene(Action<Scene> fn) => m_scenes.ForEachScene(fn);

    // ---- frame -----------------------------------------------------------------------------

    /// Fixed stepping is PER SCENE, and it runs here so anything fixed rate is fresh before any
    /// subsystem's Update reads it.
    ///
    /// THE bridge between the subsystem manager's plain floats and the scene's FrameTime: Runtime
    /// never sees a FrameTime, this builds one and hands it down.
    public override void BeginFrame(float deltaTime)
    {
        m_frameTime = new FrameTime(
            deltaTime,
            (Manager != null) ? Manager.TimeScale : 1.0f,
            1.0f,
            1.0f,
            (Manager != null) ? Manager.FixedTimeStep : 0.0f,
            (Manager != null) ? Manager.MaxFixedSteps : 4);
        m_scenes.BeginFrame(m_frameTime);
    }

    /// The delta is ignored: the FrameTime captured in BeginFrame supersedes it, so both lanes
    /// run off one chain.
    public override void Update(float deltaTime) => m_scenes.Update(m_frameTime);
}
