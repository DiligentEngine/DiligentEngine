using Diligent.Core;
using Diligent.Run;
using Xunit;

namespace Diligent.Scenes.Tests;

/// A group of scenes: creation, the active set and the current scene, the assembly hooks, the
/// group time term, and the teardown.
public class SceneManagerTests
{
    [Fact]
    public void ScenesAreCreatedActivatedAndDestroyed()
    {
        using SceneManager manager = new SceneManager();
        Assert.Equal(0, manager.SceneCount);
        Assert.Null(manager.CurrentScene);

        Scene a = manager.CreateScene("A");
        Scene b = manager.CreateScene("B");
        Assert.NotNull(a);
        Assert.NotNull(b);
        Assert.Equal(2, manager.SceneCount);
        Assert.Equal(2, manager.ActiveScenes.Length);
        Assert.True(ReferenceEquals(manager.CurrentScene, a),
            "the first created becomes current");
        Assert.Same(b, manager.GetScene("B"));

        manager.CurrentScene = b;
        Assert.Same(b, manager.CurrentScene);

        manager.DestroyScene(a);
        Assert.Equal(1, manager.SceneCount);
        Assert.Null(manager.GetScene("A"));
        Assert.True(ReferenceEquals(manager.CurrentScene, b),
            "destroying another scene leaves current alone");

        manager.DestroyScene(b);
        Assert.Equal(0, manager.SceneCount);
        Assert.True(manager.CurrentScene == null, "destroying the current one clears it");
    }

    /// The hooks are how a scene gets assembled at all, and the manager itself knows nothing about
    /// what they do: the caller owns whatever they close over.
    [Fact]
    public void TheInstallAndUninstallHooksFireAroundEachScene()
    {
        using SceneManager manager = new SceneManager();
        int installed = 0;
        int removed = 0;

        manager.SetSceneInstaller(scene => installed++);
        manager.SetSceneUninstaller(scene => removed++);

        Scene scene = manager.CreateScene("S");
        Assert.Equal(1, installed);
        Assert.Equal(0, removed);

        manager.DestroyScene(scene);
        Assert.Equal(1, removed);
    }

    /// The group term of the time chain. Zero freezes the group and a NEGATIVE scale clamps to
    /// zero: a group pauses, it never runs backwards, and the clamp does not stick afterwards.
    [Fact]
    public void TheGroupTimeScaleFoldsIntoTheTickAndClampsAtZero()
    {
        using SceneManager manager = new SceneManager();
        Scene scene = manager.CreateScene("S");
        scene.Start();
        scene.SetSimulationEnabled(true);
        Assert.Equal(1.0f, manager.TimeScale);

        manager.BeginFrame(new FrameTime(0.016f, 1.0f, 1.0f, 1.0f, 0.0f));
        manager.Update(new FrameTime(0.016f, 1.0f, 1.0f, 1.0f, 0.0f));

        manager.TimeScale = 0.0f;
        manager.BeginFrame(new FrameTime(0.016f, 1.0f, 1.0f, 1.0f, 0.0f));
        manager.Update(new FrameTime(0.016f, 1.0f, 1.0f, 1.0f, 0.0f));
        Assert.Equal(0.0f, manager.TimeScale);

        manager.TimeScale = -2.0f;
        Assert.True(manager.TimeScale == 0.0f, "a negative scale pauses rather than rewinds");

        manager.TimeScale = 0.5f;
        Assert.True(manager.TimeScale == 0.5f, "and the clamp does not stick");
    }

    [Fact]
    public void ClearDestroysTheWholeGroupAndNotifies()
    {
        using SceneManager manager = new SceneManager();
        int installed = 0;
        int removed = 0;
        manager.SetSceneInstaller(scene => installed++);
        manager.SetSceneUninstaller(scene => removed++);

        _ = manager.CreateScene("A");
        _ = manager.CreateScene("B");
        Assert.Equal(2, installed);

        manager.Clear();
        Assert.Equal(0, manager.SceneCount);
        Assert.True(removed == 2, "every scene was notified, not just the last");
        Assert.Null(manager.CurrentScene);
    }

    /// Creating INACTIVE is what an asynchronous level load needs: the scene is owned and can be
    /// populated, but it does not tick, does not render and is not a spawn target until its
    /// resources have finalised.
    [Fact]
    public void AnInactiveSceneIsOwnedButNotTickedUntilActivated()
    {
        using SceneManager manager = new SceneManager();
        Scene scene = manager.CreateScene("loading", false);
        Assert.NotNull(scene);
        Assert.Equal(1, manager.SceneCount);
        Assert.Equal(0, manager.ActiveScenes.Length);
        Assert.False(manager.IsActive(scene));
        Assert.Null(manager.CurrentScene);

        manager.ActivateScene(scene);
        Assert.Equal(1, manager.ActiveScenes.Length);
        Assert.True(manager.IsActive(scene));
        Assert.Same(scene, manager.CurrentScene);

        // Idempotent: a second activate does not add it twice, which would tick it twice.
        manager.ActivateScene(scene);
        Assert.Equal(1, manager.ActiveScenes.Length);

        // Deactivating stops the ticking and clears current WITHOUT destroying anything.
        manager.DeactivateScene(scene);
        Assert.Equal(0, manager.ActiveScenes.Length);
        Assert.False(manager.IsActive(scene));
        Assert.Null(manager.CurrentScene);
        Assert.True(manager.SceneCount == 1, "still owned");

        manager.ActivateScene(scene);
        Assert.True(manager.IsActive(scene));

        // The default is still to activate.
        Scene normal = manager.CreateScene("default");
        Assert.True(manager.IsActive(normal));
        Assert.Equal(2, manager.ActiveScenes.Length);

        // A scene this manager does not own cannot be activated into its set: it would then tick
        // something it has no claim on and does not free.
        using Scene foreign = new Scene("foreign");
        manager.ActivateScene(foreign);
        Assert.False(manager.IsActive(foreign));
        Assert.Equal(2, manager.ActiveScenes.Length);
    }

