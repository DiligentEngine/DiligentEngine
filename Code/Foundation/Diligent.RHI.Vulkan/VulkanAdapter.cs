using System;
using System.Collections.Generic;
using Diligent.Core;
using Evergine.Bindings.Vulkan;

namespace Diligent.RHI.Vulkan;

/// One physical device: what it is, what it supports, and how to pick queues and memory
/// on it.
public sealed unsafe class VulkanAdapter : IAdapter
{
    private readonly VkPhysicalDevice m_physicalDevice;
    private readonly VkInstance m_instance;

    private VkPhysicalDeviceProperties m_properties;
    private VkPhysicalDeviceFeatures m_features10;
    private VkPhysicalDeviceMemoryProperties m_memoryProperties;
    private readonly VkQueueFamilyProperties[] m_queueFamilies;
    private readonly List<VulkanDevice> m_devices = [];

    private bool m_supportsDynamicRendering;
    private bool m_supportsTimelineSemaphore;
    private bool m_supportsSynchronization2;
    private bool m_supportsDescriptorIndexing;
    private bool m_supportsMeshShader;
    private bool m_supportsRayTracing;

    /// The calibrated timestamps extension to enable (KHR or EXT), null when the device cannot
    /// read its timestamps together with the clock the profiler reads.
    private string? m_calibratedTimestampsExtension;

    private bool m_supportsMemoryBudget;
    private bool m_supportsSwapchainMutableFormat;

    /// The profiler's clock as a Vulkan time domain, chosen at RUN time rather than by a
    /// compile time platform symbol: one assembly runs on both (PORT_STATUS, the host platform
    /// tag row).
    private readonly VkTimeDomainKHR m_hostTimeDomain = OperatingSystem.IsWindows()
        ? VkTimeDomainKHR.VK_TIME_DOMAIN_QUERY_PERFORMANCE_COUNTER_KHR
        : VkTimeDomainKHR.VK_TIME_DOMAIN_CLOCK_MONOTONIC_KHR;

    public VulkanAdapter(VkPhysicalDevice physicalDevice, VkInstance instance)
    {
        m_physicalDevice = physicalDevice;
        m_instance = instance;

        VkPhysicalDeviceProperties properties;
        VulkanNative.vkGetPhysicalDeviceProperties(m_physicalDevice, &properties);
        m_properties = properties;

        VkPhysicalDeviceFeatures features;
        VulkanNative.vkGetPhysicalDeviceFeatures(m_physicalDevice, &features);
        m_features10 = features;

        VkPhysicalDeviceMemoryProperties memory;
        VulkanNative.vkGetPhysicalDeviceMemoryProperties(m_physicalDevice, &memory);
        m_memoryProperties = memory;

        uint familyCount = 0;
        VulkanNative.vkGetPhysicalDeviceQueueFamilyProperties(m_physicalDevice, &familyCount,
            null);
        m_queueFamilies = new VkQueueFamilyProperties[familyCount];
        if (familyCount > 0)
        {
            fixed (VkQueueFamilyProperties* families = m_queueFamilies)
            {
                VulkanNative.vkGetPhysicalDeviceQueueFamilyProperties(m_physicalDevice,
                    &familyCount, families);
            }
        }

        QueryExtensionSupport();
    }

    public VkPhysicalDevice PhysicalDevice => m_physicalDevice;

    public VkInstance Instance => m_instance;

    public VkPhysicalDeviceProperties Properties => m_properties;

    public VkPhysicalDeviceFeatures Features10 => m_features10;

    public ReadOnlySpan<VkQueueFamilyProperties> QueueFamilies => m_queueFamilies;

    public bool SupportsDynamicRendering => m_supportsDynamicRendering;

    public bool SupportsTimelineSemaphore => m_supportsTimelineSemaphore;

    public bool SupportsSynchronization2 => m_supportsSynchronization2;

    public bool SupportsDescriptorIndexing => m_supportsDescriptorIndexing;

    public bool SupportsMeshShader => m_supportsMeshShader;

    public bool SupportsRayTracing => m_supportsRayTracing;

    public string? CalibratedTimestampsExtension => m_calibratedTimestampsExtension;

