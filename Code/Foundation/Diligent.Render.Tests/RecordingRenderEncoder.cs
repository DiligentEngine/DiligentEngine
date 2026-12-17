using System;
using Diligent.RHI;

namespace Diligent.Render.Tests;

/// A recording surface that COUNTS what was emitted into it and stubs the rest.
///
/// What draw emission produced is the thing to assert on; a real encoder would swallow it into a
/// command buffer.
internal sealed unsafe class RecordingRenderEncoder : IRenderCommandEncoder
{
    public int PipelineCount { get; private set; }

    public int DrawCount { get; private set; }

    public int BindGroupCount { get; private set; }

    /// The binds of each group index.
    public int[] GroupCounts { get; } = new int[4];

    public int PushCount { get; private set; }

    public int VertexBufferCount { get; private set; }

    public int IndexBufferCount { get; private set; }

    /// Everything a draw set before it was issued.
    public int BindCount => PipelineCount + BindGroupCount + PushCount + VertexBufferCount
        + IndexBufferCount;

    public uint LastIndexCount { get; private set; }

    public uint LastInstanceCount { get; private set; }

    public void SetPipeline(RenderPipelineHandle pipeline) => PipelineCount++;

    public void SetBindGroup(uint index, BindGroupHandle group,
        ReadOnlySpan<uint> dynamicOffsets)
    {
        BindGroupCount++;
        GroupCounts[index]++;
    }

    public void SetPushConstants(ShaderStage stages, uint offset, uint size, void* data) =>
        PushCount++;

    public void SetVertexBuffer(uint slot, BufferHandle buffer, ulong offset = 0) =>
        VertexBufferCount++;

    public void SetIndexBuffer(BufferHandle buffer, IndexFormat format, ulong offset = 0) =>
        IndexBufferCount++;

    public void Draw(uint vertexCount, uint instanceCount = 1, uint firstVertex = 0,
        uint firstInstance = 0) => DrawCount++;

    public void DrawIndexed(uint indexCount, uint instanceCount = 1, uint firstIndex = 0,
        int baseVertex = 0, uint firstInstance = 0)
    {
        DrawCount++;
        LastIndexCount = indexCount;
        LastInstanceCount = instanceCount;
    }

    public void DrawIndirect(BufferHandle buffer, ulong offset, uint drawCount = 1,
        uint stride = 0)
    {
    }

    public void DrawIndexedIndirect(BufferHandle buffer, ulong offset, uint drawCount = 1,
        uint stride = 0)
    {
    }
}
