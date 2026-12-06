namespace Diligent.Resource;

/// A product a rebuild replaced, waiting out the frames that may still reference it.
internal struct Grave
{
    public object? Product;

    /// Counted down once a frame; released at zero.
    public uint FramesLeft;
}
