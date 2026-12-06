using Diligent.RHI;

namespace Diligent.RenderGraph;

/// The depth and stencil attachment of a render pass.
public struct RGDepthTarget
{
    public RGHandle Handle = RGHandle.Invalid;
    public LoadOp DepthLoadOp = LoadOp.Clear;
    public StoreOp DepthStoreOp = StoreOp.Store;

    /// The far plane.
    public float DepthClearValue = Depth.ClearValue;

    /// Declares the pass will not WRITE depth, which lets the same texture be sampled while it is
    /// attached.
    public bool ReadOnly = false;

    public LoadOp StencilLoadOp = LoadOp.DontCare;
    public StoreOp StencilStoreOp = StoreOp.DontCare;
    public uint StencilClearValue = 0;

    public RGSubresourceRange Subresource = RGSubresourceRange.All;

    public RGDepthTarget()
    {
    }
}
