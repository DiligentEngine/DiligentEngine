using System.Collections.Generic;
using Diligent.Core;
using Diligent.Engine.Behavior;
using Diligent.Input;
using Diligent.Run;
using Diligent.Scenes;
using Diligent.Shell;
using Xunit;

using static Diligent.Core.IO.FileSystem;

namespace Diligent.Engine.Run.Tests;

/// The running game as an object: its scene group, its bus, its input, and the load orchestration
/// it owns.
public sealed class ApplicationRunTests
{
    /// The run clock counts frames whether or not a run behaviour runs: a project with only scene
    /// behaviours is still a run, and a playtest times its input by this clock.
    [Fact]
    public void TheRunClockCountsFramesWithoutARunBehavior()
    {
        using ApplicationRun instance = new ApplicationRun();
        Assert.False(instance.RunBehaviorRunning);
        for (int i = 0; i < 5; i++)
        {
            instance.TickBehavior(1.0f / 60.0f, 1.0f);
        }

        Assert.True(System.Math.Abs(instance.RunTime - (5.0 / 60.0)) < 1e-6,
            instance.RunTime.ToString(System.Globalization.CultureInfo.InvariantCulture));
        instance.ResetRunClock();
        Assert.Equal(0.0, instance.RunTime);
    }

    /// A contributed service is installed in every run, live ones included, steps with its frame
    /// (not while paused), and leaves every run with its contribution.
    [Fact]
    public void AContributedServiceIsInEveryRunStepsWithItsFrameAndLeavesWithItsContribution()
    {
        RunServiceContributions contributions = RunServiceContributions.Global;
        Assert.True(
            contributions.Add(new RunServiceContribution("nothing", null!, InstallStepCounter))
                == 0, "no type: nothing added");
        Assert.True(
            contributions.Add(new RunServiceContribution("nothing", typeof(StepCounter), null!))
                == 0, "no install: nothing added");

        // Made before the contribution: installed as it is added.
        using ApplicationRun before = new ApplicationRun();
        ulong token = contributions.Add(
            new RunServiceContribution("step_counter", typeof(StepCounter), InstallStepCounter));
        Assert.NotEqual(0ul, token);
        Assert.NotNull(before.Get<StepCounter>());
        {
            // Made after: installed as it is made.
            using ApplicationRun after = new ApplicationRun();
            Assert.NotNull(after.Get<StepCounter>());
            after.Start();

            // No run behaviour: its services still step.
            after.TickBehavior(0.25f, 1.0f);
            after.TickBehavior(0.25f, 1.0f);
            Assert.Equal(2, after.Get<StepCounter>()!.Frames);
            Assert.True(System.Math.Abs(after.Get<StepCounter>()!.Seconds - 0.5f) < 1e-6f);
            after.SetPaused(true);

            // Paused: not stepped.
            after.TickBehavior(0.25f, 1.0f);
            Assert.Equal(2, after.Get<StepCounter>()!.Frames);
        }

        // The plugin unloading: out of every live run.
        contributions.Remove(token);
        Assert.Null(before.Get<StepCounter>());
        using ApplicationRun later = new ApplicationRun();
        Assert.Null(later.Get<StepCounter>());
    }

    /// The player's rebinding is kept in the run's save and lies over the game's controls the next
    /// run, whether the map is installed before the save opens or after.
    [Fact]
    public void ThePlayersRebindingIsKeptInTheSaveAndLiesOverTheControlsTheNextRun()
    {
        const string Scratch = "scratch_run_bindings";
        _ = RemoveDirectoryRecursive(Scratch);
        Assert.True(CreateDirectory(Scratch));
        try
        {
            string path = Core.IO.Path.Join(Scratch, "game.saves");
            Binding space = new Binding { Code = (uint)KeyCode.Space };
            Binding j = new Binding { Code = (uint)KeyCode.J };
            InputMap map = new InputMap();
            ActionSet gameplay = new ActionSet { Name = "Gameplay" };
            InputAction jump = new InputAction { Name = "Jump" };
            jump.Bindings.Add(space);
            gameplay.Actions.Add(jump);
            map.Sets.Add(gameplay);

            {
                using ApplicationRun run = new ApplicationRun();
                run.SetSavesFolder(path);
                run.SetInputMap(map);
                _ = run.Saves.Global.Values.SetInt("runs", 1);
                Assert.True(run.Bindings.Set(string.Empty, "Jump", j));
                Assert.True(run.Saves.Global.HasChanges);
                Assert.True(run.Saves.Flush());
            }

            {
                // The map installed before the save opens: the save's bindings apply as it opens.
                using ApplicationRun run = new ApplicationRun();
                run.SetInputMap(map);
                Assert.Equal((uint)KeyCode.Space,
                    run.InputRuntime.FindAction("Gameplay", "Jump")!.Bindings[0].Code);
                run.SetSavesFolder(path);
                Assert.Equal(j.Code,
                    run.InputRuntime.FindAction("Gameplay", "Jump")!.Bindings[0].Code);
                Assert.True(run.Saves.Global.Values.GetInt("runs", 0) == 1,
                    "the values beside them");
            }
        }
        finally
        {
            _ = RemoveDirectoryRecursive(Scratch);
        }
    }

