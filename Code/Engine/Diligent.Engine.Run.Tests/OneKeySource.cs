using Diligent.Input;
using Diligent.Core;
using Diligent.Shell;

namespace Diligent.Engine.Run.Tests;

/// One keyboard reporting a single held key, and no other device.
///
/// Two of these, each behind its own run, is what the per run isolation case is measured with: the
/// same map and the same key, and only the source actually holding it may fire.
public sealed class OneKeySource : IInputSourceProvider
{
    private readonly OneKeyKeyboard m_keyboard = new OneKeyKeyboard();

    public KeyCode Key
    {
        get => m_keyboard.Key;
        set => m_keyboard.Key = value;
    }

    public bool Down
    {
        get => m_keyboard.Down;
        set => m_keyboard.Down = value;
    }

    public IKeyboard? Keyboard => m_keyboard;

    public IMouse? Mouse => null;

    public int GamepadCount => 0;

    public IGamepad? GetGamepad(int index) => null;

    public Float2 PointerArea => new Float2(0.0f, 0.0f);

    private sealed class OneKeyKeyboard : IKeyboard
    {
        public KeyCode Key = KeyCode.A;

        public bool Down;

        public KeyModifiers Modifiers => KeyModifiers.None;

        public bool IsKeyDown(KeyCode key) => Down && (key == Key);

        public bool IsKeyPressed(KeyCode key) => Down && (key == Key);

        public bool IsKeyReleased(KeyCode key) => false;
    }
}
