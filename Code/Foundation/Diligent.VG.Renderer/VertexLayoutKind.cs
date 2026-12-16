namespace Diligent.VG.Renderer;

/// What a pipeline's vertices are, and with that the resources it binds.
internal enum VertexLayoutKind
{
    /// VGRenderVertex.
    Shape,

    /// VGBoxVertex.
    Box,

    /// VGRenderVertex with a UnifiedVertexKey stream beside it, over the unified pipeline's layout.
    Unified,
}
