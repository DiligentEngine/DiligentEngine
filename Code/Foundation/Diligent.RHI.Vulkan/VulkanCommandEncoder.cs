using System;
using Diligent.Core;
using Evergine.Bindings.Vulkan;

namespace Diligent.RHI.Vulkan;

/// Records GPU work into a primary command buffer.
public sealed unsafe class VulkanCommandEncoder : ICommandEncoder, IRayTracingEncoderExt
{
    private readonly VkCommandBuffer m_commandBuffer;
    private readonly VkDevice m_device;
    private readonly VulkanCommandPool m_pool;

    private readonly VulkanRenderPassEncoder m_renderPass;
    private readonly VulkanComputePassEncoder m_computePass;
    private VulkanCommandBuffer? m_finished;
    private VulkanRayTracingPipeline? m_rayTracingPipeline;

    /// The device's counts, BORROWED; null counts nothing.
    private readonly DeviceCounterBlock? m_counters;

    /// The device's tables, BORROWED: a handle is looked up as it is recorded.
    private readonly VulkanTables? m_tables;

    /// Begun by the pool at CreateEncoder; handed to the command buffer at Finish.
    public ulong Recording;

    public VulkanCommandEncoder(VkCommandBuffer commandBuffer, VkDevice device,
        VulkanCommandPool pool)
    {
        ArgumentNullException.ThrowIfNull(pool);

        m_commandBuffer = commandBuffer;
        m_device = device;
        m_pool = pool;
        m_renderPass = new VulkanRenderPassEncoder(commandBuffer, device);
        m_computePass = new VulkanComputePassEncoder(commandBuffer);
        m_counters = pool.Owner?.CounterBlock;
        m_tables = pool.Owner?.Tables;
        m_renderPass.Counters = m_counters;
        m_computePass.Counters = m_counters;
        m_renderPass.Tables = m_tables;
        m_computePass.Tables = m_tables;
    }

    public VkCommandBuffer Handle => m_commandBuffer;

    /// Begins a pass through DYNAMIC RENDERING: there is no render pass object and no
    /// framebuffer, only the attachments named here.
    public IRenderPassEncoder BeginRenderPass(RenderPassDesc desc)
    {
        m_counters?.RenderPass();

        int colorCount = desc.ColorAttachments.Count;
        VkRenderingAttachmentInfo* colorInfos =
            stackalloc VkRenderingAttachmentInfo[(colorCount == 0) ? 1 : colorCount];

        for (int i = 0; i < colorCount; i++)
        {
            ColorAttachment attachment = desc.ColorAttachments[i];
            VulkanTextureView? view = VulkanTables.LookUp(m_tables, attachment.View);

            colorInfos[i] = new VkRenderingAttachmentInfo();
            colorInfos[i].imageView = (view != null) ? view.Handle : VkImageView.Null;
            colorInfos[i].imageLayout = VkImageLayout.VK_IMAGE_LAYOUT_COLOR_ATTACHMENT_OPTIMAL;

            // Beginning a pass IMPLICITLY transitions the attachment, so the tracking is
            // updated to match or the next barrier would name the wrong old layout.
            if (view != null)
            {
                VulkanTexture? texture = VulkanTables.LookUp(m_tables, view.Texture);
                texture?.SetSubresourceLayout(view.Desc.BaseMipLevel, 1,
                    view.Desc.BaseArrayLayer, 1,
                    VkImageLayout.VK_IMAGE_LAYOUT_COLOR_ATTACHMENT_OPTIMAL);
            }

            colorInfos[i].loadOp = VulkanConversions.ToVkLoadOp(attachment.LoadOp);
            colorInfos[i].storeOp = VulkanConversions.ToVkStoreOp(attachment.StoreOp);
            colorInfos[i].clearValue.color = new VkClearColorValue(
                attachment.ClearValue.R, attachment.ClearValue.G, attachment.ClearValue.B,
                attachment.ClearValue.A);

            VulkanTextureView? resolve =
                VulkanTables.LookUp(m_tables, attachment.ResolveTarget);
            if (resolve != null)
            {
                colorInfos[i].resolveMode = VkResolveModeFlags.VK_RESOLVE_MODE_AVERAGE_BIT;
                colorInfos[i].resolveImageView = resolve.Handle;
                colorInfos[i].resolveImageLayout =
                    VkImageLayout.VK_IMAGE_LAYOUT_COLOR_ATTACHMENT_OPTIMAL;
            }
        }

        // The render area comes from the first attachment's VIEW extent, which is the mip
        // it starts at rather than the texture's full size.
        uint areaWidth = 0;
        uint areaHeight = 0;
        if (colorCount > 0)
        {
            VulkanTextureView? view =
                VulkanTables.LookUp(m_tables, desc.ColorAttachments[0].View);
            if (view != null)
            {
                areaWidth = view.Width;
                areaHeight = view.Height;
            }
        }
        else if (desc.DepthStencilAttachment.HasValue)
        {
            VulkanTextureView? view = VulkanTables.LookUp(m_tables,
                desc.DepthStencilAttachment.Value.View);
            if (view != null)
            {
                areaWidth = view.Width;
                areaHeight = view.Height;
            }
        }

        // Never zero: Vulkan requires a positive extent, and a pass with no attachments
        // would otherwise be rejected rather than simply drawing nothing.
        VkRenderingInfo renderingInfo = new VkRenderingInfo();
        renderingInfo.renderArea = new VkRect2D
        {
            offset = new VkOffset2D { x = 0, y = 0 },
            extent = new VkExtent2D
            {
                width = uint.Max(1, areaWidth),
                height = uint.Max(1, areaHeight),
            },
        };
        renderingInfo.layerCount = 1;
        renderingInfo.colorAttachmentCount = (uint)colorCount;
        renderingInfo.pColorAttachments = colorInfos;

        VkRenderingAttachmentInfo depthInfo = new VkRenderingAttachmentInfo();
        VkRenderingAttachmentInfo stencilInfo = new VkRenderingAttachmentInfo();

        if (desc.DepthStencilAttachment.HasValue)
        {
            DepthStencilAttachment depth = desc.DepthStencilAttachment.Value;
            VulkanTextureView? view = VulkanTables.LookUp(m_tables, depth.View);
            if (view != null)
            {
                depthInfo.imageView = view.Handle;

                // A read only attachment takes the read only layout, which is what lets the
                // same texture be sampled while it is attached.
                depthInfo.imageLayout = depth.DepthReadOnly
                    ? VkImageLayout.VK_IMAGE_LAYOUT_DEPTH_STENCIL_READ_ONLY_OPTIMAL
                    : VkImageLayout.VK_IMAGE_LAYOUT_DEPTH_STENCIL_ATTACHMENT_OPTIMAL;

                VulkanTexture? texture = VulkanTables.LookUp(m_tables, view.Texture);
                texture?.SetSubresourceLayout(view.Desc.BaseMipLevel, 1,
                    view.Desc.BaseArrayLayer, 1, depthInfo.imageLayout);

                depthInfo.loadOp = VulkanConversions.ToVkLoadOp(depth.DepthLoadOp);
                depthInfo.storeOp = VulkanConversions.ToVkStoreOp(depth.DepthStoreOp);
                depthInfo.clearValue.depthStencil = new VkClearDepthStencilValue
                {
                    depth = depth.DepthClearValue,
                    stencil = depth.StencilClearValue,
                };
                renderingInfo.pDepthAttachment = &depthInfo;

                // The stencil aspect is a SEPARATE attachment pointing at the same view,
                // with its own load and store ops, which is how a pass clears one and keeps
                // the other.
                if (TextureFormats.HasStencil(view.Format))
                {
                    stencilInfo = depthInfo;
                    stencilInfo.loadOp =
                        VulkanConversions.ToVkLoadOp(depth.StencilLoadOp);
                    stencilInfo.storeOp =
                        VulkanConversions.ToVkStoreOp(depth.StencilStoreOp);
                    renderingInfo.pStencilAttachment = &stencilInfo;
                }
            }
        }

        // Vulkan must be told at BEGIN time that the body comes from secondaries; it cannot
        // be discovered when the bundles are executed.
        if (desc.Contents == RenderPassContents.SecondaryCommandBuffers)
        {
            renderingInfo.flags |=
                VkRenderingFlags.VK_RENDERING_CONTENTS_SECONDARY_COMMAND_BUFFERS_BIT;
        }

        VulkanNative.vkCmdBeginRendering(m_commandBuffer, &renderingInfo);
        m_renderPass.Begin(m_commandBuffer);
        return m_renderPass;
    }

