using System.Collections.Generic;
using Diligent.Input;
using Diligent.Run;
using Diligent.Runtime;
using Diligent.Shell;
using Xunit;

namespace Diligent.Engine.Input.Tests;

/// The runtime hookup around the action runtime: which source is active, and the scene the active
/// source speaks for.
public sealed class InputSubsystemTests
{
    /// The subsystem offers its idle `Input` on the application's services while it is registered.
    [Fact]
    public void TheIdleInputIsTheApplicationsServiceWhileRegistered()
    {
        using SubsystemManager context = new SubsystemManager();
        InputSubsystem input = new InputSubsystem(null);
        _ = context.RegisterSubsystem(input);
        Assert.Same(input.ServiceFacade, context.FindService(typeof(InputFacade)));
        Assert.True(!input.ServiceFacade.IsDown("jump"), "idle: every action released");
        context.RemoveSubsystem<InputSubsystem>();
        Assert.True(context.FindService(typeof(InputFacade)) == null, "gone as it leaves");
    }

    /// The binding rides the override rather than being set on its own, so a source and the scene
    /// it represents can never disagree.
    [Fact]
    public void ThePerSurfaceSceneBindingRidesTheSourceOverride()
    {
        InputSubsystem input = new InputSubsystem(null);
        Assert.Null(input.BoundSceneKey);
        Assert.True(input.UnboundScenePolicy == UnboundInputScenePolicy.AllScenes,
            "the player's default");

        StubSource devices = new StubSource();

        // Any stable identity serves as a key; the Beef compared an address.
        object sceneStandIn = new object();
        input.SetSourceProvider(devices, sceneStandIn);
        Assert.Same(sceneStandIn, input.BoundSceneKey);
        Assert.Same(devices, input.ActiveSource);

        // Re-setting without a scene UN-binds: the tab stops playing, its provider stays.
        input.SetSourceProvider(devices, null);
        Assert.Null(input.BoundSceneKey);

        // Clearing the provider always clears the binding, since the shell source is un-bound by
        // definition.
        input.SetSourceProvider(devices, sceneStandIn);
        input.SetSourceProvider(null, sceneStandIn);
        Assert.Null(input.BoundSceneKey);

        input.UnboundScenePolicy = UnboundInputScenePolicy.ScreenTierOnly;
        Assert.Equal(UnboundInputScenePolicy.ScreenTierOnly, input.UnboundScenePolicy);
    }

    /// A closing tab clears its own source before it goes, and must not disturb a different one
    /// that is still open.
    [Fact]
    public void ClearSourceProviderIfDropsOnlyItsOwnDanglingOverride()
    {
        InputSubsystem input = new InputSubsystem(null);
        StubSource tabA = new StubSource();
        StubSource tabB = new StubSource();
        object keyA = new object();

        input.SetSourceProvider(tabA, keyA);
        Assert.Same(tabA, input.ActiveSource);

        // A NON active tab closing leaves the active override alone.
        input.ClearSourceProviderIf(tabB);
        Assert.Same(tabA, input.ActiveSource);
        Assert.Same(keyA, input.BoundSceneKey);

        // The ACTIVE tab closing drops the override and its binding, and the active source falls
        // back to the always valid shell one, so the next pump cannot read a dead source.
        input.ClearSourceProviderIf(tabA);
        Assert.NotSame(tabA, input.ActiveSource);
        Assert.Null(input.BoundSceneKey);

        // Idempotent once cleared.
        input.ClearSourceProviderIf(tabA);
        Assert.NotSame(tabA, input.ActiveSource);
    }

    /// The runtimes in play: the subsystem's own, then each run's (an application run's, the
    /// ActionRuntime it holds as a service), found through the runs on its subsystem manager, so
    /// the UI's consumption and the touch guide reach the game too.
    [Fact]
    public void EveryRuntimeInPlayIsReached()
    {
        InputSubsystem input = new InputSubsystem(null);
        int seen = 0;
        input.ForEachActionRuntime(runtime =>
        {
            Assert.Same(input.Runtime, runtime);
            seen++;
        });
        Assert.True(seen == 1, "no runs: its own alone");

        ActionRuntime first = new ActionRuntime();
        ActionRuntime second = new ActionRuntime();
        using RunRegistry runs = new RunRegistry();
        using TestRun runA = new TestRun();
        using TestRun runB = new TestRun();
        _ = runA.Register<ActionRuntime>(first);
        _ = runB.Register<ActionRuntime>(second);
        runs.Add(runA);
        runs.Add(runB);

        // Registered, so the context drives it and finds the runs for it.
        using SubsystemManager context = new SubsystemManager();
        _ = context.RegisterSubsystem(input);
        context.SetRunManager(runs);
        List<ActionRuntime> order = [];
        input.ForEachActionRuntime(order.Add);
        Assert.Equal(3, order.Count);
        Assert.Same(input.Runtime, order[0]);
        Assert.Same(first, order[1]);
        Assert.Same(second, order[2]);
    }

