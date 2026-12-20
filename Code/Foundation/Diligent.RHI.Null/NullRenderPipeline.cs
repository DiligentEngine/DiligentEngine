using Diligent.RHI;

namespace Diligent.RHI.Null;

public sealed class NullRenderPipeline : IRenderPipeline
{
    public IPipelineLayout Layout { get; set; } = null!;

    /// The primitive state the pipeline was created with, so a test can see what a caller asked
    /// for (its culling, whether depth clips).
    public PrimitiveState Primitive;

    /// The multisample state it was created with: its sample count must equal its targets'.
    public MultisampleState Multisample;

    /// The colour targets it was created with (none for a depth-only pipeline), copied, so a
    /// test can see each one's format and blend.
    public ColorTargetState[] ColorTargets = [];
}
