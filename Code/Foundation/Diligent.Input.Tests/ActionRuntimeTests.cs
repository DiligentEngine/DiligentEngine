using Diligent.Core;
using Diligent.Shell;
using Xunit;

namespace Diligent.Input.Tests;

/// Evaluating a map against devices: edges, folding, dead zones and the set model.
public unsafe class ActionRuntimeTests
{
    private const float Step = 1.0f / 60.0f;

    private static bool Near(float a, float b, float epsilon = 0.01f) =>
        float.Abs(a - b) <= epsilon;

    [Fact]
    public void APressGivesOneEdgeAndThenReadsHeld()
    {
        InputMap map = InputTestMaps.Gameplay();
        ActionRuntime runtime = new ActionRuntime();
        runtime.SetMap(map);

        // So Space resolves to Gameplay's Jump rather than the higher priority Confirm.
        runtime.DisableSet("Menu");

        FakeDevices devices = new FakeDevices();
        FakeGamepad pad = devices.AddPad();
        ActionRef jump = runtime.Resolve("Jump");
        Assert.True(jump.IsValid);

        runtime.Update(devices, Step);
        Assert.False(runtime.IsDown(jump));

        devices.FakeKeyboard.SetDown(KeyCode.Space);
        runtime.Update(devices, Step);
        Assert.True(runtime.IsDown(jump));
        Assert.True(runtime.WasPressed(jump), "the edge lands on the frame the press did");

        runtime.Update(devices, Step);
        Assert.True(runtime.IsDown(jump));
        Assert.False(runtime.WasPressed(jump), "and does not repeat while it is held");

        devices.FakeKeyboard.SetDown(KeyCode.Space, false);
        runtime.Update(devices, Step);
        Assert.False(runtime.IsDown(jump));
        Assert.True(runtime.WasReleased(jump));

        // The same action off a different device: two bindings fold into one press.
        pad.SetDown(GamepadButton.South);
        runtime.Update(devices, Step);
        Assert.True(runtime.IsDown(jump));
    }

    /// A modifier gated binding waits for its modifier.
    [Fact]
    public void AModifierGatedBindingNeedsItsModifier()
    {
        InputMap map = InputTestMaps.Single("QuickSave", ActionKind.Button,
            InputTestMaps.Key(KeyCode.S, (uint)KeyModifiers.LeftCtrl));
        ActionRuntime runtime = new ActionRuntime();
        runtime.SetMap(map);
        ActionRef quickSave = runtime.Resolve("QuickSave");

        FakeDevices devices = new FakeDevices();
        devices.FakeKeyboard.SetDown(KeyCode.S);
        runtime.Update(devices, Step);
        Assert.False(runtime.IsDown(quickSave), "the key alone is not the binding");

        devices.FakeKeyboard.Modifiers = KeyModifiers.LeftCtrl;
        runtime.Update(devices, Step);
        Assert.True(runtime.IsDown(quickSave));
    }

    /// A modifier GROUP is satisfied by either side. Requiring every bit of the mask would make a
    /// Shift binding unreachable: nobody holds both shifts to fire one action.
    [Fact]
    public void AModifierGroupIsSatisfiedByEitherSide()
    {
        InputMap map = InputTestMaps.Single("Sprint", ActionKind.Button,
            InputTestMaps.Key(KeyCode.W, (uint)KeyModifiers.Shift));
        ActionRuntime runtime = new ActionRuntime();
        runtime.SetMap(map);
        ActionRef sprint = runtime.Resolve("Sprint");

        FakeDevices devices = new FakeDevices();
        devices.FakeKeyboard.SetDown(KeyCode.W);
        runtime.Update(devices, Step);
        Assert.False(runtime.IsDown(sprint), "no shift at all");

        devices.FakeKeyboard.Modifiers = KeyModifiers.LeftShift;
        runtime.Update(devices, Step);
        Assert.True(runtime.IsDown(sprint), "the left one is a shift");

        devices.FakeKeyboard.Modifiers = KeyModifiers.RightShift;
        runtime.Update(devices, Step);
        Assert.True(runtime.IsDown(sprint), "and so is the right one");

        devices.FakeKeyboard.Modifiers = KeyModifiers.LeftCtrl;
        runtime.Update(devices, Step);
        Assert.False(runtime.IsDown(sprint), "a different modifier is not a shift");
    }

