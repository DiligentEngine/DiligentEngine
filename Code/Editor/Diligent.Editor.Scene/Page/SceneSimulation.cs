using System;
using System.Diagnostics.CodeAnalysis;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.Editor.Core;
using Diligent.Engine.Behavior;
using Diligent.Resource;
using Diligent.Run;
using Diligent.Scenes.Resource;

namespace Diligent.Editor.Scene;

/// A scene page's run: its Simulate's behaviours, screens and sounds. It holds a behaviour host and
/// nothing a game has besides (no input map, save, network or `Run` service), as Simulate has none
/// of those.
public sealed class SimulationRun : RunBase
{
    /// OWNED: the run's behaviours, registered among its services so its scenes' behaviours bind to
    /// it; they find this run's services through it.
    private readonly BehaviorRunHost m_behaviors = new BehaviorRunHost();

    public SimulationRun(string name)
        : base(name)
    {
        _ = Register(m_behaviors);
        m_behaviors.OwningRun = this;
    }

    public BehaviorRunHost Behaviors => m_behaviors;

    /// THE BEEF'S DESTRUCTOR did this: the run disposed while the host it registered still exists,
    /// the host's own teardown after. The subsystem that installed the host's check may be gone by
    /// now, so it is not asked again.
    public void Close()
    {
        Dispose();
        m_behaviors.TeardownCheck = null;
        m_behaviors.Teardown();
    }
}

/// Edit mode Simulate over a page's scene: a snapshot taken, the scene started and run, the page's
/// command stack locked meanwhile (runtime mutations do not belong on the edit history, and undoing
/// into entities the restore recreates is a guid minefield); paused, the simulation holds; stopped,
/// the scene stops and the snapshot is restored into the same scene, so the scene the page holds
/// stays the one it had and the guid keyed selection resolves again (what the run spawned drops
/// out). The game's UI stays not interactive meanwhile: Simulate's pointer serves selection and the
/// camera, the Game tab is the interactive run. Out of the page's class, so the page stays the view
/// and this the run.
///
/// The page's scene belongs to a run of its own (SimulationRun), as a game's scenes belong to the
/// game's: its behaviours run on the run's host, and what they put on screen and play is the run's,
/// ended when the run's session stops. Each Simulate is one session of the run; edit mode is
/// between sessions. The run lives as long as the page, so its scenes always carry it.
[SuppressMessage("Reliability", "CA1001",
    Justification = "The run lives as long as the page; Close ends it, as the Beef's destructor did.")]
public sealed class SceneSimulation
{
    private readonly SimulationRun m_run;
    private SceneSnapshot? m_snapshot;
    private bool m_running;
    private bool m_paused;

    /// The run named `name` (the page's title).
    public SceneSimulation(string name) => m_run = new SimulationRun(name);

    /// The page's run: its scenes carry it whether or not a Simulate is under way.
    public SimulationRun Run => m_run;

    public bool IsRunning => m_running;

    public bool IsPaused => m_paused;

    /// The page closing: the run goes with it.
    public void Close() => m_run.Close();

    /// Snapshots `scene` and runs it, `commands` locked; false when it runs already or the snapshot
    /// failed (said in the log).
    [RequiresUnreferencedCode("A scene snapshot reads its components by reflection.")]
    public bool Start(Diligent.Scenes.Scene scene, EditorCommandStack commands)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(commands);

        if (m_running)
        {
            return false;
        }

        m_snapshot = SceneSnapshot.Capture(scene);
        if (m_snapshot == null)
        {
            GlobalLogger.Log(LogLevel.Error,
                $"Editor: Simulate: scene snapshot capture failed");
            return false;
        }

        // The session first, so the scene starts inside it.
        m_run.Start();
        scene.Start();
        scene.SetSimulationEnabled(true);
        commands.IsLocked = true;
        m_running = true;
        m_paused = false;
        return true;
    }

    /// Builds the scene as it was when Simulate started into `into`, an empty scene (a save during
    /// Simulate writes that, not what the run changed). NotFound when not running.
    [RequiresUnreferencedCode("A scene snapshot reads its components by reflection.")]
    public Result RestoreStartInto(Diligent.Scenes.Scene into)
    {
        if (!m_running || (m_snapshot == null))
        {
            return Result.Fail(ErrorCode.NotFound);
        }

        return m_snapshot.Restore(into);
    }

    /// Holds or resumes a running simulation (the per frame freeze, not the start and stop callbacks
    /// the systems get on the big transitions); the run pauses with it.
    public void Pause(Diligent.Scenes.Scene scene, bool paused)
    {
        ArgumentNullException.ThrowIfNull(scene);

        if (!m_running)
        {
            return;
        }

        m_paused = paused;
        scene.SetSimulationEnabled(!paused);
        m_run.SetPaused(paused);
    }

    /// Stops and restores the snapshot into `scene`, its resources resolved through `resources`
    /// (null: none), `commands` unlocked. The run's session ends last, after the scene's behaviours
    /// have stopped, taking down what they left on screen and playing.
    [RequiresUnreferencedCode("A scene snapshot reads its components by reflection.")]
    public void Stop(Diligent.Scenes.Scene scene, EditorCommandStack commands,
        ResourceManager? resources)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(commands);

        if (!m_running)
        {
            return;
        }

        scene.Stop();
        if (m_snapshot != null)
        {
            if (m_snapshot.Restore(scene, resources).IsError)
            {
                GlobalLogger.Log(LogLevel.Error,
                    $"Editor: Simulate: snapshot restore failed");
            }

            m_snapshot = null;
        }

        scene.SetSimulationEnabled(false);
        commands.IsLocked = false;
        m_running = false;
        m_paused = false;
        m_run.Stop();
    }

    /// A page closing with its scene running: the scene stops and the session ends, with no restore
    /// (the scene is going).
    public void Abandon(Diligent.Scenes.Scene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);

        if (!m_running)
        {
            return;
        }

        scene.Stop();
        m_snapshot = null;
        m_running = false;
        m_paused = false;
        m_run.Stop();
    }
}
