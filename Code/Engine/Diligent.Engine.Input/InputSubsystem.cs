using System;
using Diligent.Input;
using Diligent.Run;
using Diligent.Runtime;
using Diligent.Shell;

namespace Diligent.Engine.Input;

/// The runtime hookup: it owns the action runtime and the device source, and evaluates it and every
/// run's once per frame, as the frame begins, before scenes step.
///
/// The provider seam is the play in editor story. The player hands over the shell's devices; an
/// editor's game tab hands over its viewport's gated facades, so an unfocused viewport forwards
/// nothing and the same map evaluates either way.
public sealed class InputSubsystem : Subsystem, IRunListener
{
    private readonly ShellInputSource m_shellSource;

    /// BORROWED: whoever installed it owns it, and clears it before it goes.
    private IInputSourceProvider? m_override;

    /// BORROWED: the runs whose `Input` names controls by this subsystem's input kind, from OnReady
    /// to OnShutdown.
    private IRunManager? m_runManager;

    /// A null device hub is tolerated: a headless run reads every device as released.
    public InputSubsystem(IInputManager? input)
    {
        m_shellSource = new ShellInputSource(input);
        ServiceFacade.InputKinds = InputKinds;
    }

    public ActionRuntime Runtime { get; } = new ActionRuntime();

    /// The kind of input in use (the pointer, the keyboard or a pad), from the active source each
    /// frame: the one the GUI's prompts and a game's describe follow.
    public InputKindTracker InputKinds { get; } = new InputKindTracker();

    /// The idle `Input` offered on the application's services: every action released and at rest
    /// rather than a fault on a missing service, for code outside every run (the editor's
    /// Simulate). A run's own, over its action runtime, comes first for that run. OWNED.
    public InputFacade ServiceFacade { get; } = new InputFacade(null);

    /// The raw shell devices as a source, for a host with no gated viewport to point at.
    public IInputSourceProvider ShellSource => m_shellSource;

    /// The active source's scene binding, or null when it is un-bound.
    ///
    /// The Beef compared an opaque `void*`; an object reference compares the same way and keeps
    /// this module free of Scene just as well.
    public object? BoundSceneKey { get; private set; }

    /// How an un-bound source routes. An editor sets this once at startup; the player keeps the
    /// default.
    public UnboundInputScenePolicy UnboundScenePolicy { get; set; } =
        UnboundInputScenePolicy.AllScenes;

    /// What actions evaluate against. The UI subsystem reads the SAME facades, so game UI sees
    /// viewport coordinates in an editor and window coordinates in the player without knowing which
    /// it is.
    public IInputSourceProvider ActiveSource => m_override ?? m_shellSource;

    /// After the GUI (-640), which marks what it takes on every runtime, and before physics (-600)
    /// and the scenes (-500), whose fixed steps run in their BeginFrame.
    public override int UpdateOrder => -620;

    public override void OnRegister(SubsystemManager manager)
    {
        base.OnRegister(manager);
        ArgumentNullException.ThrowIfNull(manager);
        manager.RegisterService(ServiceFacade);
        manager.RegisterService(InputKinds);
    }

    public override void OnUnregister()
    {
        if (Manager != null)
        {
            Manager.UnregisterService<InputFacade>();
            Manager.UnregisterService<InputKindTracker>();
        }

        base.OnUnregister();
    }

    // IRunListener: a run's `Input` names its controls by the input kind tracked here.
    public void OnRunCreated(IRun run) => PointRunInput(run, InputKinds);

    /// This subsystem's runtime, then each run's (the player's, the editor's Game tabs': the
    /// ActionRuntime a run holds as a service): the UI marks what it takes on every one (else a tap
    /// on a menu also reached the game's actions) and shows their touch controls. No runs here:
    /// this subsystem's runtime alone.
    public void ForEachActionRuntime(Action<ActionRuntime> visit)
    {
        ArgumentNullException.ThrowIfNull(visit);
        visit(Runtime);
        IRunManager? runs = Manager?.RunManager;
        runs?.ForEachRun(run =>
        {
            ActionRuntime? runtime = RunServices.Get<ActionRuntime>(run);
            if (runtime != null)
            {
                visit(runtime);
            }
        });
    }

    /// Installs a COPY of a map, from a cooked resource, a test, or written by hand.
    public void SetMap(InputMap map) => Runtime.SetMap(map);

    /// Overrides the device source. Null restores the shell devices.
    ///
    /// `boundSceneKey` is the PER SURFACE SCENE BINDING: the opaque identity of the scene this
    /// source represents, compared and never dereferenced, which is what keeps this module free of
    /// Scene. Bound, the UI pump routes pointer, keyboard and gamepad navigation to that scene's
    /// root alone, so two interactive scenes on overlapping coordinates can no longer cross route.
    /// Null leaves it to the policy.
    ///
    /// The binding RIDES the override, so clearing the provider clears it.
    public void SetSourceProvider(IInputSourceProvider? provider, object? boundSceneKey = null)
    {
        m_override = provider;
        BoundSceneKey = (provider != null) ? boundSceneKey : null;
    }

    /// Clears the override only if it currently points at `source`.
    ///
    /// A source about to go, a closing tab's viewport, calls this so the next pump cannot read a
    /// dead one. Guarded, so it never clears a DIFFERENT still open tab's active source.
    public void ClearSourceProviderIf(IInputSourceProvider source)
    {
        if (ReferenceEquals(m_override, source))
        {
            m_override = null;
            BoundSceneKey = null;
        }
    }

    /// Actions are evaluated as the frame begins, this subsystem's and every run's, so what a scene
    /// reads in its fixed steps and its update is this frame's input, not the last.
    public override void BeginFrame(float deltaTime)
    {
        float timeScale = Manager?.TimeScale ?? 1.0f;
        Runtime.SetTimeScale(timeScale);
        IInputSourceProvider devices = ActiveSource;
        InputKinds.Update(devices);
        Runtime.Update(devices, deltaTime);
        Manager?.RunManager?.ForEachRun(run =>
        {
            IRunInput? input = RunServices.Get<IRunInput>(run);
            input?.DriveInput(deltaTime, timeScale);
        });
    }

    protected override void OnReady()
    {
        if (Manager == null)
        {
            return;
        }

        m_runManager = Manager.RunManager;
        if (m_runManager != null)
        {
            m_runManager.Subscribe(this);

            // The runs made before this was ready name their controls by it too.
            m_runManager.ForEachRun(run => PointRunInput(run, InputKinds));
        }
    }

    protected override void OnShutdown()
    {
        if (m_runManager != null)
        {
            // The runs still alive let go of the tracker, which goes with this subsystem.
            m_runManager.ForEachRun(run => PointRunInput(run, null));
            m_runManager.Unsubscribe(this);
            m_runManager = null;
        }
    }

    /// Points `run`'s own `Input` (an application run's) at `kinds`; null: none.
    private static void PointRunInput(IRun run, InputKindTracker? kinds)
    {
        InputFacade? facade = RunServices.Get<InputFacade>(run);
        if (facade != null)
        {
            facade.InputKinds = kinds;
        }
    }
}