    /// A compute pass is not a Vulkan object, so this only resets what is bound.
    public IComputePassEncoder BeginComputePass(string? label = null)
    {
        m_counters?.ComputePass();
        m_computePass.Begin(m_commandBuffer);
        return m_computePass;
    }

    /// Bundles are POOL scoped, so this needs no open encoder and delegates.
    public IRenderBundleEncoder? CreateRenderBundleEncoder(RenderBundleDesc desc) =>
        m_pool.CreateRenderBundleEncoder(desc);

    /// Every barrier's stages and accesses go through here, because a state maps to them
    /// without knowing which family will execute them and this encoder does know.
    private StageAccess ForQueue(StageAccess stageAccess) =>
        VulkanBarrierHelper.MaskForQueue(stageAccess, m_pool.QueueType);

    /// Submits every barrier in the group as ONE dependency, which is what makes a group
    /// cheaper than the same barriers issued separately.
    public void Barrier(BarrierGroup group)
    {
        int memoryCount = group.MemoryBarriers.Length;
        int bufferCount = group.BufferBarriers.Length;
        int textureCount = group.TextureBarriers.Length;

        VkMemoryBarrier2* memoryBarriers =
            stackalloc VkMemoryBarrier2[(memoryCount == 0) ? 1 : memoryCount];
        VkBufferMemoryBarrier2* bufferBarriers =
            stackalloc VkBufferMemoryBarrier2[(bufferCount == 0) ? 1 : bufferCount];
        VkImageMemoryBarrier2* imageBarriers =
            stackalloc VkImageMemoryBarrier2[(textureCount == 0) ? 1 : textureCount];

        for (int i = 0; i < memoryCount; i++)
        {
            MemoryBarrier barrier = group.MemoryBarriers[i];
            StageAccess src = ForQueue(VulkanBarrierHelper.GetStageAccess(barrier.OldState));
            StageAccess dst = ForQueue(VulkanBarrierHelper.GetStageAccess(barrier.NewState));
            memoryBarriers[i] = new VkMemoryBarrier2();
            memoryBarriers[i].srcStageMask = (ulong)src.StageMask;
            memoryBarriers[i].srcAccessMask = (ulong)src.AccessMask;
            memoryBarriers[i].dstStageMask = (ulong)dst.StageMask;
            memoryBarriers[i].dstAccessMask = (ulong)dst.AccessMask;
        }

        for (int i = 0; i < bufferCount; i++)
        {
            BufferBarrier barrier = group.BufferBarriers[i];
            StageAccess src = ForQueue(VulkanBarrierHelper.GetStageAccess(barrier.OldState));
            StageAccess dst = ForQueue(VulkanBarrierHelper.GetStageAccess(barrier.NewState));
            bufferBarriers[i] = new VkBufferMemoryBarrier2();
            bufferBarriers[i].srcStageMask = (ulong)src.StageMask;
            bufferBarriers[i].srcAccessMask = (ulong)src.AccessMask;
            bufferBarriers[i].dstStageMask = (ulong)dst.StageMask;
            bufferBarriers[i].dstAccessMask = (ulong)dst.AccessMask;

            // Not a queue transfer, which is a separate concern the RHI does not express.
            bufferBarriers[i].srcQueueFamilyIndex = VulkanNative.VK_QUEUE_FAMILY_IGNORED;
            bufferBarriers[i].dstQueueFamilyIndex = VulkanNative.VK_QUEUE_FAMILY_IGNORED;

            VulkanBuffer? buffer = VulkanTables.LookUp(m_tables, barrier.Buffer);
            if (buffer != null)
            {
                bufferBarriers[i].buffer = buffer.Handle;
            }

            bufferBarriers[i].offset = barrier.Offset;
            bufferBarriers[i].size = (barrier.Size == ulong.MaxValue)
                ? VulkanNative.VK_WHOLE_SIZE
                : barrier.Size;
        }

        for (int i = 0; i < textureCount; i++)
        {
            TextureBarrier barrier = group.TextureBarriers[i];
            StageAccess src = ForQueue(VulkanBarrierHelper.GetStageAccess(barrier.OldState));
            StageAccess dst = ForQueue(VulkanBarrierHelper.GetStageAccess(barrier.NewState));
            VulkanTexture? texture = VulkanTables.LookUp(m_tables, barrier.Texture);
            TextureFormat format = (texture != null)
                ? texture.Desc.Format
                : TextureFormat.Undefined;
            VkImageLayout newLayout =
                VulkanBarrierHelper.GetImageLayout(barrier.NewState, format);

            // The old layout comes from TRACKING rather than from the caller's stated old
            // state. The caller may not know what a previous pass left the image in, and a
            // mismatched old layout is undefined behaviour.
            VkImageLayout oldLayout;
            if (texture != null)
            {
                bool wholeResource = (barrier.MipLevelCount == uint.MaxValue)
                    && (barrier.ArrayLayerCount == uint.MaxValue);
                oldLayout = wholeResource
                    ? texture.CurrentLayout
                    : texture.GetSubresourceLayout(barrier.BaseMipLevel,
                        barrier.BaseArrayLayer);
                texture.SetSubresourceLayout(barrier.BaseMipLevel, barrier.MipLevelCount,
                    barrier.BaseArrayLayer, barrier.ArrayLayerCount, newLayout);
            }
            else
            {
                oldLayout = VulkanBarrierHelper.GetImageLayout(barrier.OldState, format);
            }

            imageBarriers[i] = new VkImageMemoryBarrier2();

            // Undefined discards the contents, not the earlier work on the image: a transient
            // reused every frame is still being written by the previous frame in flight, and a
            // swapchain image is still read by the presentation engine until the acquire
            // semaphore's wait. The transition (itself a write) waits for all of it, or it
            // races that work: on a tiled GPU, whose transition resets the image's compression
            // state, that can lose the device.
            if ((oldLayout == VkImageLayout.VK_IMAGE_LAYOUT_UNDEFINED)
                || (barrier.OldState == ResourceState.Undefined))
            {
                imageBarriers[i].srcStageMask =
                    (ulong)VkPipelineStageFlags2.VK_PIPELINE_STAGE_2_ALL_COMMANDS_BIT;
                imageBarriers[i].srcAccessMask =
                    (ulong)VulkanBarrierHelper.MaskAccessForQueue(
                        VkAccessFlags2.VK_ACCESS_2_MEMORY_WRITE_BIT, m_pool.QueueType);
            }
            else
            {
                imageBarriers[i].srcStageMask = (ulong)src.StageMask;
                imageBarriers[i].srcAccessMask = (ulong)src.AccessMask;
            }

            imageBarriers[i].dstStageMask = (ulong)dst.StageMask;
            imageBarriers[i].dstAccessMask = (ulong)dst.AccessMask;
            imageBarriers[i].oldLayout = oldLayout;
            imageBarriers[i].newLayout = newLayout;
            imageBarriers[i].srcQueueFamilyIndex = VulkanNative.VK_QUEUE_FAMILY_IGNORED;
            imageBarriers[i].dstQueueFamilyIndex = VulkanNative.VK_QUEUE_FAMILY_IGNORED;
            if (texture != null)
            {
                imageBarriers[i].image = texture.Handle;
            }

            imageBarriers[i].subresourceRange = new VkImageSubresourceRange
            {
                aspectMask = VulkanConversions.GetAspectMask(format),
                baseMipLevel = barrier.BaseMipLevel,
                levelCount = (barrier.MipLevelCount == uint.MaxValue)
                    ? VulkanNative.VK_REMAINING_MIP_LEVELS
                    : barrier.MipLevelCount,
                baseArrayLayer = barrier.BaseArrayLayer,
                layerCount = (barrier.ArrayLayerCount == uint.MaxValue)
                    ? VulkanNative.VK_REMAINING_ARRAY_LAYERS
                    : barrier.ArrayLayerCount,
            };
        }

        VkDependencyInfo dependency = new VkDependencyInfo();
        dependency.memoryBarrierCount = (uint)memoryCount;
        dependency.pMemoryBarriers = (memoryCount > 0) ? memoryBarriers : null;
        dependency.bufferMemoryBarrierCount = (uint)bufferCount;
        dependency.pBufferMemoryBarriers = (bufferCount > 0) ? bufferBarriers : null;
        dependency.imageMemoryBarrierCount = (uint)textureCount;
        dependency.pImageMemoryBarriers = (textureCount > 0) ? imageBarriers : null;

        VulkanNative.vkCmdPipelineBarrier2(m_commandBuffer, &dependency);
    }

