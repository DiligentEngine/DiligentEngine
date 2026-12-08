using System;
using Diligent.Core.Logging;
using Wgpu;

using static Wgpu.WgpuConstants;

namespace Diligent.RHI.WebGPU;

/// A render pass.
public sealed unsafe class WebGpuRenderPassEncoder : IRenderPassEncoder
{
    /// The device's tables, BORROWED: a handle is looked up as it is recorded.
    public WebGpuTables? Tables;

    /// How many bundles go per execute call. Batched rather than one at a time, and flushed
    /// when full, so a long list costs a bounded number of calls.
    private const int BundleBatch = 16;

    private WGPURenderPassEncoder* m_encoder;

    /// The render area, which scissors are clipped to; zero when not known.
    private uint m_width;
    private uint m_height;

    private readonly PushConstantEmulator m_pushConstants = new PushConstantEmulator();

    /// The aspects the pass's depth-stencil attachment holds read-only (false for one it has
    /// not), which a bundle it executes must leave unwritten too, and the pass's label.
    private bool m_depthReadOnly;
    private bool m_stencilReadOnly;
    private string m_label = string.Empty;

    /// A bundle that does not fit its pass is said once per command encoder.
    private bool m_mismatchLogged;

    /// The device's counts, BORROWED, set by the command encoder; null counts nothing.
    public DeviceCounterBlock? Counters;

    /// `width` by `height`: the pass's render area (its attachments' size), which scissors are
    /// clipped to. `depthReadOnly` and `stencilReadOnly`: the aspects its depth-stencil
    /// attachment holds read-only; `label` names the pass when a bundle does not fit it.
    public void Begin(WGPUDevice* device, WGPURenderPassEncoder* encoder, uint width,
        uint height, bool depthReadOnly = false, bool stencilReadOnly = false,
        string? label = null)
    {
        m_encoder = encoder;
        m_width = width;
        m_height = height;
        m_depthReadOnly = depthReadOnly;
        m_stencilReadOnly = stencilReadOnly;
        m_label = label ?? string.Empty;
        m_pushConstants.Begin(device);
    }

    public void SetPipeline(RenderPipelineHandle pipeline)
    {
        WebGpuRenderPipeline? wgpuPipeline = WebGpuTables.LookUp(Tables, pipeline);
        if (wgpuPipeline == null)
        {
            return;
        }

        WgpuNative.wgpuRenderPassEncoderSetPipeline(m_encoder, wgpuPipeline.Handle);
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
            WgpuNative.wgpuRenderPassEncoderSetBindGroup(m_encoder, index, wgpuGroup.Handle,
                (nuint)dynamicOffsets.Length, offsets);
        }

