using System;
using System.Collections.Generic;
using Diligent.Shell;

namespace Diligent.Input;

/// A game's controls as the player has them: the game's map with the player's overrides over it,
/// kept on an action runtime. The map stays as authored and the overrides (InputBindingOverrides)
/// lie over it, kept wherever the host saves them (a run's save file); a change reaches the runtime
/// at once without resetting the game's sets. A binding comes by name (ParseControl) or as the
/// player's next press (a capture), and replaces only the action's binding for that kind of device:
/// rebinding the keyboard keeps the pad's. Without a store the overrides live here, for the run
/// only.
public sealed class PlayerBindings
{
    /// The game's own, as authored.
    private readonly InputMap m_map = new InputMap();
    private readonly InputBindingOverrides m_own = new InputBindingOverrides();

    /// BORROWED.
    private ActionRuntime? m_runtime;
    private bool m_installed;

    /// BORROWED; null: m_own.
    private InputBindingOverrides? m_store;
    private Action? m_changed;
    private bool m_capturing;

    /// A capture ended this frame: the runtime rests until the next Poll.
    private bool m_resting;
    private InputKind m_captureKind = InputKind.Keyboard;
    private string m_captureSet = string.Empty;
    private string m_captureAction = string.Empty;

    public bool IsCapturing => m_capturing;

    /// The overrides now. BORROWED.
    public InputBindingOverrides Current => Overrides;

    private InputBindingOverrides Overrides => m_store ?? m_own;

    /// A control by name, as a binding: "Key.Space", "Mouse.Left", "Pad.South",
    /// "PadAxis.RightTrigger", each name as the shell's enum spells it, in any case. False when the
    /// device or the name is unknown.
    public static bool ParseControl(string text, out Binding outBinding)
    {
        ArgumentNullException.ThrowIfNull(text);

        outBinding = new Binding();
        int dot = text.IndexOf('.', StringComparison.Ordinal);
        if (dot < 0)
        {
            return false;
        }

        string device = text[..dot];
        string name = text[(dot + 1)..];
        if (SameName(device, "Key"))
        {
            if (!ScriptedInputSource.ParseKey(name, out KeyCode key))
            {
                return false;
            }

            outBinding.Source = BindingSource.Key;
            outBinding.Code = (uint)key;
        }
        else if (SameName(device, "Mouse"))
        {
            if (!ScriptedInputSource.ParseMouseButton(name, out MouseButton button))
            {
                return false;
            }

            outBinding.Source = BindingSource.MouseButton;
            outBinding.Code = (uint)button;
        }
        else if (SameName(device, "Pad"))
        {
            if (!ScriptedInputSource.ParsePadButton(name, out GamepadButton button))
            {
                return false;
            }

            outBinding.Source = BindingSource.GamepadButton;
            outBinding.Code = (uint)button;
        }
        else if (SameName(device, "PadAxis"))
        {
            if (!ScriptedInputSource.ParsePadAxis(name, out GamepadAxis axis))
            {
                return false;
            }

            outBinding.Source = BindingSource.GamepadAxis;
            outBinding.Code = (uint)axis;
        }
        else
        {
            return false;
        }

        return true;
    }

    /// current with replacement in place of its first binding of the same kind (the keyboard and
    /// the mouse are one kind, the pad another, touch a third), the rest of that kind dropped;
    /// after the others when it has none of that kind. Appended to outBindings.
    public static void WithBindingOfKind(ReadOnlySpan<Binding> current, Binding replacement,
        List<Binding> outBindings)
    {
        ArgumentNullException.ThrowIfNull(outBindings);

        InputKind kind = ShownBinding.KindOf(replacement);
        bool placed = false;
        foreach (Binding binding in current)
        {
            if (ShownBinding.KindOf(binding) != kind)
            {
                outBindings.Add(binding);
                continue;
            }

            if (!placed)
            {
                outBindings.Add(replacement);
                placed = true;
            }
        }

        if (!placed)
        {
            outBindings.Add(replacement);
        }
    }

    /// Where the overrides are kept (BORROWED), and what to call when they change. Null: kept here.
    public void SetStore(InputBindingOverrides? store, Action? changed)
    {
        m_store = store;
        m_changed = changed;
    }

    /// Installs map on runtime with the overrides over it; runtime is remembered.
    public void Install(ActionRuntime runtime, InputMap map)
    {
        ArgumentNullException.ThrowIfNull(runtime);
        ArgumentNullException.ThrowIfNull(map);

        m_runtime = runtime;
        map.CopyTo(m_map);
        m_installed = true;

        InputMap effective = new InputMap();
        map.CopyTo(effective);
        Overrides.ApplyTo(effective);
        runtime.SetMap(effective);
    }

    /// Applies the overrides again over the game's bindings, action by action, keeping the
    /// runtime's sets as they are: after the store changed underneath (a save file opened).
    public void Reapply()
    {
        if ((m_runtime == null) || !m_installed)
        {
            return;
        }

        InputMap effective = new InputMap();
        m_map.CopyTo(effective);
        Overrides.ApplyTo(effective);
        foreach (ActionSet set in effective.Sets)
        {
            foreach (InputAction action in set.Actions)
            {
                _ = m_runtime.ReplaceBindings(set.Name, action.Name,
                    System.Runtime.InteropServices.CollectionsMarshal.AsSpan(action.Bindings));
            }
        }
    }

