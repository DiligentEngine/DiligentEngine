using System;

namespace Diligent.RHI;

public struct VertexState
{
    public ProgrammableStage Shader = new ProgrammableStage();

    /// One layout per bound vertex buffer slot, in slot order.
    public ReadOnlyMemory<VertexBufferLayout> Buffers = default;

    public VertexState()
    {
    }
}