    /// Actions were evaluated in Update at order 0 (and a game's in the app's update, later still),
    /// after the scenes had stepped and updated on the last frame's input.
    [Fact]
    public void ActionsAreEvaluatedAsTheFrameBeginsTheSubsystemsAndEveryRuns()
    {
        using RunRegistry runs = new RunRegistry();
        using InputRun run = new InputRun();
        run.Runtime.SetMap(JumpAndConfirm());
        run.Runtime.DisableSet("Menu");
        runs.Add(run);

        using SubsystemManager context = new SubsystemManager();
        InputSubsystem input = new InputSubsystem(null);
        _ = context.RegisterSubsystem(input);
        context.SetRunManager(runs);
        PadSource devices = new PadSource();
        input.SetSourceProvider(devices);
        input.SetMap(JumpAndConfirm());
        input.Runtime.DisableSet("Menu");

        devices.Gamepad.Pressed = GamepadButton.South;
        run.Devices.Gamepad.Pressed = GamepadButton.South;
        context.BeginFrame(1.0f / 60.0f);
        Assert.True(input.Runtime.WasPressed(input.Runtime.Resolve("Jump")),
            "the subsystem's, at BeginFrame");
        Assert.True(run.Runtime.WasPressed(run.Runtime.Resolve("Jump")), "and the run's");

        // Before the scenes, which step in their BeginFrame at -500, and after the GUI (-640),
        // which marks what it takes on every runtime first.
        Assert.True((input.UpdateOrder < -500) && (input.UpdateOrder > -640));
        context.RemoveSubsystem<InputSubsystem>();
    }

    /// The subsystem tracks the input kind from its active source, before its actions read, and
    /// offers the tracker on the application's services while it is registered.
    [Fact]
    public void TheSubsystemTracksTheInputKindFromItsActiveSource()
    {
        PadSource devices = new PadSource();
        InputSubsystem input = new InputSubsystem(null);
        input.SetSourceProvider(devices);
        input.BeginFrame(1.0f / 60.0f);
        Assert.True(input.InputKinds.Kind == InputKind.Pointer, "nothing deliberate yet");
        devices.Gamepad.Pressed = GamepadButton.South;
        input.BeginFrame(1.0f / 60.0f);
        Assert.Equal(InputKind.Pad, input.InputKinds.Kind);

        using SubsystemManager context = new SubsystemManager();
        _ = context.RegisterSubsystem(input);
        Assert.Same(input.InputKinds, context.FindService(typeof(InputKindTracker)));
        context.RemoveSubsystem<InputSubsystem>();
        Assert.True(context.FindService(typeof(InputKindTracker)) == null, "gone as it leaves");
    }

    /// `Input.Describe` names the control for the device in hand, as a prompt shows it: the
    /// keyboard's under the pointer, the pad's once a pad is picked up, a named set's enabled or
    /// not, and nothing for an action with no binding or with no runtime.
    [Fact]
    public void DescribeNamesTheControlForTheDeviceInHandAsAPromptShowsIt()
    {
        ActionRuntime runtime = new ActionRuntime();
        runtime.SetMap(JumpAndConfirm());
        runtime.DisableSet("Menu");
        InputKindTracker kinds = new InputKindTracker();
        InputFacade facade = new InputFacade(runtime);
        Assert.True(facade.Describe("Jump") == "Space", "no tracker: the keyboard's");
        facade.InputKinds = kinds;
        Assert.True(facade.Describe("Jump") == "Space", "the pointer: the keyboard's");
        Assert.True(facade.Describe("Confirm", "Menu") == "Space",
            "a named set, enabled or not");
        Assert.True(facade.Describe("Confirm").Length == 0, "unnamed, only an enabled set");
        Assert.Empty(facade.Describe("Fly"));

        // A pad picked up: the pad's button.
        PadSource devices = new PadSource();
        devices.Gamepad.Pressed = GamepadButton.South;
        kinds.Update(devices);
        Assert.Equal(InputKind.Pad, kinds.Kind);
        Assert.Equal("Pad South", facade.Describe("Jump"));

        // No binding of the pad's: its first.
        Assert.Equal("Space", facade.Describe("Confirm", "Menu"));

        // The idle one, over no runtime: nothing to name, never a fault.
        InputFacade idle = new InputFacade(null) { InputKinds = kinds };
        Assert.Empty(idle.Describe("Jump"));
    }

