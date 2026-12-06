namespace Diligent.Shell;

/// A gamepad button by POSITION, not by label: South is the bottom face button whatever the pad
/// prints on it, so a binding does not change meaning across controllers.
public enum GamepadButton : uint
{
    South,
    East,
    West,
    North,
    LeftShoulder,
    RightShoulder,
    LeftStick,
    RightStick,
    DPadUp,
    DPadDown,
    DPadLeft,
    DPadRight,
    Back,
    Guide,
    Start,
    LeftPaddle1,
    LeftPaddle2,
    RightPaddle1,
    RightPaddle2,
    Touchpad,
    Misc1,
    Count,
}
