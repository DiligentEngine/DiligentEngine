using System;

namespace Diligent.RHI;

/// A mesh shader pipeline, which replaces the vertex input and vertex stage with an optional task
/// stage feeding a mesh stage.
///
/// There is no VertexState at all: a mesh shader produces its primitives itself rather than
/// reading a vertex buffer, which is the point of it.
public struct MeshPipelineDesc
{
    public PipelineLayoutHandle Layout = PipelineLayoutHandle.Invalid;

    /// The amplification stage. Null runs the mesh shader directly.
    public ProgrammableStage? Task = null;

    /// Required.
    public ProgrammableStage Mesh = new ProgrammableStage();

    public FragmentState? Fragment = null;
    public ReadOnlyMemory<ColorTargetState> ColorTargets = default;
    public PrimitiveState Primitive = new PrimitiveState();
    public DepthStencilState? DepthStencil = null;
    public MultisampleState Multisample = new MultisampleState();
    public PipelineCacheHandle Cache = PipelineCacheHandle.Invalid;
    public string? Label = null;

    public MeshPipelineDesc()
    {
    }
}
