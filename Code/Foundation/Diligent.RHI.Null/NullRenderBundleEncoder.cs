using System;
using Diligent.RHI;

namespace Diligent.RHI.Null;

/// Records nothing and finishes into a bundle it OWNS, matching the real contract that a bundle
/// belongs to the pool rather than the caller.
public sealed unsafe class NullRenderBundleEncoder : IRenderBundleEncoder
{
    private readonly NullRenderBundle m_bundle = new NullRenderBundle();

    /// What this recording has recorded, which the bundle counts each time it runs.
    private RecordedCounts m_recorded;

    public void SetPipeline(RenderPipelineHandle pipeline) => m_recorded.PipelineBinds++;

    public void SetBindGroup(uint index, BindGroupHandle group,
        ReadOnlySpan<uint> dynamicOffsets = default) => m_recorded.BindGroupBinds++;

    public void SetPushConstants(ShaderStage stages, uint offset, uint size, void* data)
    {
    }

    public void SetVertexBuffer(uint slot, BufferHandle buffer, ulong offset = 0)
    {
    }

    public void SetIndexBuffer(BufferHandle buffer, IndexFormat format, ulong offset = 0)
    {
    }

    public void Draw(uint vertexCount, uint instanceCount = 1, uint firstVertex = 0,
        uint firstInstance = 0) => m_recorded.Draws++;

    public void DrawIndexed(uint indexCount, uint instanceCount = 1, uint firstIndex = 0,
        int baseVertex = 0, uint firstInstance = 0) => m_recorded.Draws++;

    public void DrawIndirect(BufferHandle buffer, ulong offset, uint drawCount = 1,
        uint stride = 0) => m_recorded.Draws += drawCount;

    public void DrawIndexedIndirect(BufferHandle buffer, ulong offset, uint drawCount = 1,
        uint stride = 0) => m_recorded.Draws += drawCount;

    /// The one bundle takes what was recorded, and the next recording starts from nought.
    public IRenderBundle Finish()
    {
        m_bundle.Counts = m_recorded;
        m_recorded = default;
        return m_bundle;
    }
}