    /// Naming ONE side still means that side, because a one bit requirement leaves one bit to
    /// match.
    [Fact]
    public void ASpecificModifierSideStaysSpecific()
    {
        InputMap map = InputTestMaps.Single("Act", ActionKind.Button,
            InputTestMaps.Key(KeyCode.W, (uint)KeyModifiers.LeftAlt));
        ActionRuntime runtime = new ActionRuntime();
        runtime.SetMap(map);
        ActionRef act = runtime.Resolve("Act");

        FakeDevices devices = new FakeDevices();
        devices.FakeKeyboard.SetDown(KeyCode.W);
        devices.FakeKeyboard.Modifiers = KeyModifiers.RightAlt;
        runtime.Update(devices, Step);
        Assert.False(runtime.IsDown(act));

        devices.FakeKeyboard.Modifiers = KeyModifiers.LeftAlt;
        runtime.Update(devices, Step);
        Assert.True(runtime.IsDown(act));
    }

    [Fact]
    public void ACompositeNormalisesItsDiagonal()
    {
        InputMap map = InputTestMaps.Gameplay();
        ActionRuntime runtime = new ActionRuntime();
        runtime.SetMap(map);
        runtime.DisableSet("Menu");
        ActionRef move = runtime.Resolve("Move");

        FakeDevices devices = new FakeDevices();
        devices.FakeKeyboard.SetDown(KeyCode.W);
        devices.FakeKeyboard.SetDown(KeyCode.D);
        runtime.Update(devices, Step);

        Float2 value = runtime.Value2D(move);
        Assert.True(Near(value.X, 0.7071f), "a diagonal is not faster than a cardinal");
        Assert.True(Near(value.Y, 0.7071f));
        Assert.True(runtime.IsDown(move));
    }

    [Fact]
    public void AStickReadsZeroInsideItsDeadZoneAndRescalesOutside()
    {
        InputMap map = InputTestMaps.Gameplay();
        ActionRuntime runtime = new ActionRuntime();
        runtime.SetMap(map);
        runtime.DisableSet("Menu");
        ActionRef move = runtime.Resolve("Move");

        FakeDevices devices = new FakeDevices();
        FakeGamepad pad = devices.AddPad();

        pad.SetAxis(GamepadAxis.LeftX, 0.1f);
        runtime.Update(devices, Step);
        Assert.True(Near(runtime.Value2D(move).X, 0.0f),
            "drift inside the zone is not input");

        // Full deflection still reaches one: the zone rescales rather than clipping, so the top of
        // the range is not lost along with the bottom.
        pad.SetAxis(GamepadAxis.LeftX, 1.0f);
        runtime.Update(devices, Step);
        Assert.True(Near(runtime.Value2D(move).X, 1.0f));
    }

    /// Two bindings on one action fold by MAGNITUDE, so the quieter source does not drag the
    /// louder one down or cancel it out.
    [Fact]
    public void TheLargerMagnitudeWinsTheFold()
    {
        InputMap map = InputTestMaps.Gameplay();
        ActionRuntime runtime = new ActionRuntime();
        runtime.SetMap(map);
        runtime.DisableSet("Menu");
        ActionRef move = runtime.Resolve("Move");

        FakeDevices devices = new FakeDevices();
        FakeGamepad pad = devices.AddPad();

        // A full press left on the keys against a light push right on the stick.
        devices.FakeKeyboard.SetDown(KeyCode.A);
        pad.SetAxis(GamepadAxis.LeftX, 0.4f);
        runtime.Update(devices, Step);
        Assert.True(Near(runtime.Value2D(move).X, -1.0f),
            "the key out-magnitudes the nudge");
    }

    /// The same name in two sets: the highest priority ENABLED one answers.
    [Fact]
    public void PriorityDecidesWhichSetAnswers()
    {
        InputMap map = InputTestMaps.Gameplay();
        ActionRuntime runtime = new ActionRuntime();
        runtime.SetMap(map);

        FakeDevices devices = new FakeDevices();
        devices.FakeKeyboard.SetDown(KeyCode.Space);
        runtime.Update(devices, Step);

        // Both sets are enabled and both hold Space, but each name resolves on its own.
        Assert.True(runtime.IsDown(runtime.Resolve("Confirm")));
        Assert.True(runtime.IsDown(runtime.Resolve("Jump")));
        Assert.True(runtime.IsSetEnabled("Menu"));

        runtime.DisableSet("Menu");
        runtime.Update(devices, Step);
        Assert.False(runtime.IsSetEnabled("Menu"));
        Assert.False(runtime.IsDown(runtime.Resolve("Confirm")),
            "a disabled set answers nothing");
    }

