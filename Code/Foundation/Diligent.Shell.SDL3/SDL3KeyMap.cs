namespace Diligent.Shell.SDL3;

using global::SDL3;

/// SDL's enums to the shell's.
///
/// SCANCODES, not keycodes: a scancode is the physical key, so WASD stays under the same
/// fingers on a French layout. A keycode would move with the layout, which is right for
/// typing and wrong for controls.
public static class SDL3KeyMap
{
    /// The ranges are contiguous in BOTH enums, so they map by offset. Anything else is a
    /// table below. A scancode with no mapping is Unknown, which is a key the shell does
    /// not name rather than an error.
    public static KeyCode Key(SDL_Scancode scancode)
    {
        int sc = (int)scancode;

        if ((sc >= (int)SDL_Scancode.SDL_SCANCODE_A) && (sc <= (int)SDL_Scancode.SDL_SCANCODE_Z))
        {
            return (KeyCode)((int)KeyCode.A + (sc - (int)SDL_Scancode.SDL_SCANCODE_A));
        }

        // SDL orders the digit row 1..9 then 0, and so does KeyCode, but zero is not
        // adjacent to nine in either, so it is handled apart.
        if ((sc >= (int)SDL_Scancode.SDL_SCANCODE_1) && (sc <= (int)SDL_Scancode.SDL_SCANCODE_9))
        {
            return (KeyCode)((int)KeyCode.Num1 + (sc - (int)SDL_Scancode.SDL_SCANCODE_1));
        }

        if (sc == (int)SDL_Scancode.SDL_SCANCODE_0)
        {
            return KeyCode.Num0;
        }

        if ((sc >= (int)SDL_Scancode.SDL_SCANCODE_F1)
            && (sc <= (int)SDL_Scancode.SDL_SCANCODE_F12))
        {
            return (KeyCode)((int)KeyCode.F1 + (sc - (int)SDL_Scancode.SDL_SCANCODE_F1));
        }

        if ((sc >= (int)SDL_Scancode.SDL_SCANCODE_F13)
            && (sc <= (int)SDL_Scancode.SDL_SCANCODE_F24))
        {
            return (KeyCode)((int)KeyCode.F13 + (sc - (int)SDL_Scancode.SDL_SCANCODE_F13));
        }

        // The keypad runs 1..9 then 0, same as the digit row.
        if ((sc >= (int)SDL_Scancode.SDL_SCANCODE_KP_1)
            && (sc <= (int)SDL_Scancode.SDL_SCANCODE_KP_9))
        {
            return (KeyCode)((int)KeyCode.Keypad1
                + (sc - (int)SDL_Scancode.SDL_SCANCODE_KP_1));
        }

        return scancode switch
        {
            SDL_Scancode.SDL_SCANCODE_RETURN => KeyCode.Return,
            SDL_Scancode.SDL_SCANCODE_ESCAPE => KeyCode.Escape,
            SDL_Scancode.SDL_SCANCODE_BACKSPACE => KeyCode.Backspace,
            SDL_Scancode.SDL_SCANCODE_TAB => KeyCode.Tab,
            SDL_Scancode.SDL_SCANCODE_SPACE => KeyCode.Space,
            SDL_Scancode.SDL_SCANCODE_UP => KeyCode.Up,
            SDL_Scancode.SDL_SCANCODE_DOWN => KeyCode.Down,
            SDL_Scancode.SDL_SCANCODE_LEFT => KeyCode.Left,
            SDL_Scancode.SDL_SCANCODE_RIGHT => KeyCode.Right,
            SDL_Scancode.SDL_SCANCODE_LCTRL => KeyCode.LeftCtrl,
            SDL_Scancode.SDL_SCANCODE_LSHIFT => KeyCode.LeftShift,
            SDL_Scancode.SDL_SCANCODE_LALT => KeyCode.LeftAlt,
            SDL_Scancode.SDL_SCANCODE_LGUI => KeyCode.LeftGui,
            SDL_Scancode.SDL_SCANCODE_RCTRL => KeyCode.RightCtrl,
            SDL_Scancode.SDL_SCANCODE_RSHIFT => KeyCode.RightShift,
            SDL_Scancode.SDL_SCANCODE_RALT => KeyCode.RightAlt,
            SDL_Scancode.SDL_SCANCODE_RGUI => KeyCode.RightGui,
            SDL_Scancode.SDL_SCANCODE_DELETE => KeyCode.Delete,
            SDL_Scancode.SDL_SCANCODE_INSERT => KeyCode.Insert,
            SDL_Scancode.SDL_SCANCODE_HOME => KeyCode.Home,
            SDL_Scancode.SDL_SCANCODE_END => KeyCode.End,
            SDL_Scancode.SDL_SCANCODE_PAGEUP => KeyCode.PageUp,
            SDL_Scancode.SDL_SCANCODE_PAGEDOWN => KeyCode.PageDown,
            SDL_Scancode.SDL_SCANCODE_KP_ENTER => KeyCode.KeypadEnter,
            SDL_Scancode.SDL_SCANCODE_KP_0 => KeyCode.Keypad0,
            SDL_Scancode.SDL_SCANCODE_KP_DIVIDE => KeyCode.KeypadDivide,
            SDL_Scancode.SDL_SCANCODE_KP_MULTIPLY => KeyCode.KeypadMultiply,
            SDL_Scancode.SDL_SCANCODE_KP_MINUS => KeyCode.KeypadMinus,
            SDL_Scancode.SDL_SCANCODE_KP_PLUS => KeyCode.KeypadPlus,
            SDL_Scancode.SDL_SCANCODE_KP_PERIOD => KeyCode.KeypadDecimal,
            SDL_Scancode.SDL_SCANCODE_MINUS => KeyCode.Minus,
            SDL_Scancode.SDL_SCANCODE_EQUALS => KeyCode.Equals,
            SDL_Scancode.SDL_SCANCODE_LEFTBRACKET => KeyCode.LeftBracket,
            SDL_Scancode.SDL_SCANCODE_RIGHTBRACKET => KeyCode.RightBracket,
            SDL_Scancode.SDL_SCANCODE_BACKSLASH => KeyCode.Backslash,
            SDL_Scancode.SDL_SCANCODE_SEMICOLON => KeyCode.Semicolon,
            SDL_Scancode.SDL_SCANCODE_APOSTROPHE => KeyCode.Apostrophe,
            SDL_Scancode.SDL_SCANCODE_GRAVE => KeyCode.Grave,
            SDL_Scancode.SDL_SCANCODE_COMMA => KeyCode.Comma,
            SDL_Scancode.SDL_SCANCODE_PERIOD => KeyCode.Period,
            SDL_Scancode.SDL_SCANCODE_SLASH => KeyCode.Slash,
            SDL_Scancode.SDL_SCANCODE_CAPSLOCK => KeyCode.CapsLock,
            SDL_Scancode.SDL_SCANCODE_SCROLLLOCK => KeyCode.ScrollLock,
            SDL_Scancode.SDL_SCANCODE_NUMLOCKCLEAR => KeyCode.NumLock,
            SDL_Scancode.SDL_SCANCODE_PRINTSCREEN => KeyCode.PrintScreen,
            SDL_Scancode.SDL_SCANCODE_PAUSE => KeyCode.Pause,
            SDL_Scancode.SDL_SCANCODE_APPLICATION => KeyCode.Menu,

            // A phone's back button, a keyboard's Back key.
            SDL_Scancode.SDL_SCANCODE_AC_BACK => KeyCode.Back,
            _ => KeyCode.Unknown,
        };
    }

