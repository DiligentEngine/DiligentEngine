namespace Diligent.RHI;

/// The depth stencil attachment of a render pass.
///
/// Depth and stencil carry their own load and store ops because a pass commonly clears one and
/// preserves the other.
public struct DepthStencilAttachment
{
    public TextureViewHandle View = TextureViewHandle.Invalid;
    public LoadOp DepthLoadOp = LoadOp.Clear;
    public StoreOp DepthStoreOp = StoreOp.Store;

    /// The far plane, so the first fragment anywhere wins: see Depth.
    public float DepthClearValue = Depth.ClearValue;

    /// Declares the pass will not WRITE depth, which lets the same texture be sampled while it is
    /// attached.
    public bool DepthReadOnly = false;

    public LoadOp StencilLoadOp = LoadOp.Clear;
    public StoreOp StencilStoreOp = StoreOp.Store;
    public uint StencilClearValue = 0;
    public bool StencilReadOnly = false;

    public DepthStencilAttachment()
    {
    }
}