    /// The whole modal contract, which is the reason held latching exists: a key held across a
    /// modal boundary fires nothing on either side of it.
    [Fact]
    public void AnExclusiveSetSuppressesAndLatchesWhatIsHeld()
    {
        InputMap map = InputTestMaps.Gameplay();
        ActionRuntime runtime = new ActionRuntime();
        runtime.SetMap(map);
        ActionRef jump = runtime.Resolve("Jump");
        ActionRef confirm = runtime.Resolve("Confirm");

        FakeDevices devices = new FakeDevices();
        devices.FakeKeyboard.SetDown(KeyCode.Space);
        runtime.Update(devices, Step);
        Assert.True(runtime.IsDown(jump));

        // The menu opens mid hold.
        runtime.PushExclusiveSet("Menu");
        Assert.Equal(1, runtime.ExclusiveDepth);
        runtime.Update(devices, Step);
        Assert.False(runtime.IsDown(jump));
        Assert.True(runtime.WasReleased(jump),
            "the release edge still fires, exactly once");
        Assert.False(runtime.IsDown(confirm),
            "the held key must not confirm the menu it opened");

        // Released and pressed again INSIDE the menu: Confirm takes it, Jump does not.
        devices.FakeKeyboard.SetDown(KeyCode.Space, false);
        runtime.Update(devices, Step);
        devices.FakeKeyboard.SetDown(KeyCode.Space);
        runtime.Update(devices, Step);
        Assert.True(runtime.IsDown(confirm));
        Assert.True(runtime.WasPressed(confirm));
        Assert.False(runtime.IsDown(jump));

        // The menu closes while Space is STILL held.
        runtime.PopExclusiveSet();
        Assert.Equal(0, runtime.ExclusiveDepth);
        runtime.Update(devices, Step);
        Assert.False(runtime.IsDown(jump),
            "and the held key must not re-fire on the way out");

        devices.FakeKeyboard.SetDown(KeyCode.Space, false);
        runtime.Update(devices, Step);
        devices.FakeKeyboard.SetDown(KeyCode.Space);
        runtime.Update(devices, Step);
        Assert.True(runtime.IsDown(jump), "a fresh press works normally");
        Assert.True(runtime.WasPressed(jump));
    }

    /// A menu set repeating an action of the game's, the menu's set pushed exclusive while a menu
    /// is up: the query answers from the set in effect, not the first enabled one, so Escape still
    /// closes the menu it opened.
    [Fact]
    public void AnActionTwoSetsShareAnswersFromTheExclusiveSetWhileItIsPushed()
    {
        InputMap map = new InputMap();
        ActionSet gameplay = new ActionSet();
        gameplay.Name = "Gameplay";
        map.Sets.Add(gameplay);
        InputAction gamePause = new InputAction();
        gamePause.Name = "Pause";
        gamePause.Kind = ActionKind.Button;
        gamePause.Bindings.Add(InputTestMaps.Key(KeyCode.Escape));
        gameplay.Actions.Add(gamePause);
        InputAction tag = new InputAction();
        tag.Name = "Tag";
        tag.Kind = ActionKind.Button;
        tag.Bindings.Add(InputTestMaps.Key(KeyCode.F));
        gameplay.Actions.Add(tag);
        ActionSet menu = new ActionSet();

        // The same priority as Gameplay, after it.
        menu.Name = "Menu";
        map.Sets.Add(menu);
        InputAction menuPause = new InputAction();
        menuPause.Name = "Pause";
        menuPause.Kind = ActionKind.Button;
        menuPause.Bindings.Add(InputTestMaps.Key(KeyCode.Escape));
        menu.Actions.Add(menuPause);

        ActionRuntime runtime = new ActionRuntime();
        runtime.SetMap(map);
        FakeDevices devices = new FakeDevices();
        ActionRef pauseRef = runtime.Resolve("Pause");
        ActionRef tagRef = runtime.Resolve("Tag");

        // In play, Escape pauses (the game's Pause).
        devices.FakeKeyboard.SetDown(KeyCode.Escape);
        runtime.Update(devices, Step);
        Assert.True(runtime.WasPressed(pauseRef));
        devices.FakeKeyboard.SetDown(KeyCode.Escape, false);
        runtime.Update(devices, Step);

        // The menu is up: Tag reads released, and Escape is the menu's Pause, pressed.
        runtime.PushExclusiveSet("Menu");
        devices.FakeKeyboard.SetDown(KeyCode.F);
        runtime.Update(devices, Step);
        Assert.False(runtime.WasPressed(tagRef));
        Assert.False(runtime.IsDown(tagRef));
        devices.FakeKeyboard.SetDown(KeyCode.F, false);
        devices.FakeKeyboard.SetDown(KeyCode.Escape);
        runtime.Update(devices, Step);
        Assert.True(runtime.WasPressed(pauseRef),
            "was the Gameplay copy: suppressed, never pressed");
        devices.FakeKeyboard.SetDown(KeyCode.Escape, false);
        runtime.Update(devices, Step);

        // Closed: the game's own again.
        runtime.PopExclusiveSet();
        runtime.Update(devices, Step);
        devices.FakeKeyboard.SetDown(KeyCode.F);
        runtime.Update(devices, Step);
        Assert.True(runtime.WasPressed(tagRef));
    }