    public void CopyBufferToBuffer(BufferHandle src, ulong srcOffset, BufferHandle dst,
        ulong dstOffset, ulong size)
    {
        VulkanBuffer? source = VulkanTables.LookUp(m_tables, src);
        VulkanBuffer? destination = VulkanTables.LookUp(m_tables, dst);
        if ((source == null) || (destination == null))
        {
            return;
        }

        VkBufferCopy region = new VkBufferCopy
        {
            srcOffset = srcOffset,
            dstOffset = dstOffset,
            size = size,
        };
        VulkanNative.vkCmdCopyBuffer(m_commandBuffer, source.Handle, destination.Handle, 1,
            &region);
    }

    public void CopyBufferToTexture(BufferHandle src, TextureHandle dst,
        BufferTextureCopyRegion region)
    {
        VulkanBuffer? source = VulkanTables.LookUp(m_tables, src);
        VulkanTexture? destination = VulkanTables.LookUp(m_tables, dst);
        if ((source == null) || (destination == null))
        {
            return;
        }

        VkBufferImageCopy copy = MakeBufferImageCopy(destination, region);
        VulkanNative.vkCmdCopyBufferToImage(m_commandBuffer, source.Handle,
            destination.Handle, VkImageLayout.VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL, 1, &copy);
    }

    public void CopyTextureToBuffer(TextureHandle src, BufferHandle dst,
        BufferTextureCopyRegion region)
    {
        VulkanTexture? source = VulkanTables.LookUp(m_tables, src);
        VulkanBuffer? destination = VulkanTables.LookUp(m_tables, dst);
        if ((source == null) || (destination == null))
        {
            return;
        }

        VkBufferImageCopy copy = MakeBufferImageCopy(source, region);
        VulkanNative.vkCmdCopyImageToBuffer(m_commandBuffer, source.Handle,
            VkImageLayout.VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL, destination.Handle, 1, &copy);
    }

