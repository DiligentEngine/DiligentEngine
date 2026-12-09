using System;

namespace Diligent.Shell.Web;

/// One browser gamepad, read through the W3C STANDARD MAPPING.
///
/// That mapping is what makes fixed indices mean fixed buttons: 0 is the south face button on
/// every pad the browser recognises. A pad it cannot map reports an empty mapping string and its
/// indices mean nothing, which is why BrowserButton is a table rather than a cast.
internal sealed class WebGamepad : IGamepad
{
    /// The standard mapping's button count.
    private const int MaxButtons = 20;

    private const int MaxAxes = 8;

    private readonly bool[] m_buttons = new bool[MaxButtons];
    private readonly bool[] m_previousButtons = new bool[MaxButtons];
    private readonly float[] m_axes = new float[MaxAxes];
    private readonly float[] m_analog = new float[MaxButtons];

    private int m_index;
    private string m_name = string.Empty;
    private bool m_connected;

    public int Index => m_index;

    public string Name => m_name;

    public bool Connected => m_connected;

    public bool IsButtonDown(GamepadButton button)
    {
        int index = BrowserButton(button);
        return (index >= 0) && m_buttons[index];
    }

    public bool IsButtonPressed(GamepadButton button)
    {
        int index = BrowserButton(button);
        return (index >= 0) && m_buttons[index] && !m_previousButtons[index];
    }

    public bool IsButtonReleased(GamepadButton button)
    {
        int index = BrowserButton(button);
        return (index >= 0) && !m_buttons[index] && m_previousButtons[index];
    }

    public float Axis(GamepadAxis axis) => axis switch
    {
        GamepadAxis.LeftX => m_axes[0],
        GamepadAxis.LeftY => m_axes[1],
        GamepadAxis.RightX => m_axes[2],
        GamepadAxis.RightY => m_axes[3],

        // The triggers are ANALOG BUTTONS in the standard mapping, not axes.
        GamepadAxis.LeftTrigger => m_analog[6],
        GamepadAxis.RightTrigger => m_analog[7],
        _ => 0.0f,
    };

    /// The Gamepad API's haptics are a separate promise based interface that html5.h does not
    /// bind, so there is nothing to drive.
    public void SetRumble(float lowFrequency, float highFrequency, uint durationMs)
    {
    }

    public void BeginFrame() => m_buttons.CopyTo(m_previousButtons, 0);

    public void SetDisconnected()
    {
        m_connected = false;
        Array.Clear(m_buttons);
    }

    /// Takes the state by `in` rather than by pointer: the caller has it on the stack and nothing
    /// here keeps it, where the Beef passed the address because that is all it had.
    public void Ingest(int index, in EmscriptenGamepadEvent state)
    {
        m_index = index;
        m_connected = state.Connected != 0;

        if (m_name.Length == 0)
        {
            m_name = EmscriptenLayout.ReadUtf8(state.Id);
        }

        int buttons = System.Math.Min(state.NumButtons, MaxButtons);
        for (int i = 0; i < buttons; i++)
        {
            m_buttons[i] = state.DigitalButton[i] != 0;
            m_analog[i] = (float)state.AnalogButton[i];
        }

        for (int i = buttons; i < MaxButtons; i++)
        {
            m_buttons[i] = false;
            m_analog[i] = 0.0f;
        }

        int axes = System.Math.Min(state.NumAxes, MaxAxes);
        for (int i = 0; i < axes; i++)
        {
            m_axes[i] = (float)state.Axis[i];
        }

        for (int i = axes; i < MaxAxes; i++)
        {
            m_axes[i] = 0.0f;
        }
    }

    /// The standard mapping's index for each of ours, or minus one where the browser has no
    /// counterpart: the paddles, the touchpad and the miscellaneous button are not in it.
    private static int BrowserButton(GamepadButton button) => button switch
    {
        GamepadButton.South => 0,
        GamepadButton.East => 1,
        GamepadButton.West => 2,
        GamepadButton.North => 3,
        GamepadButton.LeftShoulder => 4,
        GamepadButton.RightShoulder => 5,
        GamepadButton.Back => 8,
        GamepadButton.Start => 9,
        GamepadButton.LeftStick => 10,
        GamepadButton.RightStick => 11,
        GamepadButton.DPadUp => 12,
        GamepadButton.DPadDown => 13,
        GamepadButton.DPadLeft => 14,
        GamepadButton.DPadRight => 15,
        GamepadButton.Guide => 16,
        _ => -1,
    };
}
