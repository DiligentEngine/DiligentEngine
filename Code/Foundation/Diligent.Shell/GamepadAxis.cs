namespace Diligent.Shell;

/// A gamepad axis. Sticks report -1 to 1; triggers report 0 to 1.
public enum GamepadAxis : uint
{
    LeftX,
    LeftY,
    RightX,
    RightY,
    LeftTrigger,
    RightTrigger,
    Count,
}
