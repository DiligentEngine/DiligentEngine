using Diligent.Shell;
using Xunit;

namespace Diligent.Input.Tests;

/// The player's rebinding: controls by name, a rebind replacing one device's binding only, the
/// overrides kept over the game's map, a capture taking the next press while every action rests.
public class PlayerBindingsTests
{
    private static Binding KeyBinding(KeyCode key)
    {
        Binding binding = new Binding();
        binding.Source = BindingSource.Key;
        binding.Code = (uint)key;
        return binding;
    }

    private static Binding PadBinding(GamepadButton button)
    {
        Binding binding = new Binding();
        binding.Source = BindingSource.GamepadButton;
        binding.Code = (uint)button;
        return binding;
    }

    /// Gameplay: Jump (Space, then the pad's South) and Move (WASD); Menu: Back (Escape).
    private static InputMap TwoSets()
    {
        InputMap map = new InputMap();
        ActionSet gameplay = new ActionSet();
        gameplay.Name = "Gameplay";
        InputAction jump = new InputAction();
        jump.Name = "Jump";
        jump.Bindings.Add(KeyBinding(KeyCode.Space));
        jump.Bindings.Add(PadBinding(GamepadButton.South));
        gameplay.Actions.Add(jump);
        InputAction move = new InputAction();
        move.Name = "Move";
        move.Kind = ActionKind.Axis2D;
        Binding wasd = new Binding();
        wasd.Source = BindingSource.Composite2D;
        move.Bindings.Add(wasd);
        gameplay.Actions.Add(move);
        map.Sets.Add(gameplay);
        ActionSet menu = new ActionSet();
        menu.Name = "Menu";
        menu.Priority = 10;
        InputAction back = new InputAction();
        back.Name = "Back";
        back.Bindings.Add(KeyBinding(KeyCode.Escape));
        menu.Actions.Add(back);
        map.Sets.Add(menu);
        return map;
    }

    private static ScriptedInput KeyAt(double at, KeyCode key, bool down)
    {
        ScriptedInput input = default;
        input.At = at;
        input.Kind = ScriptedInputKind.Key;
        input.Key = key;
        input.Down = down;
        return input;
    }

    private static ScriptedInput PadAt(double at, GamepadButton button, bool down)
    {
        ScriptedInput input = default;
        input.At = at;
        input.Kind = ScriptedInputKind.PadButton;
        input.PadButton = button;
        input.Down = down;
        return input;
    }

    [Fact]
    public void AControlByNameIsABindingInAnyCaseAndAnUnknownOneIsNone()
    {
        Assert.True(PlayerBindings.ParseControl("Key.Space", out Binding space));
        Assert.True((space.Source == BindingSource.Key)
            && (space.Code == (uint)KeyCode.Space));
        Assert.True(PlayerBindings.ParseControl("pad.south", out Binding south));
        Assert.Equal(BindingSource.GamepadButton, south.Source);
        Assert.True(PlayerBindings.ParseControl("PadAxis.RightTrigger", out Binding trigger));
        Assert.Equal(BindingSource.GamepadAxis, trigger.Source);
        Assert.True(PlayerBindings.ParseControl("Mouse.Left", out _));
        Assert.False(PlayerBindings.ParseControl("Space", out _));
        Assert.False(PlayerBindings.ParseControl("Key.Nothing", out _));
        Assert.False(PlayerBindings.ParseControl("Wheel.Up", out _));
    }

    [Fact]
    public void ARebindReplacesTheDevicesBindingKeepsTheOthersAndTheSetsAndAResetRestores()
    {
        ActionRuntime runtime = new ActionRuntime();
        PlayerBindings bindings = new PlayerBindings();
        int changes = 0;
        InputBindingOverrides store = new InputBindingOverrides();
        bindings.SetStore(store, () => changes++);
        InputMap map = TwoSets();
        bindings.Install(runtime, map);
        runtime.DisableSet("Menu");

        Assert.True(bindings.Set(string.Empty, "Jump", KeyBinding(KeyCode.J)));
        InputAction? jump = runtime.FindAction("Gameplay", "Jump");
        Assert.NotNull(jump);
        Assert.Equal(2, jump.Bindings.Count);
        Assert.Equal((uint)KeyCode.J, jump.Bindings[0].Code);
        Assert.Equal(BindingSource.GamepadButton, jump.Bindings[1].Source);
        Assert.False(runtime.IsSetEnabled("Menu"), "the sets as the game left them");
        Assert.Equal(1, changes);
        Assert.Single(store.Overrides);
        Assert.Equal("Gameplay", store.Overrides[0].SetName);
        Assert.False(bindings.Set(string.Empty, "Move", KeyBinding(KeyCode.J)), "two axes");
        Assert.False(bindings.Set(string.Empty, "Fly", KeyBinding(KeyCode.J)));

        Assert.True(bindings.Reset(string.Empty, "Jump"));
        Assert.Equal((uint)KeyCode.Space,
            runtime.FindAction("Gameplay", "Jump")!.Bindings[0].Code);
        Assert.Empty(store.Overrides);
    }