    public bool SupportsMemoryBudget => m_supportsMemoryBudget;

    /// Swapchain images viewable in another format (an sRGB swapchain's UNORM view).
    public bool SupportsSwapchainMutableFormat => m_supportsSwapchainMutableFormat;

    /// The profiler's clock as a Vulkan time domain: CLOCK_MONOTONIC on POSIX,
    /// QueryPerformanceCounter on Windows.
    public VkTimeDomainKHR HostTimeDomain => m_hostTimeDomain;

    public void GetInfo(AdapterInfo outInfo)
    {
        ArgumentNullException.ThrowIfNull(outInfo);

        // deviceName is a fixed byte array in the properties, so it is read up to its
        // terminator rather than by its full length.
        fixed (byte* name = m_properties.deviceName)
        {
            outInfo.Name = VulkanStrings.FromFixed(name);
        }

        outInfo.VendorId = m_properties.vendorID;
        outInfo.DeviceId = m_properties.deviceID;

        outInfo.Type = m_properties.deviceType switch
        {
            VkPhysicalDeviceType.VK_PHYSICAL_DEVICE_TYPE_DISCRETE_GPU =>
                AdapterType.DiscreteGpu,
            VkPhysicalDeviceType.VK_PHYSICAL_DEVICE_TYPE_INTEGRATED_GPU =>
                AdapterType.IntegratedGpu,
            VkPhysicalDeviceType.VK_PHYSICAL_DEVICE_TYPE_CPU => AdapterType.Cpu,
            _ => AdapterType.Unknown,
        };

        outInfo.SupportedFeatures = BuildFeatures();
    }

    public Result<IDevice> CreateDevice(DeviceDesc desc)
    {
        VulkanDevice device = new VulkanDevice();
        if (device.Initialize(this, desc).IsError)
        {
            device.Destroy();
            return ErrorCode.Unknown;
        }

        m_devices.Add(device);
        return device;
    }

    /// Destroys every device made from this adapter.
    ///
    /// The Beef's destructor did it, `delete` running down the owned list. A C# finalizer must
    /// not touch a device (it runs on another thread, in any order), so the backend's Destroy
    /// calls this: see the destructor row in PORT_STATUS.
    public void DestroyDevices()
    {
        foreach (VulkanDevice device in m_devices)
        {
            device.Destroy();
        }

        m_devices.Clear();
    }

    /// Forgets a device that destroyed itself, so this adapter does not destroy it twice.
    internal void Forget(VulkanDevice device) => m_devices.Remove(device);