    /// The subsystem points its idle `Input` and every run's (made before it was ready or after) at
    /// its tracker, and lets them go as it shuts down.
    [Fact]
    public void EveryRunsInputFollowsTheSubsystemsInputKind()
    {
        InputFacade earlyInput = new InputFacade(null);
        InputFacade lateInput = new InputFacade(null);
        using RunRegistry runs = new RunRegistry();
        using TestRun early = new TestRun();
        _ = early.Register<InputFacade>(earlyInput);
        runs.Add(early);
        InputSubsystem input = new InputSubsystem(null);
        Assert.Same(input.InputKinds, input.ServiceFacade.InputKinds);
        using SubsystemManager context = new SubsystemManager();
        _ = context.RegisterSubsystem(input);
        context.SetRunManager(runs);
        context.Startup();
        Assert.Same(input.InputKinds, earlyInput.InputKinds);

        using TestRun late = new TestRun();
        _ = late.Register<InputFacade>(lateInput);
        runs.Add(late);
        Assert.Same(input.InputKinds, lateInput.InputKinds);

        context.Shutdown();
        Assert.True((earlyInput.InputKinds == null) && (lateInput.InputKinds == null),
            "let go as it shuts down");
    }

    /// `Input.LockPointer` asks the run's own runtime, which reads it back only once an update has
    /// applied it; the idle one, over no runtime, is a no-op reading unlocked, never a fault.
    [Fact]
    public void LockPointerAsksTheRunsRuntimeAndTheIdleOneIsANoOp()
    {
        ActionRuntime runtime = new ActionRuntime();
        InputFacade facade = new InputFacade(runtime);
        facade.LockPointer(true);
        Assert.True(!facade.PointerLocked(), "asked, not yet applied");
        Assert.False(runtime.PointerLockApplied);

        InputFacade idle = new InputFacade(null);
        idle.LockPointer(true);
        Assert.False(idle.PointerLocked());
    }

    /// A map with Jump on Space then the pad's south button, in Gameplay, and Confirm on Space in
    /// Menu.
    private static InputMap JumpAndConfirm()
    {
        InputMap map = new InputMap();
        ActionSet gameplay = new ActionSet { Name = "Gameplay" };
        map.Sets.Add(gameplay);
        InputAction jump = new InputAction { Name = "Jump" };
        Binding space = new Binding
        {
            Source = BindingSource.Key,
            Code = (uint)KeyCode.Space,
        };
        jump.Bindings.Add(space);
        Binding south = new Binding
        {
            Source = BindingSource.GamepadButton,
            Code = (uint)GamepadButton.South,
        };
        jump.Bindings.Add(south);
        gameplay.Actions.Add(jump);
        ActionSet menu = new ActionSet { Name = "Menu" };
        map.Sets.Add(menu);
        InputAction confirm = new InputAction { Name = "Confirm" };
        confirm.Bindings.Add(space);
        menu.Actions.Add(confirm);
        return map;
    }

    /// A run of its own (an application's run is the real one).
    private sealed class TestRun : RunBase
    {
        public TestRun()
            : base("test")
        {
        }
    }

    /// A run with input of its own, as an application run has.
    private sealed class InputRun : RunBase, IRunInput
    {
        public InputRun()
            : base("input") => _ = Register<IRunInput>(this);

        public ActionRuntime Runtime { get; } = new ActionRuntime();

        public PadSource Devices { get; } = new PadSource();

        public void DriveInput(float deltaTime, float timeScale)
        {
            Runtime.SetTimeScale(timeScale);
            Runtime.Update(Devices, deltaTime);
        }
    }
}
