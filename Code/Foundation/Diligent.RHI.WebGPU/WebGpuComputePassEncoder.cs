using System;
using Wgpu;

namespace Diligent.RHI.WebGPU;

/// A compute pass.
public sealed unsafe class WebGpuComputePassEncoder : IComputePassEncoder
{
    /// The device's tables, BORROWED: a handle is looked up as it is recorded.
    public WebGpuTables? Tables;

    private WGPUComputePassEncoder* m_encoder;
    private readonly PushConstantEmulator m_pushConstants = new PushConstantEmulator();

    /// The device's counts, BORROWED, set by the command encoder; null counts nothing.
    public DeviceCounterBlock? Counters;

    public void Begin(WGPUDevice* device, WGPUComputePassEncoder* encoder)
    {
        m_encoder = encoder;
        m_pushConstants.Begin(device);
    }

    public void SetPipeline(ComputePipelineHandle pipeline)
    {
        WebGpuComputePipeline? wgpuPipeline = WebGpuTables.LookUp(Tables, pipeline);
        if (wgpuPipeline == null)
        {
            return;
        }

        WgpuNative.wgpuComputePassEncoderSetPipeline(m_encoder, wgpuPipeline.Handle);
        m_pushConstants.SetPipeline(wgpuPipeline.PushConstants);
        Counters?.PipelineBinds();
    }

    public void SetBindGroup(uint index, BindGroupHandle group,
        ReadOnlySpan<uint> dynamicOffsets = default)
    {
        WebGpuBindGroup? wgpuGroup = WebGpuTables.LookUp(Tables, group);
        if (wgpuGroup == null)
        {
            return;
        }

        fixed (uint* offsets = dynamicOffsets)
        {
            WgpuNative.wgpuComputePassEncoderSetBindGroup(m_encoder, index, wgpuGroup.Handle,
                (nuint)dynamicOffsets.Length, offsets);
        }

        Counters?.BindGroupBinds();
    }

    public void SetPushConstants(ShaderStage stages, uint offset, uint size, void* data)
    {
        // An emulating pipeline folds this into the shadow, to be bound before the next
        // dispatch. Otherwise the pipeline declared native immediates, so issue them.
        if (!m_pushConstants.Write(offset, size, data))
        {
            WebGpuApi.NativeOnly.ComputeSetImmediates(m_encoder, offset, data, size);
        }
    }

    public void Dispatch(uint x, uint y = 1, uint z = 1)
    {
        FlushPushConstants();
        WgpuNative.wgpuComputePassEncoderDispatchWorkgroups(m_encoder, x, y, z);
        Counters?.Dispatches();
    }

    public void DispatchIndirect(BufferHandle buffer, ulong offset)
    {
        WebGpuBuffer? wgpuBuffer = WebGpuTables.LookUp(Tables, buffer);
        if (wgpuBuffer == null)
        {
            return;
        }

        FlushPushConstants();
        WgpuNative.wgpuComputePassEncoderDispatchWorkgroupsIndirect(m_encoder,
            wgpuBuffer.Handle, offset);
        Counters?.Dispatches();
    }

    /// Nothing to do: WebGPU tracks hazards itself, and dispatch ordering within a pass is
    /// already dependency correct.
    public void ComputeBarrier()
    {
    }

    /// Nothing to do: a timestamp INSIDE a pass has no WebGPU shape, which only has begin and
    /// end of pass writes.
    public void WriteTimestamp(QuerySetHandle querySet, uint index)
    {
    }

    public void End()
    {
        WgpuNative.wgpuComputePassEncoderEnd(m_encoder);

        // AFTER End: the pass commands hold their own references now, so the emulated uniform
        // buffers and bind groups can go.
        m_pushConstants.Release();
        WgpuNative.wgpuComputePassEncoderRelease(m_encoder);
        m_encoder = null;
    }

    /// Uploads and binds any pending emulated block before a dispatch. A no-op for a pipeline
    /// using native immediates.
    private void FlushPushConstants()
    {
        if (m_pushConstants.FlushBeforeDraw(out int group, out WGPUBindGroup* bindGroup))
        {
            WgpuNative.wgpuComputePassEncoderSetBindGroup(m_encoder, (uint)group, bindGroup, 0,
                null);
        }
    }
}
