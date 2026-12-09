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

/// Where a picture sits in its box on one axis (CSS's object-position): a share of the room left
/// over, plus pixels.
public partial struct ObjectPositionAxis
{
}

public partial class Image
{
}

/// What Image.bf keeps out of the public surface.
internal static partial class ImageDetail
{
}