    /// Pushing a set the map does not have suppresses NOTHING. A typo should not make the game
    /// unplayable.
    ///
    /// The transition still latches what is held, because that part is about the boundary rather
    /// than about which set is on top: a press that spans the boundary needs a fresh press either
    /// way.
    [Fact]
    public void AnUnknownExclusiveSetSuppressesNothing()
    {
        InputMap map = InputTestMaps.Gameplay();
        ActionRuntime runtime = new ActionRuntime();
        runtime.SetMap(map);
        ActionRef jump = runtime.Resolve("Jump");

        FakeDevices devices = new FakeDevices();
        runtime.PushExclusiveSet("Inventory");
        Assert.Equal(1, runtime.ExclusiveDepth);

        devices.FakeKeyboard.SetDown(KeyCode.Space);
        runtime.Update(devices, Step);
        Assert.False(runtime.IsDown(jump),
            "the boundary latched the press that spanned it");

        // The stack is STILL non-empty here. A real exclusive set would keep Jump released for as
        // long as it is on top; an unknown one lets the next press straight through.
        devices.FakeKeyboard.SetDown(KeyCode.Space, false);
        runtime.Update(devices, Step);
        devices.FakeKeyboard.SetDown(KeyCode.Space);
        runtime.Update(devices, Step);
        Assert.Equal(1, runtime.ExclusiveDepth);
        Assert.True(runtime.IsDown(jump));
    }

    /// A device filtered binding reads only the pad it names.
    [Fact]
    public void ADeviceFilteredBindingIgnoresOtherPads()
    {
        Binding padButton = new Binding();
        padButton.Source = BindingSource.GamepadButton;
        padButton.Code = (uint)GamepadButton.South;
        padButton.Device = 1;

        InputMap map = InputTestMaps.Single("Jump", ActionKind.Button, padButton);
        ActionRuntime runtime = new ActionRuntime();
        runtime.SetMap(map);
        ActionRef jump = runtime.Resolve("Jump");

        FakeDevices devices = new FakeDevices();
        FakeGamepad first = devices.AddPad();
        FakeGamepad second = devices.AddPad();

        first.SetDown(GamepadButton.South);
        runtime.Update(devices, Step);
        Assert.False(runtime.IsDown(jump), "player one's pad is not player two's");

        first.SetDown(GamepadButton.South, false);
        second.SetDown(GamepadButton.South);
        runtime.Update(devices, Step);
        Assert.True(runtime.IsDown(jump));
    }

    /// A disconnected pad reads as released rather than as an error: pads come and go.
    [Fact]
    public void ADisconnectedPadReadsAsReleased()
    {
        Binding padButton = new Binding();
        padButton.Source = BindingSource.GamepadButton;
        padButton.Code = (uint)GamepadButton.South;

        InputMap map = InputTestMaps.Single("Jump", ActionKind.Button, padButton);
        ActionRuntime runtime = new ActionRuntime();
        runtime.SetMap(map);
        ActionRef jump = runtime.Resolve("Jump");

        FakeDevices devices = new FakeDevices();
        FakeGamepad pad = devices.AddPad();
        pad.SetDown(GamepadButton.South);
        runtime.Update(devices, Step);
        Assert.True(runtime.IsDown(jump));

        pad.Connected = false;
        runtime.Update(devices, Step);
        Assert.False(runtime.IsDown(jump));
        Assert.True(runtime.WasReleased(jump),
            "and it is a proper release, not a freeze");
    }

    /// An unresolvable name never crashes a query, it just reads released. A game asking for an
    /// action a designer removed keeps running.
    [Fact]
    public void AnUnknownActionReadsReleased()
    {
        InputMap map = InputTestMaps.Gameplay();
        ActionRuntime runtime = new ActionRuntime();
        runtime.SetMap(map);

        ActionRef missing = runtime.Resolve("Teleport");
        Assert.True(missing.IsValid, "it resolves to a handle with no candidates");
        Assert.False(runtime.IsDown(missing));
        Assert.False(runtime.WasPressed(missing));
        Assert.Equal(0.0f, runtime.Value(missing));
        Assert.Equal(Float2.Zero, runtime.Value2D(missing));

        ActionRef never = ActionRef.Invalid;
        Assert.False(never.IsValid);
        Assert.False(runtime.IsDown(never));
    }

    /// Resolving the same name twice hands back the same handle rather than growing the table
    /// every frame a caller asks.
    [Fact]
    public void ResolvingTheSameNameTwiceIsTheSameHandle()
    {
        InputMap map = InputTestMaps.Gameplay();
        ActionRuntime runtime = new ActionRuntime();
        runtime.SetMap(map);
        Assert.Equal(runtime.Resolve("Jump").Index, runtime.Resolve("Jump").Index);
    }

