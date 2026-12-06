namespace Diligent.RHI;

public struct RenderPipelineDesc
{
    public PipelineLayoutHandle Layout = PipelineLayoutHandle.Invalid;
    public VertexState Vertex = new VertexState();

    /// Null for a depth only pass, which writes no colour and needs no fragment stage.
    public FragmentState? Fragment = null;

    public PrimitiveState Primitive = new PrimitiveState();

    /// Null when the pipeline neither tests nor writes depth.
    public DepthStencilState? DepthStencil = null;

    public MultisampleState Multisample = new MultisampleState();

    /// Optional. Speeds up creation and is otherwise invisible.
    public PipelineCacheHandle Cache = PipelineCacheHandle.Invalid;

    public string? Label = null;

    public RenderPipelineDesc()
    {
    }
}
