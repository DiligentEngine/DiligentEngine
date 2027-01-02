namespace Diligent.RenderGraph;

using Diligent.RHI;

/// A colour attachment of a render pass.
public struct RGColorTarget
{
    public RGHandle Handle = RGHandle.Invalid;
    public LoadOp LoadOp = LoadOp.Clear;
    public StoreOp StoreOp = StoreOp.Store;
    public ClearColor ClearValue = ClearColor.Black;
    public RGSubresourceRange Subresource = RGSubresourceRange.All;

    /// Where the multisampled attachment RESOLVES to at the end of the pass.
    ///
    /// Valid means the hardware resolve runs, which averages the samples and is the correct
    /// resolve for scene colour. The multisampled attachment's store then becomes a discard,
    /// since its samples are not wanted afterwards. Invalid is the single sampled path.
    public RGHandle ResolveHandle = RGHandle.Invalid;

    /// Drawn through the texture's alternate view (its sRGB or UNORM twin) rather than its own.
    public bool AlternateView;

    public RGColorTarget()
    {
    }
}
