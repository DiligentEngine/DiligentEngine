using Diligent.Shell;

namespace Diligent.Input.Tests;

/// Maps the runtime tests are measured against.
internal static class InputTestMaps
{
    /// One action, one binding, in one set. The shape most behaviours only need.
    public static InputMap Single(string actionName, ActionKind kind, Binding binding,
        string setName = "S")
    {
        InputMap map = new InputMap();
        ActionSet set = new ActionSet();
        set.Name = setName;
        map.Sets.Add(set);

        InputAction action = new InputAction();
        action.Name = actionName;
        action.Kind = kind;
        action.Bindings.Add(binding);
        set.Actions.Add(action);
        return map;
    }

    public static Binding Key(KeyCode key, uint modifiers = 0)
    {
        Binding binding = new Binding();
        binding.Source = BindingSource.Key;
        binding.Code = (uint)key;
        binding.Modifiers = modifiers;
        return binding;
    }

    /// Gameplay and Menu, sharing Space between Jump and Confirm on purpose: that overlap is what
    /// the priority and exclusivity rules exist to settle.
    public static InputMap Gameplay()
    {
        InputMap map = new InputMap();

        ActionSet gameplay = new ActionSet();
        gameplay.Name = "Gameplay";
        gameplay.Priority = 0;
        map.Sets.Add(gameplay);

        InputAction jump = new InputAction();
        jump.Name = "Jump";
        jump.Kind = ActionKind.Button;
        jump.Bindings.Add(Key(KeyCode.Space));
        Binding padButton = new Binding();
        padButton.Source = BindingSource.GamepadButton;
        padButton.Code = (uint)GamepadButton.South;
        jump.Bindings.Add(padButton);
        gameplay.Actions.Add(jump);

        InputAction move = new InputAction();
        move.Name = "Move";
        move.Kind = ActionKind.Axis2D;
        Binding wasd = new Binding();
        wasd.Source = BindingSource.Composite2D;
        wasd.NegX = (uint)KeyCode.A;
        wasd.PosX = (uint)KeyCode.D;
        wasd.NegY = (uint)KeyCode.S;
        wasd.PosY = (uint)KeyCode.W;
        move.Bindings.Add(wasd);
        Binding stick = new Binding();
        stick.Source = BindingSource.GamepadStick;
        stick.Code = (uint)StickCode.Left;
        stick.DeadZone = 0.2f;
        move.Bindings.Add(stick);
        gameplay.Actions.Add(move);

        ActionSet menu = new ActionSet();
        menu.Name = "Menu";
        menu.Priority = 10;
        map.Sets.Add(menu);

        InputAction confirm = new InputAction();
        confirm.Name = "Confirm";
        confirm.Kind = ActionKind.Button;
        confirm.Bindings.Add(Key(KeyCode.Space));
        menu.Actions.Add(confirm);

        return map;
    }
}