    /// A scene system unhooks itself from what outlives the scene in its stop hook (a script
    /// system's handlers on a run's event bus). A running scene destroyed without a stop (a run
    /// loading the scene it is already in) left those handlers pointing at freed memory.
    [Fact]
    public void ARunningSceneIsStoppedBeforeItIsDestroyed()
    {
        using SceneManager manager = new SceneManager();
        Counter stops = new Counter();
        Scene running = manager.CreateScene("running");
        running.AddSystem<StopWitness>().Stops = stops;
        running.Start();
        manager.DestroyScene(running);
        Assert.True(stops.Value == 1, "stopped on the way out");

        // A scene that never started is not stopped (its systems never began).
        Scene idle = manager.CreateScene("idle");
        idle.AddSystem<StopWitness>().Stops = stops;
        manager.DestroyScene(idle);
        Assert.Equal(1, stops.Value);

        // A scene already stopped is not stopped twice.
        Scene stopped = manager.CreateScene("stopped");
        stopped.AddSystem<StopWitness>().Stops = stops;
        stopped.Start();
        stopped.Stop();
        Assert.Equal(2, stops.Value);
        manager.DestroyScene(stopped);
        Assert.Equal(2, stops.Value);

        // The group's teardown stops what still runs, too.
        Scene last = manager.CreateScene("last");
        last.AddSystem<StopWitness>().Stops = stops;
        last.Start();
        manager.Clear();
        Assert.True(stops.Value == 3, "a clear stops the running scenes it destroys");
    }

    /// Every scene a manager creates carries the run its owner set, before assembly, so a system
    /// sees its run at create; with none set, a scene is outside every run.
    [Fact]
    public void CreatedScenesCarryTheRunTheManagerWasGiven()
    {
        using SceneManager manager = new SceneManager();
        Scene loose = manager.CreateScene("Loose");
        Assert.True(loose.Run == null, "outside every run");

        using RunBase run = new RunBase("test");
        manager.SetSceneRun(run);
        Scene owned = manager.CreateScene("Owned");
        Assert.Same(run, owned.Run);
    }

    /// A scene destroyed from its own fixed step goes after the lane, which still steps it; one
    /// destroyed from a run bus handler goes at the run's flush, once however often it is asked.
    [Fact]
    public void ASceneDestroyedFromItsFixedStepOrARunHandlerGoesAfterOnce()
    {
        // Outlives the manager.
        using RunBase run = new RunBase("test");
        using SceneManager manager = new SceneManager();
        manager.SetSceneRun(run);
        Scene level = manager.CreateScene("self");
        SelfDestroyer destroyer = level.AddSystem<SelfDestroyer>();
        destroyer.Manager = manager;

        // Two fixed steps of a quarter second each; the destroy waits for both.
        manager.BeginFrame(new FrameTime(0.5f, 1.0f, 1.0f, 1.0f, 0.25f));
        Assert.True(destroyer.AliveAfterAsk, "the step still saw its scene");
        Assert.True(destroyer.Steps == 2, "the lane stepped the scene to its end");
        Assert.True(manager.SceneCount == 0, "destroyed once the lane was done");

        // From a run bus handler, asked twice: destroyed once, at the flush.
        Scene other = manager.CreateScene("other");
        int countInHandler = -1;
        run.Events.Subscribe(new StringHash("leave"), payload =>
        {
            manager.DestroyScene(other);
            manager.DestroyScene(other);
            countInHandler = manager.SceneCount;
        });
        run.Events.Publish(new StringHash("leave"), default);
        run.DrainEvents();
        Assert.True(countInHandler == 1, "still there inside the handler");
        Assert.Equal(0, manager.SceneCount);
    }

    /// Scenes stepped with the app's catch-up cap, whatever MaxFixedStepsPerFrame said, rather
    /// than a fixed four.
    [Fact]
    public void AFramesCatchUpCapIsTheAppsNotAFixedFour()
    {
        using SceneManager manager = new SceneManager();
        Scene scene = manager.CreateScene("steps");

        // A second behind.
        manager.BeginFrame(new FrameTime(1.0f, 1.0f, 1.0f, 1.0f, 1.0f / 60.0f, 8));
        Assert.True(scene.MaxFixedSteps == 8, $"cap {scene.MaxFixedSteps}");
        manager.Clear();
    }

    /// Counts stops into a counter that outlives the scene (the system goes with it).
    private sealed class StopWitness : SceneSystem
    {
        public Counter? Stops { get; set; }

        public override void OnSceneStopped()
        {
            if (Stops != null)
            {
                Stops.Value++;
            }
        }
    }

    /// Destroys its own scene from the fixed step, as a level load from a fixed update does.
    ///
    /// The Beef kept its state in STATICS, because its system could not be reached from the test
    /// once added. The C# AddSystem hands the system back, so the state is the instance's and two
    /// of these cannot tread on each other.
    private sealed class SelfDestroyer : SceneSystem
    {
        public SceneManager? Manager { get; set; }

        public int Steps { get; private set; }

        public bool AliveAfterAsk { get; private set; }

        public override void OnFixedUpdate(float fixedDeltaTime)
        {
            Steps++;
            if (Steps != 1)
            {
                return;
            }

            Manager?.DestroyScene(Scene);

            // Still there for the rest of the lane.
            AliveAfterAsk = Scene?.Name == "self";
        }
    }
}
