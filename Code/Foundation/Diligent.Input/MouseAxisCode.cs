namespace Diligent.Input;

/// Which mouse axis a binding reads.
///
/// The Beef's [Reflect(.StaticFields)] is gone for the reason given on StickCode. An input map
/// stores the numbers, so the values are the Beef's.
public enum MouseAxisCode : uint
{
    DeltaX = 0,
    DeltaY = 1,
    Wheel = 2,
}