    /// What this adapter can do, read from its properties, features and extensions.
    public DeviceFeatures BuildFeatures()
    {
        // `new`, not `default`: DeviceFeatures carries field initialisers (MaxBindGroups is 4,
        // not nought) and only the constructor runs them.
        DeviceFeatures f = new DeviceFeatures();

        f.BindlessDescriptors = m_supportsDescriptorIndexing;
        f.TimestampQueries = m_properties.limits.timestampComputeAndGraphics;

        // True unconditionally: vkCmdBeginQuery works anywhere inside a pass on Vulkan,
        // which is the shape the RHI's occlusion queries assume. WebGPU is the backend that
        // cannot honour it.
        f.OcclusionQueries = true;
        f.BorderSampling = true;
        f.MultiDrawIndirect = m_features10.multiDrawIndirect;
        f.DepthClamp = m_features10.depthClamp;
        f.FillModeWireframe = m_features10.fillModeNonSolid;
        f.TextureCompressionBC = m_features10.textureCompressionBC;
        f.TextureCompressionASTC = m_features10.textureCompressionASTC_LDR;
        f.IndependentBlend = m_features10.independentBlend;
        f.MultiViewport = m_features10.multiViewport;
        f.MeshShaders = m_supportsMeshShader;
        f.RayTracing = m_supportsRayTracing;
        f.PipelineStatisticsQueries = m_features10.pipelineStatisticsQuery;
        f.TimestampCalibration = m_calibratedTimestampsExtension != null;
        f.MemoryBudget = m_supportsMemoryBudget;

        // Mesh limits come from a second properties query, and are only asked for when the
        // extension is there: chaining the struct otherwise reads a field the driver never
        // filled in.
        if (m_supportsMeshShader)
        {
            VkPhysicalDeviceMeshShaderPropertiesEXT meshProperties =
                new VkPhysicalDeviceMeshShaderPropertiesEXT();
            VkPhysicalDeviceProperties2 properties2 = new VkPhysicalDeviceProperties2();
            properties2.pNext = &meshProperties;
            VulkanNative.vkGetPhysicalDeviceProperties2(m_physicalDevice, &properties2);

            f.MaxMeshOutputVertices = meshProperties.maxMeshOutputVertices;
            f.MaxMeshOutputPrimitives = meshProperties.maxMeshOutputPrimitives;
            f.MaxMeshWorkgroupSize = meshProperties.maxMeshWorkGroupInvocations;
            f.MaxTaskWorkgroupSize = meshProperties.maxTaskWorkGroupInvocations;
        }

        VkPhysicalDeviceLimits limits = m_properties.limits;

        f.MaxBindGroups = limits.maxBoundDescriptorSets;
        f.MaxBindingsPerGroup = limits.maxDescriptorSetUniformBuffers;
        f.MaxPushConstantSize = limits.maxPushConstantsSize;
        f.MaxTextureDimension2D = limits.maxImageDimension2D;
        f.MaxTextureArrayLayers = limits.maxImageArrayLayers;

        // The Beef indexed `maxComputeWorkGroupSize[0]`. This binding's generator expands a
        // fixed length array of STRUCTURES into numbered fields, and while these two are
        // primitives and really are `fixed` buffers, the index here is a constant either way,
        // so the numbered field is what it means and needs no pinning.
        f.MaxComputeWorkgroupSizeX = limits.maxComputeWorkGroupSize_0;
        f.MaxComputeWorkgroupSizeY = limits.maxComputeWorkGroupSize_1;
        f.MaxComputeWorkgroupSizeZ = limits.maxComputeWorkGroupSize_2;
        f.MaxComputeWorkgroupsPerDimension = limits.maxComputeWorkGroupCount_0;
        f.MaxBufferSize = limits.maxStorageBufferRange;
        f.MinUniformBufferOffsetAlignment = (uint)limits.minUniformBufferOffsetAlignment;
        f.MinStorageBufferOffsetAlignment = (uint)limits.minStorageBufferOffsetAlignment;
        f.TimestampPeriodNs = (uint)limits.timestampPeriod;

        return f;
    }

    /// The best queue family for a kind of work, or -1 when there is none.
    ///
    /// A DEDICATED family is preferred for compute and transfer: hardware that has one runs
    /// that work in parallel with graphics, and falling back to a shared family only when
    /// there is no dedicated one is what makes the difference available where it exists.
    public int FindQueueFamily(QueueType type)
    {
        int count = m_queueFamilies.Length;

        switch (type)
        {
            case QueueType.Graphics:
                for (int i = 0; i < count; i++)
                {
                    if (m_queueFamilies[i].queueFlags.HasFlag(
                        VkQueueFlags.VK_QUEUE_GRAPHICS_BIT))
                    {
                        return i;
                    }
                }

                break;

            case QueueType.Compute:
                for (int i = 0; i < count; i++)
                {
                    VkQueueFlags flags = m_queueFamilies[i].queueFlags;
                    if (flags.HasFlag(VkQueueFlags.VK_QUEUE_COMPUTE_BIT)
                        && !flags.HasFlag(VkQueueFlags.VK_QUEUE_GRAPHICS_BIT))
                    {
                        return i;
                    }
                }

                for (int i = 0; i < count; i++)
                {
                    if (m_queueFamilies[i].queueFlags.HasFlag(
                        VkQueueFlags.VK_QUEUE_COMPUTE_BIT))
                    {
                        return i;
                    }
                }

                break;

            case QueueType.Transfer:
                for (int i = 0; i < count; i++)
                {
                    VkQueueFlags flags = m_queueFamilies[i].queueFlags;
                    if (flags.HasFlag(VkQueueFlags.VK_QUEUE_TRANSFER_BIT)
                        && !flags.HasFlag(VkQueueFlags.VK_QUEUE_GRAPHICS_BIT)
                        && !flags.HasFlag(VkQueueFlags.VK_QUEUE_COMPUTE_BIT))
                    {
                        return i;
                    }
                }

                for (int i = 0; i < count; i++)
                {
                    if (m_queueFamilies[i].queueFlags.HasFlag(
                        VkQueueFlags.VK_QUEUE_TRANSFER_BIT))
                    {
                        return i;
                    }
                }

                break;

            default:
                break;
        }

        return -1;
    }

