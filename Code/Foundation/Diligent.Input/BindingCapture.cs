using System;
using Diligent.Shell;

namespace Diligent.Input;

/// Listening for the next physical input, for a rebind screen.
///
/// Polled once a frame while the screen is listening: the first ACTIVATED input matching the
/// filter comes back as a ready made Binding, and false means keep listening. Cancelling is the
/// screen's business, not this one's.
public static class BindingCapture
{
    /// Deliberately high, and deliberately not the press point: an axis at rest is rarely at
    /// exactly zero, and a rebind that captured drift would bind a stick the player never touched.
    public const float ActivatePoint = 0.6f;

    public static bool Capture(IInputSourceProvider devices, CaptureFilter filter,
        out Binding binding)
    {
        ArgumentNullException.ThrowIfNull(devices);

        binding = new Binding();

        if (filter.Keys)
        {
            IKeyboard? keyboard = devices.Keyboard;
            if (keyboard != null)
            {
                // From one: Unknown is not a key anybody can press.
                for (uint code = 1; code < (uint)KeyCode.Count; code++)
                {
                    if (!keyboard.IsKeyPressed((KeyCode)code))
                    {
                        continue;
                    }

                    binding.Source = BindingSource.Key;
                    binding.Code = code;
                    return true;
                }
            }
        }

        if (filter.MouseButtons)
        {
            IMouse? mouse = devices.Mouse;
            if (mouse != null)
            {
                for (uint code = 0; code < (uint)MouseButton.Count; code++)
                {
                    if (!mouse.IsButtonPressed((MouseButton)code))
                    {
                        continue;
                    }

                    binding.Source = BindingSource.MouseButton;
                    binding.Code = code;
                    return true;
                }
            }
        }

        int pads = devices.GamepadCount;
        for (int p = 0; p < pads; p++)
        {
            IGamepad? pad = devices.GetGamepad(p);
            if ((pad == null) || !pad.Connected)
            {
                continue;
            }

            if (filter.GamepadButtons)
            {
                for (uint code = 0; code < (uint)GamepadButton.Count; code++)
                {
                    if (!pad.IsButtonPressed((GamepadButton)code))
                    {
                        continue;
                    }

                    binding.Source = BindingSource.GamepadButton;
                    binding.Code = code;
                    return true;
                }
            }

            // Sticks BEFORE axes: a deflected stick is two axes over the threshold, and binding it
            // as one of them would give a rebind screen half a stick.
            if (filter.GamepadSticks)
            {
                float lx = pad.Axis(GamepadAxis.LeftX);
                float ly = pad.Axis(GamepadAxis.LeftY);
                float rx = pad.Axis(GamepadAxis.RightX);
                float ry = pad.Axis(GamepadAxis.RightY);

                if (((lx * lx) + (ly * ly)) > (ActivatePoint * ActivatePoint))
                {
                    binding.Source = BindingSource.GamepadStick;
                    binding.Code = (uint)StickCode.Left;
                    return true;
                }

                if (((rx * rx) + (ry * ry)) > (ActivatePoint * ActivatePoint))
                {
                    binding.Source = BindingSource.GamepadStick;
                    binding.Code = (uint)StickCode.Right;
                    return true;
                }
            }

            if (filter.GamepadAxes)
            {
                for (uint code = 0; code < (uint)GamepadAxis.Count; code++)
                {
                    if (float.Abs(pad.Axis((GamepadAxis)code)) <= ActivatePoint)
                    {
                        continue;
                    }

                    binding.Source = BindingSource.GamepadAxis;
                    binding.Code = code;
                    return true;
                }
            }
        }

        return false;
    }
}