    [Fact]
    public void OverridesSavedBeforeLieOverTheGamesMapWhenTheStoreChanges()
    {
        InputBindingOverrides saved = new InputBindingOverrides();
        Binding[] pad = [PadBinding(GamepadButton.East)];
        saved.Set("Gameplay", "Jump", pad);
        ActionRuntime runtime = new ActionRuntime();
        PlayerBindings bindings = new PlayerBindings();
        InputMap map = TwoSets();

        // No store yet: the game's own.
        bindings.Install(runtime, map);
        Assert.Equal(2, runtime.FindAction("Gameplay", "Jump")!.Bindings.Count);

        bindings.SetStore(saved, null);
        bindings.Reapply();
        InputAction jump = runtime.FindAction("Gameplay", "Jump")!;
        Assert.Single(jump.Bindings);
        Assert.Equal((uint)GamepadButton.East, jump.Bindings[0].Code);

        bindings.ResetAll();
        Assert.Equal(2, runtime.FindAction("Gameplay", "Jump")!.Bindings.Count);
        Assert.Empty(saved.Overrides);
    }

    [Fact]
    public void ACaptureRestsEveryActionTakesTheNextPressOfItsDeviceAndEscapeCancels()
    {
        ActionRuntime runtime = new ActionRuntime();
        PlayerBindings bindings = new PlayerBindings();
        InputMap map = TwoSets();
        bindings.Install(runtime, map);
        ScriptedInputSource source = new ScriptedInputSource();

        // Held as the capture begins.
        Assert.True(source.Add(KeyAt(0.0, KeyCode.Space, true)));

        // Another device: ignored.
        Assert.True(source.Add(PadAt(0.1, GamepadButton.West, true)));
        Assert.True(source.Add(KeyAt(0.2, KeyCode.K, true)));
        Assert.True(source.Add(KeyAt(0.3, KeyCode.Escape, true)));
        Assert.True(source.Add(KeyAt(0.35, KeyCode.K, false)));
        Assert.True(source.Add(KeyAt(0.4, KeyCode.L, true)));
        ActionRef jump = runtime.Resolve("Jump");

        source.Advance(0.0);
        bindings.Poll(source);
        runtime.Update(source, 0.016f);
        Assert.True(runtime.IsDown(jump));

        Assert.True(bindings.BeginCapture(string.Empty, "Jump", InputKind.Keyboard));
        Assert.False(bindings.BeginCapture(string.Empty, "Move", InputKind.Keyboard),
            "not a button");
        source.Advance(0.1);
        bindings.Poll(source);
        runtime.Update(source, 0.016f);
        Assert.True(bindings.IsCapturing);
        Assert.False(runtime.IsDown(jump), "resting while it listens, Space still held");

        source.Advance(0.2);

        // K is taken.
        bindings.Poll(source);
        runtime.Update(source, 0.016f);
        Assert.False(bindings.IsCapturing);
        InputAction rebound = runtime.FindAction("Gameplay", "Jump")!;
        Assert.Equal((uint)KeyCode.K, rebound.Bindings[0].Code);
        Assert.Equal(BindingSource.GamepadButton, rebound.Bindings[1].Source);
        Assert.False(runtime.IsDown(jump),
            "K, held through the capture, waits for its release");
        source.Advance(0.25);
        bindings.Poll(source);
        runtime.Update(source, 0.016f);
        Assert.False(runtime.IsDown(jump));

        Assert.True(bindings.BeginCapture(string.Empty, "Jump", InputKind.Keyboard));
        source.Advance(0.3);

        // Escape cancels.
        bindings.Poll(source);
        Assert.False(bindings.IsCapturing);
        Assert.Equal((uint)KeyCode.K,
            runtime.FindAction("Gameplay", "Jump")!.Bindings[0].Code);

        // From nothing held: K let go, a capture takes L. The frame that takes it still rests, so
        // L fires nothing as it is taken.
        source.Advance(0.35);
        bindings.Poll(source);
        runtime.Update(source, 0.016f);
        Assert.False(runtime.IsDown(jump));
        Assert.True(bindings.BeginCapture(string.Empty, "Jump", InputKind.Keyboard));
        source.Advance(0.4);

        // L is taken.
        bindings.Poll(source);
        runtime.Update(source, 0.016f);
        Assert.Equal((uint)KeyCode.L,
            runtime.FindAction("Gameplay", "Jump")!.Bindings[0].Code);
        Assert.False(runtime.IsDown(jump),
            "the press that was captured does not also fire the action");
    }
}