    /// Left and right are kept APART, because a shortcut that means one of them (right alt
    /// as AltGr) cannot be told from the other once they are merged.
    ///
    /// Takes a `ushort` where the Beef took `SDL_Keymod`: the binding declares that name as a
    /// `global using` alias for `ushort`, and a `global using` stops at the assembly that
    /// declares it. The underlying type is what the name meant, so it is what the signature
    /// says, and the bits are SDL's own `uint` constants.
    public static KeyModifiers Modifiers(ushort mod)
    {
        KeyModifiers result = KeyModifiers.None;
        if ((mod & SDL.SDL_KMOD_LSHIFT) != 0)
        {
            result |= KeyModifiers.LeftShift;
        }

        if ((mod & SDL.SDL_KMOD_RSHIFT) != 0)
        {
            result |= KeyModifiers.RightShift;
        }

        if ((mod & SDL.SDL_KMOD_LCTRL) != 0)
        {
            result |= KeyModifiers.LeftCtrl;
        }

        if ((mod & SDL.SDL_KMOD_RCTRL) != 0)
        {
            result |= KeyModifiers.RightCtrl;
        }

        if ((mod & SDL.SDL_KMOD_LALT) != 0)
        {
            result |= KeyModifiers.LeftAlt;
        }

        if ((mod & SDL.SDL_KMOD_RALT) != 0)
        {
            result |= KeyModifiers.RightAlt;
        }

        if ((mod & SDL.SDL_KMOD_LGUI) != 0)
        {
            result |= KeyModifiers.LeftGui;
        }

        if ((mod & SDL.SDL_KMOD_RGUI) != 0)
        {
            result |= KeyModifiers.RightGui;
        }

        if ((mod & SDL.SDL_KMOD_NUM) != 0)
        {
            result |= KeyModifiers.NumLock;
        }

        if ((mod & SDL.SDL_KMOD_CAPS) != 0)
        {
            result |= KeyModifiers.CapsLock;
        }

        if ((mod & SDL.SDL_KMOD_SCROLL) != 0)
        {
            result |= KeyModifiers.ScrollLock;
        }

        return result;
    }

