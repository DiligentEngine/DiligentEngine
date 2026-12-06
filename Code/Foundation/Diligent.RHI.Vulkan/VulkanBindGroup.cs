using System;
using Diligent.Core;
using Evergine.Bindings.Vulkan;

namespace Diligent.RHI.Vulkan;

/// A descriptor set filled from a bind group descriptor.
public sealed unsafe class VulkanBindGroup : IBindGroup
{
    /// The device's tables, BORROWED: a handle is looked up as it is recorded.
    public VulkanTables? Tables;

    /// The layout it was made against, by handle (the device's LayoutOf).
    public BindGroupLayoutHandle LayoutHandle;

    private VkDevice m_device;
    private VulkanBindGroupLayout? m_layout;
    private VkDescriptorPool m_pool;
    private VkDescriptorSet m_set;
    private BindingShifts m_shifts;

    public IBindGroupLayout Layout => m_layout!;

    public VkDescriptorSet Handle => m_set;

    public Result Initialize(VkDevice device, VulkanDescriptorPoolManager pools,
        BindGroupDesc desc, BindingShifts shifts)
    {
        ArgumentNullException.ThrowIfNull(pools);

        m_device = device;
        m_shifts = shifts;
        LayoutHandle = desc.Layout;
        m_layout = VulkanTables.LookUp(Tables, desc.Layout);
        if (m_layout == null)
        {
            return ErrorCode.Unknown;
        }

        // A bindless layout needs an update-after-bind pool and a variable count, so both
        // travel with the request rather than being decided by the pool.
        if (!pools.Allocate(m_layout.Handle, m_layout.HasBindless, m_layout.BindlessCount)
            .TryGetValue(out VkDescriptorPool pool))
        {
            return ErrorCode.Unknown;
        }

        m_pool = pool;
        m_set = pools.LastAllocatedSet;
        WriteDescriptors(desc);
        return Result.Ok;
    }

    public void Cleanup(VulkanDescriptorPoolManager pools)
    {
        ArgumentNullException.ThrowIfNull(pools);

        if ((m_set != VkDescriptorSet.Null) && (m_pool != VkDescriptorPool.Null))
        {
            pools.Free(m_pool, m_set);
            m_set = VkDescriptorSet.Null;
            m_pool = VkDescriptorPool.Null;
        }
    }