    private static VkBufferImageCopy MakeBufferImageCopy(VulkanTexture texture,
        BufferTextureCopyRegion region)
    {
        VkBufferImageCopy copy = default;
        copy.bufferOffset = region.BufferOffset;

        // In TEXELS, not bytes, so the caller's byte stride is converted. Zero means
        // tightly packed, which is the answer both when the caller gave no stride and when
        // the format is block compressed: a compressed format has no bytes per PIXEL to
        // divide by, and its data is packed per level anyway.
        uint bytesPerPixel = TextureFormats.BytesPerPixel(texture.Desc.Format);
        copy.bufferRowLength = ((bytesPerPixel > 0) && (region.BytesPerRow > 0))
            ? region.BytesPerRow / bytesPerPixel
            : 0;
        copy.bufferImageHeight = (bytesPerPixel > 0) ? region.RowsPerImage : 0;
        copy.imageSubresource = new VkImageSubresourceLayers
        {
            aspectMask = VulkanConversions.GetAspectMask(texture.Desc.Format),
            mipLevel = region.TextureMipLevel,
            baseArrayLayer = region.TextureArrayLayer,
            layerCount = 1,
        };
        copy.imageOffset = new VkOffset3D
        {
            x = (int)region.TextureOrigin.X,
            y = (int)region.TextureOrigin.Y,
            z = (int)region.TextureOrigin.Z,
        };
        copy.imageExtent = new VkExtent3D
        {
            width = region.TextureExtent.Width,
            height = region.TextureExtent.Height,
            depth = region.TextureExtent.Depth,
        };
        return copy;
    }

    public void CopyTextureToTexture(TextureHandle src, TextureHandle dst,
        TextureCopyRegion region)
    {
        VulkanTexture? source = VulkanTables.LookUp(m_tables, src);
        VulkanTexture? destination = VulkanTables.LookUp(m_tables, dst);
        if ((source == null) || (destination == null))
        {
            return;
        }

        VkImageCopy copy = default;
        copy.srcSubresource = new VkImageSubresourceLayers
        {
            aspectMask = VulkanConversions.GetAspectMask(source.Desc.Format),
            mipLevel = region.SrcMipLevel,
            baseArrayLayer = region.SrcArrayLayer,
            layerCount = 1,
        };
        copy.dstSubresource = new VkImageSubresourceLayers
        {
            aspectMask = VulkanConversions.GetAspectMask(destination.Desc.Format),
            mipLevel = region.DstMipLevel,
            baseArrayLayer = region.DstArrayLayer,
            layerCount = 1,
        };
        copy.extent = new VkExtent3D
        {
            width = region.Extent.Width,
            height = region.Extent.Height,
            depth = region.Extent.Depth,
        };

        VulkanNative.vkCmdCopyImage(m_commandBuffer, source.Handle,
            VkImageLayout.VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL, destination.Handle,
            VkImageLayout.VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL, 1, &copy);
    }

    /// A SCALED copy, so source and destination need not match in size.
    public void Blit(TextureHandle src, TextureHandle dst)
    {
        VulkanTexture? source = VulkanTables.LookUp(m_tables, src);
        VulkanTexture? destination = VulkanTables.LookUp(m_tables, dst);
        if ((source == null) || (destination == null))
        {
            return;
        }

        // The Beef indexed `srcOffsets[1]`. This binding expands a fixed length array of
        // STRUCTURES into numbered fields, so the second corner is `srcOffsets_1`; the first
        // stays zero either way.
        VkImageBlit blit = default;
        blit.srcSubresource = new VkImageSubresourceLayers
        {
            aspectMask = VulkanConversions.GetAspectMask(source.Desc.Format),
            mipLevel = 0,
            baseArrayLayer = 0,
            layerCount = 1,
        };
        blit.srcOffsets_1 = new VkOffset3D
        {
            x = (int)source.Desc.Width,
            y = (int)source.Desc.Height,
            z = (int)source.Desc.Depth,
        };
        blit.dstSubresource = new VkImageSubresourceLayers
        {
            aspectMask = VulkanConversions.GetAspectMask(destination.Desc.Format),
            mipLevel = 0,
            baseArrayLayer = 0,
            layerCount = 1,
        };
        blit.dstOffsets_1 = new VkOffset3D
        {
            x = (int)destination.Desc.Width,
            y = (int)destination.Desc.Height,
            z = (int)destination.Desc.Depth,
        };

        VulkanNative.vkCmdBlitImage(m_commandBuffer, source.Handle,
            VkImageLayout.VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL, destination.Handle,
            VkImageLayout.VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL, 1, &blit,
            VkFilter.VK_FILTER_LINEAR);
    }

