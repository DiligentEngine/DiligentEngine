namespace Diligent.Shell.SDL3;

using global::SDL3;

/// One connected pad.
///
/// Owns its SDL handle and closes it, so unplugging a pad frees the device with no separate
/// bookkeeping. Must go before SDL_Quit, which the input manager guarantees.
///
/// The Beef closed the handle from a destructor. A C# finalizer must not call into SDL from
/// another thread, so `Close` is an explicit call the input manager makes: the same rule the
/// RHI's destructor row sets out.
public sealed class SDL3Gamepad : IGamepad
{
    private SDL_Gamepad m_pad;
    private readonly uint m_id;
    private readonly int m_index;
    private readonly string m_name;
    private readonly ButtonLatch[] m_buttons = new ButtonLatch[(int)GamepadButton.Count];

    public SDL3Gamepad(SDL_Gamepad pad, uint id, int index, string name)
    {
        m_pad = pad;
        m_id = id;
        m_index = index;
        m_name = name;
    }

    public uint Id => m_id;

    public SDL_Gamepad Handle => m_pad;

    public int Index => m_index;

    public string Name => m_name;

    /// A pad that has been unplugged reports disconnected but stays in the list until the
    /// manager sweeps it, so an index a caller is holding does not shift under it mid frame.
    public bool Connected => !m_pad.IsNull;

    public bool IsButtonDown(GamepadButton button) => m_buttons[IndexOf(button)].Down;

    public bool IsButtonPressed(GamepadButton button) => m_buttons[IndexOf(button)].Pressed;

    public bool IsButtonReleased(GamepadButton button) => m_buttons[IndexOf(button)].Released;

    /// Sticks come back in [-1, 1] and triggers in [0, 1], which is what SDL's signed
    /// sixteen bit range divides down to.
    public float Axis(GamepadAxis axis)
    {
        if (m_pad.IsNull)
        {
            return 0.0f;
        }

        SDL_GamepadAxis sdlAxis = SdlAxis(axis);
        if (sdlAxis == SDL_GamepadAxis.SDL_GAMEPAD_AXIS_INVALID)
        {
            return 0.0f;
        }

        short raw = SDL.SDL_GetGamepadAxis(m_pad, sdlAxis);
        if ((axis == GamepadAxis.LeftTrigger) || (axis == GamepadAxis.RightTrigger))
        {
            return raw / 32767.0f;
        }

        // The negative side of the range is one larger, so dividing by 32767 would let a
        // full deflection read slightly past minus one.
        return (raw < 0) ? (raw / 32768.0f) : (raw / 32767.0f);
    }

    public void SetRumble(float lowFrequency, float highFrequency, uint durationMs)
    {
        if (m_pad.IsNull)
        {
            return;
        }

        ushort low = (ushort)(float.Clamp(lowFrequency, 0.0f, 1.0f) * 65535.0f);
        ushort high = (ushort)(float.Clamp(highFrequency, 0.0f, 1.0f) * 65535.0f);
        SDL.SDL_RumbleGamepad(m_pad, low, high, durationMs);
    }

    public void SetButton(GamepadButton button, bool down) =>
        m_buttons[IndexOf(button)].Set(down);

    /// The device is gone but the object stays, so a caller mid frame reads disconnected
    /// rather than following a freed handle.
    public void Disconnect() => m_pad = default;

    /// Closes the SDL device. The input manager calls it, before SDL_Quit.
    public void Close()
    {
        if (!m_pad.IsNull)
        {
            SDL.SDL_CloseGamepad(m_pad);
            m_pad = default;
        }
    }

    public void BeginFrame()
    {
        for (int i = 0; i < m_buttons.Length; i++)
        {
            m_buttons[i].BeginFrame();
        }
    }

    private static int IndexOf(GamepadButton button)
    {
        int index = (int)button;
        return ((index >= 0) && (index < (int)GamepadButton.Count)) ? index : 0;
    }

    private static SDL_GamepadAxis SdlAxis(GamepadAxis axis) => axis switch
    {
        GamepadAxis.LeftX => SDL_GamepadAxis.SDL_GAMEPAD_AXIS_LEFTX,
        GamepadAxis.LeftY => SDL_GamepadAxis.SDL_GAMEPAD_AXIS_LEFTY,
        GamepadAxis.RightX => SDL_GamepadAxis.SDL_GAMEPAD_AXIS_RIGHTX,
        GamepadAxis.RightY => SDL_GamepadAxis.SDL_GAMEPAD_AXIS_RIGHTY,
        GamepadAxis.LeftTrigger => SDL_GamepadAxis.SDL_GAMEPAD_AXIS_LEFT_TRIGGER,
        GamepadAxis.RightTrigger => SDL_GamepadAxis.SDL_GAMEPAD_AXIS_RIGHT_TRIGGER,
        _ => SDL_GamepadAxis.SDL_GAMEPAD_AXIS_INVALID,
    };
}
