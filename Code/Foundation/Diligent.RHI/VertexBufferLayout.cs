using System;

namespace Diligent.RHI;

/// How one bound vertex buffer is read.
public struct VertexBufferLayout
{
    /// Bytes between consecutive elements.
    public uint Stride = 0;

    /// Whether an element is per vertex or per instance.
    public VertexStepMode StepMode = VertexStepMode.Vertex;

    public ReadOnlyMemory<VertexAttribute> Attributes = default;

    public VertexBufferLayout()
    {
    }
}