    /// Builds the mip chain by blitting each level from the one above.
    ///
    /// Each level is transitioned to a transfer SOURCE once it has been written, so the
    /// next blit can read it. That is why this walks the chain rather than issuing one
    /// barrier for the whole texture.
    public void GenerateMipmaps(TextureHandle texture)
    {
        VulkanTexture? target = VulkanTables.LookUp(m_tables, texture);
        if (target == null)
        {
            return;
        }

        uint mipLevels = target.Desc.MipLevelCount;
        if (mipLevels <= 1)
        {
            return;
        }

        VkImageAspectFlags aspect =
            VulkanConversions.GetAspectMask(target.Desc.Format);
        int width = (int)target.Desc.Width;
        int height = (int)target.Desc.Height;

        // One block for every level, filled anew each time round: a stackalloc inside the loop
        // would grow the frame per level (CA2014), which a long mip chain could overrun.
        VkImageMemoryBarrier2* barriers = stackalloc VkImageMemoryBarrier2[2];

        for (uint level = 1; level < mipLevels; level++)
        {
            // The level above becomes the blit SOURCE.
            //
            // For the base level the old layout is UNDEFINED rather than the transfer
            // destination, because whatever the caller left it in is unknown: an upload
            // through the transfer batch leaves it shader readable, and naming the wrong
            // old layout is an error even though the contents are about to be read.
            // Discarding is safe here only because the base level is read, not written.
            VkImageMemoryBarrier2 toSource = new VkImageMemoryBarrier2();
            toSource.srcStageMask =
                (ulong)VkPipelineStageFlags2.VK_PIPELINE_STAGE_2_ALL_TRANSFER_BIT;
            toSource.srcAccessMask = (ulong)VkAccessFlags2.VK_ACCESS_2_TRANSFER_WRITE_BIT;
            toSource.dstStageMask =
                (ulong)VkPipelineStageFlags2.VK_PIPELINE_STAGE_2_ALL_TRANSFER_BIT;
            toSource.dstAccessMask = (ulong)VkAccessFlags2.VK_ACCESS_2_TRANSFER_READ_BIT;
            toSource.oldLayout = (level == 1)
                ? VkImageLayout.VK_IMAGE_LAYOUT_UNDEFINED
                : VkImageLayout.VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL;
            toSource.newLayout = VkImageLayout.VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL;
            toSource.srcQueueFamilyIndex = VulkanNative.VK_QUEUE_FAMILY_IGNORED;
            toSource.dstQueueFamilyIndex = VulkanNative.VK_QUEUE_FAMILY_IGNORED;
            toSource.image = target.Handle;
            toSource.subresourceRange = new VkImageSubresourceRange
            {
                aspectMask = aspect,
                baseMipLevel = level - 1,
                levelCount = 1,
                baseArrayLayer = 0,
                layerCount = target.Desc.ArrayLayerCount,
            };

            // This level becomes the blit DESTINATION. It has never been written, so
            // UNDEFINED is both true and the cheapest thing to say.
            VkImageMemoryBarrier2 toDestination = new VkImageMemoryBarrier2();
            toDestination.srcStageMask =
                (ulong)VkPipelineStageFlags2.VK_PIPELINE_STAGE_2_TOP_OF_PIPE_BIT;
            toDestination.srcAccessMask = 0;
            toDestination.dstStageMask =
                (ulong)VkPipelineStageFlags2.VK_PIPELINE_STAGE_2_ALL_TRANSFER_BIT;
            toDestination.dstAccessMask =
                (ulong)VkAccessFlags2.VK_ACCESS_2_TRANSFER_WRITE_BIT;
            toDestination.oldLayout = VkImageLayout.VK_IMAGE_LAYOUT_UNDEFINED;
            toDestination.newLayout = VkImageLayout.VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL;
            toDestination.srcQueueFamilyIndex = VulkanNative.VK_QUEUE_FAMILY_IGNORED;
            toDestination.dstQueueFamilyIndex = VulkanNative.VK_QUEUE_FAMILY_IGNORED;
            toDestination.image = target.Handle;
            toDestination.subresourceRange = new VkImageSubresourceRange
            {
                aspectMask = aspect,
                baseMipLevel = level,
                levelCount = 1,
                baseArrayLayer = 0,
                layerCount = target.Desc.ArrayLayerCount,
            };

            barriers[0] = toSource;
            barriers[1] = toDestination;

            VkDependencyInfo dependency = new VkDependencyInfo();
            dependency.imageMemoryBarrierCount = 2;
            dependency.pImageMemoryBarriers = barriers;
            VulkanNative.vkCmdPipelineBarrier2(m_commandBuffer, &dependency);

            int nextWidth = int.Max(1, width / 2);
            int nextHeight = int.Max(1, height / 2);

            VkImageBlit blit = default;
            blit.srcSubresource = new VkImageSubresourceLayers
            {
                aspectMask = aspect,
                mipLevel = level - 1,
                baseArrayLayer = 0,
                layerCount = target.Desc.ArrayLayerCount,
            };
            blit.srcOffsets_1 = new VkOffset3D { x = width, y = height, z = 1 };
            blit.dstSubresource = new VkImageSubresourceLayers
            {
                aspectMask = aspect,
                mipLevel = level,
                baseArrayLayer = 0,
                layerCount = target.Desc.ArrayLayerCount,
            };
            blit.dstOffsets_1 = new VkOffset3D { x = nextWidth, y = nextHeight, z = 1 };

            VulkanNative.vkCmdBlitImage(m_commandBuffer, target.Handle,
                VkImageLayout.VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL, target.Handle,
                VkImageLayout.VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL, 1, &blit,
                VkFilter.VK_FILTER_LINEAR);

            width = nextWidth;
            height = nextHeight;
        }

        // The last level was only ever written, so it is brought to match the rest. Leaving
        // it a destination would make the whole chain non uniform, and the caller's next
        // barrier over every level would then name the wrong old layout for exactly one.
        VkImageMemoryBarrier2 lastToSource = new VkImageMemoryBarrier2();
        lastToSource.srcStageMask =
            (ulong)VkPipelineStageFlags2.VK_PIPELINE_STAGE_2_ALL_TRANSFER_BIT;
        lastToSource.srcAccessMask = (ulong)VkAccessFlags2.VK_ACCESS_2_TRANSFER_WRITE_BIT;
        lastToSource.dstStageMask =
            (ulong)VkPipelineStageFlags2.VK_PIPELINE_STAGE_2_ALL_TRANSFER_BIT;
        lastToSource.dstAccessMask = (ulong)VkAccessFlags2.VK_ACCESS_2_TRANSFER_READ_BIT;
        lastToSource.oldLayout = VkImageLayout.VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL;
        lastToSource.newLayout = VkImageLayout.VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL;
        lastToSource.srcQueueFamilyIndex = VulkanNative.VK_QUEUE_FAMILY_IGNORED;
        lastToSource.dstQueueFamilyIndex = VulkanNative.VK_QUEUE_FAMILY_IGNORED;
        lastToSource.image = target.Handle;
        lastToSource.subresourceRange = new VkImageSubresourceRange
        {
            aspectMask = aspect,
            baseMipLevel = mipLevels - 1,
            levelCount = 1,
            baseArrayLayer = 0,
            layerCount = target.Desc.ArrayLayerCount,
        };

        VkDependencyInfo lastDependency = new VkDependencyInfo();
        lastDependency.imageMemoryBarrierCount = 1;
        lastDependency.pImageMemoryBarriers = &lastToSource;
        VulkanNative.vkCmdPipelineBarrier2(m_commandBuffer, &lastDependency);

        // EVERY level is now a transfer source, so the tracking is uniform again.
        target.CurrentLayout = VkImageLayout.VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL;
        target.SetSubresourceLayout(0, mipLevels, 0, uint.MaxValue,
            VkImageLayout.VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL);
    }

    public void ResolveTexture(TextureHandle src, TextureHandle dst)
    {
        VulkanTexture? source = VulkanTables.LookUp(m_tables, src);
        VulkanTexture? destination = VulkanTables.LookUp(m_tables, dst);
        if ((source == null) || (destination == null))
        {
            return;
        }

        VkImageResolve resolve = default;
        resolve.srcSubresource = new VkImageSubresourceLayers
        {
            aspectMask = VulkanConversions.GetAspectMask(source.Desc.Format),
            mipLevel = 0,
            baseArrayLayer = 0,
            layerCount = 1,
        };
        resolve.dstSubresource = new VkImageSubresourceLayers
        {
            aspectMask = VulkanConversions.GetAspectMask(destination.Desc.Format),
            mipLevel = 0,
            baseArrayLayer = 0,
            layerCount = 1,
        };
        resolve.extent = new VkExtent3D
        {
            width = destination.Desc.Width,
            height = destination.Desc.Height,
            depth = 1,
        };

        VulkanNative.vkCmdResolveImage(m_commandBuffer, source.Handle,
            VkImageLayout.VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL, destination.Handle,
            VkImageLayout.VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL, 1, &resolve);
    }