    /// Fills the set from the descriptor.
    ///
    /// The entries are POSITIONAL against the layout's non bindless slots, so the layout is
    /// walked and the bindless ones skipped: an entry lines up with the next slot that
    /// takes one, not with the slot at the same index.
    private void WriteDescriptors(BindGroupDesc desc)
    {
        ReadOnlySpan<BindGroupEntry> entries = desc.Entries.Span;
        if (entries.IsEmpty)
        {
            return;
        }

        ReadOnlySpan<BindGroupLayoutEntry> layoutEntries = m_layout!.Entries;
        int capacity = entries.Length;

        // Sized ONCE, up front. The write structures point INTO these, so anything that
        // moved them would leave the driver reading freed memory. The Beef grew a List of
        // writes; a count into a block of the same capacity is the same thing and keeps the
        // pointer the native call needs, since at most one write comes of each entry.
        VkWriteDescriptorSet* writes = stackalloc VkWriteDescriptorSet[capacity];
        VkDescriptorBufferInfo* bufferInfos = stackalloc VkDescriptorBufferInfo[capacity];
        VkDescriptorImageInfo* imageInfos = stackalloc VkDescriptorImageInfo[capacity];
        VkWriteDescriptorSetAccelerationStructureKHR* accelInfos =
            stackalloc VkWriteDescriptorSetAccelerationStructureKHR[capacity];
        VkAccelerationStructureKHR* accelHandles =
            stackalloc VkAccelerationStructureKHR[capacity];
        int writeCount = 0;
        int bufferCount = 0;
        int imageCount = 0;
        int accelCount = 0;

        int entryIndex = 0;
        for (int i = 0; i < layoutEntries.Length; i++)
        {
            BindGroupLayoutEntry layoutEntry = layoutEntries[i];

            // Bindless slots are not filled here: their contents are written later through
            // UpdateBindless, which is the point of them.
            if ((layoutEntry.Type == BindingType.BindlessTextures)
                || (layoutEntry.Type == BindingType.BindlessSamplers)
                || (layoutEntry.Type == BindingType.BindlessStorageBuffers)
                || (layoutEntry.Type == BindingType.BindlessStorageTextures))
            {
                continue;
            }

            if (entryIndex >= entries.Length)
            {
                break;
            }

            BindGroupEntry entry = entries[entryIndex];
            entryIndex++;

            VkWriteDescriptorSet write = new VkWriteDescriptorSet();
            write.dstSet = m_set;
            write.dstBinding = m_shifts.Apply(layoutEntry.Type, layoutEntry.Binding);
            write.dstArrayElement = 0;
            write.descriptorCount = 1;
            write.descriptorType = VulkanBindGroupLayout.ToVkDescriptorType(layoutEntry);

            switch (layoutEntry.Type)
            {
                case BindingType.UniformBuffer:
                case BindingType.StorageBufferReadOnly:
                case BindingType.StorageBufferReadWrite:
                {
                    VulkanBuffer? buffer = VulkanTables.LookUp(Tables, entry.Buffer);
                    if (buffer == null)
                    {
                        continue;
                    }

                    bufferInfos[bufferCount] = new VkDescriptorBufferInfo
                    {
                        buffer = buffer.Handle,
                        offset = entry.BufferOffset,

                        // Zero means the rest of the buffer, which is what binding a whole
                        // buffer asks for without having to restate its size.
                        range = (entry.BufferSize > 0)
                            ? entry.BufferSize
                            : VulkanNative.VK_WHOLE_SIZE,
                    };
                    write.pBufferInfo = &bufferInfos[bufferCount];
                    bufferCount++;
                    break;
                }

                case BindingType.SampledTexture:
                case BindingType.StorageTextureReadOnly:
                case BindingType.StorageTextureReadWrite:
                {
                    VulkanTextureView? view = VulkanTables.LookUp(Tables, entry.TextureView);
                    if (view == null)
                    {
                        continue;
                    }

                    VkImageLayout layout;
                    if (layoutEntry.Type == BindingType.SampledTexture)
                    {
                        // A sampled depth texture is read in the DEPTH_STENCIL read only
                        // layout; the shader read only layout is for colour alone.
                        VulkanTexture? texture = VulkanTables.LookUp(Tables, view.Texture);
                        layout = ((texture != null)
                            && TextureFormats.IsDepthFormat(texture.Desc.Format))
                            ? VkImageLayout.VK_IMAGE_LAYOUT_DEPTH_STENCIL_READ_ONLY_OPTIMAL
                            : VkImageLayout.VK_IMAGE_LAYOUT_SHADER_READ_ONLY_OPTIMAL;
                    }
                    else
                    {
                        // A storage image is written as well as read, and only GENERAL allows
                        // both.
                        layout = VkImageLayout.VK_IMAGE_LAYOUT_GENERAL;
                    }

                    imageInfos[imageCount] = new VkDescriptorImageInfo
                    {
                        imageView = view.Handle,
                        imageLayout = layout,
                    };
                    write.pImageInfo = &imageInfos[imageCount];
                    imageCount++;
                    break;
                }

                case BindingType.Sampler:
                case BindingType.ComparisonSampler:
                {
                    VulkanSampler? sampler = VulkanTables.LookUp(Tables, entry.Sampler);
                    if (sampler == null)
                    {
                        continue;
                    }

                    imageInfos[imageCount] = new VkDescriptorImageInfo
                    {
                        sampler = sampler.Handle,
                    };
                    write.pImageInfo = &imageInfos[imageCount];
                    imageCount++;
                    break;
                }

                case BindingType.AccelerationStructure:
                {
                    VulkanAccelStruct? accelStruct =
                        VulkanTables.LookUp(Tables, entry.AccelStruct);
                    if (accelStruct == null)
                    {
                        continue;
                    }

                    accelHandles[accelCount] = accelStruct.Handle;
                    accelInfos[accelCount] = new VkWriteDescriptorSetAccelerationStructureKHR
                    {
                        accelerationStructureCount = 1,
                        pAccelerationStructures = &accelHandles[accelCount],
                    };

                    // An acceleration structure is written through the pNext chain rather than
                    // a buffer or image info, since it is neither.
                    write.pNext = &accelInfos[accelCount];
                    accelCount++;
                    break;
                }

                default:
                    continue;
            }

            writes[writeCount] = write;
            writeCount++;
        }

        if (writeCount > 0)
        {
            VulkanNative.vkUpdateDescriptorSets(m_device, (uint)writeCount, writes, 0, null);
        }
    }