    /// A memory type satisfying both the resource's allowed types and the properties asked
    /// for, or -1 when the device has none.
    public int FindMemoryType(uint typeFilter, VkMemoryPropertyFlags properties)
    {
        // The Beef wrote `memoryTypes[i]`. This binding expands a fixed length array of
        // STRUCTURES into numbered fields, since a C# `fixed` buffer may only hold a primitive,
        // so the fork's handwritten half hands back the span over them: see
        // Dependencies/Vulkan-Net/src/InlineArrays.cs. The span aliases the field, which
        // outlives it.
        Span<VkMemoryType> types = m_memoryProperties.MemoryTypes();

        for (uint i = 0; i < m_memoryProperties.memoryTypeCount; i++)
        {
            if ((typeFilter & (1u << (int)i)) == 0)
            {
                continue;
            }

            if ((types[(int)i].propertyFlags & properties) == properties)
            {
                return (int)i;
            }
        }

        return -1;
    }

    /// The properties of one of the device's memory types (an index FindMemoryType returned).
    public VkMemoryPropertyFlags GetMemoryTypeFlags(int memoryType) =>
        m_memoryProperties.MemoryTypes()[memoryType].propertyFlags;

    /// The memory properties a location asks for.
    public static VkMemoryPropertyFlags GetMemoryFlags(MemoryLocation location) => location switch
    {
        MemoryLocation.GpuOnly => VkMemoryPropertyFlags.VK_MEMORY_PROPERTY_DEVICE_LOCAL_BIT,
        MemoryLocation.CpuToGpu => VkMemoryPropertyFlags.VK_MEMORY_PROPERTY_HOST_VISIBLE_BIT
            | VkMemoryPropertyFlags.VK_MEMORY_PROPERTY_HOST_COHERENT_BIT,

        // Cached rather than coherent: the CPU READS this, and an uncached read from
        // device memory is punishingly slow.
        MemoryLocation.GpuToCpu => VkMemoryPropertyFlags.VK_MEMORY_PROPERTY_HOST_VISIBLE_BIT
            | VkMemoryPropertyFlags.VK_MEMORY_PROPERTY_HOST_CACHED_BIT,
        MemoryLocation.Auto => VkMemoryPropertyFlags.VK_MEMORY_PROPERTY_DEVICE_LOCAL_BIT,
        _ => VkMemoryPropertyFlags.VK_MEMORY_PROPERTY_DEVICE_LOCAL_BIT,
    };

    /// Whether the device can read its own timestamps and the host clock together.
    ///
    /// Calls the entry point of the extension THIS DEVICE advertised, never KHR with an EXT
    /// fallback. The Beef resolved the name through vkGetInstanceProcAddr and said why: the
    /// loader answers for anything IT knows, so the KHR name returns a valid trampoline even on
    /// a driver that only implements the EXT form, and calling it reaches an ICD with no such
    /// entry (the loader's "ICD associated with VkPhysicalDevice does not support
    /// GetPhysicalDeviceCalibrateableTimeDomainsKHR", and the process ends).
    ///
    /// The binding here has both entry points loaded already, so the same care is taken by
    /// CHOOSING between two generated functions rather than by resolving one name:
    /// m_calibratedTimestampsExtension says which one the extension list had.
    private bool HasCalibrationDomains()
    {
        if (m_calibratedTimestampsExtension == null)
        {
            return false;
        }

        bool khr = m_calibratedTimestampsExtension == "VK_KHR_calibrated_timestamps";

        uint count = 0;
        VkResult counted = khr
            ? VulkanNative.vkGetPhysicalDeviceCalibrateableTimeDomainsKHR(m_physicalDevice,
                &count, null)
            : VulkanNative.vkGetPhysicalDeviceCalibrateableTimeDomainsEXT(m_physicalDevice,
                &count, null);
        if ((counted != VkResult.VK_SUCCESS) || (count == 0))
        {
            return false;
        }

        VkTimeDomainKHR* domains = stackalloc VkTimeDomainKHR[(int)count];
        VkResult read = khr
            ? VulkanNative.vkGetPhysicalDeviceCalibrateableTimeDomainsKHR(m_physicalDevice,
                &count, domains)
            : VulkanNative.vkGetPhysicalDeviceCalibrateableTimeDomainsEXT(m_physicalDevice,
                &count, domains);
        if (read != VkResult.VK_SUCCESS)
        {
            return false;
        }

        bool device = false;
        bool host = false;
        for (uint i = 0; i < count; i++)
        {
            device |= domains[i] == VkTimeDomainKHR.VK_TIME_DOMAIN_DEVICE_KHR;
            host |= domains[i] == m_hostTimeDomain;
        }

        return device && host;
    }

