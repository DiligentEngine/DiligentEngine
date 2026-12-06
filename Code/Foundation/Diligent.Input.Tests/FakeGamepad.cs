using Diligent.Shell;

namespace Diligent.Input.Tests;

/// A pad whose buttons and axes a test sets directly.
internal sealed class FakeGamepad : IGamepad
{
    private readonly bool[] m_down = new bool[32];
    private readonly bool[] m_pressed = new bool[32];
    private readonly float[] m_axes = new float[6];

    public int Index { get; set; }

    public bool Connected { get; set; } = true;

    public string Name => "fake";

    /// The last rumble asked of the pad, and how many times one was.
    public float RumbleLow { get; set; }

    public float RumbleHigh { get; set; }

    public uint RumbleMs { get; set; }

    public int RumbleCalls { get; set; }

    public bool IsButtonDown(GamepadButton button) => m_down[(uint)button & 31];

    public bool IsButtonPressed(GamepadButton button) => m_pressed[(uint)button & 31];

    public bool IsButtonReleased(GamepadButton button) => false;

    public float Axis(GamepadAxis axis) => m_axes[(uint)axis % 6];

    public void SetDown(GamepadButton button, bool value = true) =>
        m_down[(uint)button & 31] = value;

    public void SetPressed(GamepadButton button, bool value = true) =>
        m_pressed[(uint)button & 31] = value;

    public void SetAxis(GamepadAxis axis, float value) => m_axes[(uint)axis % 6] = value;

    public void SetRumble(float lowFrequency, float highFrequency, uint durationMs)
    {
        RumbleLow = lowFrequency;
        RumbleHigh = highFrequency;
        RumbleMs = durationMs;
        RumbleCalls++;
    }
}
