using System;
using System.Collections.Generic;
using Wgpu;

namespace Diligent.RHI.WebGPU;

/// Records commands.
///
/// WebGPU encoders are ONE SHOT; this wrapper is reusable. After Finish, the next call that
/// needs an encoder lazily opens a fresh one, which is exactly the frame loop's reset and
/// re-encode shape.
///
/// Barriers are no-ops. WebGPU tracks hazards itself, so the RHI's explicit transitions carry
/// no information that could be acted on here.
///
/// Blit and GenerateMipmaps ride the internal fullscreen blit pass, WebGPU having no image
/// blit, though a same extent same format blit stays a plain copy. ResolveTexture is a resolve
/// only render pass: load the MSAA attachment, discard it, resolve out.
public sealed unsafe class WebGpuCommandEncoder : ICommandEncoder
{
    private WGPUDevice* m_device;

    /// BORROWED, owned by the device.
    private WebGpuBlitHelper? m_blitHelper;

    private WGPUCommandEncoder* m_encoder;
    private readonly WebGpuRenderPassEncoder m_renderPass = new WebGpuRenderPassEncoder();
    private readonly WebGpuComputePassEncoder m_computePass = new WebGpuComputePassEncoder();
    private readonly WebGpuCommandBuffer m_commandBuffer = new WebGpuCommandBuffer();
    private readonly List<WebGpuRenderBundleEncoder> m_bundleEncoders = [];

    private WGPUBuffer* m_queryScratch;
    private ulong m_queryScratchSize;

    private DeviceCounterBlock? m_counters;
    private WebGpuTables? m_tables;

    /// The device's tables, BORROWED: a handle is looked up as it is recorded, here and in its
    /// passes and bundles.
    public WebGpuTables? Tables
    {
        set
        {
            m_tables = value;
            m_renderPass.Tables = value;
            m_computePass.Tables = value;
        }
    }

    /// The device's counts, BORROWED: this encoder and its passes bump them.
    public DeviceCounterBlock? Counters
    {
        set
        {
            m_counters = value;
            m_renderPass.Counters = value;
            m_computePass.Counters = value;
        }
    }

    public void Initialize(WGPUDevice* device, WebGpuBlitHelper blitHelper)
    {
        m_device = device;
        m_blitHelper = blitHelper;
    }

