using System.Collections.Generic;
using Diligent.Core;
using Evergine.Bindings.Vulkan;

namespace Diligent.RHI.Vulkan;

/// Hands out descriptor sets, growing by whole pools.
///
/// A Vulkan pool has a FIXED capacity decided at creation, and allocating past it fails
/// rather than growing. So allocation tries every pool it already has and makes another
/// only when they are all full, which is what lets a caller allocate freely without
/// knowing how many sets it will end up needing.
public sealed unsafe class VulkanDescriptorPoolManager
{
    private readonly VkDevice m_device;

    /// Plain pools, then update-after-bind ones: each kind of set comes from pools of its own
    /// kind.
    private readonly List<VkDescriptorPool>[] m_pools = [[], []];

    private readonly uint m_maxSetsPerPool;
    private readonly bool m_accelStructEnabled;
    private VkDescriptorSet m_lastAllocatedSet;

    public VulkanDescriptorPoolManager(VkDevice device, uint maxSetsPerPool = 256,
        bool accelStructEnabled = false)
    {
        m_device = device;
        m_maxSetsPerPool = maxSetsPerPool;
        m_accelStructEnabled = accelStructEnabled;
    }

    /// The set the last successful Allocate produced. Read straight after allocating.
    public VkDescriptorSet LastAllocatedSet => m_lastAllocatedSet;

    /// How many pools of one kind exist.
    public int PoolCount(bool updateAfterBind) => m_pools[updateAfterBind ? 1 : 0].Count;

    public Result<VkDescriptorPool> Allocate(VkDescriptorSetLayout layout,
        bool updateAfterBind = false, uint variableCount = 0)
    {
        uint count = variableCount;
        VkDescriptorSetVariableDescriptorCountAllocateInfo variableInfo =
            new VkDescriptorSetVariableDescriptorCountAllocateInfo();
        if (variableCount > 0)
        {
            variableInfo.descriptorSetCount = 1;
            variableInfo.pDescriptorCounts = &count;
        }

        // Every existing pool of the same kind first: an update-after-bind layout must come
        // from an update-after-bind pool, and a plain set has no place in one (their sizes are
        // 64x). A failure here is "this pool is full", not an error: it is the ordinary way to
        // discover the capacity has run out.
        List<VkDescriptorPool> pools = m_pools[updateAfterBind ? 1 : 0];
        foreach (VkDescriptorPool pool in pools)
        {
            if (TryAllocateFrom(pool, layout, variableCount, &variableInfo)
                .TryGetValue(out VkDescriptorSet set))
            {
                m_lastAllocatedSet = set;
                return pool;
            }
        }

        if (CreatePool(updateAfterBind).IsError)
        {
            return ErrorCode.Unknown;
        }

        VkDescriptorPool fresh = pools[^1];
        if (TryAllocateFrom(fresh, layout, variableCount, &variableInfo)
            .TryGetValue(out VkDescriptorSet fromFresh))
        {
            m_lastAllocatedSet = fromFresh;
            return fresh;
        }

        return ErrorCode.Unknown;
    }

    private Result<VkDescriptorSet> TryAllocateFrom(VkDescriptorPool pool,
        VkDescriptorSetLayout layout, uint variableCount,
        VkDescriptorSetVariableDescriptorCountAllocateInfo* variableInfo)
    {
        VkDescriptorSetLayout setLayout = layout;
        VkDescriptorSet set = VkDescriptorSet.Null;

        VkDescriptorSetAllocateInfo allocateInfo = new VkDescriptorSetAllocateInfo();
        allocateInfo.descriptorPool = pool;
        allocateInfo.descriptorSetCount = 1;
        allocateInfo.pSetLayouts = &setLayout;
        if (variableCount > 0)
        {
            allocateInfo.pNext = variableInfo;
        }

        if (VulkanNative.vkAllocateDescriptorSets(m_device, &allocateInfo, &set)
            != VkResult.VK_SUCCESS)
        {
            return ErrorCode.Unknown;
        }

        return set;
    }

    public void Free(VkDescriptorPool pool, VkDescriptorSet set)
    {
        VkDescriptorSet target = set;
        VulkanNative.vkFreeDescriptorSets(m_device, pool, 1, &target);
    }

    public void Destroy()
    {
        foreach (List<VkDescriptorPool> pools in m_pools)
        {
            foreach (VkDescriptorPool pool in pools)
            {
                VulkanNative.vkDestroyDescriptorPool(m_device, pool, null);
            }

            pools.Clear();
        }
    }

