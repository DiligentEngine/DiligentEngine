namespace Diligent.RHI;

/// One colour attachment of a render pass.
public struct ColorAttachment
{
    public TextureViewHandle View = TextureViewHandle.Invalid;

    /// Where a multisampled attachment resolves to. Invalid means no resolve.
    public TextureViewHandle ResolveTarget = TextureViewHandle.Invalid;

    public LoadOp LoadOp = LoadOp.Clear;
    public StoreOp StoreOp = StoreOp.Store;
    public ClearColor ClearValue = ClearColor.Black;

    public ColorAttachment()
    {
    }
}