    public IRenderPassEncoder BeginRenderPass(RenderPassDesc desc)
    {
        EnsureOpen();

        // AsSpan, not .Span: the RHI's colour attachments are a FixedList over inline
        // storage, which is what Beef's fixed-capacity list became.
        Span<ColorAttachment> colorAttachments = desc.ColorAttachments.AsSpan();

        // `new` per element, not a zeroed block: a colour attachment defaults depthSlice to
        // UNDEFINED, and a zeroed 0 is a real slice WebGPU rejects on a 2D view.
        WGPURenderPassColorAttachment* colors =
            stackalloc WGPURenderPassColorAttachment[RhiLimits.MaxColorAttachments];
        for (int i = 0; i < colorAttachments.Length; i++)
        {
            ColorAttachment attachment = colorAttachments[i];
            WGPURenderPassColorAttachment color = new WGPURenderPassColorAttachment();

            WebGpuTextureView? view = WebGpuTables.LookUp(m_tables, attachment.View);
            if (view != null)
            {
                color.view = view.Handle;
            }

            WebGpuTextureView? resolve =
                WebGpuTables.LookUp(m_tables, attachment.ResolveTarget);
            if (resolve != null)
            {
                color.resolveTarget = resolve.Handle;
            }

            color.loadOp = WebGpuConversions.ToWgpuLoadOp(attachment.LoadOp);
            color.storeOp = WebGpuConversions.ToWgpuStoreOp(attachment.StoreOp);
            color.clearValue = new WGPUColor
            {
                r = attachment.ClearValue.R,
                g = attachment.ClearValue.G,
                b = attachment.ClearValue.B,
                a = attachment.ClearValue.A,
            };

            colors[i] = color;
        }

        using WebGpuStrings.Label label = new WebGpuStrings.Label(desc.Label);

        WGPURenderPassDescriptor wgpu = new WGPURenderPassDescriptor
        {
            label = label.View,
            colorAttachmentCount = (nuint)colorAttachments.Length,
            colorAttachments = colors,
        };

        WGPURenderPassDepthStencilAttachment depth =
            new WGPURenderPassDepthStencilAttachment();
        if (desc.DepthStencilAttachment.HasValue)
        {
            DepthStencilAttachment attachment = desc.DepthStencilAttachment.Value;
            WebGpuTextureView? view = WebGpuTables.LookUp(m_tables, attachment.View);
            if (view != null)
            {
                depth.view = view.Handle;
            }

            // The clear value must be FINITE even on a read only or load op plane. The wgpu
            // initialiser's sentinel is a NaN, which native wgpu ignores when it is not
            // clearing, but a browser rejects a non finite clear value unconditionally. So the
            // attachment's own value always goes through, which is a finite one by default,
            // and a read only depth pass validates in a browser as well as natively.
            depth.depthClearValue = attachment.DepthClearValue;

            if (attachment.DepthReadOnly)
            {
                // A read only plane must leave its load and store ops undefined.
                depth.depthReadOnly = 1;
            }
            else
            {
                depth.depthLoadOp = WebGpuConversions.ToWgpuLoadOp(attachment.DepthLoadOp);
                depth.depthStoreOp = WebGpuConversions.ToWgpuStoreOp(attachment.DepthStoreOp);
            }

            // A view made with a default descriptor INHERITS the texture's format, its own
            // staying Undefined, so the format is resolved through the owner. Read only off
            // the view, a stencil capable attachment is misjudged as depth only and the
            // browser rejects the pass for the stencil ops it then omits.
            TextureFormat dsFormat = TextureFormat.Undefined;
            if (view != null)
            {
                dsFormat = view.Desc.Format;
                if (dsFormat == TextureFormat.Undefined)
                {
                    dsFormat = view.TextureDesc.Format;
                }
            }

            if (HasStencil(dsFormat))
            {
                if (attachment.StencilReadOnly)
                {
                    depth.stencilReadOnly = 1;
                }
                else
                {
                    depth.stencilLoadOp =
                        WebGpuConversions.ToWgpuLoadOp(attachment.StencilLoadOp);
                    depth.stencilStoreOp =
                        WebGpuConversions.ToWgpuStoreOp(attachment.StencilStoreOp);
                    depth.stencilClearValue = attachment.StencilClearValue;
                }
            }

            wgpu.depthStencilAttachment = &depth;
        }

        WebGpuQuerySet? occlusion = WebGpuTables.LookUp(m_tables, desc.OcclusionQuerySet);
        if (occlusion != null)
        {
            wgpu.occlusionQuerySet = occlusion.Handle;
        }

        WGPUPassTimestampWrites timestamps = new WGPUPassTimestampWrites();
        WebGpuQuerySet? timestampSet = WebGpuTables.LookUp(m_tables, desc.TimestampQuerySet);
        if (timestampSet != null)
        {
            timestamps.querySet = timestampSet.Handle;
            timestamps.beginningOfPassWriteIndex = desc.BeginTimestampIndex;
            timestamps.endOfPassWriteIndex = desc.EndTimestampIndex;
            wgpu.timestampWrites = &timestamps;
        }

        WGPURenderPassEncoder* pass =
            WgpuNative.wgpuCommandEncoderBeginRenderPass(m_encoder, &wgpu);

        // The render area, which scissors are clipped to: the attachments' size at the viewed
        // mip.
        uint width = 0;
        uint height = 0;
        TextureViewHandle sizedHandle = (colorAttachments.Length > 0)
            ? colorAttachments[0].View
            : (desc.DepthStencilAttachment.HasValue
                ? desc.DepthStencilAttachment.Value.View
                : TextureViewHandle.Invalid);

        WebGpuTextureView? sized = WebGpuTables.LookUp(m_tables, sizedHandle);
        if (sized != null)
        {
            int mip = (int)sized.Desc.BaseMipLevel;
            width = System.Math.Max(sized.TextureDesc.Width >> mip, 1);
            height = System.Math.Max(sized.TextureDesc.Height >> mip, 1);
        }

        // The aspects the pass holds read-only, which a bundle it executes must leave
        // unwritten.
        bool depthReadOnly = false;
        bool stencilReadOnly = false;
        if (desc.DepthStencilAttachment.HasValue)
        {
            DepthStencilAttachment attachment = desc.DepthStencilAttachment.Value;
            depthReadOnly = attachment.DepthReadOnly;
            stencilReadOnly = attachment.StencilReadOnly && (depth.stencilReadOnly != 0);
        }

        m_renderPass.Begin(m_device, pass, width, height, depthReadOnly, stencilReadOnly,
            desc.Label);
        m_counters?.RenderPass();
        return m_renderPass;
    }