    /// SDL numbers its mouse buttons from ONE. Count means unmapped.
    public static MouseButton Mouse(uint sdlButton) => sdlButton switch
    {
        1 => MouseButton.Left,
        2 => MouseButton.Middle,
        3 => MouseButton.Right,
        4 => MouseButton.X1,
        5 => MouseButton.X2,
        _ => MouseButton.Count,
    };

    /// Count means a button this shell does not name, which is dropped rather than
    /// misfiled onto a neighbour.
    public static GamepadButton Button(SDL_GamepadButton button) => button switch
    {
        SDL_GamepadButton.SDL_GAMEPAD_BUTTON_SOUTH => GamepadButton.South,
        SDL_GamepadButton.SDL_GAMEPAD_BUTTON_EAST => GamepadButton.East,
        SDL_GamepadButton.SDL_GAMEPAD_BUTTON_WEST => GamepadButton.West,
        SDL_GamepadButton.SDL_GAMEPAD_BUTTON_NORTH => GamepadButton.North,
        SDL_GamepadButton.SDL_GAMEPAD_BUTTON_BACK => GamepadButton.Back,
        SDL_GamepadButton.SDL_GAMEPAD_BUTTON_GUIDE => GamepadButton.Guide,
        SDL_GamepadButton.SDL_GAMEPAD_BUTTON_START => GamepadButton.Start,
        SDL_GamepadButton.SDL_GAMEPAD_BUTTON_LEFT_STICK => GamepadButton.LeftStick,
        SDL_GamepadButton.SDL_GAMEPAD_BUTTON_RIGHT_STICK => GamepadButton.RightStick,
        SDL_GamepadButton.SDL_GAMEPAD_BUTTON_LEFT_SHOULDER => GamepadButton.LeftShoulder,
        SDL_GamepadButton.SDL_GAMEPAD_BUTTON_RIGHT_SHOULDER => GamepadButton.RightShoulder,
        SDL_GamepadButton.SDL_GAMEPAD_BUTTON_DPAD_UP => GamepadButton.DPadUp,
        SDL_GamepadButton.SDL_GAMEPAD_BUTTON_DPAD_DOWN => GamepadButton.DPadDown,
        SDL_GamepadButton.SDL_GAMEPAD_BUTTON_DPAD_LEFT => GamepadButton.DPadLeft,
        SDL_GamepadButton.SDL_GAMEPAD_BUTTON_DPAD_RIGHT => GamepadButton.DPadRight,
        SDL_GamepadButton.SDL_GAMEPAD_BUTTON_MISC1 => GamepadButton.Misc1,
        SDL_GamepadButton.SDL_GAMEPAD_BUTTON_LEFT_PADDLE1 => GamepadButton.LeftPaddle1,
        SDL_GamepadButton.SDL_GAMEPAD_BUTTON_LEFT_PADDLE2 => GamepadButton.LeftPaddle2,
        SDL_GamepadButton.SDL_GAMEPAD_BUTTON_RIGHT_PADDLE1 => GamepadButton.RightPaddle1,
        SDL_GamepadButton.SDL_GAMEPAD_BUTTON_RIGHT_PADDLE2 => GamepadButton.RightPaddle2,
        SDL_GamepadButton.SDL_GAMEPAD_BUTTON_TOUCHPAD => GamepadButton.Touchpad,
        _ => GamepadButton.Count,
    };

    public static GamepadAxis Axis(SDL_GamepadAxis axis) => axis switch
    {
        SDL_GamepadAxis.SDL_GAMEPAD_AXIS_LEFTX => GamepadAxis.LeftX,
        SDL_GamepadAxis.SDL_GAMEPAD_AXIS_LEFTY => GamepadAxis.LeftY,
        SDL_GamepadAxis.SDL_GAMEPAD_AXIS_RIGHTX => GamepadAxis.RightX,
        SDL_GamepadAxis.SDL_GAMEPAD_AXIS_RIGHTY => GamepadAxis.RightY,
        SDL_GamepadAxis.SDL_GAMEPAD_AXIS_LEFT_TRIGGER => GamepadAxis.LeftTrigger,
        SDL_GamepadAxis.SDL_GAMEPAD_AXIS_RIGHT_TRIGGER => GamepadAxis.RightTrigger,
        _ => GamepadAxis.Count,
    };
}
