using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.Shell;

namespace Diligent.Input;

/// Human readable names for bindings and the enums around them.
///
/// Formatting over shell codes and a Binding, and nothing else: no UI and no editor. It lives here
/// rather than in the editor's input map page so a HUD button prompt and a rebind screen render a
/// binding exactly the way the editor does, instead of each growing its own table that drifts.
public static class BindingNames
{
    /// A key code to a short label: "A".."Z", "0".."9", "F1".."F24", the named keys, else
    /// "Key#&lt;code&gt;" so an unnamed key still shows something a person can report.
    public static void KeyName(uint code, StringBuilder outName)
    {
        ArgumentNullException.ThrowIfNull(outName);

        const uint A = (uint)KeyCode.A;
        const uint Z = (uint)KeyCode.Z;
        const uint Num0 = (uint)KeyCode.Num0;
        const uint Num9 = (uint)KeyCode.Num9;
        const uint F1 = (uint)KeyCode.F1;
        const uint F24 = (uint)KeyCode.F24;

        if ((code >= A) && (code <= Z))
        {
            _ = outName.Append((char)('A' + (code - A)));
            return;
        }

        if ((code >= Num0) && (code <= Num9))
        {
            _ = outName.Append((char)('0' + (code - Num0)));
            return;
        }

        if ((code >= F1) && (code <= F24))
        {
            _ = outName.Append(CultureInfo.InvariantCulture, $"F{code - F1 + 1}");
            return;
        }

        switch ((KeyCode)code)
        {
            case KeyCode.Return: _ = outName.Append("Return"); break;
            case KeyCode.Escape: _ = outName.Append("Escape"); break;
            case KeyCode.Backspace: _ = outName.Append("Backspace"); break;
            case KeyCode.Tab: _ = outName.Append("Tab"); break;
            case KeyCode.Space: _ = outName.Append("Space"); break;
            case KeyCode.Left: _ = outName.Append("Left"); break;
            case KeyCode.Right: _ = outName.Append("Right"); break;
            case KeyCode.Up: _ = outName.Append("Up"); break;
            case KeyCode.Down: _ = outName.Append("Down"); break;
            case KeyCode.LeftShift: _ = outName.Append("LShift"); break;
            case KeyCode.RightShift: _ = outName.Append("RShift"); break;
            case KeyCode.LeftCtrl: _ = outName.Append("LCtrl"); break;
            case KeyCode.RightCtrl: _ = outName.Append("RCtrl"); break;
            case KeyCode.LeftAlt: _ = outName.Append("LAlt"); break;
            case KeyCode.RightAlt: _ = outName.Append("RAlt"); break;
            default:
                _ = outName.Append(CultureInfo.InvariantCulture, $"Key#{code}");
                break;
        }
    }

    /// A gamepad button by POSITION, which is how it is bound: "Pad South" whatever the pad prints
    /// on that button. One of its own for every button, so a prompt's sheet can tell any two apart.
    public static string PadButtonName(uint code) => (GamepadButton)code switch
    {
        GamepadButton.South => "Pad South",
        GamepadButton.East => "Pad East",
        GamepadButton.West => "Pad West",
        GamepadButton.North => "Pad North",
        GamepadButton.LeftShoulder => "Pad LB",
        GamepadButton.RightShoulder => "Pad RB",
        GamepadButton.DPadUp => "DPad Up",
        GamepadButton.DPadDown => "DPad Down",
        GamepadButton.DPadLeft => "DPad Left",
        GamepadButton.DPadRight => "DPad Right",
        GamepadButton.Start => "Pad Start",
        GamepadButton.Back => "Pad Back",

        // The left stick pressed.
        GamepadButton.LeftStick => "Pad LS",
        GamepadButton.RightStick => "Pad RS",
        GamepadButton.Guide => "Pad Guide",
        GamepadButton.LeftPaddle1 => "Pad Left Paddle 1",
        GamepadButton.LeftPaddle2 => "Pad Left Paddle 2",
        GamepadButton.RightPaddle1 => "Pad Right Paddle 1",
        GamepadButton.RightPaddle2 => "Pad Right Paddle 2",
        GamepadButton.Touchpad => "Pad Touchpad",
        GamepadButton.Misc1 => "Pad Misc",
        _ => "Pad Button",
    };

