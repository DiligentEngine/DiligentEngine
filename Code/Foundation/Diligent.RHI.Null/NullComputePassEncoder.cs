using System;
using Diligent.RHI;

namespace Diligent.RHI.Null;

public sealed unsafe class NullComputePassEncoder : IComputePassEncoder
{
    /// The device's counts, BORROWED, set by the command encoder; null counts nothing.
    public DeviceCounterBlock? Counters;

    public void SetPipeline(ComputePipelineHandle pipeline) => Counters?.PipelineBinds();

    public void SetBindGroup(uint index, BindGroupHandle group,
        ReadOnlySpan<uint> dynamicOffsets = default) => Counters?.BindGroupBinds();

    public void SetPushConstants(ShaderStage stages, uint offset, uint size, void* data)
    {
    }

    public void Dispatch(uint x, uint y = 1, uint z = 1) => Counters?.Dispatches();

    public void DispatchIndirect(BufferHandle buffer, ulong offset) => Counters?.Dispatches();

    public void ComputeBarrier()
    {
    }

    public void WriteTimestamp(QuerySetHandle querySet, uint index)
    {
    }

    public void End()
    {
    }
}
