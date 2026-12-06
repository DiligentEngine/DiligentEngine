namespace Diligent.Shell;

public enum InputEventKind : byte
{
    KeyDown,
    KeyUp,
    TextInput,
    MouseMove,
    MouseButtonDown,
    MouseButtonUp,
    MouseWheel,
    GamepadButtonDown,
    GamepadButtonUp,
    GamepadAxis,
    TouchDown,
    TouchMove,
    TouchUp,

    /// An IME's composition so far, empty when it ended (WindowSettings.DrawsTextComposition).
    TextEditing,

    /// The platform took a finger back (a system gesture): no TouchUp follows.
    TouchCancel,

    /// A trackpad's pinch (the platform's gesture; its fingers are not touches): Value is the
    /// scale change since the last update, above 1 spreading.
    PinchBegin,
    PinchUpdate,
    PinchEnd,
}