    public IComputePassEncoder BeginComputePass(string? label = null)
    {
        EnsureOpen();

        using WebGpuStrings.Label name = new WebGpuStrings.Label(label);

        WGPUComputePassDescriptor wgpu = new WGPUComputePassDescriptor
        {
            label = name.View,
        };

        WGPUComputePassEncoder* pass =
            WgpuNative.wgpuCommandEncoderBeginComputePass(m_encoder, &wgpu);
        m_computePass.Begin(m_device, pass);
        m_counters?.ComputePass();
        return m_computePass;
    }

    public IRenderBundleEncoder? CreateRenderBundleEncoder(RenderBundleDesc desc)
    {
        WebGpuRenderBundleEncoder encoder = new WebGpuRenderBundleEncoder
        {
            Tables = m_tables,
        };

        if (encoder.Initialize(m_device, desc).IsError)
        {
            encoder.Destroy();
            return null;
        }

        m_bundleEncoders.Add(encoder);
        return encoder;
    }

    /// Nothing to do: WebGPU tracks hazards itself, so the RHI's explicit transitions carry no
    /// information that could be acted on here.
    public void Barrier(BarrierGroup group)
    {
    }

    public void CopyBufferToBuffer(BufferHandle src, ulong srcOffset, BufferHandle dst,
        ulong dstOffset, ulong size)
    {
        WebGpuBuffer? source = WebGpuTables.LookUp(m_tables, src);
        WebGpuBuffer? destination = WebGpuTables.LookUp(m_tables, dst);
        if ((source == null) || (destination == null))
        {
            return;
        }

        EnsureOpen();
        WgpuNative.wgpuCommandEncoderCopyBufferToBuffer(m_encoder, source.Handle, srcOffset,
            destination.Handle, dstOffset, size);
    }

    public void CopyBufferToTexture(BufferHandle src, TextureHandle dst,
        BufferTextureCopyRegion region)
    {
        EnsureOpen();
        WGPUTexelCopyBufferInfo source = MakeBufferInfo(src, region);
        WGPUTexelCopyTextureInfo destination = MakeTextureInfo(dst, region);
        WGPUExtent3D extent = MakeExtent(region.TextureExtent);
        WgpuNative.wgpuCommandEncoderCopyBufferToTexture(m_encoder, &source, &destination,
            &extent);
    }

    public void CopyTextureToBuffer(TextureHandle src, BufferHandle dst,
        BufferTextureCopyRegion region)
    {
        EnsureOpen();
        WGPUTexelCopyTextureInfo source = MakeTextureInfo(src, region);
        WGPUTexelCopyBufferInfo destination = MakeBufferInfo(dst, region);
        WGPUExtent3D extent = MakeExtent(region.TextureExtent);
        WgpuNative.wgpuCommandEncoderCopyTextureToBuffer(m_encoder, &source, &destination,
            &extent);
    }

    public void CopyTextureToTexture(TextureHandle src, TextureHandle dst,
        TextureCopyRegion region)
    {
        WebGpuTexture? sourceTexture = WebGpuTables.LookUp(m_tables, src);
        WebGpuTexture? destinationTexture = WebGpuTables.LookUp(m_tables, dst);
        if ((sourceTexture == null) || (destinationTexture == null))
        {
            return;
        }

        EnsureOpen();

        WGPUTexelCopyTextureInfo source = new WGPUTexelCopyTextureInfo
        {
            texture = sourceTexture.Handle,
            mipLevel = region.SrcMipLevel,
        };

        source.origin.z = region.SrcArrayLayer;

        WGPUTexelCopyTextureInfo destination = new WGPUTexelCopyTextureInfo
        {
            texture = destinationTexture.Handle,
            mipLevel = region.DstMipLevel,
        };

        destination.origin.z = region.DstArrayLayer;

        WGPUExtent3D extent = MakeExtent(region.Extent);
        WgpuNative.wgpuCommandEncoderCopyTextureToTexture(m_encoder, &source, &destination,
            &extent);
    }