    [Fact]
    public void AdHocCompositionBuildsAnAxisAndAVector()
    {
        InputMap map = new InputMap();
        ActionSet set = new ActionSet();
        set.Name = "S";
        map.Sets.Add(set);

        foreach ((string name, KeyCode key) pair in new[]
        {
            ("Left", KeyCode.A), ("Right", KeyCode.D), ("Back", KeyCode.S),
            ("Forward", KeyCode.W),
        })
        {
            InputAction action = new InputAction();
            action.Name = pair.name;
            action.Kind = ActionKind.Button;
            action.Bindings.Add(InputTestMaps.Key(pair.key));
            set.Actions.Add(action);
        }

        ActionRuntime runtime = new ActionRuntime();
        runtime.SetMap(map);
        ActionRef left = runtime.Resolve("Left");
        ActionRef right = runtime.Resolve("Right");
        ActionRef back = runtime.Resolve("Back");
        ActionRef forward = runtime.Resolve("Forward");

        FakeDevices devices = new FakeDevices();
        devices.FakeKeyboard.SetDown(KeyCode.D);
        runtime.Update(devices, Step);
        Assert.True(Near(runtime.Axis(left, right), 1.0f));

        devices.FakeKeyboard.SetDown(KeyCode.W);
        runtime.Update(devices, Step);
        Float2 vector = runtime.Vector2(left, right, back, forward);
        Assert.True(Near(vector.X, 0.7071f), "clamped to length one, like a composite");
        Assert.True(Near(vector.Y, 0.7071f));
    }

    [Fact]
    public void TheTimeScaleScalesFlaggedValuesAndLeavesThePressAlone()
    {
        InputMap map = new InputMap();
        ActionSet set = new ActionSet();
        set.Name = "S";
        map.Sets.Add(set);

        foreach ((string name, bool scaled) pair in new[]
        {
            ("Scaled", true), ("Raw", false),
        })
        {
            InputAction action = new InputAction();
            action.Name = pair.name;
            action.Kind = ActionKind.Axis1D;
            action.Bindings.Add(InputTestMaps.Key(KeyCode.W));
            action.Processors = new ActionProcessors { TimeScale = pair.scaled };
            set.Actions.Add(action);
        }

        ActionRuntime runtime = new ActionRuntime();
        runtime.SetMap(map);
        ActionRef scaled = runtime.Resolve("Scaled");
        ActionRef raw = runtime.Resolve("Raw");

        FakeDevices devices = new FakeDevices();
        devices.FakeKeyboard.SetDown(KeyCode.W);

        runtime.SetTimeScale(0.25f);
        Assert.Equal(0.25f, runtime.TimeScale);
        runtime.Update(devices, Step);
        Assert.True(Near(runtime.Value(scaled), 0.25f));
        Assert.True(Near(runtime.Value(raw), 1.0f), "an unflagged action is untouched");
        Assert.True(runtime.IsDown(raw));

        // A paused world: the flagged VALUE is zero and the press is still a press, because being
        // held is physical and has nothing to do with the clock.
        runtime.SetTimeScale(0.0f);
        runtime.Update(devices, Step);
        Assert.True(Near(runtime.Value(scaled), 0.0f));
        Assert.True(runtime.IsDown(scaled));

        // A negative scale is meaningless, so it clamps rather than inverting everything.
        runtime.SetTimeScale(-2.0f);
        Assert.Equal(0.0f, runtime.TimeScale);
    }

