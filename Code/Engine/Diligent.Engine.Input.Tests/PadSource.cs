using Diligent.Input;
using Diligent.Core;
using Diligent.Shell;

namespace Diligent.Engine.Input.Tests;

/// One pad and no other device, its buttons pressed as the test says.
public sealed class PadSource : IInputSourceProvider
{
    public Pad Gamepad { get; } = new Pad();

    public IKeyboard? Keyboard => null;

    public IMouse? Mouse => null;

    public int GamepadCount => 1;

    public IGamepad? GetGamepad(int index) => (index == 0) ? Gamepad : null;

    public Float2 PointerArea => new Float2(0.0f, 0.0f);

    public sealed class Pad : IGamepad
    {
        /// The button pressed this frame, if any.
        public GamepadButton? Pressed;

        public int Index => 0;

        public string Name => "pad";

        public bool Connected => true;

        public bool IsButtonDown(GamepadButton button) =>
            Pressed.HasValue && (Pressed.Value == button);

        public bool IsButtonPressed(GamepadButton button) =>
            Pressed.HasValue && (Pressed.Value == button);

        public bool IsButtonReleased(GamepadButton button) => false;

        public float Axis(GamepadAxis axis) => 0.0f;

        public void SetRumble(float lowFrequency, float highFrequency, uint durationMs)
        {
        }
    }
}