    [Fact]
    public void AFreshInstanceIsIdleAndOwnsAUsableGroup()
    {
        using ApplicationRun instance = new ApplicationRun();
        Assert.Equal(1.0f, instance.InstanceTimeScale);

        instance.InstanceTimeScale = 0.5f;
        Assert.Equal(0.5f, instance.InstanceTimeScale);
        Assert.Null(instance.GetScene());
        Assert.False(instance.SceneReady);

        Assert.Equal(0, instance.Scenes.SceneCount);
        Scene level = instance.Scenes.CreateScene("L1");
        Assert.NotNull(level);
        Assert.Equal(1, instance.Scenes.SceneCount);
        Assert.Same(level, instance.Scenes.CurrentScene);
    }

    [Fact]
    public void EachInstancesInputReadsOnlyItsOwnSource()
    {
        // Each instance has its OWN runtime bound to its OWN source, so one surface's keys never
        // reach another's game. The same map and the same key, two sources, and only the one
        // actually holding it fires.
        using ApplicationRun a = new ApplicationRun();
        using ApplicationRun b = new ApplicationRun();

        OneKeySource sourceA = new OneKeySource { Key = KeyCode.H, Down = true };
        OneKeySource sourceB = new OneKeySource { Key = KeyCode.H, Down = false };

        a.SetInputSource(sourceA);
        a.SetInputMap(MakeFireMap(KeyCode.H));
        b.SetInputSource(sourceB);
        b.SetInputMap(MakeFireMap(KeyCode.H));

        a.DriveInput(0.016f, 1.0f);
        b.DriveInput(0.016f, 1.0f);

        Assert.True(a.InputRuntime.IsDown(a.InputRuntime.Resolve("fire")));
        Assert.False(b.InputRuntime.IsDown(b.InputRuntime.Resolve("fire")));

        // And the other way round, so this is isolation rather than an accident of order.
        sourceA.Down = false;
        sourceB.Down = true;

        a.DriveInput(0.016f, 1.0f);
        b.DriveInput(0.016f, 1.0f);

        Assert.False(a.InputRuntime.IsDown(a.InputRuntime.Resolve("fire")));
        Assert.True(b.InputRuntime.IsDown(b.InputRuntime.Resolve("fire")));
    }

