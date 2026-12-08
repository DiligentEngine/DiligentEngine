using Diligent.RHI;

namespace Diligent.Render;

/// One entry of the debug geometry pipeline cache: the four buckets built for a given pair of
/// target formats.
///
/// Keyed by BOTH formats, because a frame can hold views whose targets differ, and destroying
/// a set on a mismatch would free pipelines an earlier view's recorded commands still refer to.
public struct DebugGeomPipelines
{
    public TextureFormat ColorFormat = TextureFormat.Undefined;
    public TextureFormat DepthFormat = TextureFormat.Undefined;
    public RenderPipelineHandle LineDepth = RenderPipelineHandle.Invalid;
    public RenderPipelineHandle LineOverlay = RenderPipelineHandle.Invalid;
    public RenderPipelineHandle TriangleDepth = RenderPipelineHandle.Invalid;
    public RenderPipelineHandle TriangleOverlay = RenderPipelineHandle.Invalid;

    /// The shader grid; invalid when it did not build, and then the grid is skipped.
    public RenderPipelineHandle Grid = RenderPipelineHandle.Invalid;

    /// What the shader's version was when these were built, so a hot reload rebuilds them.
    public ulong ShaderVersion = 0;

    public DebugGeomPipelines()
    {
    }
}
