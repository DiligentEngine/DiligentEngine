using System;
using Diligent.Core;
using Evergine.Bindings.Vulkan;

namespace Diligent.RHI.Vulkan;

/// A descriptor set layout.
public sealed unsafe class VulkanBindGroupLayout : IBindGroupLayout
{
    /// Vulkan's own VK_DESCRIPTOR_TYPE_MAX_ENUM, which the generator does not emit: the
    /// registry declares the MAX_ENUM sentinels and upstream's emitter skips them. Named here
    /// because ToVkDescriptorType needs a value meaning "no descriptor type at all".
    public const VkDescriptorType NoDescriptorType = (VkDescriptorType)0x7FFFFFFF;

    /// What an unbounded bindless array is sized at.
    ///
    /// A concrete ceiling, because Vulkan needs a number even for a "runtime sized" array;
    /// the partially bound flag is what makes the unused ones cost nothing.
    public const uint BindlessCapacity = 1024 * 16;

    private VkDescriptorSetLayout m_layout;
    private BindGroupLayoutEntry[] m_entries = [];
    private bool m_hasBindless;
    private uint m_bindlessCount;

    public VkDescriptorSetLayout Handle => m_layout;

    public bool HasBindless => m_hasBindless;

    public uint BindlessCount => m_bindlessCount;

    public ReadOnlySpan<BindGroupLayoutEntry> Entries => m_entries;

    /// What descriptor type a layout entry becomes.
    ///
    /// A dynamic offset changes the TYPE, not a flag: Vulkan has separate descriptor types
    /// for the dynamic forms, and binding a plain one where the pipeline expects a dynamic
    /// one is invalid.
    public static VkDescriptorType ToVkDescriptorType(BindGroupLayoutEntry entry) => entry.Type
        switch
    {
        BindingType.UniformBuffer => entry.HasDynamicOffset
            ? VkDescriptorType.VK_DESCRIPTOR_TYPE_UNIFORM_BUFFER_DYNAMIC
            : VkDescriptorType.VK_DESCRIPTOR_TYPE_UNIFORM_BUFFER,
        BindingType.StorageBufferReadOnly or BindingType.StorageBufferReadWrite =>
            entry.HasDynamicOffset
                ? VkDescriptorType.VK_DESCRIPTOR_TYPE_STORAGE_BUFFER_DYNAMIC
                : VkDescriptorType.VK_DESCRIPTOR_TYPE_STORAGE_BUFFER,
        BindingType.SampledTexture or BindingType.BindlessTextures =>
            VkDescriptorType.VK_DESCRIPTOR_TYPE_SAMPLED_IMAGE,
        BindingType.StorageTextureReadOnly or BindingType.StorageTextureReadWrite
            or BindingType.BindlessStorageTextures =>
            VkDescriptorType.VK_DESCRIPTOR_TYPE_STORAGE_IMAGE,
        BindingType.Sampler or BindingType.ComparisonSampler or BindingType.BindlessSamplers =>
            VkDescriptorType.VK_DESCRIPTOR_TYPE_SAMPLER,
        BindingType.BindlessStorageBuffers =>
            VkDescriptorType.VK_DESCRIPTOR_TYPE_STORAGE_BUFFER,
        BindingType.AccelerationStructure =>
            VkDescriptorType.VK_DESCRIPTOR_TYPE_ACCELERATION_STRUCTURE_KHR,

        // Beef's switch was exhaustive. A binding type from outside the enumeration has no
        // descriptor type at all, and answering with the zero one (SAMPLER) would bind a
        // sampler where a shader reads a buffer, so it is refused: the layout's caller sees
        // the create fail rather than a validation error later.
        _ => NoDescriptorType,
    };

    public Result Initialize(VkDevice device, BindGroupLayoutDesc desc, BindingShifts shifts)
    {
        ReadOnlySpan<BindGroupLayoutEntry> entries = desc.Entries.Span;
        m_entries = entries.ToArray();

        int count = entries.Length;
        VkDescriptorSetLayoutBinding* bindings =
            stackalloc VkDescriptorSetLayoutBinding[(count == 0) ? 1 : count];
        VkDescriptorBindingFlags* bindingFlags =
            stackalloc VkDescriptorBindingFlags[(count == 0) ? 1 : count];

        for (int i = 0; i < count; i++)
        {
            BindGroupLayoutEntry entry = entries[i];

            bindings[i] = default;

            // The SHIFTED binding, so it matches where DXC put the resource when it
            // compiled the shader.
            bindings[i].binding = shifts.Apply(entry.Type, entry.Binding);
            bindings[i].descriptorType = ToVkDescriptorType(entry);
            bindings[i].descriptorCount = entry.Count;
            bindings[i].stageFlags = VulkanConversions.ToVkShaderStageFlags(entry.Visibility);
            bindingFlags[i] = default;

            if (bindings[i].descriptorType == NoDescriptorType)
            {
                return ErrorCode.InvalidArgument;
            }

            // A count of all ones means UNBOUNDED, which is how a bindless array is asked
            // for. It becomes a large fixed capacity that is partially bound, updatable
            // after binding, and variable sized at allocation.
            if (entry.Count == uint.MaxValue)
            {
                bindings[i].descriptorCount = BindlessCapacity;
                m_hasBindless = true;
                m_bindlessCount = BindlessCapacity;
                bindingFlags[i] =
                    VkDescriptorBindingFlags.VK_DESCRIPTOR_BINDING_PARTIALLY_BOUND_BIT
                    | VkDescriptorBindingFlags
                        .VK_DESCRIPTOR_BINDING_UPDATE_AFTER_BIND_BIT
                    | VkDescriptorBindingFlags
                        .VK_DESCRIPTOR_BINDING_VARIABLE_DESCRIPTOR_COUNT_BIT;
            }
        }

        VkDescriptorSetLayoutBindingFlagsCreateInfo flagsInfo =
            new VkDescriptorSetLayoutBindingFlagsCreateInfo();
        flagsInfo.bindingCount = (uint)count;
        flagsInfo.pBindingFlags = bindingFlags;

        VkDescriptorSetLayoutCreateInfo createInfo = new VkDescriptorSetLayoutCreateInfo();
        createInfo.bindingCount = (uint)count;
        createInfo.pBindings = bindings;

        // The flags chain is attached ONLY for a bindless layout: an update after bind pool
        // costs more, and asking for it where nothing needs it is waste.
        if (m_hasBindless)
        {
            createInfo.flags |= VkDescriptorSetLayoutCreateFlags
                .VK_DESCRIPTOR_SET_LAYOUT_CREATE_UPDATE_AFTER_BIND_POOL_BIT;
            createInfo.pNext = &flagsInfo;
        }

        VkDescriptorSetLayout layout;
        if (VulkanNative.vkCreateDescriptorSetLayout(device, &createInfo, null, &layout)
            != VkResult.VK_SUCCESS)
        {
            return ErrorCode.Unknown;
        }

        m_layout = layout;
        return Result.Ok;
    }

    public void Cleanup(VkDevice device)
    {
        if (m_layout != VkDescriptorSetLayout.Null)
        {
            VulkanNative.vkDestroyDescriptorSetLayout(device, m_layout, null);
            m_layout = VkDescriptorSetLayout.Null;
        }
    }
}
