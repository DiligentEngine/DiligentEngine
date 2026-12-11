using System;
using System.Collections.Generic;
using Diligent.Behavior;
using Diligent.Behavior.Resource;
using Diligent.Engine.Behavior;
using Diligent.Engine.Input;
using Diligent.Input;
using Diligent.Net.Manager;
using Diligent.Net.Tls;
using Diligent.Net.Tls.MbedTls;
using Diligent.Http.Client;
using Diligent.Run;
using Diligent.Scenes;

namespace Diligent.Engine.Run;

/// ONE running game, as an object.
///
/// It owns a scene group, that group's event bus, this run's input runtime, its networking, its
/// saves and its time scale. A player owns one; an editor owns an array of them, which is what
/// makes several games in flight at once, and a headless dedicated server beside them, possible at
/// all.
///
/// The scene is CREATED BY THE CALLER and paired in, and the app keeps its own policy: what to
/// load, and what to do to a scene once it is live. What lives here is the orchestration both of
/// those would otherwise hand roll identically.
///
/// A GAME reaches it as the run's own service, so the instance its calls land on is the one that
/// started its code and never another's. Its verbs are the level loads, the exit, the time scale
/// and the run bus, which is what a run behaviour drives boot and level flow with.
///
/// It IS its run, through RunBase: its id, name, sessions, event bus, and what it owns registered
/// on it, so others reach those through the run.
public sealed partial class ApplicationRun : RunBase, IRunInput
{
    /// The loads in flight, keyed by ticket. An entry lives only while its load is IN FLIGHT or has
    /// FAILED: a successful activation RETIRES its entry, and a retired ticket then reads terminal
    /// safe through the unknown ticket fallback, which is exactly the answer after activation
    /// anyway. A failed one lingers so the failure stays truthful, and failures are exceptional, so
    /// this stays bounded across level changes.
    private readonly List<TrackedLoad> m_loads = [];

    /// This run's scenes, ticked once registered with the scene subsystem.
    private readonly SceneManager m_sceneManager = new SceneManager();

    /// This run's networking, which outlives every endpoint it opens.
    private readonly NetworkController m_network = new NetworkController();

    /// This run's HTTP. Its client is made on the first request, pumped by TickBehavior and reset
    /// by StopRunBehavior.
    private readonly RunHttp m_http = new RunHttp();

    /// The quality levels and present modes this run offers: the host fills them.
    private readonly QualityLevels m_quality = new QualityLevels();

    private readonly DisplayOptions m_display = new DisplayOptions();

    /// This run's action state, so one instance's input never reaches another's.
    private readonly ActionRuntime m_inputRuntime = new ActionRuntime();

    /// The player's rebinding of the action runtime, kept in the saves' global store.
    private readonly PlayerBindings m_bindings = new PlayerBindings();

    /// This run's behaviour host: the context this run's behaviours and its run behaviour share.
    private readonly BehaviorRunHost m_runHost = new BehaviorRunHost();

    /// `Input` to this run, over this run's action runtime alone.
    private readonly RunInput m_input;

    /// This run's saves.
    private readonly RunSaves m_saves = new RunSaves();

    /// The run bus subscriptions the run behaviour's declared names took.
    private readonly Dictionary<string, uint> m_behaviorSubscriptions =
        new Dictionary<string, uint>(StringComparer.Ordinal);

    /// BORROWED: the current scene, which the group owns.
    private Scene? m_scene;

    /// The platform's TLS backend for this run, made on first use: https requests and wss joins
    /// check with it.
    private ITlsBackend? m_tls;

    /// BORROWED: the viewport or the shell's devices. Null means no input at all.
    private IInputSourceProvider? m_inputSource;

    /// Only ever grows, so a ticket never aliases a retired one.
    private int m_nextTicket;

    /// The orchestrator: the run behaviour. Null when none runs.
    private RunBehavior? m_behavior;

    /// BORROWED: the resource manager owns the product.
    private BehaviorClass? m_behaviorClass;

    /// Why the last run behaviour stopped on its own: the hook it faulted in and its reason, or why
    /// it did not start. Empty while it runs or after a clean stop; a start clears it.
    private string m_behaviorFault = string.Empty;

    /// Seconds of frames TickBehavior has run since ResetRunClock: the host's delta, NOT scaled by
    /// the context's, the run's or the scene's time scale, so it keeps going while the game pauses
    /// its scene with a time scale of nought (a menu over a paused scene still takes clicks).
    private double m_runTime;

    /// The host's delta of the last TickBehavior, before any time scale.
    private float m_realDelta;

    private Action<Scene>? m_activationPolicy;

    private Func<Guid, SceneLoadHandle>? m_sceneLoader;