    /// Queries must be RESET before they are written, and only a command can do it.
    public void ResetQuerySet(QuerySetHandle querySet, uint first, uint count)
    {
        VulkanQuerySet? query = VulkanTables.LookUp(m_tables, querySet);
        if (query == null)
        {
            return;
        }

        VulkanNative.vkCmdResetQueryPool(m_commandBuffer, query.Handle, first, count);
    }

    public void WriteTimestamp(QuerySetHandle querySet, uint index)
    {
        VulkanQuerySet? query = VulkanTables.LookUp(m_tables, querySet);
        if (query == null)
        {
            return;
        }

        VulkanNative.vkCmdWriteTimestamp(m_commandBuffer,
            VkPipelineStageFlags.VK_PIPELINE_STAGE_BOTTOM_OF_PIPE_BIT, query.Handle, index);
    }

    public void BeginPipelineStatisticsQuery(QuerySetHandle querySet, uint index)
    {
        VulkanQuerySet? query = VulkanTables.LookUp(m_tables, querySet);
        if (query != null)
        {
            VulkanNative.vkCmdBeginQuery(m_commandBuffer, query.Handle, index, 0);
        }
    }

    public void EndPipelineStatisticsQuery(QuerySetHandle querySet, uint index)
    {
        VulkanQuerySet? query = VulkanTables.LookUp(m_tables, querySet);
        if (query != null)
        {
            VulkanNative.vkCmdEndQuery(m_commandBuffer, query.Handle, index);
        }
    }

    /// Copies results into a buffer, WAITING for them: without that the destination holds
    /// whatever was there when the copy ran. One result per query, as wide as its kind
    /// (IDevice.QueryResultSize): a statistics query carries all six of its counters.
    public void ResolveQuerySet(QuerySetHandle querySet, uint first, uint count,
        BufferHandle dst, ulong dstOffset)
    {
        VulkanQuerySet? query = VulkanTables.LookUp(m_tables, querySet);
        VulkanBuffer? destination = VulkanTables.LookUp(m_tables, dst);
        if ((query == null) || (destination == null))
        {
            return;
        }

        ulong stride = (query.Type == QueryType.PipelineStatistics)
            ? (ulong)VulkanQuerySet.PipelineStatisticsCounters * sizeof(ulong)
            : sizeof(ulong);
        VulkanNative.vkCmdCopyQueryPoolResults(m_commandBuffer, query.Handle, first, count,
            destination.Handle, dstOffset, stride,
            VkQueryResultFlags.VK_QUERY_RESULT_64_BIT
            | VkQueryResultFlags.VK_QUERY_RESULT_WAIT_BIT);
    }

    /// The label calls are made UNCONDITIONALLY by callers, the render graph emitting one
    /// per pass, so an unavailable extension has to degrade to NOTHING rather than to a
    /// call through an unresolved entry point. The loader only resolves these when the
    /// instance enabled the extension, and a null there is a crash on the first pass.
    public void BeginDebugLabel(string label, float r = 0, float g = 0, float b = 0,
        float a = 1)
    {
        if (!VulkanBackend.DebugUtilsEnabled)
        {
            return;
        }

        using VulkanStrings.Utf8 text = new VulkanStrings.Utf8(label);
        VkDebugUtilsLabelEXT info = new VkDebugUtilsLabelEXT();
        info.pLabelName = text.Pointer;
        info.color_0 = r;
        info.color_1 = g;
        info.color_2 = b;
        info.color_3 = a;
        VulkanNative.vkCmdBeginDebugUtilsLabelEXT(m_commandBuffer, &info);
    }

    public void EndDebugLabel()
    {
        if (!VulkanBackend.DebugUtilsEnabled)
        {
            return;
        }

        VulkanNative.vkCmdEndDebugUtilsLabelEXT(m_commandBuffer);
    }

    public void InsertDebugLabel(string label, float r = 0, float g = 0, float b = 0,
        float a = 1)
    {
        if (!VulkanBackend.DebugUtilsEnabled)
        {
            return;
        }

        using VulkanStrings.Utf8 text = new VulkanStrings.Utf8(label);
        VkDebugUtilsLabelEXT info = new VkDebugUtilsLabelEXT();
        info.pLabelName = text.Pointer;
        info.color_0 = r;
        info.color_1 = g;
        info.color_2 = b;
        info.color_3 = a;
        VulkanNative.vkCmdInsertDebugUtilsLabelEXT(m_commandBuffer, &info);
    }

    /// Ends recording. The buffer is registered with the pool so its handle is recycled on
    /// the next reset rather than leaked.
    public ICommandBuffer Finish()
    {
        if (m_finished != null)
        {
            return m_finished;
        }

        if (VulkanNative.vkEndCommandBuffer(m_commandBuffer) != VkResult.VK_SUCCESS)
        {
            // Null, as the Beef returned, and as every caller already reads (RhiTestSupport's
            // readback tests it before submitting). The RHI declares the return
            // non-nullable, so the suppression says what the contract does not.
            return null!;
        }

        m_finished = new VulkanCommandBuffer(m_commandBuffer);
        m_finished.Recording = Recording;
        Recording = 0;
        m_pool.TrackCommandBuffer(m_finished);
        return m_finished;
    }

    // ---- IRayTracingEncoderExt ----

    /// The address a build or a shader reaches this buffer by.
    ///
    /// Zero when the buffer was not created for it, which the driver rejects rather than
    /// silently reading nothing.
    private ulong GetBufferDeviceAddress(VulkanBuffer? buffer)
    {
        if (buffer == null)
        {
            return 0;
        }

        VkBufferDeviceAddressInfo info = new VkBufferDeviceAddressInfo();
        info.buffer = buffer.Handle;
        return VulkanNative.vkGetBufferDeviceAddress(m_device, &info);
    }

