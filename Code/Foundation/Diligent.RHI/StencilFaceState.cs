namespace Diligent.RHI;

/// The stencil test and its three outcomes, for one facing.
public struct StencilFaceState
{
    public CompareFunction Compare = CompareFunction.Always;

    /// Applied when the STENCIL test fails.
    public StencilOperation FailOp = StencilOperation.Keep;

    /// Applied when the stencil test passes but the DEPTH test fails.
    public StencilOperation DepthFailOp = StencilOperation.Keep;

    /// Applied when both pass.
    public StencilOperation PassOp = StencilOperation.Keep;

    public StencilFaceState()
    {
    }
}
