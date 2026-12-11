using System;
using System.Collections.Generic;

namespace Diligent.GUI;

/// One action of the game's input map and what it does in the GUI.
///
/// WHERE THE BEEF HELD VIEWS, with the caller keeping the text alive while they were used, these
/// are strings: a C# struct cannot hold a span, and a string needs no such promise.
public readonly struct InputMapCommand : IEquatable<InputMapCommand>
{
    public InputMapCommand(string action, string command)
        : this(action, command, string.Empty, string.Empty)
    {
    }

    public InputMapCommand(string action, string command, string context, string set)
    {
        Action = action;
        Command = command;
        Context = context;
        Set = set;
    }

    /// Its name in the input map ("Back", "Confirm").
    public string Action { get; }

    /// The command it runs.
    public string Command { get; }

    /// Where (a key context predicate; empty: everywhere).
    public string Context { get; }

    /// The action set to read it from (empty: any).
    public string Set { get; }

    public static bool operator ==(InputMapCommand left, InputMapCommand right) =>
        left.Equals(right);

    public static bool operator !=(InputMapCommand left, InputMapCommand right) =>
        !left.Equals(right);

    public bool Equals(InputMapCommand other) =>
        (Action == other.Action) && (Command == other.Command) && (Context == other.Context)
            && (Set == other.Set);

    public override bool Equals(object? obj) => (obj is InputMapCommand other) && Equals(other);

    public override int GetHashCode() => HashCode.Combine(Action, Command, Context, Set);
}

/// Filling a GUI keymap from the game's own input map, which is the one place the two meet.
///
/// The Beef declared this as a free function in a `static {}` block; C# has no free functions, so
/// it is a static class, as every other Beef free function in this port became one.
public static class Keymaps
{
    /// Binds, in `keymap`, each of `actions` to the keys and gamepad buttons the game's input map
    /// gives it, so the menu's Back is the player's Back, rebinding included: Escape and the East
    /// button by default. How many bindings it made.
    public static uint BindFromInputMap(Keymap keymap, Diligent.Input.InputMap map,
        IReadOnlyList<InputMapCommand> actions)
    {
        ArgumentNullException.ThrowIfNull(keymap);
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(actions);

        uint made = 0;
        foreach (InputMapCommand wanted in actions)
        {
            foreach (Diligent.Input.ActionSet set in map.Sets)
            {
                if ((wanted.Set.Length != 0) && (set.Name != wanted.Set))
                {
                    continue;
                }

                foreach (Diligent.Input.InputAction action in set.Actions)
                {
                    if (action.Name != wanted.Action)
                    {
                        continue;
                    }

                    foreach (Diligent.Input.Binding binding in action.Bindings)
                    {
                        if (!StrokeOf(binding, out Keystroke stroke))
                        {
                            continue;
                        }

                        if (keymap.Bind(stroke, wanted.Command, wanted.Context))
                        {
                            made++;
                        }
                    }
                }
            }
        }

        return made;
    }

    /// One binding of the input map as a keystroke; false for what is no keystroke at all (axes,
    /// the mouse, touch) and for a key or a pad button the GUI does not name.
    private static bool StrokeOf(Diligent.Input.Binding binding, out Keystroke outStroke)
    {
        outStroke = new Keystroke();
        if (binding.Source == Diligent.Input.BindingSource.Key)
        {
            uint code = GuiInputBridge.MapKey((Diligent.Shell.KeyCode)binding.Code);
            if (code == (uint)KeyCode.Unknown)
            {
                return false;
            }

            outStroke = new Keystroke(
                code,
                GuiInputBridge.MapModifiers((Diligent.Shell.KeyModifiers)binding.Modifiers),
                false);
            return true;
        }

        if (binding.Source == Diligent.Input.BindingSource.GamepadButton)
        {
            if (!GuiInputBridge.MapPadButton(
                (Diligent.Shell.GamepadButton)binding.Code, out PadButton pad))
            {
                return false;
            }

            outStroke = new Keystroke((uint)pad, 0, true);
            return true;
        }

        return false;
    }
}