    private static VkGeometryFlagsKHR ToVkGeometryFlags(GeometryFlags flags)
    {
        VkGeometryFlagsKHR result = default;
        if (flags.HasFlag(GeometryFlags.Opaque))
        {
            result |= VkGeometryFlagsKHR.VK_GEOMETRY_OPAQUE_BIT_KHR;
        }

        if (flags.HasFlag(GeometryFlags.NoDuplicateAnyHitInvocation))
        {
            result |=
                VkGeometryFlagsKHR.VK_GEOMETRY_NO_DUPLICATE_ANY_HIT_INVOCATION_BIT_KHR;
        }

        return result;
    }

    public void BuildBottomLevelAccelStruct(AccelStructHandle dst, BufferHandle scratchBuffer,
        ulong scratchOffset, ReadOnlySpan<AccelStructGeometryTriangles> triangles,
        ReadOnlySpan<AccelStructGeometryAABBs> aabbs)
    {
        VulkanAccelStruct? accelStruct = VulkanTables.LookUp(m_tables, dst);
        VulkanBuffer? scratch = VulkanTables.LookUp(m_tables, scratchBuffer);
        if ((accelStruct == null) || (scratch == null))
        {
            return;
        }

        int total = triangles.Length + aabbs.Length;
        if (total == 0)
        {
            return;
        }

        VkAccelerationStructureGeometryKHR* geometries =
            stackalloc VkAccelerationStructureGeometryKHR[total];
        VkAccelerationStructureBuildRangeInfoKHR* ranges =
            stackalloc VkAccelerationStructureBuildRangeInfoKHR[total];
        int count = 0;

        foreach (AccelStructGeometryTriangles triangle in triangles)
        {
            VulkanBuffer? vertexBuffer = VulkanTables.LookUp(m_tables, triangle.VertexBuffer);

            // A geometry with no vertices is SKIPPED rather than built empty, which keeps
            // the caller from having to filter its own list.
            if (vertexBuffer == null)
            {
                continue;
            }

            VkAccelerationStructureGeometryTrianglesDataKHR data =
                new VkAccelerationStructureGeometryTrianglesDataKHR();
            data.vertexFormat = VulkanConversions.ToVkVertexFormat(triangle.VertexFormat);
            data.vertexData.deviceAddress = GetBufferDeviceAddress(vertexBuffer)
                + triangle.VertexOffset;
            data.vertexStride = triangle.VertexStride;

            // The highest INDEX, not the count, which is what bounds the driver's reads.
            data.maxVertex = triangle.VertexCount - 1;

            VulkanBuffer? indexBuffer = VulkanTables.LookUp(m_tables, triangle.IndexBuffer);
            if (indexBuffer != null)
            {
                data.indexType = VulkanConversions.ToVkIndexType(triangle.IndexFormat);
                data.indexData.deviceAddress = GetBufferDeviceAddress(indexBuffer)
                    + triangle.IndexOffset;
            }
            else
            {
                data.indexType = VkIndexType.VK_INDEX_TYPE_NONE_KHR;
            }

            VulkanBuffer? transformBuffer =
                VulkanTables.LookUp(m_tables, triangle.TransformBuffer);
            if (transformBuffer != null)
            {
                data.transformData.deviceAddress = GetBufferDeviceAddress(transformBuffer)
                    + triangle.TransformOffset;
            }

            geometries[count] = new VkAccelerationStructureGeometryKHR();
            geometries[count].geometryType = VkGeometryTypeKHR.VK_GEOMETRY_TYPE_TRIANGLES_KHR;
            geometries[count].geometry.triangles = data;
            geometries[count].flags = ToVkGeometryFlags(triangle.Flags);

            ranges[count] = new VkAccelerationStructureBuildRangeInfoKHR();

            // Indexed geometry counts its INDICES, not its vertices, since the vertex
            // buffer is then shared between triangles.
            ranges[count].primitiveCount = triangle.IndexBuffer.IsValid
                ? triangle.IndexCount / 3
                : triangle.VertexCount / 3;
            count++;
        }

        foreach (AccelStructGeometryAABBs aabb in aabbs)
        {
            VulkanBuffer? aabbBuffer = VulkanTables.LookUp(m_tables, aabb.AabbBuffer);
            if (aabbBuffer == null)
            {
                continue;
            }

            VkAccelerationStructureGeometryAabbsDataKHR data =
                new VkAccelerationStructureGeometryAabbsDataKHR();
            data.data.deviceAddress = GetBufferDeviceAddress(aabbBuffer) + aabb.Offset;
            data.stride = aabb.Stride;

            geometries[count] = new VkAccelerationStructureGeometryKHR();
            geometries[count].geometryType = VkGeometryTypeKHR.VK_GEOMETRY_TYPE_AABBS_KHR;
            geometries[count].geometry.aabbs = data;
            geometries[count].flags = ToVkGeometryFlags(aabb.Flags);

            ranges[count] = new VkAccelerationStructureBuildRangeInfoKHR();
            ranges[count].primitiveCount = aabb.Count;
            count++;
        }

        if (count == 0)
        {
            return;
        }

        VkAccelerationStructureBuildGeometryInfoKHR buildInfo =
            new VkAccelerationStructureBuildGeometryInfoKHR();
        buildInfo.type =
            VkAccelerationStructureTypeKHR.VK_ACCELERATION_STRUCTURE_TYPE_BOTTOM_LEVEL_KHR;

        // Tracing is what these are built for, so the build pays for a faster traversal.
        buildInfo.flags = VkBuildAccelerationStructureFlagsKHR
            .VK_BUILD_ACCELERATION_STRUCTURE_PREFER_FAST_TRACE_BIT_KHR;
        buildInfo.mode = VkBuildAccelerationStructureModeKHR
            .VK_BUILD_ACCELERATION_STRUCTURE_MODE_BUILD_KHR;
        buildInfo.dstAccelerationStructure = accelStruct.Handle;
        buildInfo.geometryCount = (uint)count;
        buildInfo.pGeometries = geometries;
        buildInfo.scratchData.deviceAddress =
            GetBufferDeviceAddress(scratch) + scratchOffset;

        VkAccelerationStructureBuildRangeInfoKHR* rangePointer = ranges;
        VulkanNative.vkCmdBuildAccelerationStructuresKHR(m_commandBuffer, 1, &buildInfo,
            &rangePointer);
    }

