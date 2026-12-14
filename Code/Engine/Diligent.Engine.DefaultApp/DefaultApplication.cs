using System;
using System.Collections.Generic;
using Diligent.Behavior.Resource;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Logging;
using Diligent.Engine.Animation;
using Diligent.Engine.Behavior;
using Diligent.Engine.Composition;
using Diligent.Engine.GUI;
using Diligent.Engine.Input;
using Diligent.Engine.Net;
using Diligent.Engine.Render;
using Diligent.Engine.Run;
using Diligent.Engine.Scenes;
using Diligent.Graphics;
using Diligent.Imaging;
using Diligent.Input;
using Diligent.Net.Manager;
using Diligent.Net.Replication;
using Diligent.Profiling;
using Diligent.Profiling.Capture;
using Diligent.Resource;
using Diligent.Render;
using Diligent.RHI;
using Diligent.RHI.Capture;
using Diligent.Run;
using Diligent.Runtime;
using Diligent.Runtime.Client;
using Diligent.Scenes;
using Diligent.Scenes.Resource;
using Diligent.Shell;
using Diligent.VFS;


using Math = Diligent.Core.Math;

namespace Diligent.Engine.DefaultApp;

/// An opinionated application base that registers the standard engine subsystems.
///
/// A game wanting the batteries included engine derives from this and adds its own in Configure,
/// calling the base first; a game wanting only its own implements the application interface
/// directly and links none of this.
///
/// It lives in its OWN library precisely so the base client never pulls the engine subsystems in,
/// and it registers ALL of them, so subsystem registration has one home rather than one per entry
/// point.
///
/// It also owns the RUN BEHAVIOUR lifecycle: each run's host wiring, the scene loader a game's
/// level flow goes through, and the behaviour tick. THE SCRIPT LIFECYCLE IT OWNED IS GONE: the
/// Beef populated the runtime script surface here, registered it with the process's surfaces,
/// handed each new script runtime a bind of it, and offered a `Save` facade for scripts outside
/// every run. A native behaviour calls the engine, so what remains is the wiring that is not about
/// a language.
public partial class DefaultApplication : IApplication, ISceneObserver, IPluginDomainObserver,
    IDisposable
{
    private const string DataRootArgumentName = DataRoot.DataRootArgument;

    /// The live runs (every ApplicationRun), handed to the subsystem manager for every subsystem.
    /// Made in Configure.
    private readonly List<ApplicationRun> m_extraInstances = [];

    /// The primary running game, which every application level operation targets.
    private readonly ApplicationRun m_instance = new ApplicationRun();

    /// What CreatePluginHost hands the process's plugin host, which goes before them.
    private readonly ClientServices m_clientServices = new ClientServices();

    private readonly ScreenshotCapture m_screenshot = new ScreenshotCapture();

    /// BORROWED: stable for the application's lifetime.
    private IApplicationHost? m_host;

    private SceneSubsystem? m_scenes;
    private RenderSubsystem? m_render;
    /// Offered to the subsystems (the audio plugin reads the project's bus layout through it).
    private readonly ApplicationResources m_resourcesService = new ApplicationResources();
    private InputSubsystem? m_input;

    /// None without graphics.
    private AnimationSubsystem? m_animation;

    /// The engine's GUI. OWNED and REGISTERED.
    private GuiSubsystem? m_gui;

    private RunRegistry? m_runs;

    /// Names the extra instances' runs ("Game 2", ...).
    private uint m_runsMade = 1;

    private string m_dataRootOverride = string.Empty;
    private string m_dataRoot = string.Empty;

    /// OWNED: the mount over the data root, resolved once in Configure or given by the host
    /// (SetDataFileSystem); null when the host gave its own layered mount (SetDataLayers). The
    /// Beef's layered mount owned its base and took this field's place; a C# LayeredFileSystem
    /// owns nothing, so the app keeps disposing the mount it owns here, under the layers.
    private IFileSystem? m_dataMount;

    /// The data mount every consumer of engine data is handed: the plugins' Data/ laid over the
    /// data root. Made over m_dataMount in Configure, or the host's (BORROWED then).
    private LayeredFileSystem? m_dataLayers;

    /// The project packages' layers, taken off with the plugin host.
    private readonly List<string> m_projectDataLayers = [];

    private EnginePluginServices? m_enginePluginServices;

    /// The process's plugin host.
    private PluginHost? m_plugins;

    /// OWNED only when this application made it. Embedded in a larger host it BORROWS one, and
    /// then the host pumps it.
    private ResourceManager? m_ownedResources;
    private ResourceManager? m_borrowedResources;

    /// BORROWED: what the resources this application makes read.
    private IContentDatabase? m_contentDatabase;

    /// BORROWED: where a scene id resolves for a run's level flow.
    private IContentDatabase? m_sceneDatabase;

    /// What a run's own code loads resources through: this application's manager, whichever it is
    /// at the call.
    private ResourceSource? m_resourceSource;

    private NetworkStartup m_netStartup;

    /// The resolution the game draws at, fitted into the window by m_renderFit; nought draws at
    /// the window's size. With it, the pointer the game and its screen GUI read is in render
    /// pixels (m_fittedInput).
    private uint m_renderWidth;
    private uint m_renderHeight;
    private FitMode m_renderFit = FitMode.Letterbox;
    private FittedInputSource? m_fittedInput;
    private ScreenOrientation m_orientation = ScreenOrientation.Any;

    /// The window's safe area is less than the window (a phone's bars, its camera's cutout): the
    /// game's frame is fitted into it, and the pointer through that fit.
    private bool m_inset;

    /// The window's units are not its pixels (a scaled display): the pointer, which arrives in
    /// units, goes through the fit, which scales it to pixels.
    private bool m_scaledPointer;

    // ---- screenshots ----

    private ScreenshotOptions m_screenshotOptions = new ScreenshotOptions();

    /// The frames FinishFrame saw, which is what --screenshot-frame counts.
    private ulong m_renderedFrames;

    /// Of the --screenshot run: --screenshot-count frames, then done.
    private uint m_screenshotsTaken;
    private bool m_screenshotExitPending;

    /// The P key armed the profiler, for the rest of the run.
    private bool m_profilerArmedByKey;

    /// --profile-overlay: the overlay shown from the start, once the GUI is up.
    private bool m_profilerOverlayAtStart;

    /// Made on first show (F3, --profile-overlay, a run's profiler overlay request).
    private ProfilerOverlayHost? m_profilerOverlay;

    /// OnStartup installed the global profiler, so OnShutdown takes it down.
    private bool m_installedProfiler;
    private float m_exitAfterSeconds;

    /// --profile-capture: seconds to capture from the start, begun once the profiler is installed.
    private double m_profileCaptureSeconds;
    private float m_runSeconds;

    // ==================== accessors ====================

    public ApplicationRun Instance => m_instance;

    /// The live runs (null before Configure); also on the subsystem manager, for subsystems. A run
    /// the application does not make (an editor scene page's) joins them here.
    public RunRegistry? Runs => m_runs;

    /// The primary instance's scene group: a scene created here renders.
    public SceneManager PrimaryScenes => m_instance.Scenes;

    public InputSubsystem? Input => m_input;

    /// The engine's GUI: its screen tier, its components.
    public GuiSubsystem? Gui => m_gui;

    public NetworkManager? Net => m_instance.NetEndpoint;

    public ResourceManager? Resources => m_borrowedResources ?? m_ownedResources;

    /// Whether an overlay host exists at all: OnShutdown takes it down with the GUI it drew on, so
    /// nothing of it outlives that GUI's element tables.
    public bool HasProfilerOverlay => m_profilerOverlay != null;

    /// The overlay host, made on first use over the global profiler; it shows on this app's GUI.
    public ProfilerOverlayHost ProfilerOverlay =>
        m_profilerOverlay ??= new ProfilerOverlayHost(
            GlobalProfiler.Has ? GlobalProfiler.Current! : null);

    /// Where engine data was found, empty when it was not.
    public string DataRootPath => m_dataRoot;

    /// The mount over that root, the plugins' Data/ laid over it, which is what every consumer of
    /// engine data is handed.
    public IFileSystem? DataFileSystem => m_dataLayers;

    /// The same mount, for laying a package over it.
    public LayeredFileSystem? DataLayers => m_dataLayers;

    /// The process's plugin host, or null when none is made. BORROWED.
    public PluginHost? Plugins => m_plugins;

    public IContentDatabase? SceneDatabase => m_sceneDatabase ?? m_contentDatabase;

    public bool HasRenderResolution => (m_renderWidth > 0) && (m_renderHeight > 0);

    public ScreenOrientation Orientation => m_orientation;

    public Scene? PrimaryScene => m_instance.GetScene();

    public bool RunBehaviorRunning => m_instance.RunBehaviorRunning;

    /// The main window's render configuration. Declared here rather than left to the interface's
    /// default, because an interface default is reachable only through the interface: a subclass
    /// could not override it.
    public virtual RenderWindowDesc MainRenderWindow => RenderWindowDesc.Create();

    /// A render resolution, an orientation or a safe area may move the game's frame off the
    /// window's: the game then reads its pointer through the fitted source.
    private bool FitsInput =>
        HasRenderResolution || (m_orientation != ScreenOrientation.Any) || m_inset
        || m_scaledPointer;

    /// The source a run reads the devices through: fitted when the game's frame may be off the
    /// window's (pointer positions in render pixels), the shell's own otherwise.
    private IInputSourceProvider? GameInputSource =>
        (FitsInput && (m_fittedInput != null)) ? m_fittedInput : m_input?.ShellSource;

    /// Resolves a prefab a replicated spawn named, into the scene the endpoint replicates.
    ///
    /// The APP owns this because it is the only thing that knows the resource manager; the
    /// NetworkController applies it to each endpoint, so a reconnect keeps it and the app hands it
    /// over once at wiring rather than rewiring per endpoint.
    ///
    /// Answers an unassigned handle for every failure, and does so deliberately: a replicated
    /// spawn that cannot be resolved should produce NO entity rather than half of one, and the
    /// replication that follows applies transform and fields on top of whatever this returns.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "A spawned component's entity references are remapped by reflection; see PrefabEntityRefs.")]
    public static EntityHandle ResolveNetworkPrefab(ResourceManager? resources, Scene scene,
        Guid prefab) => PrefabSpawnSystem.SpawnInto(scene, resources, prefab);

    /// A preset role entered at startup. None leaves it offline, which is the default.
    public void SetNetworkStartup(NetworkStartup startup) => m_netStartup = startup;

    // ---- screenshots ----

    /// Captures the next presented frame of the main window to `path` as a PNG. F11 does this with
    /// a timestamped name in the working directory; --screenshot does it at a chosen frame. The
    /// write lands one frame later, the GPU having to finish the copy first.
    public void CaptureScreenshot(string path) => m_screenshot.Request(path);

    /// The --screenshot flags, from ScreenshotOptions.FromArguments: capture at frame N or after S
    /// seconds, optionally exiting once written.
    public void SetScreenshotOptions(ScreenshotOptions options) => m_screenshotOptions = options;

    /// Exits the host after this many seconds of updates, nought never. The player's
    /// --exit-after.
    public void SetExitAfterSeconds(float seconds) => m_exitAfterSeconds = seconds;

    /// A profile capture of the first `seconds` of the run, to &lt;user-data&gt;/profiles (as F9
    /// takes one of the next five); nought takes none.
    public void SetProfileCaptureSeconds(double seconds) => m_profileCaptureSeconds = seconds;

    /// Shows the profiler overlay once the GUI is up (the player's --profile-overlay, the web
    /// page's ?profile-overlay). F3 toggles it at any time.
    public void SetProfilerOverlayAtStart(bool shown) => m_profilerOverlayAtStart = shown;

    /// An explicit data root, which beats the discovery walk. The player fills this from
    /// --data-root; set it before Configure or it is too late to matter.
    public void SetDataRoot(string path) => m_dataRootOverride = path;

    /// The data mount itself, made by the host, for engine data that is not a folder (an Android
    /// app's, under its APK's assets/Data, read in place). Set it before Configure; the application
    /// TAKES OWNERSHIP. No data root is resolved then, and DataRootPath stays empty.
    public void SetDataFileSystem(IFileSystem? mount)
    {
        if (!ReferenceEquals(m_dataMount, mount))
        {
            (m_dataMount as IDisposable)?.Dispose();
        }

        m_dataMount = mount;
    }

    /// A layered data mount the host made and keeps (the editor reads its own files through the
    /// same one), BORROWED: plugin packages are laid on it. Set it before Configure; no data root
    /// is resolved then.
    public void SetDataLayers(LayeredFileSystem? mount) => m_dataLayers = mount;

    /// The process's plugin host, for `role`: over this app's subsystem manager, checking plugins
    /// against this engine's version, and given what this app offers its plugins (the client
    /// services, its host and data mount, and the engine's service for Engine parts). One per
    /// process, OWNED by the app: the caller adds the plugins compiled in and enables the
    /// project's. A host made before is unloaded and replaced (the editor makes one per open
    /// project). The app destroys it in OnShutdown, so no plugin outlives the subsystems it added
    /// to, and an app overriding OnShutdown calls this one. Null before Configure. BORROWED.
    public PluginHost? CreatePluginHost(HostRole role)
    {
        if (m_host == null)
        {
            // Not configured yet: there is no host or data mount to offer.
            return null;
        }

        // One per process.
        DestroyPluginHost();
        PluginHost plugins = new PluginHost(m_host.Subsystems, role,
            Project.EngineVersion.Version);
        m_clientServices.Host = m_host;
        m_clientServices.Data = m_dataLayers;
        if (m_enginePluginServices == null)
        {
            m_enginePluginServices = new EnginePluginServices();

            // The plugins' factories follow their domains.
            m_enginePluginServices.SetObserver(this);
        }

        // A new host has enabled nothing: both are accepted.
        _ = plugins.Provide(m_clientServices);
        _ = m_enginePluginServices.Attach(plugins);
        m_plugins = plugins;
        return plugins;
    }

    /// Unloads the process's plugins and destroys their host (nothing when there is none).
    public void DestroyPluginHost()
    {
        if (m_plugins == null)
        {
            return;
        }

        m_plugins.Unload();
        m_plugins.Dispose();
        m_plugins = null;
        foreach (string id in m_projectDataLayers)
        {
            _ = m_dataLayers?.RemoveLayer(id);
        }

        m_projectDataLayers.Clear();
    }

    /// Lays the `Data/` folder of each project package `enabled` names that the plugin host loaded
    /// over the data mount, under the plugin's id, so a file it holds is read at the path it would
    /// have under the data root. Called after the project's plugins load; they come off again with
    /// the plugin host (DestroyPluginHost). The packages the binary links are laid in Configure. A
    /// package whose Data/ holds a file already in the mount is not laid, and that is logged
    /// naming both.
    public void LayProjectPluginData(string projectDir, List<EnabledPlugin> enabled)
    {
        ArgumentNullException.ThrowIfNull(enabled);
        if ((m_plugins == null) || (m_dataLayers == null) || string.IsNullOrEmpty(projectDir))
        {
            return;
        }

        foreach (EnabledPlugin entry in enabled)
        {
            if ((entry.Path.Length == 0) || !m_plugins.IsLoaded(entry.Id)
                || m_dataLayers.HasLayer(entry.Id))
            {
                continue;
            }

            string folder = Path.Join(Path.Join(projectDir, entry.Path), "Data");
            if (PluginData.Lay(m_dataLayers, entry.Id, folder) && m_dataLayers.HasLayer(entry.Id))
            {
                m_projectDataLayers.Add(entry.Id);
            }
        }
    }

    /// A data-root-relative path as an absolute one, for the few things that take a path rather
    /// than a mount: a cooked output database, a model a loader opens itself.
    public string DataPath(string relative) => DataRoot.DataPath(m_dataRoot, relative);

    /// Hands over a manager this application does NOT own, which is what an editor embedding it
    /// does.
    public void SetResourceManager(ResourceManager? borrowed)
    {
        m_borrowedResources = borrowed;

        // The GUI's documents, sheets and images by guid.
        m_gui?.SetResourceManager(Resources);
        PointSpawnersAtScenes();
    }

    public void SetContentDatabase(IContentDatabase? database) => m_contentDatabase = database;

    /// The database scene ids resolve in for a run's level loads; the content database when none
    /// is named. A game run from its project folder names its sources here while its content
    /// database is its cooked one over them, which lets no scene through.
    public void SetSceneDatabase(IContentDatabase? database) => m_sceneDatabase = database;

    /// Attaches a borrowed manager AFTER startup, registering the standard factories on it.
    public void AttachResourceManager(ResourceManager? borrowed, IApplicationHost host)
    {
        m_borrowedResources = borrowed;
        if (borrowed != null)
        {
            RegisterStandardFactories(borrowed, host);
        }

        m_gui?.SetResourceManager(Resources);
        PointSpawnersAtScenes();
    }

    public void SetPrimaryScene(Scene? scene) => m_instance.SetScene(scene);

    // ==================== configuration ====================

    /// IApplication declares no annotation, so this is suppressed rather than annotated: open
    /// question 6, the trimming question the port is keeping in one place.
    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Wires the runs' loads and spawns, which reflect; see open question 6.")]
    public virtual void Configure(IApplicationHost host)
    {
        ArgumentNullException.ThrowIfNull(host);

        m_host = host;

        // The runs: the primary instance first, extra ones as CreateInstance makes them; every
        // subsystem finds them through the subsystem manager.
        m_runs = new RunRegistry();
        m_runs.Add(m_instance);
        host.Subsystems.SetRunManager(m_runs);

        // The current resource manager, for subsystems that read the project's content themselves
        // (the audio plugin's bus layout): a getter, as the manager changes with the project.
        m_resourcesService.Current = () => Resources;
        host.Subsystems.RegisterService(m_resourcesService);

        // The data root is resolved ONCE, here, and mounted. Nothing below the application knows
        // where it is, only what it reads relative to it. A mount the host gave is used as it is,
        // with no root to resolve.
        if (m_dataLayers != null)
        {
            GlobalLogger.Log(LogLevel.Information,
                $"DefaultApplication: data root: the layered mount the host gave");

            // For DataPath; the mount is the host's.
            m_dataRoot = DataRoot.ResolveDataRoot(m_dataRootOverride);
        }
        else if (m_dataMount != null)
        {
            GlobalLogger.Log(LogLevel.Information,
                $"DefaultApplication: data root: the mount the host gave");
        }
        else
        {
            m_dataRoot = DataRoot.ResolveDataRoot(m_dataRootOverride);
            if (string.IsNullOrEmpty(m_dataRoot))
            {
                // The mount still points at where a dist would keep it, so every miss on the way
                // out names the place rather than reading as an unexplained absence.
                GlobalLogger.Log(LogLevel.Error,
                    $"DefaultApplication: no data root, so there are no engine shaders and no built in font. Put Data beside the executable, or pass {DataRootArgumentName} <dir>.");
                m_dataRoot = Path.Join(FileSystem.ExecutableDirectory, "Data");
                host.RequestExit(1);
            }

            m_dataMount = new NativeFileSystem(m_dataRoot);
        }

        if ((m_dataLayers == null) && (m_dataMount != null))
        {
            // Plugin packages lay their Data/ over the root: in a source checkout each linked
            // plugin's package.
            m_dataLayers = new LayeredFileSystem(m_dataMount, "the data root");
            PluginData.LayOwn(m_dataLayers, m_dataRoot);
        }

        m_scenes = host.Subsystems.AddSubsystem<SceneSubsystem>();

        // The assembly blueprint: every registered manager's scene is built from the FULL
        // composition, which is the single source of truth.
        m_scenes.SetComposition(EngineSceneComposition.Build());

        // The run's scene group lives on the instance, so it is registered here to tick on the
        // context's lane.
        m_scenes.RegisterManager(m_instance.Scenes);

        // A spawn reaches the content through the scene's spawn system, which only the app can
        // point at the database and the manager.
        m_scenes.RegisterObserver(this, SceneLifecycleStage.SystemsReady);

        GraphicsDevice? graphics = host.Graphics;
        if ((graphics != null) && (graphics.Raw != null))
        {
            m_render = new RenderSubsystem(graphics.Raw, graphics.FramesInFlight, m_dataLayers);
            _ = host.Subsystems.RegisterSubsystem(m_render);

            // Camera views draw plain meshes from retained mesh scenes (unless --no-mesh-scene),
            // which see a reload through whichever resource manager the app has at the time.
            m_render.SetMeshSceneResources(() => Resources);
            m_render.MeshScenes = m_meshScenesAtStart;

            // Drives skeletal animation off the scene tick, and needs the render managers.
            m_animation = host.Subsystems.AddSubsystem<AnimationSubsystem>();
        }

        // The behaviours: each run's host, found through the run. THE BEEF BOUND A SCRIPT SURFACE
        // HERE, handing every new runtime the complete runtime surface from the composition root
        // and logging what it could not bind; a native behaviour needs no such binding, and the
        // subsystem finds a run's host itself.
        _ = host.Subsystems.AddSubsystem<BehaviorSubsystem>();
        m_resourceSource ??= new ResourceSource(() => Resources);
        host.Subsystems.RegisterService(m_resourceSource);
        WireInstanceRun(m_instance, host);

        // The net subsystem injects the replication managers into every scene so authored network
        // components work, and OWNS the per frame transport pump, over the runs' endpoints (it
        // finds the runs on the subsystem manager).
        _ = host.Subsystems.AddSubsystem<NetworkSubsystem>();

        m_input = new InputSubsystem(host.Shell?.Input);
        _ = host.Subsystems.RegisterSubsystem(m_input);

        // Every run's action runtime reaches the GUI's consumption and touch guide through the
        // runs. The primary instance reads the shell's devices by default, which is the player's
        // path; an editor tab overrides this to its own gated source.
        m_instance.SetInputSource(m_input.ShellSource);

        // The engine's GUI: every game has it (its screen tier, its components).
        m_gui = new GuiSubsystem(m_dataLayers);
        _ = host.Subsystems.RegisterSubsystem(m_gui);

        // Its prompts name the game's bindings: the primary instance's runtime, which the game
        // runs on.
        m_gui.SetPromptRuntime(m_instance.InputRuntime);

        // Each instance owns its OWN endpoint and goes online at runtime, so there is no
        // application owned socket. The primary carries the prefab spawn resolver and the optional
        // startup preset; an extra gets the resolver when created.
        m_instance.Network.SetSpawnResolverFactory(MakeSpawnResolver);
        ApplyNetworkStartup(m_instance);
    }

    // ==================== instances ====================

    /// An ADDITIONAL running game, which is what several games in flight at once needs, and what an
    /// in editor dedicated server is when headless.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "Wires the run's loads and spawns, which reflect; see open question 6.")]
    public ApplicationRun? CreateInstance(bool headless = false)
    {
        if ((m_scenes == null) || (m_host == null))
        {
            return null;
        }

        ApplicationRun instance = new ApplicationRun();
        m_runsMade++;
        instance.SetName($"Game {m_runsMade}");

        // It leaves the registry as it is destroyed (ReleaseInstance).
        m_runs?.Add(instance);
        instance.Headless = headless;

        m_scenes.RegisterManager(instance.Scenes);
        instance.Network.SetSpawnResolverFactory(MakeSpawnResolver);

        if (m_input != null)
        {
            instance.SetInputSource(GameInputSource);
        }

        WireInstanceRun(instance, m_host);

        m_extraInstances.Add(instance);
        return instance;
    }

    public void ReleaseInstance(ApplicationRun? instance)
    {
        if ((instance == null) || ReferenceEquals(instance, m_instance))
        {
            return;
        }

        int at = m_extraInstances.IndexOf(instance);
        if (at < 0)
        {
            return;
        }

        // Destroy whatever scenes are left, with the aware subsystems notified: before the manager
        // is unregistered, which takes away the uninstaller that tells them.
        instance.Scenes.Clear();
        m_scenes?.UnregisterManager(instance.Scenes);
        m_extraInstances.RemoveAt(at);

        // Its sound, its screens and its audio end with it: its run's end reaches every subsystem.
        instance.Dispose();
    }

    // ==================== the game's run behaviour ====================

    /// Launches the game's run behaviour on the primary instance. The CALLER resolves where the
    /// class comes from, the manifest's startup behaviour for the player. A fault stops the
    /// behaviour, not the game.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "A behaviour's properties and its scene's components are reached by reflection; see open question 6.")]
    public bool StartRunBehavior(BehaviorClass? behaviorClass) =>
        m_instance.StartRunBehavior(behaviorClass);

    public void StopRunBehavior() => m_instance.StopRunBehavior();

    // ==================== lifecycle ====================

    /// As Configure: the interface declares no annotation, so this is suppressed. Open question 6.
    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "The scenes' resource walk and the factories' products reflect; see open question 6.")]
    public virtual void OnStartup(IApplicationHost host)
    {
        ArgumentNullException.ThrowIfNull(host);

        // An application gets a profiler, so the P key below has a CPU tree to print.
        //
        // The profiler is an installable global rather than an always-live singleton, which is the
        // better shape for a tool or a test that wants none, but nothing was installing one, so
        // HasGlobalProfiler was false in every sample. An application is exactly the case that
        // should have one.
        if (!GlobalProfiler.Has)
        {
            GlobalProfiler.Init(new Profiler());
            m_installedProfiler = true;
        }

        if (m_profileCaptureSeconds > 0.0)
        {
            StartProfileCapture(m_profileCaptureSeconds);
        }

        RegisterProductTypes();

        GraphicsDevice? graphics = host.Graphics;
        if ((graphics != null) && (graphics.Raw != null) && (m_gui != null))
        {
            m_gui.EnsureRenderReady(graphics.Raw, (int)graphics.FramesInFlight);
        }

        if ((m_borrowedResources == null) && (m_contentDatabase != null))
        {
            // The host's task pool, so a factory that supports it decodes off the main thread
            // without holding the frame's workers; with none, loads are synchronous.
            m_ownedResources = new ResourceManager(m_contentDatabase, host.Tasks);

            // What nothing has held for a while is released; the scenes say what they use.
            m_ownedResources.SetUnusedFrames(ResourceManager.ApplicationUnusedFrames);
            Scene.HoldResources(m_ownedResources);
            if (m_contentDatabase is LayeredContentDatabase layered)
            {
                ResourceManager resources = m_ownedResources;
                layered.SetFallthrough(storedTypeName =>
                    resources.ReadsAuthoredRecord(storedTypeName));
            }
        }

        PointSpawnersAtScenes();

        ResourceManager? attached = Resources;
        if ((m_gui != null) && m_profilerOverlayAtStart)
        {
            ProfilerOverlay.Show(m_gui);
        }

        // The GUI's documents, sheets and images by guid.
        m_gui?.SetResourceManager(attached);

        // A headless or content free application attaches one later, or never.
        if (attached == null)
        {
            return;
        }

        RegisterStandardFactories(attached, host);
    }

    /// Nothing by default: a subclass hooks the moment the engine is up and the project can start
    /// being read.
    public virtual void OnLaunch(IApplicationHost host)
    {
    }

    /// Leaving play: the runs' games and scenes go while the subsystems they live in are alive.
    /// The player's host shuts the subsystems down next and calls OnShutdown after that, so scene
    /// teardown there reached physics, audio and the rest after they had gone. An app overriding
    /// this calls this one.
    public virtual void OnExit(IApplicationHost host) => TearDownRuns();

    public virtual void OnUpdate(IApplicationHost host, float deltaTime)
    {
        ArgumentNullException.ThrowIfNull(host);

        if (m_measureFrames > 0)
        {
            MeasureStep(host);
        }

        // A back button nothing in the game handled (no GUI used it, no action binds it) is the
        // platform's: a phone puts the app in the background.
        if ((m_gui != null) && m_gui.BackUnhandled && (host.Shell != null))
        {
            host.Shell.PassBackToPlatform();
        }

        // A screenshot recorded last frame: the GPU has run that frame by now for any slot the
        // host reuses, but not necessarily this one, and a screenshot is a one off, so wait for
        // everything, then map, write, and honour --screenshot-exit.
        if (m_screenshot.Recorded)
        {
            GraphicsDevice? graphics = host.Graphics;
            if ((graphics != null) && (graphics.Raw != null))
            {
                graphics.Raw.WaitIdle();
                Imaging.Image written = new Imaging.Image();
                _ = m_screenshot.Complete(graphics.Raw, written);
            }

            if (m_screenshotExitPending)
            {
                host.RequestExit(0);
            }
        }

        m_runSeconds += deltaTime;
        if (m_render != null)
        {
            // The WIND sway's clock.
            m_render.TimeSeconds = m_runSeconds;
        }

        if ((m_exitAfterSeconds > 0.0f) && (m_runSeconds >= m_exitAfterSeconds))
        {
            host.RequestExit(0);
        }

        // Finish the async loads FIRST, so this frame's spawns and ticks see ready resources. Only
        // the manager this application OWNS is pumped: embedded in a larger host it borrows one,
        // and that host pumps it, so pumping here as well would double pump it.
        if (m_ownedResources != null)
        {
            m_ownedResources.Pump();

            // Once a frame, as the editor does for its own: products a reload replaced, and those
            // nothing has held for a while, go.
            m_ownedResources.CollectGarbage();
        }

        float contextScale = host.Subsystems.TimeScale;

        // Every instance, the primary and any extras. Their input was evaluated as the frame began
        // (the input subsystem drives every run's), so a tick sees this frame's keys.
        ForEachInstance(instance =>
        {
            // Activate any load that finished, which is why this follows the pump.
            instance.PumpLoads();

            // The run behaviour sees this frame's input, and the bus drains after it with no
            // behaviour call active.
            instance.TickBehavior(deltaTime, contextScale);
            instance.DrainRunEvents();
        });

        DumpProfileOnRequest(host);
        ProfileCaptureOnRequest(host);
        ProfilerOverlayOnRequest(host);
        CaptureOnRequest(host);
    }

    public virtual void OnFixedUpdate(IApplicationHost host, float fixedDeltaTime)
    {
    }

    /// The scenes, the overlays, then the screenshot. A subclass that draws something of its own
    /// over the scenes overrides this and calls RenderFrame, its own drawing, then FinishFrame, in
    /// that order, so a screenshot has the whole frame in it.
    public virtual void OnRenderWindow(IApplicationHost host, ref FrameContext frame)
    {
        RenderFrame(host, ref frame);
        FinishFrame(host, ref frame);
    }

    /// Going to the background, each run writes what its game saved: the platform may end the app
    /// there without asking, and a run's save is otherwise written as the run ends.
    public virtual void OnEnterBackground(IApplicationHost host) =>
        ForEachInstance(instance => _ = instance.Saves.Flush());

    public virtual void OnEnterForeground(IApplicationHost host)
    {
    }

    public virtual void OnShutdown(IApplicationHost host)
    {
        ArgumentNullException.ThrowIfNull(host);

        // The plugins first, after the subsystems have stopped and before anything they added to
        // goes: the reverse of their load, which came between Configure and the start.
        DestroyPluginHost();

        // The subsystems have shut down (and stopped listening): nothing reaches the runs through
        // the subsystem manager after this. The runs themselves go with the app.
        host.Subsystems.SetRunManager(null);
        host.Subsystems.UnregisterService<ApplicationResources>();

        // Off the GUI's overlay layer and the profiler let go, while both are alive.
        if (m_profilerOverlay != null)
        {
            m_profilerOverlay.Hide();

            // And gone with it: its widgets hold that GUI's element tables, and left to the app's
            // own teardown its nodes released tables the GUI had already freed.
            m_profilerOverlay.Dispose();
            m_profilerOverlay = null;
        }

        // Paired with the install in OnStartup; owned, so this frees it. One this application
        // found installed (an editor's, which its Play-in-editor game shares) stays.
        if (m_installedProfiler)
        {
            GlobalProfiler.Shutdown();
            m_installedProfiler = false;
        }

        // The runs' games and scenes: gone already in the player (OnExit); for the editor here.
        TearDownRuns();

        // Each manager's scenes go before it is unregistered, so the aware subsystems hear of them.
        foreach (ApplicationRun instance in m_extraInstances)
        {
            instance.Scenes.Clear();
            m_scenes?.UnregisterManager(instance.Scenes);
            instance.Dispose();
        }

        m_extraInstances.Clear();

        m_instance.Scenes.Clear();
        m_scenes?.UnregisterManager(m_instance.Scenes);

        GraphicsDevice? graphics = host.Graphics;
        if ((graphics != null) && (graphics.Raw != null))
        {
            m_screenshot.Release(graphics.Raw);
        }

        // The products release while the device is alive, then the factories (the texture factory
        // holds the device). A borrowed manager outlives this application, so it forgets them
        // first.
        m_gui?.SetResourceManager(null);

        // The view's predicate asks the manager this application made, which goes next.
        if ((m_ownedResources != null) && (m_contentDatabase is LayeredContentDatabase layered))
        {
            layered.SetFallthrough(null);
        }

        m_ownedResources?.Dispose();
        m_ownedResources = null;
        if (m_borrowedResources != null)
        {
            m_factories.Unregister(m_borrowedResources);
        }

        m_factories.Clear();
    }

    /// The subsystems this application OWNS rather than adds, in the Beef's field order: the GUI
    /// and the input subsystem it registered, its runs, and the data mount it made.
    ///
    /// A registered subsystem is driven by the context and never freed by it, which is what the
    /// Beef's `~delete _` on each field meant.
    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    public void OnSystemsReady(Scene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);

        PrefabSpawnSystem? spawner = scene.GetSystem<PrefabSpawnSystem>();
        spawner?.SetSource(Resources);
    }

    /// The game draws at `width` x `height`, fitted into the window by `fit` (the bars black), and
    /// its screen GUI lays out at that size and draws crisp at the window's; its pointer reads in
    /// render pixels. Nought on either axis draws at the window's own size.
    public void SetRenderResolution(uint width, uint height, FitMode fit)
    {
        bool fixedSize = (width > 0) && (height > 0);
        m_renderWidth = fixedSize ? width : 0;
        m_renderHeight = fixedSize ? height : 0;
        m_renderFit = fit;

        // The GUI's screen tier too.
        m_gui?.SetScreenResolution(m_renderWidth, m_renderHeight, fit);
        UpdateFittedInput();
    }

    /// The shape the game is made for: on a window of the other shape it is presented turned a
    /// quarter. Any takes the window's shape.
    public void SetOrientation(ScreenOrientation orientation)
    {
        m_orientation = orientation;
        m_gui?.SetScreenOrientation(orientation);
        UpdateFittedInput();
    }

    /// What a scene gets the moment a load lands: started and simulating. A player seeds a camera
    /// first, so a loaded level renders.
    protected virtual void ApplyLoadedSceneActivation(Scene? scene)
    {
        if (scene == null)
        {
            return;
        }

        scene.Start();
        scene.SetSimulationEnabled(true);
    }

    /// Every run's behaviour told it exits, then every run's scenes stopped and gone. Idempotent:
    /// OnExit does it in the player, and OnShutdown again for the editor, which calls that before
    /// it shuts its runtime's subsystems down and never calls OnExit.
    protected void TearDownRuns()
    {
        // Every run behaviour's stop before its scenes go.
        ForEachInstance(instance => instance.StopRunBehavior());
        ForEachInstance(instance => instance.Scenes.Clear());
    }

    /// The last thing a frame does before the host presents it: records the armed screenshot copy
    /// off the backbuffer, which is in the RenderTarget state and is left there. The base
    /// OnRenderWindow calls it; a subclass that overrides OnRenderWindow calls it at its end, after
    /// its last draw into the backbuffer.
    protected void FinishFrame(IApplicationHost host, ref FrameContext frame)
    {
        ArgumentNullException.ThrowIfNull(host);

        m_renderedFrames++;

        // The --screenshot run: from the due frame, one file a frame until --screenshot-count are
        // taken (each recorded here and written by the next frame's update, before this records the
        // next), and --screenshot-exit only after the last.
        if (m_screenshotOptions.Requested && (m_screenshotsTaken < m_screenshotOptions.Count)
            && ((m_screenshotsTaken > 0)
                || m_screenshotOptions.Due(m_renderedFrames, m_runSeconds)))
        {
            m_screenshot.Request(m_screenshotOptions.PathFor(m_screenshotsTaken));
            m_screenshotsTaken++;
            m_screenshotExitPending = m_screenshotOptions.ExitAfter
                && (m_screenshotsTaken == m_screenshotOptions.Count);
        }

        if (!m_screenshot.Armed)
        {
            return;
        }

        GraphicsDevice? graphics = host.Graphics;
        if ((graphics == null) || (graphics.Raw == null) || (frame.Encoder == null)
            || (frame.Window == null))
        {
            // Stays armed for a frame that has a backbuffer.
            return;
        }

        bool recorded = m_screenshot.Record(graphics.Raw, frame.Encoder!, frame.Backbuffer,
            frame.Window!.Swap!.Format, frame.Width, frame.Height,
            RHI.ResourceState.RenderTarget, 0, 0, frame.PreRotation);
        if (!recorded && m_screenshotExitPending)
        {
            // Asked for a file that cannot be produced: the exit code says so.
            host.RequestExit(1);
        }
    }

    /// Every non headless instance's scenes and the window space overlays, into the backbuffer,
    /// which is left in the RenderTarget state.
    protected void RenderFrame(IApplicationHost host, ref FrameContext frame)
    {
        ArgumentNullException.ThrowIfNull(host);

        RenderSubsystem? render = host.Subsystems.GetSubsystem<RenderSubsystem>();
        SceneSubsystem? scenes = host.Subsystems.GetSubsystem<SceneSubsystem>();

        if ((render == null) || !render.IsReady || (scenes == null) || (frame.Encoder == null)
            || !frame.BackbufferView.IsValid || (frame.Window == null))
        {
            // No renderer, so present something rather than nothing.
            frame.Clear(0.08f, 0.09f, 0.12f, 1.0f);
            return;
        }

        TextureFormat colorFormat = frame.Window!.Swap!.Format;

        // The texture canvases draw BEFORE the scene, so a material sampling one sees this frame's
        // interface.
        m_gui?.RenderTextures(frame.Encoder!, (uint)frame.FrameIndex);

        // The part of the window nothing of the system covers (a phone's status bar, its camera's
        // cutout): the game's frame, its screens and its pointer keep inside it. All of it is in
        // the window's space, where the pointer is; a frame drawn pre-rotated (a phone's display
        // that presents turned) takes the window's picture turned into the backbuffer.
        ContentRotation preRotation = frame.PreRotation;
        float frameW = (frame.WindowWidth != 0) ? frame.WindowWidth : frame.Width;
        float frameH = (frame.WindowHeight != 0) ? frame.WindowHeight : frame.Height;
        Float2 window = new Float2(frameW, frameH);
        Rectangle safe = frame.Window.Window.SafeArea;
        safe.X = Math.Clamp(safe.X, 0.0f, frameW);
        safe.Y = Math.Clamp(safe.Y, 0.0f, frameH);
        safe.Width = Math.Clamp(safe.Width, 1.0f, frameW - safe.X);
        safe.Height = Math.Clamp(safe.Height, 1.0f, frameH - safe.Y);
        bool inset = (safe.X > 0.0f) || (safe.Y > 0.0f) || (safe.Width < frameW)
            || (safe.Height < frameH);
        if (inset != m_inset)
        {
            m_inset = inset;

            // The pointer goes through the fit from now on, or no longer.
            UpdateFittedInput();
        }

        IWindow os = frame.Window.Window;
        Float2 pixelsPerUnit = new Float2(
            (os.Width > 0) ? ((float)os.PixelWidth / os.Width) : 1.0f,
            (os.Height > 0) ? ((float)os.PixelHeight / os.Height) : 1.0f);
        bool scaledPointer = (pixelsPerUnit.X != 1.0f) || (pixelsPerUnit.Y != 1.0f);
        if (scaledPointer != m_scaledPointer)
        {
            m_scaledPointer = scaledPointer;
            UpdateFittedInput();
        }

        if (m_fittedInput != null)
        {
            m_fittedInput.PixelsPerUnit = pixelsPerUnit;
        }

        render.BeginRendering(frame.Encoder!, frame.FrameIndex);

        // Every NON headless instance's scenes: a headless dedicated server simulates but is never
        // drawn. The clear comes from the scene's own camera.
        TextureViewHandle target = frame.BackbufferView;
        uint width = frame.Width;
        uint height = frame.Height;
        ForEachInstance(instance =>
        {
            if (instance.Headless)
            {
                return;
            }

            foreach (Scene scene in instance.Scenes.ActiveScenes)
            {
                RenderInstanceScene(render, scene, target, width, height, colorFormat, safe,
                    window, preRotation);
            }
        });

        // The scene tier's overlays draw inside the compose.
        render.EndRendering();

        // And the window space ones composite over the finished frame through the registry, so the
        // host names no source; through the backbuffer's UNORM view when the window has one, so the
        // screen GUI blends encoded values, as browsers do (VG's Encoded blend space). The overlays
        // load the backbuffer the scene's last pass wrote, and nothing between them orders the two:
        // the render graph leaves the backbuffer as it found it (RenderTarget) and adds no barrier,
        // and a pass begins without one. A tiled GPU can then run them overlapped and the scene's
        // write can land after the overlays', dropping the UI from a frame.
        frame.Encoder!.TransitionTexture(frame.Backbuffer, RHI.ResourceState.RenderTarget,
            RHI.ResourceState.RenderTarget);
        render.RenderOverlays(frame.Encoder!, frame.BackbufferView, colorFormat, frame.Width,
            frame.Height, frame.FrameIndex, frame.BackbufferAlternateView, safe, preRotation);
    }

    protected virtual void Dispose(bool disposing)
    {
        if (!disposing)
        {
            return;
        }

        m_profilerOverlay?.Dispose();
        m_profilerOverlay = null;
        m_gui?.Dispose();
        m_render?.Dispose();
        foreach (ApplicationRun instance in m_extraInstances)
        {
            instance.Dispose();
        }

        m_extraInstances.Clear();
        m_instance.Dispose();
        m_runs?.Dispose();
        m_factories.Dispose();
        m_plugins?.Dispose();
        m_plugins = null;
        (m_dataMount as IDisposable)?.Dispose();
        m_dataMount = null;
        m_dataLayers = null;
    }

    /// Every composed scene's spawn system pointed at the app's resources, which its prefabs load
    /// through. When they change, the scenes that already exist follow (an editor's, across a
    /// project close or switch), not only those composed after: one left pointing at a closed
    /// project's manager would spawn from freed memory.
    private void PointSpawnersAtScenes() =>
        m_scenes?.ForEachScene(scene => scene.GetSystem<PrefabSpawnSystem>()?.SetSource(Resources));

    /// An instance's run verbs backed by this app: scene ids resolve in the scene database, a
    /// load's scene gets the app's activation, and an exit reaches the host.
    ///
    /// THE BEEF ALSO CONFIGURED THE SCRIPT HOST HERE, through the scripting subsystem's
    /// per-runtime configurator. The behaviour subsystem finds a run's host itself.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "A load's scene resolves its resources and spawns its prefabs by reflection; see open question 6.")]
    private void WireInstanceRun(ApplicationRun instance, IApplicationHost host)
    {
        instance.SetSceneLoader(sceneId =>
        {
            IContentDatabase? db = SceneDatabase;
            Instance? sceneInstance = db?.GetInstance(sceneId);
            if (sceneInstance == null)
            {
                return new SceneLoadHandle { Failed = true };
            }

            return instance.LoadSceneAsync(sceneInstance, Resources!);
        });
        instance.SetExitRequest(code => host.RequestExit(code));

        // A run's profiler overlay request: this app's overlay, the one F3 toggles.
        instance.SetProfilerOverlay(shown =>
        {
            if (m_gui == null)
            {
                return;
            }

            if (shown)
            {
                ProfilerOverlay.Show(m_gui);
            }
            else
            {
                m_profilerOverlay?.Hide();
            }
        }, () => (m_gui != null) && GlobalProfiler.Has);
        instance.SetSceneActivationPolicy(ApplyLoadedSceneActivation);
    }

    /// The primary first, then every extra.
    private void ForEachInstance(Action<ApplicationRun> fn)
    {
        fn(m_instance);
        foreach (ApplicationRun instance in m_extraInstances)
        {
            fn(instance);
        }
    }

    /// F9: a capture of the next five seconds, to &lt;user-data&gt;/profiles (a profile stream and
    /// a .json beside it for Perfetto).
    private static void ProfileCaptureOnRequest(IApplicationHost host)
    {
        IKeyboard? keyboard = host.Shell?.Input?.Keyboard;
        if ((keyboard != null) && keyboard.IsKeyPressed(KeyCode.F9))
        {
            StartProfileCapture(5.0);
        }
    }

    /// F3: the profiler overlay on and off; and while it shows, the frames that ended since reach
    /// it before the GUI draws.
    private void ProfilerOverlayOnRequest(IApplicationHost host)
    {
        IKeyboard? keyboard = host.Shell?.Input?.Keyboard;
        if ((keyboard != null) && keyboard.IsKeyPressed(KeyCode.F3) && (m_gui != null))
        {
            ProfilerOverlay.Toggle(m_gui);
        }

        m_profilerOverlay?.Refresh();
    }

    private static void StartProfileCapture(double seconds)
    {
        if (!GlobalProfiler.Has)
        {
            return;
        }

        string folder = Path.Join(SystemPaths.GetUserDataDirectory(), "profiles");
        if (CaptureRecorder.Process.Start(GlobalProfiler.Current!, seconds, folder))
        {
            GlobalLogger.Log(LogLevel.Information,
                $"Profiler: capturing {seconds} seconds to {folder}");
        }
    }

    /// Press F11 for a timestamped PNG in the working directory.
    private void CaptureOnRequest(IApplicationHost host)
    {
        IKeyboard? keyboard = host.Shell?.Input?.Keyboard;
        if ((keyboard == null) || !keyboard.IsKeyPressed(KeyCode.F11))
        {
            return;
        }

        CaptureScreenshot($"screenshot_{DateTime.Now.Ticks}.png");
    }

    /// Press P for the previous frame's processor scope tree and the per pass timings.
    ///
    /// A subclass overriding the update calls the base to keep this, and the timings are read after
    /// a stall, which is fine for something asked for by hand.
    private void DumpProfileOnRequest(IApplicationHost host)
    {
        IKeyboard? keyboard = host.Shell?.Input?.Keyboard;
        if ((keyboard == null) || !keyboard.IsKeyPressed(KeyCode.P))
        {
            return;
        }

        if (GlobalProfiler.Has)
        {
            // The profiler records only while something watches it: the first press arms it for
            // the rest of the run, and each press prints the newest frame.
            if (!m_profilerArmedByKey)
            {
                GlobalProfiler.Current!.Arm();
                m_profilerArmedByKey = true;
                Console.WriteLine("Profiler armed; press P again for a frame.");
                return;
            }

            // The newest frame, its GPU passes included once they have arrived (a frame or two
            // late).
            Console.WriteLine(GlobalProfiler.Current!.BuildReport());
        }
    }

    /// The fitted input while FitsInput, the shell's devices otherwise, for the input subsystem and
    /// every instance.
    private void UpdateFittedInput()
    {
        if (m_input == null)
        {
            return;
        }

        if (FitsInput)
        {
            m_fittedInput ??= new FittedInputSource(m_input.ShellSource);

            // A placeholder until the first frame fits it to the window (RenderInstanceScene).
            m_fittedInput.Fit = new ContentFit(new Rectangle(0, 0, 1, 1),
                new Float2(m_renderWidth, m_renderHeight), m_renderFit);
            m_input.SetSourceProvider(m_fittedInput);
        }
        else if (m_fittedInput != null)
        {
            m_input.ClearSourceProviderIf(m_fittedInput);
        }

        IInputSourceProvider? source = GameInputSource;
        ForEachInstance(instance => instance.SetInputSource(source));
    }

    /// One scene into the window's safe area: at its size, or at the render resolution fitted into
    /// it, and turned a quarter when the game's orientation is not the area's shape (a landscape
    /// game on a phone held upright draws at the area's pixels, turned). The pointer's fit follows
    /// the window as it resizes and turns. All of it is in the `window`'s space; a frame drawn
    /// pre-rotated (`preRotation`) takes it turned onto the backbuffer, `width` x `height`.
    private void RenderInstanceScene(RenderSubsystem render, Scene scene,
        TextureViewHandle target, uint width, uint height, TextureFormat colorFormat,
        Rectangle safe, Float2 window, ContentRotation preRotation)
    {
        ContentRotation turn = ContentFit.TurnFor(m_orientation, safe.Width, safe.Height);
        bool turned = turn != ContentRotation.None;
        Float2 content = HasRenderResolution
            ? new Float2(m_renderWidth, m_renderHeight)
            : (turned ? new Float2(safe.Height, safe.Width) : new Float2(safe.Width, safe.Height));
        ContentFit fit = new ContentFit(safe, content,
            HasRenderResolution ? m_renderFit : FitMode.Stretch, turn);
        if (m_fittedInput != null)
        {
            m_fittedInput.Fit = fit;
        }

        if (!HasRenderResolution && !turned && !m_inset && (preRotation == ContentRotation.None))
        {
            render.RenderScene(scene, target, colorFormat, width, height);
            return;
        }

        // Drawn into the backbuffer: the window's fit, turned with the window when the frame is
        // pre-rotated (its region turned onto the backbuffer, its turn added to).
        ContentFit drawn = new ContentFit(
            ContentFit.TurnRectangle(fit.Region, preRotation, window), fit.ContentSize, fit.Mode,
            ContentFit.AddTurns(fit.Rotation, preRotation));
        Rectangle dst = drawn.DstRect();
        ViewportRect viewport = new ViewportRect((int)dst.X, (int)dst.Y,
            (uint)Math.Max(dst.Width, 1.0f), (uint)Math.Max(dst.Height, 1.0f));
        render.RenderScene(scene, target, colorFormat, width, height, viewport, null,
            default, null, null, null, SceneSize.FromFit(drawn));
    }

    /// Reads the manager WHEN INVOKED, not when wired: it is made or handed over after
    /// construction, and the controller asks for this once.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "The spawn it answers with remaps entity references by reflection; see PrefabEntityRefs.")]
    private Func<Scene, Guid, NetworkId, EntityHandle> MakeSpawnResolver() =>
        (scene, prefab, id) => ResolveNetworkPrefab(Resources, scene, prefab);

    /// Enters a preset role at startup. None leaves it offline.
    private void ApplyNetworkStartup(ApplicationRun instance)
    {
        switch (m_netStartup.Role)
        {
            case NetworkRole.Server:
                _ = instance.StartServer(m_netStartup.ListenPort, m_netStartup.Dedicated);
                break;

            case NetworkRole.Client:
                _ = instance.Connect(m_netStartup.ServerHost, m_netStartup.ServerPort);
                break;

            default:
                break;
        }
    }
}
