namespace Diligent.GUI;

/// How a picture fills its box (CSS's object-fit).
public enum ObjectFit : byte
{
    /// Stretched to the box, its aspect ignored.
    Fill,
    /// The largest that fits, aspect kept.
    Contain,
    /// The smallest that covers, aspect kept, clipped.
    Cover,
    /// Its natural size.
    None,
    /// None or contain, whichever is smaller.
    ScaleDown,
}
