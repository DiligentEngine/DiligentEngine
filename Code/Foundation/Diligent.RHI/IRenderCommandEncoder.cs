using System;

namespace Diligent.RHI;

/// The draw recording surface shared by a render PASS and a render BUNDLE.
///
/// A renderer that takes one of these records identically whether it targets a live inline pass
/// or an off thread bundle encoder, which is what makes parallel command recording fall out:
/// split a draw list across threads, record a bundle on each, then execute them all into one
/// pass.
///
/// This is exactly the subset valid inside a WebGPU render bundle. No pass level dynamic state,
/// viewport, scissor, blend constant and stencil reference all being inherited from the pass, and
/// no queries.
public unsafe interface IRenderCommandEncoder
{
    void SetPipeline(RenderPipelineHandle pipeline);

    /// Binds a resource group at a group index. The dynamic offsets apply, in order, to the
    /// group's slots that declared HasDynamicOffset.
    void SetBindGroup(uint index, BindGroupHandle group,
        ReadOnlySpan<uint> dynamicOffsets = default);

    void SetPushConstants(ShaderStage stages, uint offset, uint size, void* data);

    void SetVertexBuffer(uint slot, BufferHandle buffer, ulong offset = 0);

    void SetIndexBuffer(BufferHandle buffer, IndexFormat format, ulong offset = 0);

    void Draw(uint vertexCount, uint instanceCount = 1, uint firstVertex = 0,
        uint firstInstance = 0);

    void DrawIndexed(uint indexCount, uint instanceCount = 1, uint firstIndex = 0,
        int baseVertex = 0, uint firstInstance = 0);

    /// A draw whose parameters are read from a buffer the GPU filled. stride of zero means
    /// tightly packed.
    void DrawIndirect(BufferHandle buffer, ulong offset, uint drawCount = 1, uint stride = 0);

    void DrawIndexedIndirect(BufferHandle buffer, ulong offset, uint drawCount = 1,
        uint stride = 0);
}
