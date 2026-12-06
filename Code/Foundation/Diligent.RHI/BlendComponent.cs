namespace Diligent.RHI;

/// One side of a blend equation, being source times its factor, combined with destination times
/// its factor.
public struct BlendComponent
{
    public BlendFactor SrcFactor = BlendFactor.One;
    public BlendFactor DstFactor = BlendFactor.Zero;
    public BlendOperation Operation = BlendOperation.Add;

    public BlendComponent()
    {
    }

    public BlendComponent(BlendFactor srcFactor, BlendFactor dstFactor, BlendOperation operation)
    {
        SrcFactor = srcFactor;
        DstFactor = dstFactor;
        Operation = operation;
    }
}
