using System;
using System.Collections.Generic;
using Diligent.RHI;
using Diligent.RHI.Vulkan;
using Evergine.Bindings.Vulkan;
using Xunit;

namespace Diligent.RHI.Vulkan.Tests;

/// The RHI to Vulkan mappings. Pure; no device.
///
/// Two of these reach global state (the depth format support the device probes, and RhiLog's
/// sink), so the class runs alone rather than beside another suite that reads either.
[Collection("VulkanConversions")]
public class ConversionTests
{
    [Fact]
    public void AFailingCallIsReportedOnceAtItsSiteNotEveryTimeItRepeats()
    {
        List<string> lines = [];
        RhiLog.SetSink(lines.Add);
        try
        {
            int said = 0;
            bool reported = false;
            if (VulkanConversions.ReportVkFailure(ref reported, "vkQueueSubmit",
                VkResult.VK_ERROR_OUT_OF_DEVICE_MEMORY))
            {
                said++;
            }

            if (VulkanConversions.ReportVkFailure(ref reported, "vkQueueSubmit",
                VkResult.VK_ERROR_OUT_OF_DEVICE_MEMORY))
            {
                said++;
            }

            bool other = false;
            if (VulkanConversions.ReportVkFailure(ref other, "vkEndCommandBuffer",
                VkResult.VK_ERROR_OUT_OF_HOST_MEMORY))
            {
                said++;
            }

            Assert.True(reported);
            Assert.True(other);
            Assert.Equal(2, said); // one per site

            // What the Beef could only write to the console, the sink can read: the line names
            // the call and the result, since a VkResult number alone is not a diagnosis.
            Assert.Equal(2, lines.Count);
            Assert.Contains("vkQueueSubmit", lines[0], StringComparison.Ordinal);
            Assert.Contains("VK_ERROR_OUT_OF_DEVICE_MEMORY", lines[0], StringComparison.Ordinal);
            Assert.Contains("vkEndCommandBuffer", lines[1], StringComparison.Ordinal);
        }
        finally
        {
            RhiLog.SetSink(null);
        }
    }

    /// AMD has no X8_D24 and some drivers no D24_S8, so the device probes for them and the
    /// packed formats fall back to the 32 bit float forms rather than failing to create.
    [Fact]
    public void TheDepthFormatsFallBackToTheirFloatFormsWhereTheDriverLacksThePackedOnes()
    {
        try
        {
            VulkanConversions.SetDepthFormatSupport(true, true);
            Assert.Equal(VkFormat.VK_FORMAT_X8_D24_UNORM_PACK32,
                VulkanConversions.ToVkFormat(TextureFormat.Depth24Plus));
            Assert.Equal(VkFormat.VK_FORMAT_D24_UNORM_S8_UINT,
                VulkanConversions.ToVkFormat(TextureFormat.Depth24PlusStencil8));

            VulkanConversions.SetDepthFormatSupport(false, false);
            Assert.Equal(VkFormat.VK_FORMAT_D32_SFLOAT,
                VulkanConversions.ToVkFormat(TextureFormat.Depth24Plus));
            Assert.Equal(VkFormat.VK_FORMAT_D32_SFLOAT_S8_UINT,
                VulkanConversions.ToVkFormat(TextureFormat.Depth24PlusStencil8));

            // The two are probed separately: a driver with D24_S8 but no X8_D24 is the AMD case.
            VulkanConversions.SetDepthFormatSupport(true, false);
            Assert.Equal(VkFormat.VK_FORMAT_D32_SFLOAT,
                VulkanConversions.ToVkFormat(TextureFormat.Depth24Plus));
            Assert.Equal(VkFormat.VK_FORMAT_D24_UNORM_S8_UINT,
                VulkanConversions.ToVkFormat(TextureFormat.Depth24PlusStencil8));

            // The formats that are not packed are not affected either way.
            Assert.Equal(VkFormat.VK_FORMAT_D32_SFLOAT,
                VulkanConversions.ToVkFormat(TextureFormat.Depth32Float));
            Assert.Equal(VkFormat.VK_FORMAT_D16_UNORM,
                VulkanConversions.ToVkFormat(TextureFormat.Depth16Unorm));
        }
        finally
        {
            // What the device assumes before it has probed.
            VulkanConversions.SetDepthFormatSupport(true, true);
        }
    }

