using System;
using System.Collections.Generic;
using Diligent.Input;

namespace Diligent.Editor.Input;

/// The input map page's headless edits: the guarded lookups the editors mutate through, fresh
/// bindings, the names the page shows, the source cycle, and the capture filter a listen uses.
public static class InputMapEdit
{
    public static ActionSet? SetAt(InputMap map, int set)
    {
        ArgumentNullException.ThrowIfNull(map);
        return ((set >= 0) && (set < map.Sets.Count)) ? map.Sets[set] : null;
    }

    public static InputAction? ActionAt(InputMap map, int set, int action)
    {
        ActionSet? s = SetAt(map, set);
        return ((s != null) && (action >= 0) && (action < s.Actions.Count))
            ? s.Actions[action]
            : null;
    }

    public static bool HasBinding(InputMap map, int set, int action, int binding)
    {
        InputAction? a = ActionAt(map, set, action);
        return (a != null) && (binding >= 0) && (binding < a.Bindings.Count);
    }

    /// A fresh binding for an action: a stick for a 2D axis, a key otherwise.
    public static Binding FreshBinding(ActionKind kind)
    {
        Binding fresh = new Binding();
        if (kind == ActionKind.Axis2D)
        {
            fresh.Source = BindingSource.GamepadStick;
        }

        return fresh;
    }

    /// A fresh binding of `source`, for the Add Binding menu.
    public static Binding FreshBinding(BindingSource source)
    {
        Binding fresh = new Binding
        {
            Source = source,
        };

        return fresh;
    }

    /// Whether an action of `kind` takes a `source` binding.
    public static bool SourceFitsKind(ActionKind kind, BindingSource source)
    {
        List<BindingSource> valid = [];
        BindingNames.ValidSources(kind, valid);
        return valid.Contains(source);
    }

    /// A source as the page names it: what the user plugs in or touches.
    public static string SourceTitle(BindingSource source) => source switch
    {
        BindingSource.Key => "Key",
        BindingSource.MouseButton => "Mouse button",
        BindingSource.MouseAxis => "Mouse axis",
        BindingSource.MouseDelta => "Mouse movement",
        BindingSource.GamepadButton => "Gamepad button",
        BindingSource.GamepadAxis => "Gamepad axis",
        BindingSource.GamepadStick => "Gamepad stick",
        BindingSource.Composite2D => "Four keys",
        BindingSource.TouchButton => "Touch button",
        BindingSource.TouchStick => "Touch stick",
        _ => "Touch drag",
    };

    /// An action kind as the page names it.
    public static string KindTitle(ActionKind kind) => kind switch
    {
        ActionKind.Button => "Button",
        ActionKind.Axis1D => "1D axis",
        _ => "2D axis",
    };

    /// When an action fires, as the page names it.
    public static string InteractionTitle(InteractionKind kind) => kind switch
    {
        InteractionKind.None => "On press",
        InteractionKind.Hold => "Hold",
        InteractionKind.Tap => "Tap",
        _ => "Double tap",
    };

    /// The next source valid for the action, on a fresh binding since the source specifics mean
    /// nothing across sources.
    public static Binding CycleSource(ActionKind kind, Binding current)
    {
        List<BindingSource> valid = [];
        BindingNames.ValidSources(kind, valid);
        if (valid.Count == 0)
        {
            return current;
        }

        int index = 0;
        for (int i = 0; i < valid.Count; i++)
        {
            if (valid[i] == current.Source)
            {
                index = i;
                break;
            }
        }

        Binding fresh = new Binding
        {
            Source = valid[(index + 1) % valid.Count],
        };

        return fresh;
    }

    /// What a listen on `kind` accepts; a composite direction takes keys only.
    public static CaptureFilter FilterFor(ActionKind kind, bool compositeDirection)
    {
        CaptureFilter filter = new CaptureFilter();
        if (compositeDirection)
        {
            filter.MouseButtons = false;
            filter.GamepadButtons = false;
            return filter;
        }

        switch (kind)
        {
            case ActionKind.Button:
                // Keys, mouse and pad buttons.
                break;

            case ActionKind.Axis1D:
                filter.GamepadAxes = true;
                break;

            default:
                filter.Keys = false;
                filter.MouseButtons = false;
                filter.GamepadButtons = false;
                filter.GamepadSticks = true;
                break;
        }

        return filter;
    }

    /// Writes a captured binding into its slot: the whole binding, or one composite direction's key
    /// code.
    public static void ApplyCapture(InputMap map, int set, int action, int binding, int direction,
        Binding captured)
    {
        InputAction? a = ActionAt(map, set, action);
        if ((a == null) || (binding < 0) || (binding >= a.Bindings.Count))
        {
            return;
        }

        if (direction < 0)
        {
            a.Bindings[binding] = captured;
            return;
        }

        Binding slot = a.Bindings[binding];
        switch (direction)
        {
            case 0:
                slot.NegX = captured.Code;
                break;

            case 1:
                slot.PosX = captured.Code;
                break;

            case 2:
                slot.NegY = captured.Code;
                break;

            default:
                slot.PosY = captured.Code;
                break;
        }

        a.Bindings[binding] = slot;
    }
}