    [Fact]
    public void AScriptedTimelineDrivesOnlyItsOwnInstancesActions()
    {
        // A playtest's timeline through the project's map, as a player's keys would go: the driven
        // instance's action follows the timeline, the other instance never sees it.
        using ApplicationRun a = new ApplicationRun();
        using ApplicationRun b = new ApplicationRun();
        ScriptedInputSource scripted = new ScriptedInputSource();
        OneKeySource idle = new OneKeySource { Key = KeyCode.H };
        a.SetInputSource(scripted);
        a.SetInputMap(MakeFireMap(KeyCode.H));
        b.SetInputSource(idle);
        b.SetInputMap(MakeFireMap(KeyCode.H));

        // Names are the enums' own, any case.
        Assert.True(ScriptedInputSource.ParseKey("h", out KeyCode key) && (key == KeyCode.H));
        Assert.True(ScriptedInputSource.ParseKey("Space", out key) && (key == KeyCode.Space));
        Assert.True(ScriptedInputSource.ParseKey("leftshift", out key)
            && (key == KeyCode.LeftShift));
        Assert.False(ScriptedInputSource.ParseKey("Hyper", out key));
        Assert.True(ScriptedInputSource.ParsePadAxis("LeftX", out GamepadAxis axis)
            && (axis == GamepadAxis.LeftX));

        ScriptedInput down = new ScriptedInput
        {
            Kind = ScriptedInputKind.Key,
            Key = KeyCode.H,
            Down = true,
            At = 0.1,
        };
        ScriptedInput up = down;
        up.Down = false;
        up.At = 0.3;

        // Out of order on purpose: the timeline sorts.
        Assert.True(scripted.Add(up));
        Assert.True(scripted.Add(down));
        ScriptedInput badPad = new ScriptedInput
        {
            Kind = ScriptedInputKind.PadAxis,
            Gamepad = ScriptedInputSource.MaxGamepads,
        };
        Assert.False(scripted.Add(badPad));

        ActionRef fireA = a.InputRuntime.Resolve("fire");
        ActionRef fireB = b.InputRuntime.Resolve("fire");
        scripted.Advance(0.05);
        a.DriveInput(0.016f, 1.0f);
        b.DriveInput(0.016f, 1.0f);
        Assert.True(!a.InputRuntime.IsDown(fireA), "not yet");
        scripted.Advance(0.12);
        a.DriveInput(0.016f, 1.0f);
        b.DriveInput(0.016f, 1.0f);
        Assert.True(a.InputRuntime.IsDown(fireA));
        Assert.True(a.InputRuntime.WasPressed(fireA));
        Assert.True((scripted.Events.Length == 1)
            && (scripted.Events[0].Kind == InputEventKind.KeyDown));
        Assert.True(!b.InputRuntime.IsDown(fireB),
            "the other instance never sees the timeline");
        scripted.Advance(0.2);
        a.DriveInput(0.016f, 1.0f);
        Assert.True(a.InputRuntime.IsDown(fireA) && !a.InputRuntime.WasPressed(fireA),
            "held, no new edge");
        scripted.Advance(0.31);
        a.DriveInput(0.016f, 1.0f);
        Assert.False(a.InputRuntime.IsDown(fireA));
        Assert.True(scripted.Finished);

        // A press and its release inside one frame still reads as a press.
        ScriptedInputSource quick = new ScriptedInputSource();
        ScriptedInput tap = down;
        tap.At = 0.01;
        ScriptedInput untap = up;
        untap.At = 0.02;
        _ = quick.Add(tap);
        _ = quick.Add(untap);

        // Both inside one frame.
        quick.Advance(0.025);
        Assert.True(quick.Keyboard!.IsKeyPressed(KeyCode.H)
            && quick.Keyboard.IsKeyReleased(KeyCode.H)
            && !quick.Keyboard.IsKeyDown(KeyCode.H));
        Assert.Equal(2, quick.Events.Length);

        // A run that ends holding a key lets go of it.
        ScriptedInputSource held = new ScriptedInputSource();
        _ = held.Add(down);
        held.Advance(1.0);
        Assert.True(held.Keyboard!.IsKeyDown(KeyCode.H));
        held.ReleaseAll();
        Assert.True(!held.Keyboard.IsKeyDown(KeyCode.H)
            && held.Keyboard.IsKeyReleased(KeyCode.H));
        Assert.True((held.Events.Length == 1)
            && (held.Events[0].Kind == InputEventKind.KeyUp));
    }

    /// An application run is its IRun: its scenes are on the run's own bus, and what it owns is
    /// reached through the run.
    [Fact]
    public void TheInstanceIsAnIRunItsScenesOnTheRunsBusItsServicesThroughTheRun()
    {
        using ApplicationRun instance = new ApplicationRun();
        IRun run = instance;
        Assert.NotEqual(0ul, run.Id);
        Assert.Equal(RunState.Idle, run.State);
        Scene level = instance.Scenes.CreateScene("L1");
        Assert.NotNull(level);
        Assert.True(ReferenceEquals(level.Events, run.Events), "one bus: the run's");
        Assert.Same(run, level.Run);

        Assert.Same(instance, RunServices.Get<ApplicationRun>(run));
        Assert.Same(instance.Network, RunServices.Get<NetworkController>(run));
        Assert.Same(instance.InputRuntime, RunServices.Get<ActionRuntime>(run));
        Assert.Same(instance.Saves, RunServices.Get<RunSaves>(run));
        Assert.Same(instance.RunHost, RunServices.Get<BehaviorRunHost>(run));
        Assert.Same(instance.Http, RunServices.Get<RunHttp>(run));

        // The facades the Beef registered as script services are these, by decision 35: the run's
        // input, and the two option mediators the host fills.
        Assert.Same(instance.Quality, RunServices.Get<QualityLevels>(run));
        Assert.Same(instance.Display, RunServices.Get<DisplayOptions>(run));

        instance.Start();
        instance.SetPaused(true);
        Assert.Equal(RunState.Paused, run.State);
        instance.Stop();
        Assert.Equal(RunState.Idle, run.State);
    }

