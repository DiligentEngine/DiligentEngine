using System;
using System.Buffers;
using Diligent.Core;
using Evergine.Bindings.Vulkan;

namespace Diligent.RHI.Vulkan;

/// A Vulkan pipeline cache.
///
/// The blob is opaque and DRIVER SPECIFIC: it is written out after a run and fed back to
/// the next one, and a driver that does not recognise it ignores it and compiles again
/// rather than failing.
public sealed unsafe class VulkanPipelineCache : IPipelineCache
{
    private VkPipelineCache m_cache;
    private VkDevice m_device;

    public VkPipelineCache Handle => m_cache;

    public Result Initialize(VkDevice device, PipelineCacheDesc desc)
    {
        m_device = device;

        // Pinned for the call, as the shader module's code is, and for the same reason: the
        // Beef's `Ptr` was a span's fixed address and a `ReadOnlyMemory<byte>` is not. The
        // driver copies what it recognises before returning.
        using MemoryHandle pin = desc.InitialData.Pin();

        VkPipelineCacheCreateInfo createInfo = new VkPipelineCacheCreateInfo();
        if (!desc.InitialData.IsEmpty)
        {
            createInfo.initialDataSize = (nuint)desc.InitialData.Length;
            createInfo.pInitialData = pin.Pointer;
        }

        VkPipelineCache cache;
        if (VulkanNative.vkCreatePipelineCache(device, &createInfo, null, &cache)
            != VkResult.VK_SUCCESS)
        {
            return ErrorCode.Unknown;
        }

        m_cache = cache;
        return Result.Ok;
    }

    public void Cleanup(VkDevice device)
    {
        if (m_cache != VkPipelineCache.Null)
        {
            VulkanNative.vkDestroyPipelineCache(device, m_cache, null);
            m_cache = VkPipelineCache.Null;
        }
    }

    /// How many bytes GetData will write, asked first so a caller can size its buffer.
    public uint GetDataSize()
    {
        nuint size = 0;
        VulkanNative.vkGetPipelineCacheData(m_device, m_cache, &size, null);
        return (uint)size;
    }

    /// Writes the cache out. Fails when the buffer is smaller than GetDataSize reported.
    public Result GetData(Span<byte> outData)
    {
        nuint size = (nuint)outData.Length;
        if (size == 0)
        {
            return Result.Ok;
        }

        fixed (byte* data = outData)
        {
            if (VulkanNative.vkGetPipelineCacheData(m_device, m_cache, &size, data)
                != VkResult.VK_SUCCESS)
            {
                return ErrorCode.Unknown;
            }
        }

        return Result.Ok;
    }
}
