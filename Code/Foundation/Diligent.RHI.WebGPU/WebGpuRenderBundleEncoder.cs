using System;
using System.Collections.Generic;
using Diligent.Core;
using Wgpu;

using static Wgpu.WgpuConstants;

namespace Diligent.RHI.WebGPU;

/// Records commands once, for a pass to replay many times.
///
/// It OWNS every bundle it finishes, until the encoder itself goes.
public sealed unsafe class WebGpuRenderBundleEncoder : IRenderBundleEncoder
{
    /// The device's tables, BORROWED: a handle is looked up as it is recorded.
    public WebGpuTables? Tables;

    private WGPURenderBundleEncoder* m_encoder;
    private readonly PushConstantEmulator m_pushConstants = new PushConstantEmulator();
    private readonly List<WebGpuRenderBundle> m_bundles = [];

    /// What this recording has recorded, which the bundle counts each time it runs.
    private RecordedCounts m_recorded;

    /// The bundle's read-only aspects and label, copied to it at Finish.
    private bool m_depthReadOnly;
    private bool m_stencilReadOnly;
    private string m_label = string.Empty;

    public Result Initialize(WGPUDevice* device, RenderBundleDesc desc)
    {
        WGPUTextureFormat* colorFormats =
            stackalloc WGPUTextureFormat[RhiLimits.MaxColorAttachments];
        for (uint i = 0; i < desc.ColorFormatCount; i++)
        {
            colorFormats[i] = WebGpuConversions.ToWgpuTextureFormat(desc.ColorFormats[(int)i]);
        }

        using WebGpuStrings.Label label = new WebGpuStrings.Label(desc.Label);

        WGPURenderBundleEncoderDescriptor wgpu = new WGPURenderBundleEncoderDescriptor
        {
            label = label.View,
            colorFormatCount = desc.ColorFormatCount,
            colorFormats = colorFormats,
            depthStencilFormat =
                WebGpuConversions.ToWgpuTextureFormat(desc.DepthStencilFormat),
            depthReadOnly = desc.DepthReadOnly ? 1u : 0u,
            stencilReadOnly = desc.StencilReadOnly ? 1u : 0u,
            sampleCount = desc.SampleCount,
        };

        m_depthReadOnly = desc.DepthReadOnly;
        m_stencilReadOnly = desc.StencilReadOnly;
        m_label = desc.Label ?? string.Empty;

        m_encoder = WgpuNative.wgpuDeviceCreateRenderBundleEncoder(device, &wgpu);
        m_pushConstants.Begin(device);
        return (m_encoder != null) ? Result.Ok : Result.Fail(ErrorCode.Unknown);
    }

    public void SetPipeline(RenderPipelineHandle pipeline)
    {
        WebGpuRenderPipeline? wgpuPipeline = WebGpuTables.LookUp(Tables, pipeline);
        if (wgpuPipeline == null)
        {
            return;
        }

        WgpuNative.wgpuRenderBundleEncoderSetPipeline(m_encoder, wgpuPipeline.Handle);
        m_pushConstants.SetPipeline(wgpuPipeline.PushConstants);
        m_recorded.PipelineBinds++;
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
            WgpuNative.wgpuRenderBundleEncoderSetBindGroup(m_encoder, index, wgpuGroup.Handle,
                (nuint)dynamicOffsets.Length, offsets);
        }