    /// A pool sized by a rough profile of what a frame binds, rather than by counting.
    ///
    /// The multiples are guesses at the shape of real usage: several sampled images per
    /// set, a couple of uniform buffers, one of most other things. A bindless pool
    /// multiplies the image and buffer kinds heavily, because one bindless set holds
    /// thousands of descriptors rather than a handful.
    private Result CreatePool(bool updateAfterBind)
    {
        uint multiplier = updateAfterBind ? 64u : 1u;

        VkDescriptorPoolSize* sizes = stackalloc VkDescriptorPoolSize[12];
        sizes[0] = new VkDescriptorPoolSize
        {
            type = VkDescriptorType.VK_DESCRIPTOR_TYPE_SAMPLER,
            descriptorCount = m_maxSetsPerPool * multiplier,
        };
        sizes[1] = new VkDescriptorPoolSize
        {
            type = VkDescriptorType.VK_DESCRIPTOR_TYPE_SAMPLED_IMAGE,
            descriptorCount = m_maxSetsPerPool * 4 * multiplier,
        };
        sizes[2] = new VkDescriptorPoolSize
        {
            type = VkDescriptorType.VK_DESCRIPTOR_TYPE_STORAGE_IMAGE,
            descriptorCount = m_maxSetsPerPool * multiplier,
        };
        sizes[3] = new VkDescriptorPoolSize
        {
            type = VkDescriptorType.VK_DESCRIPTOR_TYPE_UNIFORM_BUFFER,
            descriptorCount = m_maxSetsPerPool * 2,
        };
        sizes[4] = new VkDescriptorPoolSize
        {
            type = VkDescriptorType.VK_DESCRIPTOR_TYPE_STORAGE_BUFFER,
            descriptorCount = m_maxSetsPerPool * 2 * multiplier,
        };
        sizes[5] = new VkDescriptorPoolSize
        {
            type = VkDescriptorType.VK_DESCRIPTOR_TYPE_UNIFORM_BUFFER_DYNAMIC,
            descriptorCount = m_maxSetsPerPool,
        };
        sizes[6] = new VkDescriptorPoolSize
        {
            type = VkDescriptorType.VK_DESCRIPTOR_TYPE_STORAGE_BUFFER_DYNAMIC,
            descriptorCount = m_maxSetsPerPool,
        };
        sizes[7] = new VkDescriptorPoolSize
        {
            type = VkDescriptorType.VK_DESCRIPTOR_TYPE_COMBINED_IMAGE_SAMPLER,
            descriptorCount = m_maxSetsPerPool * 4 * multiplier,
        };
        sizes[8] = new VkDescriptorPoolSize
        {
            type = VkDescriptorType.VK_DESCRIPTOR_TYPE_INPUT_ATTACHMENT,
            descriptorCount = m_maxSetsPerPool,
        };
        sizes[9] = new VkDescriptorPoolSize
        {
            type = VkDescriptorType.VK_DESCRIPTOR_TYPE_UNIFORM_TEXEL_BUFFER,
            descriptorCount = m_maxSetsPerPool,
        };
        sizes[10] = new VkDescriptorPoolSize
        {
            type = VkDescriptorType.VK_DESCRIPTOR_TYPE_STORAGE_TEXEL_BUFFER,
            descriptorCount = m_maxSetsPerPool,
        };
        sizes[11] = new VkDescriptorPoolSize
        {
            type = VkDescriptorType.VK_DESCRIPTOR_TYPE_ACCELERATION_STRUCTURE_KHR,
            descriptorCount = m_maxSetsPerPool,
        };

        // The acceleration structure entry is dropped unless ray tracing is on: naming a
        // descriptor type the device has no extension for fails pool creation.
        int sizeCount = m_accelStructEnabled ? 12 : 11;

        VkDescriptorPoolCreateInfo createInfo = new VkDescriptorPoolCreateInfo();

        // Sets are freed individually rather than only by resetting the pool, because a
        // bind group is destroyed on its own schedule.
        createInfo.flags =
            VkDescriptorPoolCreateFlags.VK_DESCRIPTOR_POOL_CREATE_FREE_DESCRIPTOR_SET_BIT;
        if (updateAfterBind)
        {
            createInfo.flags |= VkDescriptorPoolCreateFlags
                .VK_DESCRIPTOR_POOL_CREATE_UPDATE_AFTER_BIND_BIT;
        }

        createInfo.maxSets = m_maxSetsPerPool;
        createInfo.poolSizeCount = (uint)sizeCount;
        createInfo.pPoolSizes = sizes;

        VkDescriptorPool pool = VkDescriptorPool.Null;
        if (VulkanNative.vkCreateDescriptorPool(m_device, &createInfo, null, &pool)
            != VkResult.VK_SUCCESS)
        {
            return ErrorCode.Unknown;
        }

        m_pools[updateAfterBind ? 1 : 0].Add(pool);
        return Result.Ok;
    }
}