    [Fact]
    public void TheRunBusDefersDeliversInOrderAndStaysPerInstance()
    {
        using ApplicationRun instance = new ApplicationRun();
        Messaging.EventBus bus = instance.Events;

        List<int> order = [];
        int received = 0;

        _ = bus.Subscribe(new StringHash("Ping"), payload =>
        {
            order.Add(1);
            received = (payload is int value) ? value : 0;
        });
        _ = bus.Subscribe(new StringHash("Ping"), payload => order.Add(2));

        bus.Publish(new StringHash("Ping"), 42);

        // Nothing fires before the drain: delivery is DEFERRED.
        Assert.Empty(order);

        instance.DrainRunEvents();
        Assert.Equal(2, order.Count);
        Assert.Equal(1, order[0]);
        Assert.Equal(2, order[1]);
        Assert.Equal(42, received);

        // A handler's own publish lands within the SAME drain.
        bool cascaded = false;
        _ = bus.Subscribe(new StringHash("First"),
            payload => bus.Publish(new StringHash("Second"), null));
        _ = bus.Subscribe(new StringHash("Second"), payload => cascaded = true);

        bus.Publish(new StringHash("First"), null);
        instance.DrainRunEvents();
        Assert.True(cascaded);

        // Two instances own INDEPENDENT buses.
        using ApplicationRun other = new ApplicationRun();
        int hitsA = 0;
        int hitsB = 0;

        _ = instance.Events.Subscribe(new StringHash("Only"), payload => hitsA++);
        _ = other.Events.Subscribe(new StringHash("Only"), payload => hitsB++);

        instance.Events.Publish(new StringHash("Only"), null);
        instance.DrainRunEvents();
        other.DrainRunEvents();

        Assert.Equal(1, hitsA);
        Assert.Equal(0, hitsB);
    }

    [Fact]
    public void CreatedScenesShareTheRunBus()
    {
        // Every scene the instance creates is in its run and so uses the run bus: a scene's events
        // and the run's are one object. A subscriber in one scene hears an emit from another with
        // no relay at all, delivered exactly once by the instance's drain: the scenes never drain
        // it themselves.
        using ApplicationRun instance = new ApplicationRun();
        Scene a = instance.CreateScene("A");
        Scene b = instance.CreateScene("B");
        Assert.Same(instance.Events, a.Events);
        Assert.Same(instance.Events, b.Events);

        int hits = 0;
        _ = a.Events!.Subscribe(new StringHash("Ping"), payload => hits++);
        b.Events!.Publish(new StringHash("Ping"), null);

        // Ticking the scenes must not deliver it.
        a.Update(0.016f);
        b.Update(0.016f);
        Assert.Equal(0, hits);

        instance.DrainRunEvents();
        Assert.Equal(1, hits);
    }

    [Fact]
    public void ClearScenesResetsTheGroupTimeScale()
    {
        using ApplicationRun instance = new ApplicationRun();
        _ = instance.Scenes.CreateScene("L1");

        // A game paused and then stopped: the group survives the stop on a persistent instance, so
        // a run scoped scale must not leak into the next play.
        instance.Scenes.TimeScale = 0.0f;
        Assert.Equal(0.0f, instance.Scenes.TimeScale);

        instance.ClearScenes();
        Assert.Equal(0, instance.Scenes.SceneCount);
        Assert.Equal(1.0f, instance.Scenes.TimeScale);
    }

    /// An instance IS its scenes' run: the scenes it creates and the ones it adopts carry it as
    /// their run key, which is what run scoped systems (audio) group them by.
    [Fact]
    public void AnInstanceIsItsScenesRun()
    {
        using ApplicationRun instance = new ApplicationRun();
        Scene created = instance.CreateScene("Created");
        Assert.Same(instance, created.Run);

        using Scene adopted = new Scene("Adopted");
        Assert.Null(adopted.Run);
        instance.SetScene(adopted);
        Assert.Same(instance, adopted.Run);
        Assert.True(ReferenceEquals(adopted.Events, instance.Events), "and its bus with it");

        // Not left holding the scene this case owns.
        instance.SetScene(created);
    }

    /// A map with one button action bound to one key.
    private static InputMap MakeFireMap(KeyCode key)
    {
        InputMap map = new InputMap();
        ActionSet set = new ActionSet { Name = "S" };
        InputAction action = new InputAction { Name = "fire", Kind = ActionKind.Button };
        action.Bindings.Add(new Binding
        {
            Source = BindingSource.Key,
            Code = (uint)key,
        });
        set.Actions.Add(action);
        map.Sets.Add(set);
        return map;
    }

    private static void InstallStepCounter(RunBase run) => _ = run.Add(new StepCounter());

    /// A per run service a contribution installs: it counts the frames it was stepped with.
    private sealed class StepCounter : IRunService
    {
        public int Frames;

        public float Seconds;

        public void OnRunUpdate(IRun run, float deltaTime)
        {
            Frames++;
            Seconds += deltaTime;
        }
    }
}
