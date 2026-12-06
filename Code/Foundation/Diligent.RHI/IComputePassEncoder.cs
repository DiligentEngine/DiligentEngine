using System;

namespace Diligent.RHI;

/// Records dispatches inside a compute pass.
public unsafe interface IComputePassEncoder
{
    void SetPipeline(ComputePipelineHandle pipeline);

    void SetBindGroup(uint index, BindGroupHandle group,
        ReadOnlySpan<uint> dynamicOffsets = default);

    void SetPushConstants(ShaderStage stages, uint offset, uint size, void* data);

    /// Dispatches a grid of WORKGROUPS, not of threads: the total thread count is this times the
    /// workgroup size the shader declared.
    void Dispatch(uint x, uint y = 1, uint z = 1);

    void DispatchIndirect(BufferHandle buffer, ulong offset);

    /// Orders one dispatch's writes before the next dispatch's reads, within the pass.
    void ComputeBarrier();

    void WriteTimestamp(QuerySetHandle querySet, uint index);

    void End();
}