    public void Blit(TextureHandle src, TextureHandle dst)
    {
        WebGpuTexture? source = WebGpuTables.LookUp(m_tables, src);
        WebGpuTexture? destination = WebGpuTables.LookUp(m_tables, dst);
        if ((source == null) || (destination == null))
        {
            return;
        }

        // Same extent and same format is a plain COPY; anything else goes through the
        // fullscreen pass, which is what scales and converts.
        if ((source.Desc.Width == destination.Desc.Width)
            && (source.Desc.Height == destination.Desc.Height)
            && (source.Desc.Format == destination.Desc.Format))
        {
            TextureCopyRegion region = new TextureCopyRegion
            {
                Extent = new Extent3D
                {
                    Width = source.Desc.Width,
                    Height = source.Desc.Height,
                    Depth = 1,
                },
            };

            CopyTextureToTexture(src, dst, region);
            return;
        }

        EnsureOpen();
        WGPUTextureView* sourceView = MipView(source, 0, 0);
        WGPUTextureView* destinationView = MipView(destination, 0, 0);
        _ = m_blitHelper!.Blit(m_encoder, sourceView, destinationView,
            WebGpuConversions.ToWgpuTextureFormat(destination.Desc.Format));
        WgpuNative.wgpuTextureViewRelease(sourceView);
        WgpuNative.wgpuTextureViewRelease(destinationView);
    }

    public void GenerateMipmaps(TextureHandle texture)
    {
        WebGpuTexture? wgpuTexture = WebGpuTables.LookUp(m_tables, texture);
        if (wgpuTexture == null)
        {
            return;
        }

        // The blit CHAIN: each mip renders from the one above it, per array layer, a cubemap
        // being six layers. Texture creation widened the usage for exactly the formats this
        // can target, so anything else is not generatable here.
        if ((wgpuTexture.Desc.MipLevelCount < 2)
            || (wgpuTexture.Desc.Dimension != TextureDimension.Texture2D)
            || !WebGpuConversions.IsBlitCapableFormat(wgpuTexture.Desc.Format))
        {
            return;
        }

        EnsureOpen();
        WGPUTextureFormat format =
            WebGpuConversions.ToWgpuTextureFormat(wgpuTexture.Desc.Format);

        for (uint layer = 0; layer < wgpuTexture.Desc.ArrayLayerCount; layer++)
        {
            for (uint mip = 1; mip < wgpuTexture.Desc.MipLevelCount; mip++)
            {
                WGPUTextureView* sourceView = MipView(wgpuTexture, mip - 1, layer);
                WGPUTextureView* destinationView = MipView(wgpuTexture, mip, layer);
                _ = m_blitHelper!.Blit(m_encoder, sourceView, destinationView, format);
                WgpuNative.wgpuTextureViewRelease(sourceView);
                WgpuNative.wgpuTextureViewRelease(destinationView);
            }
        }
    }

    public void ResolveTexture(TextureHandle src, TextureHandle dst)
    {
        WebGpuTexture? source = WebGpuTables.LookUp(m_tables, src);
        WebGpuTexture? destination = WebGpuTables.LookUp(m_tables, dst);
        if ((source == null) || (destination == null))
        {
            return;
        }

        // WebGPU resolves through a pass's resolve target, so a standalone resolve is a pass
        // that loads the MSAA attachment, discards it, and resolves out.
        EnsureOpen();
        WGPUTextureView* sourceView = MipView(source, 0, 0);
        WGPUTextureView* destinationView = MipView(destination, 0, 0);

        WGPURenderPassColorAttachment color = new WGPURenderPassColorAttachment
        {
            view = sourceView,
            resolveTarget = destinationView,
            loadOp = WGPULoadOp.WGPULoadOp_Load,

            // The resolve IS the output.
            storeOp = WGPUStoreOp.WGPUStoreOp_Discard,
        };

        WGPURenderPassDescriptor passDesc = new WGPURenderPassDescriptor
        {
            colorAttachmentCount = 1,
            colorAttachments = &color,
        };

        WGPURenderPassEncoder* pass =
            WgpuNative.wgpuCommandEncoderBeginRenderPass(m_encoder, &passDesc);
        WgpuNative.wgpuRenderPassEncoderEnd(pass);
        WgpuNative.wgpuRenderPassEncoderRelease(pass);
        WgpuNative.wgpuTextureViewRelease(sourceView);
        WgpuNative.wgpuTextureViewRelease(destinationView);
    }