    private Action<int>? m_exitRequest;

    private Action<bool>? m_profilerOverlay;

    private Func<bool>? m_profilerAvailable;

    private bool m_headless;

    public ApplicationRun()
        : base("Game")
    {
        // This instance IS the run: its scenes carry it, so their bus is the run's (ONE object,
        // nothing relaying between them) and run scoped systems (audio) group them by it. Set on
        // the GROUP, so each scene has it as it is created, before its systems bind.
        m_sceneManager.SetSceneRun(this);
        m_input = new RunInput(m_inputRuntime, m_bindings);

        // Every context of this run finds this run's services through the run (its input, its
        // saves, its HTTP, its networking), a behaviour's as much as the run behaviour's.
        m_runHost.OwningRun = this;

        // The run's HTTP client is made on its first request, and https and a wss join use the
        // run's TLS backend, made when first needed.
        m_http.SetFactory(() => HttpClients.Create(TlsBackend));
        m_network.TlsBackendSource = () => TlsBackend;

        // An endpoint a message's handler releases inside its pump is disposed at the run's flush.
        m_network.SetMutations(Mutations);

        // What the run owns and others reach through it (RunServices.Get): borrowed, fields all.
        _ = Register<ApplicationRun>(this);
        _ = Register<RunInput>(m_input);
        _ = Register<NetworkController>(m_network);

        // How the engine's network subsystem reaches it, below this library.
        _ = Register<INetworkController>(m_network);
        _ = Register<ActionRuntime>(m_inputRuntime);

        // The input subsystem drives it as the frame begins.
        _ = Register<IRunInput>(this);
        _ = Register<RunSaves>(m_saves);

        // The run input's rebinding.
        _ = Register<PlayerBindings>(m_bindings);
        m_bindings.SetStore(m_saves.Global.Bindings, () => m_saves.Global.MarkChanged());
        _ = Register<BehaviorRunHost>(m_runHost);
        _ = Register<RunHttp>(m_http);
        _ = Register<QualityLevels>(m_quality);
        _ = Register<DisplayOptions>(m_display);

        // Then the services contributed from outside (a plugin's per run state).
        RunServiceContributions.Global.Attach(this);
    }

    /// The platform's TLS backend for this run, made on first use.
    ///
    /// The Beef compiled the browser out of this with `#if !BF_PLATFORM_WASM`, where there is no
    /// Mbed TLS and the page does TLS itself. The port has no browser host yet, so the backend is
    /// made unconditionally; the web player's half of this is owed with that host.
    public ITlsBackend? TlsBackend => m_tls ??= new MbedTlsBackend();

    /// This run's HTTP.
    public RunHttp Http => m_http;

    /// The quality levels this run offers; the host fills it.
    public QualityLevels Quality => m_quality;

    /// How the window presents; the host offers the modes and decides what a choice does.
    public DisplayOptions Display => m_display;

    /// The run's live scene, null until one is.
    public Scene? CurrentScene => m_scene;

    /// This instance has a live current scene, which is what a caller waits on rather than assuming
    /// one exists at launch.
    public bool SceneReady => m_scene != null;

    /// This run's scene group.
    public SceneManager Scenes => m_sceneManager;

    /// This run's behaviour host. The subsystem wires it; this run's scenes' behaviours and its run
    /// behaviour run on it.
    public BehaviorRunHost RunHost => m_runHost;

    /// This run's saves.
    public RunSaves Saves => m_saves;

    /// The player's bindings over the game's controls: rebinding, kept in the run's global store.
    public PlayerBindings Bindings => m_bindings;

    /// This run's action runtime.
    public ActionRuntime InputRuntime => m_inputRuntime;

    /// This run's networking controller, which is also what a game calls to host, join and send.
    public NetworkController Network => m_network;

    public NetworkManager? NetEndpoint => m_network.NetEndpoint;

    /// Simulated and behaviour driven, but NOT rendered by the host: no camera and no swapchain
    /// needed, which is what an in editor dedicated server is.
    public bool Headless
    {
        get => m_headless;
        set => m_headless = value;
    }

    /// This run's term in the time model: the delta a scene sees is the host's, times the context's
    /// scale, times THIS, times the scene's own. One by default, so a single instance collapses to
    /// the model without it. It is the scene GROUP's scale, so nought pauses the run's scenes,
    /// behaviours, physics and timers, while the run behaviour, whose update does not take this
    /// scale, keeps going and can resume.
    public float InstanceTimeScale
    {
        get => m_sceneManager.TimeScale;
        set => m_sceneManager.TimeScale = value;
    }

    /// Whether a run behaviour is running: instantiated and not faulted.
    public bool RunBehaviorRunning => m_behavior != null;