    /// Binds action (in set; empty: the set it is read from) to binding, in place of its binding of
    /// the same kind. False when there is no such action, or it is two dimensional (one control
    /// cannot drive two axes).
    public bool Set(string set, string action, Binding binding)
    {
        if (m_runtime == null)
        {
            return false;
        }

        string setName = string.IsNullOrEmpty(set) ? m_runtime.SetOf(action) : set;
        InputAction? current = m_runtime.FindAction(setName, action);
        if ((current == null) || (current.Kind == ActionKind.Axis2D))
        {
            return false;
        }

        List<Binding> bindings = [];
        WithBindingOfKind(
            System.Runtime.InteropServices.CollectionsMarshal.AsSpan(current.Bindings),
            binding, bindings);
        _ = m_runtime.ReplaceBindings(setName, action,
            System.Runtime.InteropServices.CollectionsMarshal.AsSpan(bindings));
        Overrides.Set(setName, action,
            System.Runtime.InteropServices.CollectionsMarshal.AsSpan(bindings));
        Changed();
        return true;
    }

    /// Gives action (in set; empty: the set it is read from) the game's own bindings again. False
    /// when there is no such action.
    public bool Reset(string set, string action)
    {
        if (m_runtime == null)
        {
            return false;
        }

        string setName = string.IsNullOrEmpty(set) ? m_runtime.SetOf(action) : set;
        InputAction? authored = FindIn(m_map, setName, action);
        if (authored == null)
        {
            return false;
        }

        _ = m_runtime.ReplaceBindings(setName, action,
            System.Runtime.InteropServices.CollectionsMarshal.AsSpan(authored.Bindings));
        Overrides.Clear(setName, action);
        Changed();
        return true;
    }

    /// Every action back to the game's own bindings.
    public void ResetAll()
    {
        if (Overrides.Overrides.Count == 0)
        {
            return;
        }

        Overrides.Overrides.Clear();
        Reapply();
        Changed();
    }

    /// Starts taking the player's next press on a device of kind as action's binding (in set;
    /// empty: the set it is read from); every action reads released meanwhile. Escape, or the pad's
    /// Back, cancels. False, and nothing taken, when there is no such action or it is not a button.
    public bool BeginCapture(string set, string action, InputKind kind)
    {
        if (m_runtime == null)
        {
            return false;
        }

        string setName = string.IsNullOrEmpty(set) ? m_runtime.SetOf(action) : set;
        InputAction? current = m_runtime.FindAction(setName, action);
        if ((current == null) || (current.Kind != ActionKind.Button))
        {
            return false;
        }

        m_captureSet = setName;
        m_captureAction = action;
        m_captureKind = (kind == InputKind.Pad) ? InputKind.Pad : InputKind.Keyboard;
        m_capturing = true;
        m_runtime.SetListening(true);
        return true;
    }

    public void CancelCapture()
    {
        if (!m_capturing && !m_resting)
        {
            return;
        }

        m_capturing = false;
        m_resting = false;
        m_runtime?.SetListening(false);
    }

    /// Takes this frame's first press of the kind being captured, if any. Call before the
    /// runtime's update, every frame. The frame a capture ends in still rests, so the press that
    /// ended it is held through a rest and fires nothing until it is let go.
    public void Poll(IInputSourceProvider source)
    {
        ArgumentNullException.ThrowIfNull(source);

        if (m_resting)
        {
            m_resting = false;
            if (!m_capturing)
            {
                m_runtime?.SetListening(false);
            }
        }

        if (!m_capturing)
        {
            return;
        }

        IKeyboard? keyboard = source.Keyboard;
        IMouse? mouse = source.Mouse;
        foreach (InputEvent input in source.Events)
        {
            bool taken = false;
            bool cancel = false;
            Binding binding = new Binding();
            if (m_captureKind == InputKind.Keyboard)
            {
                // A key's edge only: a held key repeats its KeyDown.
                if ((input.Kind == InputEventKind.KeyDown) && (keyboard != null)
                    && keyboard.IsKeyPressed(input.Key))
                {
                    if (input.Key == KeyCode.Escape)
                    {
                        cancel = true;
                    }
                    else
                    {
                        binding.Source = BindingSource.Key;
                        binding.Code = (uint)input.Key;
                        taken = true;
                    }
                }
                else if ((input.Kind == InputEventKind.MouseButtonDown) && (mouse != null)
                    && mouse.IsButtonPressed(input.Button))
                {
                    binding.Source = BindingSource.MouseButton;
                    binding.Code = (uint)input.Button;
                    taken = true;
                }
            }
            else if (input.Kind == InputEventKind.GamepadButtonDown)
            {
                if (input.PadButton == GamepadButton.Back)
                {
                    cancel = true;
                }
                else
                {
                    binding.Source = BindingSource.GamepadButton;
                    binding.Code = (uint)input.PadButton;
                    taken = true;
                }
            }
            else if ((input.Kind == InputEventKind.GamepadAxis)
                && (input.Value >= ActionRuntime.PressPoint)
                && ((input.PadAxis == GamepadAxis.LeftTrigger)
                    || (input.PadAxis == GamepadAxis.RightTrigger)))
            {
                binding.Source = BindingSource.GamepadAxis;
                binding.Code = (uint)input.PadAxis;
                taken = true;
            }

            if (cancel || taken)
            {
                m_capturing = false;

                // Listening ends at the next Poll.
                m_resting = true;
                if (taken)
                {
                    _ = Set(m_captureSet, m_captureAction, binding);
                }

                return;
            }
        }
    }

    /// Whether a and b are the same name, ASCII case ignored.
    private static bool SameName(string a, string b) =>
        string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private static InputAction? FindIn(InputMap map, string set, string action)
    {
        foreach (ActionSet candidate in map.Sets)
        {
            if (!string.Equals(candidate.Name, set, StringComparison.Ordinal))
            {
                continue;
            }

            foreach (InputAction a in candidate.Actions)
            {
                if (string.Equals(a.Name, action, StringComparison.Ordinal))
                {
                    return a;
                }
            }
        }

        return null;
    }

    private void Changed() => m_changed?.Invoke();
}