    /// Nothing to do: there is no WebGPU shape for it, queries being implicitly reset by the
    /// resolve semantics.
    public void ResetQuerySet(QuerySetHandle querySet, uint first, uint count)
    {
    }

    /// WebGPU has no pipeline statistics (DeviceFeatures.PipelineStatisticsQueries is false
    /// and no such query set can be made), so there is nothing to begin or end.
    public void BeginPipelineStatisticsQuery(QuerySetHandle querySet, uint index)
    {
    }

    public void EndPipelineStatisticsQuery(QuerySetHandle querySet, uint index)
    {
    }

    public void WriteTimestamp(QuerySetHandle querySet, uint index)
    {
        WebGpuQuerySet? set = WebGpuTables.LookUp(m_tables, querySet);
        if (set == null)
        {
            return;
        }

        EnsureOpen();

        // An encoder level timestamp is a wgpu-native EXTENSION. A browser has no timestamp
        // query feature and aborts on it, so the profiler's timings are simply unavailable
        // there rather than fatal.
        WebGpuApi.NativeOnly.EncoderWriteTimestamp(m_encoder, set.Handle, index);
    }

    public void ResolveQuerySet(QuerySetHandle querySet, uint first, uint count,
        BufferHandle dst, ulong dstOffset)
    {
        WebGpuQuerySet? set = WebGpuTables.LookUp(m_tables, querySet);
        WebGpuBuffer? destination = WebGpuTables.LookUp(m_tables, dst);
        if ((set == null) || (destination == null))
        {
            return;
        }

        EnsureOpen();

        // WebGPU requires a QueryResolve usage on the destination, which a mappable readback
        // buffer can never carry, MapRead combining only with CopyDst. So the resolve lands in
        // an internal scratch buffer and is copied over, which keeps the RHI's Vulkan shaped
        // contract of resolving into any CopyDst buffer.
        ulong size = (ulong)count * sizeof(ulong);
        EnsureQueryScratch(size);
        WgpuNative.wgpuCommandEncoderResolveQuerySet(m_encoder, set.Handle, first, count,
            m_queryScratch, 0);
        WgpuNative.wgpuCommandEncoderCopyBufferToBuffer(m_encoder, m_queryScratch, 0,
            destination.Handle, dstOffset, size);
    }

    public void BeginDebugLabel(string label, float r = 0, float g = 0, float b = 0,
        float a = 1)
    {
        EnsureOpen();
        using WebGpuStrings.Label name = new WebGpuStrings.Label(label);
        WgpuNative.wgpuCommandEncoderPushDebugGroup(m_encoder, name.View);
    }

    public void EndDebugLabel()
    {
        EnsureOpen();
        WgpuNative.wgpuCommandEncoderPopDebugGroup(m_encoder);
    }

    public void InsertDebugLabel(string label, float r = 0, float g = 0, float b = 0,
        float a = 1)
    {
        EnsureOpen();
        using WebGpuStrings.Label name = new WebGpuStrings.Label(label);
        WgpuNative.wgpuCommandEncoderInsertDebugMarker(m_encoder, name.View);
    }

    public ICommandBuffer Finish()
    {
        EnsureOpen();

        WGPUCommandBufferDescriptor wgpu = new WGPUCommandBufferDescriptor();
        WGPUCommandBuffer* commandBuffer =
            WgpuNative.wgpuCommandEncoderFinish(m_encoder, &wgpu);
        WgpuNative.wgpuCommandEncoderRelease(m_encoder);

        // The next use opens a fresh one.
        m_encoder = null;

        m_commandBuffer.Adopt(commandBuffer);
        return m_commandBuffer;
    }

