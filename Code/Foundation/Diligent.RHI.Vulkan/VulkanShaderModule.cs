using System.Buffers;
using Diligent.Core;
using Evergine.Bindings.Vulkan;

namespace Diligent.RHI.Vulkan;

/// One compiled SPIR-V module.
public sealed unsafe class VulkanShaderModule : IShaderModule
{
    private VkShaderModule m_module;
    private string m_entryPoint = string.Empty;

    public VkShaderModule Handle => m_module;

    public string? EntryPoint => m_entryPoint;

    public Result Initialize(VkDevice device, ShaderModuleDesc desc)
    {
        if (desc.Code.IsEmpty)
        {
            return ErrorCode.Unknown;
        }

        m_entryPoint = desc.EntryPoint ?? string.Empty;

        // The Beef read the bytes straight off `desc.Code.Ptr`, a span's own address, which is
        // already fixed. A `ReadOnlyMemory<byte>` is not: it may be a managed array the
        // collector can move, so it is pinned for the length of the call. Nothing outlives the
        // pin, vkCreateShaderModule copying the words it is given.
        using MemoryHandle pin = desc.Code.Pin();

        VkShaderModuleCreateInfo createInfo = new VkShaderModuleCreateInfo();
        createInfo.codeSize = (nuint)desc.Code.Length;

        // SPIR-V is a stream of 32 bit words, so the byte span is read as words. The
        // pointer must be 4 byte aligned, which a SPIR-V blob loaded from anywhere sane is.
        createInfo.pCode = (uint*)pin.Pointer;

        VkShaderModule module;
        if (VulkanNative.vkCreateShaderModule(device, &createInfo, null, &module)
            != VkResult.VK_SUCCESS)
        {
            return ErrorCode.Unknown;
        }

        m_module = module;
        return Result.Ok;
    }

    public void Cleanup(VkDevice device)
    {
        if (m_module != VkShaderModule.Null)
        {
            VulkanNative.vkDestroyShaderModule(device, m_module, null);
            m_module = VkShaderModule.Null;
        }
    }
}