    /// A whole binding, dispatching on the physical control its source names.
    public static void DescribeBinding(Binding binding, StringBuilder outName)
    {
        ArgumentNullException.ThrowIfNull(outName);

        switch (binding.Source)
        {
            case BindingSource.Key:
                KeyName(binding.Code, outName);
                break;

            case BindingSource.MouseButton:
                _ = outName.Append((MouseButton)binding.Code switch
                {
                    MouseButton.Left => "Mouse Left",
                    MouseButton.Right => "Mouse Right",
                    MouseButton.Middle => "Mouse Middle",
                    _ => "Mouse Button",
                });
                break;

            case BindingSource.MouseAxis:
                _ = outName.Append((MouseAxisCode)binding.Code switch
                {
                    MouseAxisCode.DeltaX => "Mouse dX",
                    MouseAxisCode.DeltaY => "Mouse dY",
                    MouseAxisCode.Wheel => "Mouse Wheel",
                    _ => "Mouse Axis",
                });
                break;

            case BindingSource.MouseDelta:
                _ = outName.Append("Mouse Delta (2D)");
                break;

            case BindingSource.GamepadButton:
                _ = outName.Append(PadButtonName(binding.Code));
                break;

            case BindingSource.GamepadAxis:
                _ = outName.Append((GamepadAxis)binding.Code switch
                {
                    GamepadAxis.LeftX => "Pad Left X",
                    GamepadAxis.LeftY => "Pad Left Y",
                    GamepadAxis.RightX => "Pad Right X",
                    GamepadAxis.RightY => "Pad Right Y",
                    GamepadAxis.LeftTrigger => "Pad LT",
                    GamepadAxis.RightTrigger => "Pad RT",
                    _ => "Pad Axis",
                });
                break;

            case BindingSource.GamepadStick:
                _ = outName.Append(((StickCode)binding.Code == StickCode.Left)
                    ? "Left Stick" : "Right Stick");
                break;

            case BindingSource.TouchButton:
                _ = outName.Append("Touch Region");
                break;

            case BindingSource.TouchStick:
                _ = outName.Append("Touch Stick");
                break;

            case BindingSource.TouchDrag:
                _ = outName.Append("Touch Drag");
                break;

            case BindingSource.Composite2D:
                // Up, left, down, right, as a player reads them ("W A S D"; the arrows "Up Left
                // Down Right").
                KeyName(binding.PosY, outName);
                _ = outName.Append(' ');
                KeyName(binding.NegX, outName);
                _ = outName.Append(' ');
                KeyName(binding.NegY, outName);
                _ = outName.Append(' ');
                KeyName(binding.PosX, outName);
                break;

            default:
                break;
        }
    }

    /// The short name of a binding source, for a grid column rather than a prompt.
    public static string SourceName(BindingSource source) => source switch
    {
        BindingSource.Key => "Key",
        BindingSource.MouseButton => "MouseBtn",
        BindingSource.MouseAxis => "MouseAxis",
        BindingSource.MouseDelta => "MouseDelta",
        BindingSource.GamepadButton => "PadBtn",
        BindingSource.GamepadAxis => "PadAxis",
        BindingSource.GamepadStick => "PadStick",
        BindingSource.Composite2D => "Keys4",
        BindingSource.TouchButton => "TouchBtn",
        BindingSource.TouchStick => "TouchStick",
        BindingSource.TouchDrag => "TouchDrag",
        _ => "Unknown",
    };

    /// The sources an action of kind accepts, in CYCLE order: an editor stepping a binding through
    /// its choices walks this list, so it has to agree with what InputMap validation allows or the
    /// editor offers a source that then fails.
    public static void ValidSources(ActionKind kind, List<BindingSource> outSources)
    {
        ArgumentNullException.ThrowIfNull(outSources);

        switch (kind)
        {
            case ActionKind.Button:
                outSources.Add(BindingSource.Key);
                outSources.Add(BindingSource.MouseButton);
                outSources.Add(BindingSource.GamepadButton);
                outSources.Add(BindingSource.TouchButton);
                break;

            case ActionKind.Axis1D:
                outSources.Add(BindingSource.Key);
                outSources.Add(BindingSource.MouseButton);
                outSources.Add(BindingSource.GamepadButton);
                outSources.Add(BindingSource.MouseAxis);
                outSources.Add(BindingSource.GamepadAxis);
                break;

            case ActionKind.Axis2D:
                outSources.Add(BindingSource.GamepadStick);
                outSources.Add(BindingSource.Composite2D);
                outSources.Add(BindingSource.MouseDelta);
                outSources.Add(BindingSource.TouchStick);
                outSources.Add(BindingSource.TouchDrag);
                break;

            default:
                break;
        }
    }

    public static string KindName(ActionKind kind) => kind switch
    {
        ActionKind.Button => "Button",
        ActionKind.Axis1D => "Axis1D",
        ActionKind.Axis2D => "Axis2D",
        _ => "Unknown",
    };

    public static string InteractionName(InteractionKind kind) => kind switch
    {
        InteractionKind.None => "On Press",
        InteractionKind.Hold => "Hold",
        InteractionKind.Tap => "Tap",
        InteractionKind.DoubleTap => "Double Tap",
        _ => "Unknown",
    };
}