    [Fact]
    public void TheConsumptionMaskGatesDeviceClassesIndependently()
    {
        InputMap map = new InputMap();
        ActionSet set = new ActionSet();
        set.Name = "G";
        map.Sets.Add(set);

        InputAction jumpAction = new InputAction();
        jumpAction.Name = "Jump";
        jumpAction.Kind = ActionKind.Button;
        jumpAction.Bindings.Add(InputTestMaps.Key(KeyCode.Space));
        set.Actions.Add(jumpAction);

        InputAction shootAction = new InputAction();
        shootAction.Name = "Shoot";
        shootAction.Kind = ActionKind.Button;
        Binding button = new Binding();
        button.Source = BindingSource.MouseButton;
        button.Code = (uint)MouseButton.Left;
        shootAction.Bindings.Add(button);
        set.Actions.Add(shootAction);

        ActionRuntime runtime = new ActionRuntime();
        runtime.SetMap(map);
        ActionRef jump = runtime.Resolve("Jump");
        ActionRef shoot = runtime.Resolve("Shoot");

        FakeDevices devices = new FakeDevices();
        devices.FakeKeyboard.SetDown(KeyCode.Space);
        devices.FakeMouse.SetDown(MouseButton.Left);
        runtime.Update(devices, Step);
        Assert.True(runtime.IsDown(jump));
        Assert.True(runtime.IsDown(shoot));

        // A menu under the mouse eats the pointer. Movement on the keyboard keeps working, which
        // is the whole reason the classes are separate.
        runtime.SetConsumptionMask(new ConsumptionMask { Pointer = true });
        Assert.True(runtime.GetConsumptionMask().Pointer);
        runtime.Update(devices, Step);
        Assert.True(runtime.IsDown(jump));
        Assert.False(runtime.IsDown(shoot));

        // A focused text field eats the keyboard too.
        runtime.SetConsumptionMask(new ConsumptionMask { Pointer = true, Keyboard = true });
        runtime.Update(devices, Step);
        Assert.False(runtime.IsDown(jump));
        Assert.False(runtime.IsDown(shoot));

        // Cleared, both come back: consumption is a mask, not a latch.
        runtime.SetConsumptionMask(new ConsumptionMask());
        runtime.Update(devices, Step);
        Assert.True(runtime.IsDown(jump));
        Assert.True(runtime.IsDown(shoot));
    }

    [Fact]
    public void SmoothingRampsRecentresAndSnapsOnAFlip()
    {
        InputMap map = new InputMap();
        ActionSet set = new ActionSet();
        set.Name = "S";
        map.Sets.Add(set);

        InputAction throttle = new InputAction();
        throttle.Name = "Throttle";
        throttle.Kind = ActionKind.Axis1D;
        throttle.Bindings.Add(InputTestMaps.Key(KeyCode.W));
        Binding back = InputTestMaps.Key(KeyCode.S);
        back.Scale = -1.0f;
        throttle.Bindings.Add(back);
        throttle.Processors = new ActionProcessors
        {
            // 0.2s to full, 0.1s back to centre.
            Sensitivity = 5.0f, Gravity = 10.0f, Snap = true,
        };
        set.Actions.Add(throttle);

        ActionRuntime runtime = new ActionRuntime();
        runtime.SetMap(map);
        ActionRef action = runtime.Resolve("Throttle");
        FakeDevices devices = new FakeDevices();

        devices.FakeKeyboard.SetDown(KeyCode.W);
        for (int i = 0; i < 6; i++)
        {
            runtime.Update(devices, Step);
        }

        Assert.True(Near(runtime.Value(action), 0.5f, 0.05f),
            "0.1s at 5/sec is half way");

        for (int i = 0; i < 12; i++)
        {
            runtime.Update(devices, Step);
        }

        Assert.True(Near(runtime.Value(action), 1.0f));

        // Snap: a reversal zeroes first rather than crossfading back through the middle.
        devices.FakeKeyboard.SetDown(KeyCode.W, false);
        devices.FakeKeyboard.SetDown(KeyCode.S);
        runtime.Update(devices, Step);
        Assert.True(runtime.Value(action) <= 0.0f);

        // Gravity recentres faster than the ramp climbed.
        devices.FakeKeyboard.SetDown(KeyCode.S, false);
        for (int i = 0; i < 8; i++)
        {
            runtime.Update(devices, Step);
        }

        Assert.True(Near(runtime.Value(action), 0.0f));
    }

    /// Smoothing is for axes. A button's press has no ramp, and one would only delay the edge a
    /// player is waiting on.
    [Fact]
    public void AButtonIsNeverSmoothed()
    {
        InputMap map = InputTestMaps.Single("Act", ActionKind.Button,
            InputTestMaps.Key(KeyCode.Space));
        map.Sets[0].Actions[0].Processors = new ActionProcessors { Sensitivity = 1.0f };

        ActionRuntime runtime = new ActionRuntime();
        runtime.SetMap(map);
        ActionRef act = runtime.Resolve("Act");

        FakeDevices devices = new FakeDevices();
        devices.FakeKeyboard.SetDown(KeyCode.Space);
        runtime.Update(devices, Step);
        Assert.True(runtime.IsDown(act),
            "the press lands on the first frame regardless");
        Assert.True(Near(runtime.Value(act), 1.0f));
    }