    /// Releases the scratch, any open encoder, the finished buffer and every bundle encoder
    /// this one made, where Beef had a destructor.
    public void Destroy()
    {
        if (m_queryScratch != null)
        {
            WgpuNative.wgpuBufferRelease(m_queryScratch);
            m_queryScratch = null;
            m_queryScratchSize = 0;
        }

        if (m_encoder != null)
        {
            WgpuNative.wgpuCommandEncoderRelease(m_encoder);
            m_encoder = null;
        }

        m_commandBuffer.ReleaseHandle();

        foreach (WebGpuRenderBundleEncoder bundleEncoder in m_bundleEncoders)
        {
            bundleEncoder.Destroy();
        }

        m_bundleEncoders.Clear();
    }

    /// Opens an encoder if there is not one, which is what makes this wrapper reusable across
    /// a one shot API.
    private void EnsureOpen()
    {
        if (m_encoder != null)
        {
            return;
        }

        WGPUCommandEncoderDescriptor wgpu = new WGPUCommandEncoderDescriptor();
        m_encoder = WgpuNative.wgpuDeviceCreateCommandEncoder(m_device, &wgpu);
    }

    private void EnsureQueryScratch(ulong size)
    {
        if ((m_queryScratch != null) && (m_queryScratchSize >= size))
        {
            return;
        }

        if (m_queryScratch != null)
        {
            WgpuNative.wgpuBufferRelease(m_queryScratch);
        }

        WGPUBufferDescriptor wgpu = new WGPUBufferDescriptor
        {
            usage = WGPUBufferUsage.WGPUBufferUsage_QueryResolve
                | WGPUBufferUsage.WGPUBufferUsage_CopySrc,
            size = size,
        };

        m_queryScratch = WgpuNative.wgpuDeviceCreateBuffer(m_device, &wgpu);
        m_queryScratchSize = size;
    }

    private static WGPUExtent3D MakeExtent(Extent3D extent) => new WGPUExtent3D
    {
        width = extent.Width,
        height = extent.Height,
        depthOrArrayLayers = extent.Depth,
    };

    private WGPUTexelCopyBufferInfo MakeBufferInfo(BufferHandle buffer,
        BufferTextureCopyRegion region)
    {
        WGPUTexelCopyBufferInfo info = new WGPUTexelCopyBufferInfo();

        WebGpuBuffer? wgpuBuffer = WebGpuTables.LookUp(m_tables, buffer);
        if (wgpuBuffer != null)
        {
            info.buffer = wgpuBuffer.Handle;
        }

        info.layout.offset = region.BufferOffset;
        info.layout.bytesPerRow = region.BytesPerRow;
        info.layout.rowsPerImage = region.RowsPerImage;
        return info;
    }

    private WGPUTexelCopyTextureInfo MakeTextureInfo(TextureHandle texture,
        BufferTextureCopyRegion region)
    {
        WGPUTexelCopyTextureInfo info = new WGPUTexelCopyTextureInfo();

        WebGpuTexture? wgpuTexture = WebGpuTables.LookUp(m_tables, texture);
        if (wgpuTexture != null)
        {
            info.texture = wgpuTexture.Handle;
        }

        info.mipLevel = region.TextureMipLevel;
        info.origin = new WGPUOrigin3D
        {
            x = region.TextureOrigin.X,
            y = region.TextureOrigin.Y,
            z = region.TextureOrigin.Z,
        };

        // A zero z means the layer is carried in the array field instead.
        info.origin.z = (region.TextureOrigin.Z != 0)
            ? region.TextureOrigin.Z
            : region.TextureArrayLayer;
        return info;
    }

    /// A single mip, single layer 2D view for the blit pass.
    private static WGPUTextureView* MipView(WebGpuTexture texture, uint mipLevel,
        uint arrayLayer)
    {
        WGPUTextureViewDescriptor wgpu = new WGPUTextureViewDescriptor
        {
            format = WebGpuConversions.ToWgpuTextureFormat(texture.Desc.Format),
            dimension = WGPUTextureViewDimension.WGPUTextureViewDimension_2D,
            baseMipLevel = mipLevel,
            mipLevelCount = 1,
            baseArrayLayer = arrayLayer,
            arrayLayerCount = 1,
            aspect = WGPUTextureAspect.WGPUTextureAspect_All,
        };

        return WgpuNative.wgpuTextureCreateView(texture.Handle, &wgpu);
    }

    private static bool HasStencil(TextureFormat format) =>
        (format == TextureFormat.Depth24PlusStencil8)
            || (format == TextureFormat.Depth32FloatStencil8)
            || (format == TextureFormat.Stencil8);
}
