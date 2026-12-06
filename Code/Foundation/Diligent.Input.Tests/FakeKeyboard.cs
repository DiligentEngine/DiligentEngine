using Diligent.Shell;

namespace Diligent.Input.Tests;

/// A keyboard whose state a test sets directly.
internal sealed class FakeKeyboard : IKeyboard
{
    private readonly bool[] m_down = new bool[512];
    private readonly bool[] m_pressed = new bool[512];

    public KeyModifiers Modifiers { get; set; } = KeyModifiers.None;

    public bool IsKeyDown(KeyCode key) => m_down[(uint)key & 511];

    public bool IsKeyPressed(KeyCode key) => m_pressed[(uint)key & 511];

    public bool IsKeyReleased(KeyCode key) => false;

    public void SetDown(KeyCode key, bool value = true) => m_down[(uint)key & 511] = value;

    public void SetPressed(KeyCode key, bool value = true) => m_pressed[(uint)key & 511] = value;
}