    /// The aspect mask follows what the format actually carries, which is what a barrier, a view
    /// and a copy are all built from: naming a stencil aspect on a depth only format is a
    /// validation error, and omitting one on a combined format silently leaves half the image
    /// untransitioned.
    [Fact]
    public void TheAspectMaskFollowsWhatTheFormatCarries()
    {
        Assert.Equal(VkImageAspectFlags.VK_IMAGE_ASPECT_COLOR_BIT,
            VulkanConversions.GetAspectMask(TextureFormat.RGBA8Unorm));
        Assert.Equal(VkImageAspectFlags.VK_IMAGE_ASPECT_DEPTH_BIT,
            VulkanConversions.GetAspectMask(TextureFormat.Depth32Float));
        Assert.Equal(VkImageAspectFlags.VK_IMAGE_ASPECT_STENCIL_BIT,
            VulkanConversions.GetAspectMask(TextureFormat.Stencil8));
        Assert.Equal(
            VkImageAspectFlags.VK_IMAGE_ASPECT_DEPTH_BIT
                | VkImageAspectFlags.VK_IMAGE_ASPECT_STENCIL_BIT,
            VulkanConversions.GetAspectMask(TextureFormat.Depth24PlusStencil8));
    }

    /// A read only storage buffer and a read write one are the same Vulkan usage, and the three
    /// ray tracing usages each bring the device address bit with them, without which the build
    /// cannot find the data.
    [Fact]
    public void BufferUsageCarriesTheDeviceAddressBitWhereVulkanNeedsIt()
    {
        Assert.Equal(VkBufferUsageFlags.VK_BUFFER_USAGE_STORAGE_BUFFER_BIT,
            VulkanConversions.ToVkBufferUsage(BufferUsage.StorageRead));
        Assert.Equal(VkBufferUsageFlags.VK_BUFFER_USAGE_STORAGE_BUFFER_BIT,
            VulkanConversions.ToVkBufferUsage(BufferUsage.Storage));

        foreach (BufferUsage usage in new[]
        {
            BufferUsage.AccelStructInput,
            BufferUsage.ShaderBindingTable,
            BufferUsage.AccelStructScratch,
        })
        {
            Assert.True(VulkanConversions.ToVkBufferUsage(usage)
                .HasFlag(VkBufferUsageFlags.VK_BUFFER_USAGE_SHADER_DEVICE_ADDRESS_BIT));
        }

        // Combined, not replaced: a vertex buffer that is also a copy destination says both.
        VkBufferUsageFlags both =
            VulkanConversions.ToVkBufferUsage(BufferUsage.Vertex | BufferUsage.CopyDst);
        Assert.True(both.HasFlag(VkBufferUsageFlags.VK_BUFFER_USAGE_VERTEX_BUFFER_BIT));
        Assert.True(both.HasFlag(VkBufferUsageFlags.VK_BUFFER_USAGE_TRANSFER_DST_BIT));
        Assert.Equal(default, VulkanConversions.ToVkBufferUsage(BufferUsage.None));
    }

    /// A sample count that is not a power of two up to 64 is not a Vulkan sample count at all,
    /// and answering a bit pattern of zero would fail image creation. One is the answer.
    [Fact]
    public void ASampleCountOutsideVulkansIsOne()
    {
        Assert.Equal(VkSampleCountFlags.VK_SAMPLE_COUNT_4_BIT,
            VulkanConversions.ToVkSampleCount(4));
        Assert.Equal(VkSampleCountFlags.VK_SAMPLE_COUNT_64_BIT,
            VulkanConversions.ToVkSampleCount(64));
        Assert.Equal(VkSampleCountFlags.VK_SAMPLE_COUNT_1_BIT,
            VulkanConversions.ToVkSampleCount(0));
        Assert.Equal(VkSampleCountFlags.VK_SAMPLE_COUNT_1_BIT,
            VulkanConversions.ToVkSampleCount(3));
        Assert.Equal(VkSampleCountFlags.VK_SAMPLE_COUNT_1_BIT,
            VulkanConversions.ToVkSampleCount(128));
    }