    /// The response curve keeps the sign and bends the magnitude, which is what a stick wants for
    /// aiming: fine control near the centre, full travel still available.
    [Fact]
    public void TheResponseCurveKeepsTheSign()
    {
        Binding axis = new Binding();
        axis.Source = BindingSource.GamepadAxis;
        axis.Code = (uint)GamepadAxis.LeftX;
        axis.DeadZone = 0.0f;

        InputMap map = InputTestMaps.Single("Look", ActionKind.Axis1D, axis);
        map.Sets[0].Actions[0].Processors = new ActionProcessors { ResponseExponent = 2.0f };

        ActionRuntime runtime = new ActionRuntime();
        runtime.SetMap(map);
        ActionRef look = runtime.Resolve("Look");

        FakeDevices devices = new FakeDevices();
        FakeGamepad pad = devices.AddPad();

        pad.SetAxis(GamepadAxis.LeftX, 0.5f);
        runtime.Update(devices, Step);
        Assert.True(Near(runtime.Value(look), 0.25f), "half deflection squared");

        pad.SetAxis(GamepadAxis.LeftX, -0.5f);
        runtime.Update(devices, Step);
        Assert.True(Near(runtime.Value(look), -0.25f),
            "and the direction survives it");

        pad.SetAxis(GamepadAxis.LeftX, 1.0f);
        runtime.Update(devices, Step);
        Assert.True(Near(runtime.Value(look), 1.0f),
            "full travel is still full travel");
    }

    /// A provider with no devices at all evaluates to released rather than crashing: an unfocused
    /// editor viewport hands over exactly this.
    [Fact]
    public void AProviderWithNoDevicesReadsReleased()
    {
        InputMap map = InputTestMaps.Gameplay();
        ActionRuntime runtime = new ActionRuntime();
        runtime.SetMap(map);
        ActionRef jump = runtime.Resolve("Jump");
        ActionRef move = runtime.Resolve("Move");

        ShellInputSource devices = new ShellInputSource(null);
        runtime.Update(devices, Step);
        Assert.False(runtime.IsDown(jump));
        Assert.Equal(Float2.Zero, runtime.Value2D(move));
        Assert.Equal(0, devices.GamepadCount);
        Assert.Null(devices.Keyboard);
        Assert.True(devices.Events.IsEmpty);
    }

    /// The bindings' version moves when what a binding resolves to may change, and only then.
    [Fact]
    public void TheBindingsVersionMovesWhenWhatABindingResolvesToMayChangeAndOnlyThen()
    {
        InputMap map = InputTestMaps.Gameplay();
        ActionRuntime runtime = new ActionRuntime();
        ulong start = runtime.BindingsVersion;
        runtime.SetMap(map);
        ulong mapped = runtime.BindingsVersion;
        Assert.NotEqual(start, mapped);

        // Already enabled: nothing changed.
        runtime.EnableSet("Menu", true);
        Assert.Equal(mapped, runtime.BindingsVersion);
        runtime.DisableSet("Menu");
        ulong disabled = runtime.BindingsVersion;
        Assert.NotEqual(mapped, disabled);
        runtime.PushExclusiveSet("Gameplay");
        Assert.NotEqual(disabled, runtime.BindingsVersion);
        ulong pushed = runtime.BindingsVersion;
        runtime.PopExclusiveSet();
        Assert.NotEqual(pushed, runtime.BindingsVersion);
        ulong popped = runtime.BindingsVersion;

        // Nothing to pop.
        runtime.PopExclusiveSet();
        Assert.Equal(popped, runtime.BindingsVersion);
    }

    /// A key is bound while an action of a set in effect listens to it.
    [Fact]
    public void AKeyIsBoundWhileAnActionOfASetInEffectListensToIt()
    {
        InputMap map = new InputMap();
        ActionSet gameplay = new ActionSet();
        gameplay.Name = "Gameplay";
        map.Sets.Add(gameplay);
        InputAction walk = new InputAction();
        walk.Name = "Walk";
        walk.Kind = ActionKind.Axis2D;
        Binding wasd = new Binding();
        wasd.Source = BindingSource.Composite2D;
        wasd.NegX = (uint)KeyCode.A;
        wasd.PosX = (uint)KeyCode.D;
        wasd.NegY = (uint)KeyCode.S;
        wasd.PosY = (uint)KeyCode.W;
        walk.Bindings.Add(wasd);
        gameplay.Actions.Add(walk);
        ActionSet menu = new ActionSet();
        menu.Name = "Menu";
        map.Sets.Add(menu);
        InputAction close = new InputAction();
        close.Name = "Close";
        close.Kind = ActionKind.Button;
        close.Bindings.Add(InputTestMaps.Key(KeyCode.Back));
        menu.Actions.Add(close);

        ActionRuntime runtime = new ActionRuntime();
        runtime.SetMap(map);
        Assert.True(runtime.IsKeyBound(KeyCode.Back), "the menu's Close");
        Assert.True(runtime.IsKeyBound(KeyCode.W), "one of Walk's four keys");
        Assert.False(runtime.IsKeyBound(KeyCode.Escape));

        // A disabled set listens to nothing.
        runtime.EnableSet("Menu", false);
        Assert.False(runtime.IsKeyBound(KeyCode.Back));
        runtime.EnableSet("Menu", true);

        // The exclusive top alone is in effect.
        runtime.PushExclusiveSet("Menu");
        Assert.True(runtime.IsKeyBound(KeyCode.Back));
        Assert.False(runtime.IsKeyBound(KeyCode.W));
    }