        m_recorded.BindGroupBinds++;
    }

    public void SetPushConstants(ShaderStage stages, uint offset, uint size, void* data)
    {
        if (!m_pushConstants.Write(offset, size, data))
        {
            WebGpuApi.NativeOnly.BundleSetImmediates(m_encoder, offset, data, size);
        }
    }

    public void SetVertexBuffer(uint slot, BufferHandle buffer, ulong offset = 0)
    {
        WebGpuBuffer? wgpuBuffer = WebGpuTables.LookUp(Tables, buffer);
        if (wgpuBuffer == null)
        {
            return;
        }

        WgpuNative.wgpuRenderBundleEncoderSetVertexBuffer(m_encoder, slot, wgpuBuffer.Handle,
            offset, WGPU_WHOLE_SIZE);
    }

    public void SetIndexBuffer(BufferHandle buffer, IndexFormat format, ulong offset = 0)
    {
        WebGpuBuffer? wgpuBuffer = WebGpuTables.LookUp(Tables, buffer);
        if (wgpuBuffer == null)
        {
            return;
        }

        WgpuNative.wgpuRenderBundleEncoderSetIndexBuffer(m_encoder, wgpuBuffer.Handle,
            (format == IndexFormat.UInt16)
                ? WGPUIndexFormat.WGPUIndexFormat_Uint16
                : WGPUIndexFormat.WGPUIndexFormat_Uint32,
            offset, WGPU_WHOLE_SIZE);
    }

    public void Draw(uint vertexCount, uint instanceCount = 1, uint firstVertex = 0,
        uint firstInstance = 0)
    {
        FlushPushConstants();
        WgpuNative.wgpuRenderBundleEncoderDraw(m_encoder, vertexCount, instanceCount,
            firstVertex, firstInstance);
        m_recorded.Draws++;
    }

    public void DrawIndexed(uint indexCount, uint instanceCount = 1, uint firstIndex = 0,
        int baseVertex = 0, uint firstInstance = 0)
    {
        FlushPushConstants();
        WgpuNative.wgpuRenderBundleEncoderDrawIndexed(m_encoder, indexCount, instanceCount,
            firstIndex, baseVertex, firstInstance);
        m_recorded.Draws++;
    }

    public void DrawIndirect(BufferHandle buffer, ulong offset, uint drawCount = 1,
        uint stride = 0)
    {
        WebGpuBuffer? wgpuBuffer = WebGpuTables.LookUp(Tables, buffer);
        if (wgpuBuffer == null)
        {
            return;
        }

        FlushPushConstants();

        // One draw per indirect call, core WebGPU having no multi draw.
        for (uint i = 0; i < drawCount; i++)
        {
            WgpuNative.wgpuRenderBundleEncoderDrawIndirect(m_encoder, wgpuBuffer.Handle,
                offset + ((ulong)i * stride));
        }

        m_recorded.Draws += drawCount;
    }

    public void DrawIndexedIndirect(BufferHandle buffer, ulong offset, uint drawCount = 1,
        uint stride = 0)
    {
        WebGpuBuffer? wgpuBuffer = WebGpuTables.LookUp(Tables, buffer);
        if (wgpuBuffer == null)
        {
            return;
        }

        FlushPushConstants();
        for (uint i = 0; i < drawCount; i++)
        {
            WgpuNative.wgpuRenderBundleEncoderDrawIndexedIndirect(m_encoder,
                wgpuBuffer.Handle, offset + ((ulong)i * stride));
        }

        m_recorded.Draws += drawCount;
    }

    public IRenderBundle Finish()
    {
        WGPURenderBundleDescriptor wgpu = new WGPURenderBundleDescriptor();
        WGPURenderBundle* handle = WgpuNative.wgpuRenderBundleEncoderFinish(m_encoder, &wgpu);
        WgpuNative.wgpuRenderBundleEncoderRelease(m_encoder);
        m_encoder = null;

        WebGpuRenderBundle bundle = new WebGpuRenderBundle();
        bundle.Adopt(handle);
        bundle.Counts = m_recorded;
        bundle.DepthReadOnly = m_depthReadOnly;
        bundle.StencilReadOnly = m_stencilReadOnly;
        bundle.Label = m_label;
        m_recorded = default;

        // Owned until this encoder goes.
        m_bundles.Add(bundle);
        return bundle;
    }

    /// Releases every bundle this encoder made, then the emulated blocks, where Beef had a
    /// destructor.
    ///
    /// The push constants go LAST, and deliberately: the emulated buffers and bind groups
    /// outlive every bundle this encoder made, a finished bundle holding its own references,
    /// so they are freed only once the bundles have gone.
    public void Destroy()
    {
        if (m_encoder != null)
        {
            WgpuNative.wgpuRenderBundleEncoderRelease(m_encoder);
            m_encoder = null;
        }

        foreach (WebGpuRenderBundle bundle in m_bundles)
        {
            bundle.Release();
        }

        m_bundles.Clear();
        m_pushConstants.Release();
    }

    /// Uploads and binds any pending emulated block before a bundle draw. The value is
    /// captured ONCE here, at record time, bundles being static.
    private void FlushPushConstants()
    {
        if (m_pushConstants.FlushBeforeDraw(out int group, out WGPUBindGroup* bindGroup))
        {
            WgpuNative.wgpuRenderBundleEncoderSetBindGroup(m_encoder, (uint)group, bindGroup,
                0, null);
        }
    }
}