        Counters?.BindGroupBinds();
    }

    public void SetPushConstants(ShaderStage stages, uint offset, uint size, void* data)
    {
        // An emulating pipeline folds this into the shadow, to be bound before the next draw.
        // Otherwise the pipeline declared native immediates, so issue them.
        if (!m_pushConstants.Write(offset, size, data))
        {
            WebGpuApi.NativeOnly.RenderSetImmediates(m_encoder, offset, data, size);
        }
    }

    public void SetVertexBuffer(uint slot, BufferHandle buffer, ulong offset = 0)
    {
        WebGpuBuffer? wgpuBuffer = WebGpuTables.LookUp(Tables, buffer);
        if (wgpuBuffer == null)
        {
            return;
        }

        WgpuNative.wgpuRenderPassEncoderSetVertexBuffer(m_encoder, slot, wgpuBuffer.Handle,
            offset, WGPU_WHOLE_SIZE);
    }

    public void SetIndexBuffer(BufferHandle buffer, IndexFormat format, ulong offset = 0)
    {
        WebGpuBuffer? wgpuBuffer = WebGpuTables.LookUp(Tables, buffer);
        if (wgpuBuffer == null)
        {
            return;
        }

        WgpuNative.wgpuRenderPassEncoderSetIndexBuffer(m_encoder, wgpuBuffer.Handle,
            (format == IndexFormat.UInt16)
                ? WGPUIndexFormat.WGPUIndexFormat_Uint16
                : WGPUIndexFormat.WGPUIndexFormat_Uint32,
            offset, WGPU_WHOLE_SIZE);
    }

    public void SetViewport(float x, float y, float width, float height, float minDepth = 0.0f,
        float maxDepth = 1.0f) =>
        WgpuNative.wgpuRenderPassEncoderSetViewport(m_encoder, x, y, width, height, minDepth,
            maxDepth);

    /// Clipped to the render area: WebGPU refuses a rect reaching outside it, and the whole
    /// command encoder with it, so the frame goes black, where Vulkan and D3D12 clip. A rect
    /// wholly outside becomes an empty one, which draws nothing.
    public void SetScissor(int x, int y, uint width, uint height)
    {
        // The render area not known: as asked.
        if ((m_width == 0) || (m_height == 0))
        {
            WgpuNative.wgpuRenderPassEncoderSetScissorRect(m_encoder, (uint)x, (uint)y, width,
                height);
            return;
        }

        long x0 = System.Math.Max((long)x, 0);
        long y0 = System.Math.Max((long)y, 0);
        long x1 = System.Math.Min((long)x + width, (long)m_width);
        long y1 = System.Math.Min((long)y + height, (long)m_height);
        if ((x1 <= x0) || (y1 <= y0))
        {
            WgpuNative.wgpuRenderPassEncoderSetScissorRect(m_encoder, 0, 0, 0, 0);
            return;
        }

        WgpuNative.wgpuRenderPassEncoderSetScissorRect(m_encoder, (uint)x0, (uint)y0,
            (uint)(x1 - x0), (uint)(y1 - y0));
    }

    public void SetBlendConstant(float r, float g, float b, float a)
    {
        WGPUColor color = new WGPUColor
        {
            r = r,
            g = g,
            b = b,
            a = a,
        };

        WgpuNative.wgpuRenderPassEncoderSetBlendConstant(m_encoder, &color);
    }

    public void SetStencilReference(uint reference) =>
        WgpuNative.wgpuRenderPassEncoderSetStencilReference(m_encoder, reference);

    public void Draw(uint vertexCount, uint instanceCount = 1, uint firstVertex = 0,
        uint firstInstance = 0)
    {
        FlushPushConstants();
        WgpuNative.wgpuRenderPassEncoderDraw(m_encoder, vertexCount, instanceCount, firstVertex,
            firstInstance);
        Counters?.Draws();
    }

    public void DrawIndexed(uint indexCount, uint instanceCount = 1, uint firstIndex = 0,
        int baseVertex = 0, uint firstInstance = 0)
    {
        FlushPushConstants();
        WgpuNative.wgpuRenderPassEncoderDrawIndexed(m_encoder, indexCount, instanceCount,
            firstIndex, baseVertex, firstInstance);
        Counters?.Draws();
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

        // Core WebGPU issues ONE draw per indirect call, having no multi draw, so a requested
        // count becomes that many calls walking the stride.
        for (uint i = 0; i < drawCount; i++)
        {
            WgpuNative.wgpuRenderPassEncoderDrawIndirect(m_encoder, wgpuBuffer.Handle,
                offset + ((ulong)i * stride));
        }

        Counters?.Draws(drawCount);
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
            WgpuNative.wgpuRenderPassEncoderDrawIndexedIndirect(m_encoder, wgpuBuffer.Handle,
                offset + ((ulong)i * stride));
        }

        Counters?.Draws(drawCount);
    }

    public void ExecuteBundles(ReadOnlySpan<IRenderBundle> bundles)
    {
        nint* handles = stackalloc nint[BundleBatch];
        int count = 0;

        foreach (IRenderBundle bundle in bundles)
        {
            if (count == BundleBatch)
            {
                WgpuNative.wgpuRenderPassEncoderExecuteBundles(m_encoder, (nuint)count,
                    (WGPURenderBundle**)handles);
                count = 0;
            }

            if (bundle is not WebGpuRenderBundle wgpuBundle)
            {
                continue;
            }

            // A browser's WebGPU refuses a bundle that may write an aspect this pass holds
            // read-only, failing the whole submit; native wgpu lets it through, so it is said
            // here, naming both, once.
            bool writesDepth = m_depthReadOnly && !wgpuBundle.DepthReadOnly;
            bool writesStencil = m_stencilReadOnly && !wgpuBundle.StencilReadOnly;
            if (!m_mismatchLogged && (writesDepth || writesStencil))
            {
                string aspect = writesDepth ? "depth" : "stencil";
                GlobalLogger.Log(LogLevel.Error,
                    $"[webgpu] render bundle '{wgpuBundle.Label}' may write {aspect} that pass '{m_label}' holds read-only");
                m_mismatchLogged = true;
            }

            handles[count] = (nint)wgpuBundle.Handle;
            count++;

            // A bundle's recorded work counts each time it runs.
            if (Counters != null)
            {
                wgpuBundle.Counts.AddTo(Counters);
            }
        }

        if (count > 0)
        {
            WgpuNative.wgpuRenderPassEncoderExecuteBundles(m_encoder, (nuint)count,
                (WGPURenderBundle**)handles);
        }
    }

    /// Nothing to do: a timestamp INSIDE a pass has no WebGPU shape. Begin and end of pass
    /// writes ride the pass descriptor instead.
    public void WriteTimestamp(QuerySetHandle querySet, uint index)
    {
    }

    /// The SET was declared when the pass began, so WebGPU only takes the index here.
    public void BeginOcclusionQuery(QuerySetHandle querySet, uint index) =>
        WgpuNative.wgpuRenderPassEncoderBeginOcclusionQuery(m_encoder, index);

    public void EndOcclusionQuery(QuerySetHandle querySet, uint index) =>
        WgpuNative.wgpuRenderPassEncoderEndOcclusionQuery(m_encoder);

    public void End()
    {
        WgpuNative.wgpuRenderPassEncoderEnd(m_encoder);

        // AFTER End: the pass commands hold their own references now, so the emulated uniform
        // buffers and bind groups can go.
        m_pushConstants.Release();
        WgpuNative.wgpuRenderPassEncoderRelease(m_encoder);
        m_encoder = null;
    }

    /// Uploads and binds any pending emulated block before a draw. A no-op for a pipeline
    /// using native immediates.
    private void FlushPushConstants()
    {
        if (m_pushConstants.FlushBeforeDraw(out int group, out WGPUBindGroup* bindGroup))
        {
            WgpuNative.wgpuRenderPassEncoderSetBindGroup(m_encoder, (uint)group, bindGroup, 0,
                null);
        }
    }
}