    /// Why the run behaviour stopped on its own; empty when it did not.
    public string RunBehaviorFault => m_behaviorFault;

    /// Seconds of frames since ResetRunClock, unscaled.
    public double RunTime => m_runTime;

    /// This frame's seconds before any time scale, the context's included. The run behaviour's
    /// update already ignores this run's time scale.
    public float RealDeltaTime => m_realDelta;

    /// Seconds of frames since the run started, unscaled.
    public float RealTime => (float)m_runTime;

    /// The live run behaviour, for a host that wants to read its state.
    public RunBehavior? Behavior => m_behavior;

    /// Pairs a scene in as the current one.
    public void SetScene(Scene? scene)
    {
        m_scene = scene;

        // Replication follows the current scene across loads.
        m_network.SetReplicatedScene(scene);

        // An ADOPTED scene belongs to this run too, and so shares its bus.
        scene?.SetRun(this);
    }

    public Scene? GetScene() => m_scene;

    /// Delivers this frame's queued events. Cascade bounded like a scene's, and safe with nothing
    /// subscribed.
    public void DrainRunEvents() => DrainEvents();

    /// Reads a property of the running run behaviour (a score, a lives count); false with none
    /// running or no such property.
    public bool TryGetRunBehaviorProperty(string name, out BehaviorValue value)
    {
        if (m_behavior == null)
        {
            value = BehaviorValue.None;
            return false;
        }

        return m_behavior.Properties.TryRead(name, out value);
    }

    /// A run's clock from zero: its time, and its real delta, which a start would otherwise read as
    /// the previous run's last frame.
    public void ResetRunClock()
    {
        m_runTime = 0;
        m_realDelta = 0;
    }

    /// Names this run's saves folder and reads its global store (the player's user data directory,
    /// a Game tab's project Editor/ folder). The run writes what changed when its behaviour stops.
    /// Empty: the global store is kept for the run only, and there are no slots. The player's
    /// bindings in the global store apply over the game's controls.
    public void SetSavesFolder(string folder)
    {
        m_saves.Open(folder);
        m_bindings.SetStore(m_saves.Global.Bindings, () => m_saves.Global.MarkChanged());
        m_bindings.Reapply();
    }

    /// This run's input source: an editor's gated viewport, or the player's shell devices.
    ///
    /// The runtime reads ONLY this source, which is what isolates input across surfaces: only the
    /// focused one reports anything. Null means no input.
    public void SetInputSource(IInputSourceProvider? source) => m_inputSource = source;

    /// Installs the action map. Each instance has its own runtime and its own copy. The player's own
    /// bindings, in the run's global store, lie over it.
    public void SetInputMap(InputMap map) => m_bindings.Install(m_inputRuntime, map);

    /// Evaluates the runtime against its source. The input subsystem calls it for every run as the
    /// frame begins (IRunInput). Nothing to do without a source.
    public void DriveInput(float deltaTime, float timeScale)
    {
        if (m_inputSource == null)
        {
            return;
        }

        m_inputRuntime.SetTimeScale(timeScale);

        // A capture takes its press before the actions read.
        m_bindings.Poll(m_inputSource);
        m_inputRuntime.Update(m_inputSource, deltaTime);
    }

    public bool StartServer(ushort port, bool dedicated) => m_network.StartServer(port, dedicated);

    public bool Connect(string host, ushort port) => m_network.Connect(host, port);

    public void StopNetworking() => m_network.StopNetworking();

    /// The run's end: its behaviour, then its scenes, whose behaviours live on the host, then the
    /// host itself.
    ///
    /// The Beef did this in a destructor, which ran AFTER the base's own teardown; the base is
    /// disposable here, so this runs first and then hands over, which is the same order: the
    /// services registered on the run are still there while the behaviour stops.
    protected override void Dispose(bool disposing)
    {
        if (!disposing)
        {
            base.Dispose(disposing);
            return;
        }

        RunServiceContributions.Global.Detach(this);

        // The input source is borrowed and may be gone by now, so the stop asks no pad of it to
        // stop rumbling.
        m_inputSource = null;

        // The host goes below whatever pins it, and the subsystem that installed its check may
        // already be gone at shutdown: the check is not asked again.
        m_runHost.TeardownCheck = null;
        StopRunBehavior();
        ClearScenes();
        m_runHost.Teardown();
        m_http.Dispose();
        m_network.Dispose();
        m_sceneManager.Dispose();
        base.Dispose(disposing);
    }

    /// One tracked load and the ticket it answers to.
    private struct TrackedLoad
    {
        public int Ticket;
        public SceneLoadHandle Handle;
    }
}