    /// Rewrites individual slots of a bindless array in place.
    ///
    /// The point of a bindless group: it holds thousands of descriptors and is written as
    /// its contents change, rather than being rebuilt each time something is streamed in.
    public void UpdateBindless(ReadOnlySpan<BindlessUpdateEntry> entries)
    {
        if (entries.IsEmpty)
        {
            return;
        }

        ReadOnlySpan<BindGroupLayoutEntry> layoutEntries = m_layout!.Entries;
        int capacity = entries.Length;

        VkWriteDescriptorSet* writes = stackalloc VkWriteDescriptorSet[capacity];
        VkDescriptorBufferInfo* bufferInfos = stackalloc VkDescriptorBufferInfo[capacity];
        VkDescriptorImageInfo* imageInfos = stackalloc VkDescriptorImageInfo[capacity];
        int writeCount = 0;
        int bufferCount = 0;
        int imageCount = 0;

        for (int i = 0; i < entries.Length; i++)
        {
            BindlessUpdateEntry entry = entries[i];
            if (entry.LayoutIndex >= (uint)layoutEntries.Length)
            {
                continue;
            }

            BindGroupLayoutEntry layoutEntry = layoutEntries[(int)entry.LayoutIndex];

            VkWriteDescriptorSet write = new VkWriteDescriptorSet();
            write.dstSet = m_set;
            write.dstBinding = m_shifts.Apply(layoutEntry.Type, layoutEntry.Binding);

            // The slot WITHIN the array, which is the index a shader will use.
            write.dstArrayElement = entry.ArrayIndex;
            write.descriptorCount = 1;
            write.descriptorType = VulkanBindGroupLayout.ToVkDescriptorType(layoutEntry);

            switch (layoutEntry.Type)
            {
                case BindingType.BindlessStorageBuffers:
                {
                    VulkanBuffer? buffer = VulkanTables.LookUp(Tables, entry.Buffer);
                    if (buffer == null)
                    {
                        continue;
                    }

                    bufferInfos[bufferCount] = new VkDescriptorBufferInfo
                    {
                        buffer = buffer.Handle,
                        offset = entry.BufferOffset,
                        range = (entry.BufferSize > 0)
                            ? entry.BufferSize
                            : VulkanNative.VK_WHOLE_SIZE,
                    };
                    write.pBufferInfo = &bufferInfos[bufferCount];
                    bufferCount++;
                    break;
                }

                case BindingType.BindlessTextures:
                case BindingType.BindlessStorageTextures:
                {
                    VulkanTextureView? view = VulkanTables.LookUp(Tables, entry.TextureView);
                    if (view == null)
                    {
                        continue;
                    }

                    imageInfos[imageCount] = new VkDescriptorImageInfo
                    {
                        imageView = view.Handle,
                        imageLayout = (layoutEntry.Type == BindingType.BindlessTextures)
                            ? VkImageLayout.VK_IMAGE_LAYOUT_SHADER_READ_ONLY_OPTIMAL
                            : VkImageLayout.VK_IMAGE_LAYOUT_GENERAL,
                    };
                    write.pImageInfo = &imageInfos[imageCount];
                    imageCount++;
                    break;
                }

                case BindingType.BindlessSamplers:
                {
                    VulkanSampler? sampler = VulkanTables.LookUp(Tables, entry.Sampler);
                    if (sampler == null)
                    {
                        continue;
                    }

                    imageInfos[imageCount] = new VkDescriptorImageInfo
                    {
                        sampler = sampler.Handle,
                    };
                    write.pImageInfo = &imageInfos[imageCount];
                    imageCount++;
                    break;
                }

                default:
                    continue;
            }

            writes[writeCount] = write;
            writeCount++;
        }

        if (writeCount > 0)
        {
            VulkanNative.vkUpdateDescriptorSets(m_device, (uint)writeCount, writes, 0, null);
        }
    }
}