    /// Frames counted from 0, like an edge that never happened, so before the first Update every
    /// action read as pressed and released this frame.
    [Fact]
    public void NoActionReadsPressedOrReleasedBeforeItsFirstUpdate()
    {
        InputMap map = InputTestMaps.Gameplay();
        ActionRuntime runtime = new ActionRuntime();
        runtime.SetMap(map);
        ActionRef jump = runtime.Resolve("Jump");
        Assert.True(jump.IsValid);
        Assert.False(runtime.WasPressed(jump));
        Assert.False(runtime.WasReleased(jump));
    }

    /// Only the state at the frame's end was read, so a tap shorter than a frame was lost.
    [Fact]
    public void AKeyPressedAndReleasedInsideOneFrameIsAPressThenARelease()
    {
        InputMap map = InputTestMaps.Gameplay();
        ActionRuntime runtime = new ActionRuntime();
        runtime.SetMap(map);
        runtime.DisableSet("Menu");
        FakeDevices devices = new FakeDevices();
        ActionRef jump = runtime.Resolve("Jump");
        runtime.Update(devices, Step);

        // Down and up again within the frame.
        devices.FakeKeyboard.SetPressed(KeyCode.Space);
        runtime.Update(devices, Step);
        Assert.True(runtime.WasPressed(jump), "the tap is a press");
        Assert.True(runtime.IsDown(jump));

        devices.FakeKeyboard.SetPressed(KeyCode.Space, false);
        runtime.Update(devices, Step);
        Assert.True(runtime.WasReleased(jump), "then a release");
        Assert.False(runtime.IsDown(jump));

        // The same for a mouse button.
        Binding click = new Binding();
        click.Source = BindingSource.MouseButton;
        click.Code = (uint)MouseButton.Left;
        InputMap shootMap = InputTestMaps.Single("Fire", ActionKind.Button, click, "Shoot");
        ActionRuntime shooter = new ActionRuntime();
        shooter.SetMap(shootMap);
        ActionRef fire = shooter.Resolve("Fire");
        devices.FakeMouse.SetPressed(MouseButton.Left);
        shooter.Update(devices, Step);
        Assert.True(shooter.WasPressed(fire), "a click inside one frame is a press");
    }

    /// Edges were per frame only: a frame of two fixed steps read a press in both, and a frame of
    /// none lost it, since the next frame's step compared against that frame.
    [Fact]
    public void AFixedStepSeesEachEdgeOnceInTheFirstStepOfAFrame()
    {
        InputMap map = InputTestMaps.Gameplay();
        ActionRuntime runtime = new ActionRuntime();
        runtime.SetMap(map);
        runtime.DisableSet("Menu");
        FakeDevices devices = new FakeDevices();
        ActionRef jump = runtime.Resolve("Jump");
        runtime.Update(devices, Step);

        // Pressed in a frame of two steps: the first sees it, the second does not.
        devices.FakeKeyboard.SetDown(KeyCode.Space);
        runtime.Update(devices, Step);
        FixedStepFrame first = new FixedStepFrame(0, 1);
        FixedStepFrame* previous = FixedStepFrames.Enter(&first);
        bool firstSaw = runtime.WasPressed(jump);
        FixedStepFrames.Exit(previous);
        FixedStepFrame second = new FixedStepFrame(1, 1);
        previous = FixedStepFrames.Enter(&second);
        bool secondSaw = runtime.WasPressed(jump);
        FixedStepFrames.Exit(previous);
        Assert.True(firstSaw, "the first step sees the press");
        Assert.False(secondSaw, "the second does not");
        Assert.True(runtime.WasPressed(jump), "the frame's update still sees it");

        // Released in a frame of no step: the next frame's first step sees it, from two frames
        // back.
        devices.FakeKeyboard.SetDown(KeyCode.Space, false);

        // No step this frame.
        runtime.Update(devices, Step);
        runtime.Update(devices, Step);
        Assert.False(runtime.WasReleased(jump), "not this frame's update");
        FixedStepFrame next = new FixedStepFrame(0, 2);
        previous = FixedStepFrames.Enter(&next);
        bool releaseSeen = runtime.WasReleased(jump);
        bool pressSeen = runtime.WasPressed(jump);
        FixedStepFrames.Exit(previous);
        Assert.True(releaseSeen, "the step after the stepless frame sees the release");
        Assert.False(pressSeen, "but not the press before the step that saw it");
        Assert.True(FixedStepFrames.Current == null);
    }
}