    /// What the device offers, from its extension list and its core version.
    private void QueryExtensionSupport()
    {
        uint extensionCount = 0;
        VulkanNative.vkEnumerateDeviceExtensionProperties(m_physicalDevice, null,
            &extensionCount, null);
        VkExtensionProperties[] extensions =
            new VkExtensionProperties[(extensionCount == 0) ? 1 : extensionCount];
        if (extensionCount > 0)
        {
            fixed (VkExtensionProperties* properties = extensions)
            {
                VulkanNative.vkEnumerateDeviceExtensionProperties(m_physicalDevice, null,
                    &extensionCount, properties);
            }
        }

        for (uint i = 0; i < extensionCount; i++)
        {
            string name;
            fixed (byte* text = extensions[(int)i].extensionName)
            {
                name = VulkanStrings.FromFixed(text);
            }

            switch (name)
            {
                case "VK_KHR_dynamic_rendering":
                    m_supportsDynamicRendering = true;
                    break;
                case "VK_KHR_timeline_semaphore":
                    m_supportsTimelineSemaphore = true;
                    break;
                case "VK_KHR_synchronization2":
                    m_supportsSynchronization2 = true;
                    break;
                case "VK_EXT_descriptor_indexing":
                    m_supportsDescriptorIndexing = true;
                    break;
                case "VK_EXT_mesh_shader":
                    m_supportsMeshShader = true;
                    break;
                case "VK_KHR_ray_tracing_pipeline":
                    m_supportsRayTracing = true;
                    break;
                case "VK_EXT_memory_budget":
                    m_supportsMemoryBudget = true;
                    break;
                case "VK_KHR_swapchain_mutable_format":
                    m_supportsSwapchainMutableFormat = true;
                    break;
                case "VK_KHR_calibrated_timestamps":
                    m_calibratedTimestampsExtension = "VK_KHR_calibrated_timestamps";
                    break;
                case "VK_EXT_calibrated_timestamps":
                    m_calibratedTimestampsExtension ??= "VK_EXT_calibrated_timestamps";
                    break;
                default:
                    break;
            }
        }

        // Calibration is only of use when both the device's domain and the host clock the
        // profiler reads are offered.
        if ((m_calibratedTimestampsExtension != null) && !HasCalibrationDomains())
        {
            m_calibratedTimestampsExtension = null;
        }

        // From 1.3 these are CORE, so a device that supports the version supports them
        // whether or not it still advertises the extension.
        uint major = m_properties.apiVersion >> 22;
        uint minor = (m_properties.apiVersion >> 12) & 0x3FF;

        if ((major > 1) || ((major == 1) && (minor >= 3)))
        {
            m_supportsDynamicRendering = true;
            m_supportsTimelineSemaphore = true;
            m_supportsSynchronization2 = true;
            m_supportsDescriptorIndexing = true;
        }
        else if ((major == 1) && (minor >= 2))
        {
            m_supportsTimelineSemaphore = true;
            m_supportsDescriptorIndexing = true;
        }
    }
}