    /// Every declared format maps to something, and only Undefined maps to UNDEFINED: a format
    /// the table forgot would create an image with no format rather than fail.
    [Fact]
    public void EveryDeclaredFormatMapsToAVulkanFormat()
    {
        foreach (TextureFormat format in Enum.GetValues<TextureFormat>())
        {
            VkFormat mapped = VulkanConversions.ToVkFormat(format);
            if (format == TextureFormat.Undefined)
            {
                Assert.Equal(VkFormat.VK_FORMAT_UNDEFINED, mapped);
            }
            else
            {
                Assert.NotEqual(VkFormat.VK_FORMAT_UNDEFINED, mapped);
            }
        }

        foreach (VertexFormat format in Enum.GetValues<VertexFormat>())
        {
            Assert.NotEqual(VkFormat.VK_FORMAT_UNDEFINED,
                VulkanConversions.ToVkVertexFormat(format));
        }

        // And a value from outside either enumeration is UNDEFINED rather than whatever the
        // arithmetic would land on.
        Assert.Equal(VkFormat.VK_FORMAT_UNDEFINED,
            VulkanConversions.ToVkFormat((TextureFormat)9999));
        Assert.Equal(VkFormat.VK_FORMAT_UNDEFINED,
            VulkanConversions.ToVkVertexFormat((VertexFormat)9999));
    }

    /// Each stage bit maps to its own Vulkan bit, and a combination keeps all of them. ShaderStage
    /// .All is every stage the engine has, so it must come back as eleven distinct bits: a stage
    /// the table forgot would make a pipeline layout that silently excludes it.
    [Fact]
    public void EveryShaderStageMapsToItsOwnVulkanBit()
    {
        VkShaderStageFlags seen = default;
        int stages = 0;
        foreach (ShaderStage stage in Enum.GetValues<ShaderStage>())
        {
            if ((stage == ShaderStage.None) || (stage == ShaderStage.All)
                || (stage == ShaderStage.AllGraphics))
            {
                continue;
            }

            VkShaderStageFlags mapped = VulkanConversions.ToVkShaderStageFlags(stage);
            Assert.NotEqual(default, mapped);
            Assert.Equal(default, seen & mapped); // nothing maps onto another stage's bit
            seen |= mapped;
            stages++;
        }

        Assert.Equal(11, stages);
        Assert.Equal(seen, VulkanConversions.ToVkShaderStageFlags(ShaderStage.All));
        Assert.Equal(default, VulkanConversions.ToVkShaderStageFlags(ShaderStage.None));
        Assert.Equal(
            VkShaderStageFlags.VK_SHADER_STAGE_VERTEX_BIT
                | VkShaderStageFlags.VK_SHADER_STAGE_FRAGMENT_BIT,
            VulkanConversions.ToVkShaderStageFlags(ShaderStage.AllGraphics));
    }

    /// The write mask is four independent bits, so a partial mask must not bring the others.
    [Fact]
    public void TheColorWriteMaskKeepsItsChannelsApart()
    {
        Assert.Equal(
            VkColorComponentFlags.VK_COLOR_COMPONENT_R_BIT
                | VkColorComponentFlags.VK_COLOR_COMPONENT_G_BIT
                | VkColorComponentFlags.VK_COLOR_COMPONENT_B_BIT
                | VkColorComponentFlags.VK_COLOR_COMPONENT_A_BIT,
            VulkanConversions.ToVkColorWriteMask(ColorWriteMask.All));
        Assert.Equal(VkColorComponentFlags.VK_COLOR_COMPONENT_A_BIT,
            VulkanConversions.ToVkColorWriteMask(ColorWriteMask.Alpha));
        Assert.Equal(default, VulkanConversions.ToVkColorWriteMask(ColorWriteMask.None));
    }