    public void BuildTopLevelAccelStruct(AccelStructHandle dst, BufferHandle scratchBuffer,
        ulong scratchOffset, BufferHandle instanceBuffer, ulong instanceOffset,
        uint instanceCount)
    {
        VulkanAccelStruct? accelStruct = VulkanTables.LookUp(m_tables, dst);
        VulkanBuffer? scratch = VulkanTables.LookUp(m_tables, scratchBuffer);
        VulkanBuffer? instances = VulkanTables.LookUp(m_tables, instanceBuffer);
        if ((accelStruct == null) || (scratch == null) || (instances == null))
        {
            return;
        }

        VkAccelerationStructureGeometryInstancesDataKHR data =
            new VkAccelerationStructureGeometryInstancesDataKHR();
        data.data.deviceAddress = GetBufferDeviceAddress(instances) + instanceOffset;

        VkAccelerationStructureGeometryKHR geometry =
            new VkAccelerationStructureGeometryKHR();
        geometry.geometryType = VkGeometryTypeKHR.VK_GEOMETRY_TYPE_INSTANCES_KHR;
        geometry.geometry.instances = data;

        VkAccelerationStructureBuildGeometryInfoKHR buildInfo =
            new VkAccelerationStructureBuildGeometryInfoKHR();
        buildInfo.type =
            VkAccelerationStructureTypeKHR.VK_ACCELERATION_STRUCTURE_TYPE_TOP_LEVEL_KHR;
        buildInfo.flags = VkBuildAccelerationStructureFlagsKHR
            .VK_BUILD_ACCELERATION_STRUCTURE_PREFER_FAST_TRACE_BIT_KHR;
        buildInfo.mode = VkBuildAccelerationStructureModeKHR
            .VK_BUILD_ACCELERATION_STRUCTURE_MODE_BUILD_KHR;
        buildInfo.dstAccelerationStructure = accelStruct.Handle;

        // A top level structure is always exactly one geometry: the instance list.
        buildInfo.geometryCount = 1;
        buildInfo.pGeometries = &geometry;
        buildInfo.scratchData.deviceAddress =
            GetBufferDeviceAddress(scratch) + scratchOffset;

        VkAccelerationStructureBuildRangeInfoKHR range =
            new VkAccelerationStructureBuildRangeInfoKHR();
        range.primitiveCount = instanceCount;

        VkAccelerationStructureBuildRangeInfoKHR* rangePointer = &range;
        VulkanNative.vkCmdBuildAccelerationStructuresKHR(m_commandBuffer, 1, &buildInfo,
            &rangePointer);
    }

    public void SetRayTracingPipeline(RayTracingPipelineHandle pipeline)
    {
        m_counters?.PipelineBinds();
        m_rayTracingPipeline = VulkanTables.LookUp(m_tables, pipeline);
        if (m_rayTracingPipeline != null)
        {
            VulkanNative.vkCmdBindPipeline(m_commandBuffer,
                VkPipelineBindPoint.VK_PIPELINE_BIND_POINT_RAY_TRACING_KHR,
                m_rayTracingPipeline.Handle);
        }
    }

    public void SetBindGroup(uint index, BindGroupHandle group,
        ReadOnlySpan<uint> dynamicOffsets = default)
    {
        m_counters?.BindGroupBinds();
        VulkanBindGroup? bindGroup = VulkanTables.LookUp(m_tables, group);
        if ((bindGroup == null) || (m_rayTracingPipeline == null))
        {
            return;
        }

        if (m_rayTracingPipeline.Layout is not VulkanPipelineLayout layout)
        {
            return;
        }

        VkDescriptorSet set = bindGroup.Handle;
        fixed (uint* offsets = dynamicOffsets)
        {
            VulkanNative.vkCmdBindDescriptorSets(m_commandBuffer,
                VkPipelineBindPoint.VK_PIPELINE_BIND_POINT_RAY_TRACING_KHR, layout.Handle,
                index, 1, &set, (uint)dynamicOffsets.Length,
                dynamicOffsets.IsEmpty ? null : offsets);
        }
    }

    public void SetPushConstants(ShaderStage stages, uint offset, uint size, void* data)
    {
        if (m_rayTracingPipeline == null)
        {
            return;
        }

        if (m_rayTracingPipeline.Layout is not VulkanPipelineLayout layout)
        {
            return;
        }

        VulkanNative.vkCmdPushConstants(m_commandBuffer, layout.Handle,
            VulkanConversions.ToVkShaderStageFlags(stages), offset, size, data);
    }

    public void TraceRays(BufferHandle raygenSBT, ulong raygenOffset, ulong raygenStride,
        BufferHandle missSBT, ulong missOffset, ulong missStride,
        BufferHandle hitSBT, ulong hitOffset, ulong hitStride,
        uint width, uint height, uint depth = 1)
    {
        m_counters?.Dispatches(); // a trace counts as a dispatch
        VulkanBuffer? raygen = VulkanTables.LookUp(m_tables, raygenSBT);

        // The raygen table is the only one a trace cannot do without.
        if (raygen == null)
        {
            return;
        }

        VkStridedDeviceAddressRegionKHR raygenRegion =
            new VkStridedDeviceAddressRegionKHR();
        raygenRegion.deviceAddress = GetBufferDeviceAddress(raygen) + raygenOffset;

        // Size equals stride: the raygen table holds exactly one record, and the spec
        // requires the two to match for it.
        raygenRegion.stride = raygenStride;
        raygenRegion.size = raygenStride;

        VkStridedDeviceAddressRegionKHR missRegion = new VkStridedDeviceAddressRegionKHR();
        VulkanBuffer? miss = VulkanTables.LookUp(m_tables, missSBT);
        if (miss != null)
        {
            missRegion.deviceAddress = GetBufferDeviceAddress(miss) + missOffset;
            missRegion.stride = missStride;
            missRegion.size = missStride;
        }

        VkStridedDeviceAddressRegionKHR hitRegion = new VkStridedDeviceAddressRegionKHR();
        VulkanBuffer? hit = VulkanTables.LookUp(m_tables, hitSBT);
        if (hit != null)
        {
            hitRegion.deviceAddress = GetBufferDeviceAddress(hit) + hitOffset;
            hitRegion.stride = hitStride;
            hitRegion.size = hitStride;
        }

        // Left empty: the RHI exposes no callable shaders, and a zeroed region is how
        // Vulkan is told there are none.
        VkStridedDeviceAddressRegionKHR callableRegion =
            new VkStridedDeviceAddressRegionKHR();

        VulkanNative.vkCmdTraceRaysKHR(m_commandBuffer, &raygenRegion, &missRegion,
            &hitRegion, &callableRegion, width, height, depth);
    }
}