    /// The fallbacks C# forced onto the exhaustive switches, each one Raptor's own rather than a
    /// guess. They are unreachable from declared values, so this is the only thing that reads
    /// them, and a later hand picking a different answer should have to change a test to do it.
    [Fact]
    public void AValueOutsideAnEnumerationTakesRaptorsFallback()
    {
        Assert.Equal(VkImageType.VK_IMAGE_TYPE_2D,
            VulkanConversions.ToVkImageType((TextureDimension)99));
        Assert.Equal(VkImageViewType.VK_IMAGE_VIEW_TYPE_2D,
            VulkanConversions.ToVkImageViewType((TextureViewDimension)99));
        Assert.Equal(VkSamplerAddressMode.VK_SAMPLER_ADDRESS_MODE_REPEAT,
            VulkanConversions.ToVkAddressMode((AddressMode)99));
        Assert.Equal(VkBorderColor.VK_BORDER_COLOR_FLOAT_TRANSPARENT_BLACK,
            VulkanConversions.ToVkBorderColor((SamplerBorderColor)99));
        Assert.Equal(VkCompareOp.VK_COMPARE_OP_NEVER,
            VulkanConversions.ToVkCompareOp((CompareFunction)99));
        Assert.Equal(VkPrimitiveTopology.VK_PRIMITIVE_TOPOLOGY_TRIANGLE_LIST,
            VulkanConversions.ToVkTopology((PrimitiveTopology)99));
        Assert.Equal(VkCullModeFlags.VK_CULL_MODE_NONE,
            VulkanConversions.ToVkCullMode((CullMode)99));
        Assert.Equal(VkBlendFactor.VK_BLEND_FACTOR_ZERO,
            VulkanConversions.ToVkBlendFactor((BlendFactor)99));
        Assert.Equal(VkBlendOp.VK_BLEND_OP_ADD,
            VulkanConversions.ToVkBlendOp((BlendOperation)99));
        Assert.Equal(VkStencilOp.VK_STENCIL_OP_KEEP,
            VulkanConversions.ToVkStencilOp((StencilOperation)99));

        // Not the Load the enumeration starts with: an attachment whose load op is not
        // understood is cleared rather than read, so nothing undefined is sampled from it.
        Assert.Equal(VkAttachmentLoadOp.VK_ATTACHMENT_LOAD_OP_CLEAR,
            VulkanConversions.ToVkLoadOp((LoadOp)99));

        // FIFO, the one present mode Vulkan always has.
        Assert.Equal(VkPresentModeKHR.VK_PRESENT_MODE_FIFO_KHR,
            VulkanConversions.ToVkPresentMode((PresentMode)99));

        // The two way mappings have no third case to fall to, and answer their else branch.
        Assert.Equal(VkFilter.VK_FILTER_LINEAR, VulkanConversions.ToVkFilter((FilterMode)99));
        Assert.Equal(VkSamplerMipmapMode.VK_SAMPLER_MIPMAP_MODE_LINEAR,
            VulkanConversions.ToVkMipmapMode((MipmapFilterMode)99));
        Assert.Equal(VkFrontFace.VK_FRONT_FACE_CLOCKWISE,
            VulkanConversions.ToVkFrontFace((FrontFace)99));
        Assert.Equal(VkPolygonMode.VK_POLYGON_MODE_LINE,
            VulkanConversions.ToVkPolygonMode((FillMode)99));
        Assert.Equal(VkAttachmentStoreOp.VK_ATTACHMENT_STORE_OP_DONT_CARE,
            VulkanConversions.ToVkStoreOp((StoreOp)99));
        Assert.Equal(VkIndexType.VK_INDEX_TYPE_UINT32,
            VulkanConversions.ToVkIndexType((IndexFormat)99));
    }
}
