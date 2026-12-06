using System;
using System.Collections.Generic;
using System.Diagnostics;
using Diligent.Core;
using Evergine.Bindings.Vulkan;

namespace Diligent.RHI.Vulkan;

/// The logical device: queues, enabled features, and everything created from it.
public sealed unsafe class VulkanDevice : IDevice, IDisposable
{
    private VulkanAdapter? m_adapter;
    private VkDevice m_device;
    private DeviceFeatures m_features = new DeviceFeatures();

    private readonly List<VulkanQueue> m_graphicsQueues = [];
    private readonly List<VulkanQueue> m_computeQueues = [];
    private readonly List<VulkanQueue> m_transferQueues = [];

    private readonly BindingShifts m_bindingShifts = BindingShifts.Standard;
    private VulkanDescriptorPoolManager? m_poolManager;

    private bool m_bindlessEnabled;
    private bool m_meshEnabled;
    private bool m_rayTracingEnabled;

    /// VK_KHR_swapchain_mutable_format is enabled: a swap chain may honour an alternate view
    /// format.
    private bool m_swapchainMutableFormat;

    private bool m_destroyed;
    private bool m_lost;

    /// Whether the device can read its timestamp beside the host clock, and which spelling of
    /// the extension it enabled.
    ///
    /// The Beef resolved vkGetCalibratedTimestampsKHR through vkGetDeviceProcAddr and fell
    /// back to the EXT name, keeping whichever came back non null. This binding has both
    /// entry points resolved already, so the choice is made from the extension the ADAPTER
    /// advertised, which is also what was enabled on the device: the same decision, taken from
    /// the extension list rather than from a null pointer.
    private bool m_hasCalibration;
    private bool m_calibrationKhr;

    /// What its encoders recorded and its resources hold (IDevice.Counters).
    private readonly DeviceCounterBlock m_counters = new DeviceCounterBlock();

    /// When a destroyed resource may go: its queues report their submissions and their pools
    /// their recordings.
    private readonly SubmissionTracker m_tracker = new SubmissionTracker();

    /// Its buffers, textures, views and samplers by handle. Encoders, bind groups and transfer
    /// batches look a handle up here as they record; a stale handle answers null.
    private readonly VulkanTables m_tables;

    private uint m_shaderGroupHandleSize;
    private uint m_shaderGroupHandleAlignment;
    private uint m_shaderGroupBaseAlignment;

    /// The counts its encoders, queues and resources bump.
    public DeviceCounterBlock CounterBlock => m_counters;

    public SubmissionTracker Tracker => m_tracker;

    public VulkanTables Tables => m_tables;

    public VulkanDevice() =>
        m_tables = new VulkanTables(m_tracker, FreeBuffer, FreeTexture, FreeTextureView,
            FreeSampler, FreeOther);

    private void FreeTexture(object held)
    {
        VulkanTexture texture = (VulkanTexture)held;
        m_counters.TextureFreed(texture.AllocationSize,
            DeviceCounterBlock.CountsAsRenderTarget(texture.Desc));
        texture.Cleanup(m_device);
    }

    private void FreeTextureView(object held) => ((VulkanTextureView)held).Cleanup(m_device);

    /// Every kind past the first four, known by its type.
    private void FreeOther(object held)
    {
        switch (held)
        {
            case VulkanShaderModule x:
                x.Cleanup(m_device);
                break;
            case VulkanBindGroupLayout x:
                x.Cleanup(m_device);
                break;
            case VulkanBindGroup x:
                if (m_poolManager != null)
                {
                    x.Cleanup(m_poolManager);
                }

                break;
            case VulkanPipelineLayout x:
                x.Cleanup(m_device);
                break;
            case VulkanPipelineCache x:
                x.Cleanup(m_device);
                break;
            case VulkanRenderPipeline x:
                x.Cleanup(m_device);
                break;
            case VulkanComputePipeline x:
                x.Cleanup(m_device);
                break;
            case VulkanMeshPipeline x:
                x.Cleanup(m_device);
                break;
            case VulkanQuerySet x:
                x.Cleanup(m_device);
                break;
            case VulkanAccelStruct x:
                x.Cleanup(m_device);
                break;
            case VulkanRayTracingPipeline x:
                x.Cleanup(m_device);
                break;
            default:
                break;
        }
    }

    private void FreeSampler(object held) => ((VulkanSampler)held).Cleanup(m_device);

    private void FreeBuffer(object held)
    {
        VulkanBuffer buffer = (VulkanBuffer)held;
        m_counters.BufferFreed(buffer.AllocationSize);
        buffer.Cleanup(m_device);
    }

    /// Frees the retired resources no recording and no queue can still use. After each submit,
    /// each destroy and each idle.
    public void CollectRetired()
    {
        SubmissionTracker.QueueValues completed = default;
        for (int queue = 0; queue < SubmissionTracker.MaxQueues; queue++)
        {
            // A slot no queue took holds nothing back.
            completed[queue] = ulong.MaxValue;
        }

        Read(m_graphicsQueues);
        Read(m_computeQueues);
        Read(m_transferQueues);
        m_tracker.Collect(completed);

        void Read(List<VulkanQueue> queues)
        {
            foreach (VulkanQueue queue in queues)
            {
                if (queue.Timeline.IsValid)
                {
                    completed[queue.Timeline.Slot] = queue.Completed;
                }
            }
        }
    }

    public VkDevice Handle => m_device;

    public VulkanAdapter Adapter => m_adapter!;

    public BindingShifts Shifts => m_bindingShifts;

    public bool BindlessEnabled => m_bindlessEnabled;

    public bool MeshShadersEnabled => m_meshEnabled;

    public bool RayTracingEnabled => m_rayTracingEnabled;

    public Result Initialize(VulkanAdapter adapter, DeviceDesc desc)
    {
        ArgumentNullException.ThrowIfNull(adapter);

        m_adapter = adapter;
        m_features = adapter.BuildFeatures();

        // A feature is enabled only where it was BOTH asked for and is available, so a
        // descriptor asking for everything on a device that has little still creates.
        m_bindlessEnabled = desc.RequiredFeatures.BindlessDescriptors
            && adapter.SupportsDescriptorIndexing;
        m_meshEnabled = desc.RequiredFeatures.MeshShaders && adapter.SupportsMeshShader;
        m_rayTracingEnabled = desc.RequiredFeatures.RayTracing && adapter.SupportsRayTracing;

        int graphicsFamily = adapter.FindQueueFamily(QueueType.Graphics);
        int computeFamily = adapter.FindQueueFamily(QueueType.Compute);
        int transferFamily = adapter.FindQueueFamily(QueueType.Transfer);
        if (graphicsFamily < 0)
        {
            return ErrorCode.Unknown;
        }

        // One create info per FAMILY, not per requested queue: two kinds that resolve to
        // the same family must be asked for together, and Vulkan rejects a duplicate family.
        List<(uint Family, uint Count)> families = [];
        AddFamily(adapter, families, graphicsFamily, desc.GraphicsQueueCount);
        AddFamily(adapter, families, computeFamily, desc.ComputeQueueCount);
        AddFamily(adapter, families, transferFamily, desc.TransferQueueCount);

        VkDeviceQueueCreateInfo[] queueInfos = new VkDeviceQueueCreateInfo[families.Count];

        // One block for every family's priorities, so each `pQueuePriorities` points into
        // storage that is pinned for the whole create call. The Beef's `scope` arrays were
        // already at fixed addresses.
        int totalQueues = 0;
        foreach ((uint Family, uint Count) request in families)
        {
            totalQueues += (int)request.Count;
        }

        float* priorities = stackalloc float[(totalQueues == 0) ? 1 : totalQueues];
        for (int i = 0; i < totalQueues; i++)
        {
            priorities[i] = 1.0f;
        }

        int priorityAt = 0;
        for (int i = 0; i < families.Count; i++)
        {
            VkDeviceQueueCreateInfo info = new VkDeviceQueueCreateInfo();
            info.queueFamilyIndex = families[i].Family;
            info.queueCount = families[i].Count;
            info.pQueuePriorities = priorities + priorityAt;
            priorityAt += (int)families[i].Count;
            queueInfos[i] = info;
        }

        using VulkanStrings.Utf8List extensions = new VulkanStrings.Utf8List();
        extensions.Add(VulkanNative.VK_KHR_SWAPCHAIN_EXTENSION_NAME);
        if (m_meshEnabled)
        {
            extensions.Add("VK_EXT_mesh_shader");
        }

        if (m_rayTracingEnabled)
        {
            extensions.Add("VK_KHR_ray_tracing_pipeline");
            extensions.Add("VK_KHR_acceleration_structure");
            extensions.Add("VK_KHR_deferred_host_operations");
            extensions.Add("VK_KHR_ray_query");
        }

        if (adapter.CalibratedTimestampsExtension != null)
        {
            extensions.Add(adapter.CalibratedTimestampsExtension);
        }

        if (adapter.SupportsMemoryBudget)
        {
            extensions.Add("VK_EXT_memory_budget");
        }

        // Swapchain images viewable in their sRGB or UNORM twin (VG's encoded blend space),
        // when the device has it; a swap chain falls back to its own format otherwise.
        m_swapchainMutableFormat = adapter.SupportsSwapchainMutableFormat;
        if (m_swapchainMutableFormat)
        {
            extensions.Add("VK_KHR_swapchain_mutable_format");
        }

        // The feature chain, built from the tail backwards. Dynamic rendering and
        // synchronization2 are what the encoders are written against, so they are required
        // rather than optional.
        VkPhysicalDeviceVulkan13Features features13 = new VkPhysicalDeviceVulkan13Features();
        features13.dynamicRendering = true;
        features13.synchronization2 = true;
        features13.shaderDemoteToHelperInvocation = true;

        VkPhysicalDeviceVulkan12Features features12 = new VkPhysicalDeviceVulkan12Features();
        features12.pNext = &features13;
        features12.timelineSemaphore = true;

        if (m_bindlessEnabled)
        {
            features12.descriptorIndexing = true;
            features12.descriptorBindingPartiallyBound = true;
            features12.descriptorBindingVariableDescriptorCount = true;
            features12.descriptorBindingSampledImageUpdateAfterBind = true;
            features12.descriptorBindingStorageBufferUpdateAfterBind = true;
            features12.runtimeDescriptorArray = true;
            features12.shaderSampledImageArrayNonUniformIndexing = true;
            features12.shaderStorageBufferArrayNonUniformIndexing = true;
        }

        if (m_rayTracingEnabled)
        {
            features12.bufferDeviceAddress = true;
        }

        void* chainTail = &features12;

        VkPhysicalDeviceMeshShaderFeaturesEXT meshFeatures =
            new VkPhysicalDeviceMeshShaderFeaturesEXT();
        if (m_meshEnabled)
        {
            meshFeatures.taskShader = true;
            meshFeatures.meshShader = true;
            meshFeatures.pNext = chainTail;
            chainTail = &meshFeatures;
        }

        VkPhysicalDeviceRayTracingPipelineFeaturesKHR rayTracingFeatures =
            new VkPhysicalDeviceRayTracingPipelineFeaturesKHR();
        VkPhysicalDeviceAccelerationStructureFeaturesKHR accelStructFeatures =
            new VkPhysicalDeviceAccelerationStructureFeaturesKHR();
        VkPhysicalDeviceRayQueryFeaturesKHR rayQueryFeatures =
            new VkPhysicalDeviceRayQueryFeaturesKHR();
        if (m_rayTracingEnabled)
        {
            rayTracingFeatures.rayTracingPipeline = true;
            accelStructFeatures.accelerationStructure = true;
            rayQueryFeatures.rayQuery = true;

            rayTracingFeatures.pNext = chainTail;
            chainTail = &rayTracingFeatures;
            accelStructFeatures.pNext = chainTail;
            chainTail = &accelStructFeatures;
            rayQueryFeatures.pNext = chainTail;
            chainTail = &rayQueryFeatures;
        }

        VkPhysicalDeviceFeatures2 features2 = new VkPhysicalDeviceFeatures2();
        features2.pNext = chainTail;
        features2.features = adapter.Features10;

        VkDevice device;
        fixed (VkDeviceQueueCreateInfo* queueInfoPtr = queueInfos)
        {
            VkDeviceCreateInfo createInfo = new VkDeviceCreateInfo();
            createInfo.pNext = &features2;
            createInfo.queueCreateInfoCount = (uint)queueInfos.Length;
            createInfo.pQueueCreateInfos = queueInfoPtr;
            createInfo.enabledExtensionCount = (uint)extensions.Count;
            createInfo.ppEnabledExtensionNames = extensions.Pointers();

            if (VulkanNative.vkCreateDevice(adapter.PhysicalDevice, &createInfo, null,
                &device) != VkResult.VK_SUCCESS)
            {
                return ErrorCode.Unknown;
            }
        }

        m_device = device;

        // The KHR and EXT calibration entry points share a signature, and the adapter already
        // said which of the two this device advertises.
        if (m_features.TimestampCalibration)
        {
            m_calibrationKhr =
                adapter.CalibratedTimestampsExtension == "VK_KHR_calibrated_timestamps";
            m_hasCalibration = adapter.CalibratedTimestampsExtension != null;
            m_features.TimestampCalibration = m_hasCalibration;
        }

        RetrieveQueues(adapter, desc, graphicsFamily, computeFamily, transferFamily);

        // Acceleration structure descriptors are only namable in a pool when the extension
        // is on, so the manager is told whether ray tracing was enabled.
        m_poolManager = new VulkanDescriptorPoolManager(m_device, 256, m_rayTracingEnabled);

        ProbeDepthFormats(adapter);

        if (m_rayTracingEnabled)
        {
            VkPhysicalDeviceRayTracingPipelinePropertiesKHR properties =
                new VkPhysicalDeviceRayTracingPipelinePropertiesKHR();
            VkPhysicalDeviceProperties2 properties2 = new VkPhysicalDeviceProperties2();
            properties2.pNext = &properties;
            VulkanNative.vkGetPhysicalDeviceProperties2(adapter.PhysicalDevice, &properties2);

            m_shaderGroupHandleSize = properties.shaderGroupHandleSize;
            m_shaderGroupHandleAlignment = properties.shaderGroupHandleAlignment;
            m_shaderGroupBaseAlignment = properties.shaderGroupBaseAlignment;
        }

        return Result.Ok;
    }

    /// Merges a request into the family list, clamped to what the family actually offers.
    private static void AddFamily(VulkanAdapter adapter, List<(uint Family, uint Count)> families,
        int family, uint requested)
    {
        if ((family < 0) || (requested == 0))
        {
            return;
        }

        uint available = adapter.QueueFamilies[family].queueCount;
        for (int i = 0; i < families.Count; i++)
        {
            if (families[i].Family == (uint)family)
            {
                families[i] = (families[i].Family,
                    uint.Min(families[i].Count + requested, available));
                return;
            }
        }

        families.Add(((uint)family, uint.Min(requested, available)));
    }

    /// Takes the queues back out of the device.
    ///
    /// The OFFSETS matter: where two kinds share a family, the second kind's queues start
    /// after the first kind's, or both would hand out the same queue.
    private void RetrieveQueues(VulkanAdapter adapter, DeviceDesc desc, int graphicsFamily,
        int computeFamily, int transferFamily)
    {
        float timestampPeriod = adapter.Properties.limits.timestampPeriod;

        uint graphicsCount = uint.Min(desc.GraphicsQueueCount,
            adapter.QueueFamilies[graphicsFamily].queueCount);
        Retrieve(graphicsFamily, graphicsCount, QueueType.Graphics, 0, m_graphicsQueues);

        if (computeFamily >= 0)
        {
            uint offset = (computeFamily == graphicsFamily) ? graphicsCount : 0;
            uint available = adapter.QueueFamilies[computeFamily].queueCount - offset;
            Retrieve(computeFamily, uint.Min(desc.ComputeQueueCount, available),
                QueueType.Compute, offset, m_computeQueues);
        }

        if (transferFamily >= 0)
        {
            uint offset = 0;
            if (transferFamily == graphicsFamily)
            {
                offset = graphicsCount + (uint)m_computeQueues.Count;
            }
            else if (transferFamily == computeFamily)
            {
                offset = (uint)m_computeQueues.Count;
            }

            uint available = adapter.QueueFamilies[transferFamily].queueCount - offset;
            Retrieve(transferFamily, uint.Min(desc.TransferQueueCount, available),
                QueueType.Transfer, offset, m_transferQueues);
        }

        void Retrieve(int family, uint count, QueueType type, uint offset,
            List<VulkanQueue> into)
        {
            if ((family < 0) || (count == 0))
            {
                return;
            }

            for (uint i = 0; i < count; i++)
            {
                VkQueue queue = VkQueue.Null;
                VulkanNative.vkGetDeviceQueue(m_device, (uint)family, offset + i, &queue);
                into.Add(new VulkanQueue(queue, type, (uint)family, timestampPeriod, this));
            }
        }
    }

    /// Asks whether the packed 24 bit depth formats are actually usable as attachments.
    ///
    /// D24_S8 is optional and absent on AMD's driver, and X8_D24 is absent on more. The
    /// conversion table falls back to the 32 bit float forms where they are missing, so a
    /// depth buffer is created rather than refused.
    private static void ProbeDepthFormats(VulkanAdapter adapter)
    {
        VkFormatProperties properties = default;

        VulkanNative.vkGetPhysicalDeviceFormatProperties(adapter.PhysicalDevice,
            VkFormat.VK_FORMAT_D24_UNORM_S8_UINT, &properties);
        bool depth24Stencil8 = properties.optimalTilingFeatures.HasFlag(
            VkFormatFeatureFlags.VK_FORMAT_FEATURE_DEPTH_STENCIL_ATTACHMENT_BIT);

        VulkanNative.vkGetPhysicalDeviceFormatProperties(adapter.PhysicalDevice,
            VkFormat.VK_FORMAT_X8_D24_UNORM_PACK32, &properties);
        bool depth24 = properties.optimalTilingFeatures.HasFlag(
            VkFormatFeatureFlags.VK_FORMAT_FEATURE_DEPTH_STENCIL_ATTACHMENT_BIT);

        VulkanConversions.SetDepthFormatSupport(depth24Stencil8, depth24);
    }

    // ---- IDevice ----

    public DeviceType Type => DeviceType.Vulkan;

    public DeviceFeatures Features => m_features;

    public ShaderFormat PreferredShaderFormat => ShaderFormat.SpirV;

    /// False: Vulkan flips clip space Y with a negative height viewport, so a screen space
    /// pass needs no further negation.
    public bool NeedsClipSpaceYFlip => false;

    public DeviceCounters Counters() => m_counters.Snapshot();

    /// The device local heaps' budget and this process's use of them (VK_EXT_memory_budget).
    public bool MemoryBudget(out ulong budgetBytes, out ulong usedBytes)
    {
        budgetBytes = 0;
        usedBytes = 0;
        if (!m_features.MemoryBudget)
        {
            return false;
        }

        VkPhysicalDeviceMemoryBudgetPropertiesEXT budget =
            new VkPhysicalDeviceMemoryBudgetPropertiesEXT();
        VkPhysicalDeviceMemoryProperties2 properties =
            new VkPhysicalDeviceMemoryProperties2();
        properties.pNext = &budget;
        VulkanNative.vkGetPhysicalDeviceMemoryProperties2(m_adapter!.PhysicalDevice,
            &properties);

        Span<VkMemoryHeap> heaps = properties.memoryProperties.MemoryHeaps();
        for (uint i = 0; i < properties.memoryProperties.memoryHeapCount; i++)
        {
            if ((heaps[(int)i].flags
                & VkMemoryHeapFlags.VK_MEMORY_HEAP_DEVICE_LOCAL_BIT) != 0)
            {
                budgetBytes += budget.heapBudget[(int)i];
                usedBytes += budget.heapUsage[(int)i];
            }
        }

        return true;
    }

    /// A statistics query carries the RHI's six counters (VulkanQuerySet), in bit order: input
    /// vertices, input primitives, vertex invocations, clipping primitives, fragment
    /// invocations, compute invocations.
    public uint QueryResultSize(QueryType type)
    {
        if (type == QueryType.PipelineStatistics)
        {
            return m_features.PipelineStatisticsQueries
                ? VulkanQuerySet.PipelineStatisticsCounters * sizeof(ulong)
                : 0;
        }

        return sizeof(ulong);
    }

    /// The Beef took a `void*` and read six ulongs off it. A span carries the length, so a
    /// result shorter than the six counters answers zeros rather than reading past it.
    public PipelineStatistics DecodePipelineStatistics(ReadOnlySpan<byte> result)
    {
        PipelineStatistics statistics = default;
        if (!m_features.PipelineStatisticsQueries
            || (result.Length < (int)(VulkanQuerySet.PipelineStatisticsCounters
                * sizeof(ulong))))
        {
            return statistics;
        }

        fixed (byte* bytes = result)
        {
            ulong* counters = (ulong*)bytes;
            statistics.InputVertices = counters[0];
            statistics.InputPrimitives = counters[1];
            statistics.VertexInvocations = counters[2];
            statistics.ClippingPrimitives = counters[3];
            statistics.FragmentInvocations = counters[4];
            statistics.ComputeInvocations = counters[5];
        }

        return statistics;
    }

    /// Reads the device's timestamp and the host clock together (IQueue.CalibrateTimestamps):
    /// CLOCK_MONOTONIC nanoseconds or QueryPerformanceCounter counts, turned into the
    /// profiler's microseconds.
    public bool CalibrateTimestamps(out ulong gpuTimestamp, out long cpuMicroseconds)
    {
        gpuTimestamp = 0;
        cpuMicroseconds = 0;
        if (!m_hasCalibration)
        {
            return false;
        }

        VkCalibratedTimestampInfoKHR* infos = stackalloc VkCalibratedTimestampInfoKHR[2]
        {
            new VkCalibratedTimestampInfoKHR(),
            new VkCalibratedTimestampInfoKHR(),
        };
        infos[0].timeDomain = VkTimeDomainKHR.VK_TIME_DOMAIN_DEVICE_KHR;
        infos[1].timeDomain = m_adapter!.HostTimeDomain;
        ulong* values = stackalloc ulong[2] { 0, 0 };
        ulong deviation = 0;

        VkResult read = m_calibrationKhr
            ? VulkanNative.vkGetCalibratedTimestampsKHR(m_device, 2, infos, values,
                &deviation)
            : VulkanNative.vkGetCalibratedTimestampsEXT(m_device, 2, infos, values,
                &deviation);
        if (read != VkResult.VK_SUCCESS)
        {
            return false;
        }

        gpuTimestamp = values[0];

        if (OperatingSystem.IsWindows())
        {
            // The Beef imported QueryPerformanceFrequency from kernel32. Stopwatch.Frequency
            // IS that counter's frequency on Windows, so the import goes and the arithmetic
            // stays: split so a large count does not overflow before the divide.
            long frequency = Stopwatch.Frequency;
            if (frequency <= 0)
            {
                return false;
            }

            ulong perSecond = (ulong)frequency;
            cpuMicroseconds = (long)(((values[1] / perSecond) * 1000000)
                + ((values[1] % perSecond) * 1000000 / perSecond));
        }
        else
        {
            cpuMicroseconds = (long)(values[1] / 1000);
        }

        return true;
    }

    public uint ShaderGroupHandleSize => m_shaderGroupHandleSize;

    public uint ShaderGroupHandleAlignment => m_shaderGroupHandleAlignment;

    public uint ShaderGroupBaseAlignment => m_shaderGroupBaseAlignment;

    public IQueue GetQueue(QueueType type, uint index = 0)
    {
        List<VulkanQueue> list = (type == QueueType.Graphics)
            ? m_graphicsQueues
            : ((type == QueueType.Compute) ? m_computeQueues : m_transferQueues);

        if (index < (uint)list.Count)
        {
            return list[(int)index];
        }

        // A device asked for no dedicated compute or transfer queue still has to answer:
        // the work runs on graphics.
        return (m_graphicsQueues.Count == 0) ? null! : m_graphicsQueues[0];
    }

    public uint GetQueueCount(QueueType type) => type switch
    {
        QueueType.Graphics => (uint)m_graphicsQueues.Count,
        QueueType.Compute => (uint)m_computeQueues.Count,
        QueueType.Transfer => (uint)m_transferQueues.Count,
        _ => 0,
    };

    public FormatSupport GetFormatSupport(TextureFormat format)
    {
        VkFormatProperties properties = default;
        VulkanNative.vkGetPhysicalDeviceFormatProperties(m_adapter!.PhysicalDevice,
            VulkanConversions.ToVkFormat(format), &properties);

        FormatSupport support = FormatSupport.Unsupported;
        VkFormatFeatureFlags optimal = properties.optimalTilingFeatures;
        VkFormatFeatureFlags buffer = properties.bufferFeatures;

        if (optimal.HasFlag(VkFormatFeatureFlags.VK_FORMAT_FEATURE_SAMPLED_IMAGE_BIT))
        {
            support |= FormatSupport.Texture;
        }

        if (optimal.HasFlag(VkFormatFeatureFlags.VK_FORMAT_FEATURE_STORAGE_IMAGE_BIT))
        {
            support |= FormatSupport.StorageTexture;
        }

        if (optimal.HasFlag(VkFormatFeatureFlags.VK_FORMAT_FEATURE_COLOR_ATTACHMENT_BIT))
        {
            support |= FormatSupport.ColorAttachment;
        }

        if (optimal.HasFlag(
            VkFormatFeatureFlags.VK_FORMAT_FEATURE_COLOR_ATTACHMENT_BLEND_BIT))
        {
            support |= FormatSupport.BlendableColor;
        }

        if (optimal.HasFlag(
            VkFormatFeatureFlags.VK_FORMAT_FEATURE_DEPTH_STENCIL_ATTACHMENT_BIT))
        {
            support |= FormatSupport.DepthStencil;
        }

        if (optimal.HasFlag(
            VkFormatFeatureFlags.VK_FORMAT_FEATURE_SAMPLED_IMAGE_FILTER_LINEAR_BIT))
        {
            support |= FormatSupport.LinearFilter;
        }

        if (buffer.HasFlag(VkFormatFeatureFlags.VK_FORMAT_FEATURE_UNIFORM_TEXEL_BUFFER_BIT))
        {
            support |= FormatSupport.Buffer;
        }

        if (buffer.HasFlag(VkFormatFeatureFlags.VK_FORMAT_FEATURE_STORAGE_TEXEL_BUFFER_BIT))
        {
            support |= FormatSupport.StorageBuffer;
        }

        if (buffer.HasFlag(VkFormatFeatureFlags.VK_FORMAT_FEATURE_VERTEX_BUFFER_BIT))
        {
            support |= FormatSupport.VertexBuffer;
        }

        return support;
    }

    /// STICKY once set: a lost device cannot recover, so the caller must stop submitting
    /// and rebuild it. Latched from a submit, present or wait that reported the loss.
    public bool IsLost() => m_lost;

    public void MarkLost()
    {
        // Said once: everything after the loss fails quietly, so this line is the whole
        // report.
        if (!m_lost)
        {
            RhiLog.Error("[RHI] the Vulkan device was lost: rendering stops until a new "
                + "device is made");
        }

        m_lost = true;
    }

    public void WaitIdle()
    {
        if (m_device != VkDevice.Null)
        {
            VulkanNative.vkDeviceWaitIdle(m_device);
        }

        CollectRetired();
    }

    public void Destroy()
    {
        if (m_destroyed)
        {
            return;
        }

        m_destroyed = true;

        // Freed while the VkDevice and the descriptor pools still live: the device is idle and
        // going.
        if (m_device != VkDevice.Null)
        {
            VulkanNative.vkDeviceWaitIdle(m_device);
        }

        m_tables.FreeAll();
        m_tracker.FreeAll();

        m_poolManager?.Destroy();

        // Each queue's timeline semaphore goes while the device still lives. The Beef's
        // `delete` ran the queues' destructors here, which did the same.
        CleanupQueues(m_graphicsQueues);
        CleanupQueues(m_computeQueues);
        CleanupQueues(m_transferQueues);

        if (m_device != VkDevice.Null)
        {
            VulkanNative.vkDestroyDevice(m_device, null);
            m_device = VkDevice.Null;
        }

        m_adapter?.Forget(this);

        // The tables' handle pools hold unmanaged storage and their debugger registrations are
        // global, so they are given back here rather than waiting on a finalizer that must not
        // touch them. Destroy has already freed what was in them.
        m_tables.Dispose();

        static void CleanupQueues(List<VulkanQueue> queues)
        {
            foreach (VulkanQueue queue in queues)
            {
                queue.Cleanup();
            }

            queues.Clear();
        }
    }

    /// Destroy by another name, for a caller that reaches for `using`. The device's own
    /// teardown is Destroy (IDevice's), and calling it twice does nothing.
    public void Dispose() => Destroy();

    /// The highest MSAA count usable for BOTH colour and depth.
    ///
    /// The intersection, not the colour limit: a scene pass needs the same count on both
    /// attachments, and a device that offers 8x colour with 4x depth cannot run an 8x pass.
    ///
    /// Capped at 4x, which is the engine's ceiling and what the web guarantees.
    public uint MaxColorDepthSampleCount
    {
        get
        {
            VkSampleCountFlags both = ColorDepthSampleCounts();
            if (both.HasFlag(VkSampleCountFlags.VK_SAMPLE_COUNT_4_BIT))
            {
                return 4;
            }

            if (both.HasFlag(VkSampleCountFlags.VK_SAMPLE_COUNT_2_BIT))
            {
                return 2;
            }

            return 1;
        }
    }

    /// Whether this EXACT count works for both attachments.
    ///
    /// Asked per count rather than derived from the maximum because the valid set is not
    /// simply everything below the ceiling.
    public bool SupportsSampleCount(uint count)
    {
        if (count <= 1)
        {
            return true;
        }

        // The engine ceiling is 4x, and only powers of two are sample counts at all.
        if ((count != 2) && (count != 4))
        {
            return false;
        }

        // A count of 2 or 4 equals its VK_SAMPLE_COUNT bit, so the mask is tested directly.
        return ((uint)ColorDepthSampleCounts() & count) != 0;
    }

    private VkSampleCountFlags ColorDepthSampleCounts()
    {
        VkPhysicalDeviceLimits limits = m_adapter!.Properties.limits;
        return limits.framebufferColorSampleCounts & limits.framebufferDepthSampleCounts;
    }

    // ---- IDevice: resource creation ----

    public Result<BufferHandle> CreateBuffer(BufferDesc desc)
    {
        VulkanBuffer buffer = new VulkanBuffer();
        if (buffer.Initialize(m_device, m_adapter!, desc).IsError)
        {
            return ErrorCode.Unknown;
        }

        Handle<BufferTag> handle = m_tables.Buffers.Add(buffer, desc.Label);
        if (!handle.IsValid)
        {
            buffer.Cleanup(m_device);
            return ErrorCode.Unknown;
        }

        m_counters.BufferMade(buffer.AllocationSize);
        return handle;
    }

    // ---- IDevice: buffers ----

    public BufferDesc? Describe(BufferHandle buffer) => m_tables.Buffers.Get(buffer)?.Desc;

    public void* Map(BufferHandle buffer)
    {
        VulkanBuffer? held = m_tables.Buffers.Get(buffer);
        return (held != null) ? held.Map() : null;
    }

    public void Unmap(BufferHandle buffer) => m_tables.Buffers.Get(buffer)?.Unmap();

    /// Nothing more to do here: Unmap flushes the whole mapping where memory is not coherent.
    public void FlushRange(BufferHandle buffer, ulong offset, ulong size)
    {
    }

    public Result<TextureHandle> CreateTexture(TextureDesc desc)
    {
        VulkanTexture texture = new VulkanTexture();
        if (texture.Initialize(m_device, m_adapter!, desc).IsError)
        {
            return ErrorCode.Unknown;
        }

        Handle<TextureTag> handle = m_tables.Textures.Add(texture, desc.Label);
        if (!handle.IsValid)
        {
            texture.Cleanup(m_device);
            return ErrorCode.Unknown;
        }

        m_counters.TextureMade(texture.AllocationSize,
            DeviceCounterBlock.CountsAsRenderTarget(desc));
        return handle;
    }

    /// Refused for a texture that is not live.
    public Result<TextureViewHandle> CreateTextureView(TextureHandle texture,
        TextureViewDesc desc)
    {
        VulkanTexture? source = m_tables.Textures.Get(texture);
        if (source == null)
        {
            return ErrorCode.Unknown;
        }

        VulkanTextureView view = new VulkanTextureView();
        if (view.Initialize(m_device, source, texture, desc).IsError)
        {
            return ErrorCode.Unknown;
        }

        Handle<TextureViewTag> handle = m_tables.Views.Add(view, desc.Label);
        if (!handle.IsValid)
        {
            view.Cleanup(m_device);
            return ErrorCode.Unknown;
        }

        return handle;
    }

    public Result<SamplerHandle> CreateSampler(SamplerDesc desc)
    {
        VulkanSampler sampler = new VulkanSampler();
        if (sampler.Initialize(m_device, desc).IsError)
        {
            return ErrorCode.Unknown;
        }

        Handle<SamplerTag> handle = m_tables.Samplers.Add(sampler, desc.Label);
        if (!handle.IsValid)
        {
            sampler.Cleanup(m_device);
            return ErrorCode.Unknown;
        }

        return handle;
    }

    // ---- IDevice: shaders, bindings, pipelines and queries ----

    public string? EntryPointOf(ShaderModuleHandle module) =>
        m_tables.ShaderModules.Get(module)?.EntryPoint;

    public ReadOnlySpan<BindGroupLayoutEntry> LayoutEntries(BindGroupLayoutHandle layout)
    {
        VulkanBindGroupLayout? held = m_tables.BindGroupLayouts.Get(layout);
        return (held != null) ? held.Entries : default;
    }

    public BindGroupLayoutHandle LayoutOf(BindGroupHandle group)
    {
        VulkanBindGroup? held = m_tables.BindGroups.Get(group);
        return (held != null) ? held.LayoutHandle : BindGroupLayoutHandle.Invalid;
    }

    public void UpdateBindless(BindGroupHandle group,
        ReadOnlySpan<BindlessUpdateEntry> entries) =>
        m_tables.BindGroups.Get(group)?.UpdateBindless(entries);

    public uint PipelineCacheDataSize(PipelineCacheHandle cache)
    {
        VulkanPipelineCache? held = m_tables.PipelineCaches.Get(cache);
        return (held != null) ? held.GetDataSize() : 0;
    }

    public Result PipelineCacheData(PipelineCacheHandle cache, Span<byte> outData)
    {
        VulkanPipelineCache? held = m_tables.PipelineCaches.Get(cache);
        return (held != null) ? held.GetData(outData) : ErrorCode.Unknown;
    }

    public QuerySetDesc? Describe(QuerySetHandle querySet) =>
        m_tables.QuerySets.Get(querySet)?.Desc;

    public ulong DeviceAddress(AccelStructHandle accelStruct)
    {
        VulkanAccelStruct? held = m_tables.AccelStructs.Get(accelStruct);
        return (held != null) ? held.DeviceAddress : 0;
    }

    // ---- IDevice: textures, views and samplers ----

    public TextureDesc? Describe(TextureHandle texture) =>
        m_tables.Textures.Get(texture)?.Desc;

    public TextureViewDesc? Describe(TextureViewHandle view) =>
        m_tables.Views.Get(view)?.Desc;

    public bool IsLive(TextureViewHandle view) => m_tables.Views.Find(view) != null;

    public string GetLabel(BufferHandle buffer) => m_tables.Buffers.GetLabel(buffer);

    public string GetLabel(TextureHandle texture) => m_tables.Textures.GetLabel(texture);

    public string GetLabel(TextureViewHandle view) => m_tables.Views.GetLabel(view);

    public string GetLabel(SamplerHandle sampler) => m_tables.Samplers.GetLabel(sampler);

    public string GetLabel(ShaderModuleHandle module) =>
        m_tables.ShaderModules.GetLabel(module);

    public string GetLabel(BindGroupLayoutHandle layout) =>
        m_tables.BindGroupLayouts.GetLabel(layout);

    public string GetLabel(BindGroupHandle group) => m_tables.BindGroups.GetLabel(group);

    public string GetLabel(PipelineLayoutHandle layout) =>
        m_tables.PipelineLayouts.GetLabel(layout);

    public string GetLabel(PipelineCacheHandle cache) =>
        m_tables.PipelineCaches.GetLabel(cache);

    public string GetLabel(RenderPipelineHandle pipeline) =>
        m_tables.RenderPipelines.GetLabel(pipeline);

    public string GetLabel(ComputePipelineHandle pipeline) =>
        m_tables.ComputePipelines.GetLabel(pipeline);

    public string GetLabel(MeshPipelineHandle pipeline) =>
        m_tables.MeshPipelines.GetLabel(pipeline);

    public string GetLabel(QuerySetHandle querySet) => m_tables.QuerySets.GetLabel(querySet);

    public string GetLabel(AccelStructHandle accelStruct) =>
        m_tables.AccelStructs.GetLabel(accelStruct);

    public string GetLabel(RayTracingPipelineHandle pipeline) =>
        m_tables.RayTracingPipelines.GetLabel(pipeline);

    public TextureHandle TextureOf(TextureViewHandle view)
    {
        VulkanTextureView? held = m_tables.Views.Get(view);
        return (held != null) ? held.Texture : TextureHandle.Invalid;
    }

    public SamplerDesc? Describe(SamplerHandle sampler) =>
        m_tables.Samplers.Get(sampler)?.Desc;

    public Result<ShaderModuleHandle> CreateShaderModule(ShaderModuleDesc desc)
    {
        VulkanShaderModule module = new VulkanShaderModule();
        if (module.Initialize(m_device, desc).IsError)
        {
            return ErrorCode.Unknown;
        }

        return m_tables.ShaderModules.AddOrFree(module, desc.Label);
    }

    public Result<BindGroupLayoutHandle> CreateBindGroupLayout(BindGroupLayoutDesc desc)
    {
        VulkanBindGroupLayout layout = new VulkanBindGroupLayout();
        if (layout.Initialize(m_device, desc, m_bindingShifts).IsError)
        {
            return ErrorCode.Unknown;
        }

        return m_tables.BindGroupLayouts.AddOrFree(layout, desc.Label);
    }

    public Result<BindGroupHandle> CreateBindGroup(BindGroupDesc desc)
    {
        VulkanBindGroup group = new VulkanBindGroup();
        group.Tables = m_tables;
        if (group.Initialize(m_device, m_poolManager!, desc, m_bindingShifts).IsError)
        {
            return ErrorCode.Unknown;
        }

        return m_tables.BindGroups.AddOrFree(group, desc.Label);
    }

    public Result<PipelineLayoutHandle> CreatePipelineLayout(PipelineLayoutDesc desc)
    {
        VulkanPipelineLayout layout = new VulkanPipelineLayout();
        layout.Tables = m_tables;
        if (layout.Initialize(m_device, desc).IsError)
        {
            return ErrorCode.Unknown;
        }

        return m_tables.PipelineLayouts.AddOrFree(layout, desc.Label);
    }

    public Result<PipelineCacheHandle> CreatePipelineCache(PipelineCacheDesc desc)
    {
        VulkanPipelineCache cache = new VulkanPipelineCache();
        if (cache.Initialize(m_device, desc).IsError)
        {
            return ErrorCode.Unknown;
        }

        return m_tables.PipelineCaches.AddOrFree(cache, desc.Label);
    }

    public Result<RenderPipelineHandle> CreateRenderPipeline(RenderPipelineDesc desc)
    {
        VulkanRenderPipeline pipeline = new VulkanRenderPipeline();
        pipeline.Tables = m_tables;
        if (pipeline.Initialize(m_device, desc).IsError)
        {
            return ErrorCode.Unknown;
        }

        return m_tables.RenderPipelines.AddOrFree(pipeline, desc.Label);
    }

    public Result<ComputePipelineHandle> CreateComputePipeline(ComputePipelineDesc desc)
    {
        VulkanComputePipeline pipeline = new VulkanComputePipeline();
        pipeline.Tables = m_tables;
        if (pipeline.Initialize(m_device, desc).IsError)
        {
            return ErrorCode.Unknown;
        }

        return m_tables.ComputePipelines.AddOrFree(pipeline, desc.Label);
    }

    public Result<ICommandPool> CreateCommandPool(QueueType queueType)
    {
        VulkanCommandPool pool = new VulkanCommandPool();
        if (pool.Initialize(m_device, m_adapter!, queueType, this).IsError)
        {
            return ErrorCode.Unknown;
        }

        return pool;
    }

    public Result<IFence> CreateFence(ulong initialValue)
    {
        VulkanFence fence = new VulkanFence();
        if (fence.Initialize(m_device, initialValue).IsError)
        {
            return ErrorCode.Unknown;
        }

        return fence;
    }

    public Result<QuerySetHandle> CreateQuerySet(QuerySetDesc desc)
    {
        VulkanQuerySet querySet = new VulkanQuerySet();
        if (querySet.Initialize(m_device, desc).IsError)
        {
            return ErrorCode.Unknown;
        }

        return m_tables.QuerySets.AddOrFree(querySet, desc.Label);
    }

    public Result<ISwapChain> CreateSwapChain(ISurface surface, SwapChainDesc desc)
    {
        if (surface is not VulkanSurface vulkanSurface)
        {
            return ErrorCode.Unknown;
        }

        VulkanSwapChain swapChain = new VulkanSwapChain();
        swapChain.Tables = m_tables;
        if (swapChain.Initialize(m_device, m_adapter!.PhysicalDevice, vulkanSurface.Handle,
            desc, this, m_swapchainMutableFormat).IsError)
        {
            return ErrorCode.Unknown;
        }

        return swapChain;
    }

    /// Stale at once; freed when no recording begun before it is open and the submissions that
    /// could use it have completed.
    public void DestroyBuffer(ref BufferHandle buffer)
    {
        if (m_tables.Buffers.Retire(ref buffer))
        {
            CollectRetired();
        }
    }

    /// As DestroyBuffer: stale at once, freed when the GPU is done with it.
    public void DestroyTexture(ref TextureHandle texture)
    {
        if (m_tables.Textures.Retire(ref texture))
        {
            CollectRetired();
        }
    }

    public void DestroyTextureView(ref TextureViewHandle view)
    {
        if (m_tables.Views.Retire(ref view))
        {
            CollectRetired();
        }
    }

    public void DestroySampler(ref SamplerHandle sampler)
    {
        if (m_tables.Samplers.Retire(ref sampler))
        {
            CollectRetired();
        }
    }

    public void DestroyShaderModule(ref ShaderModuleHandle module)
    {
        if (m_tables.ShaderModules.Retire(ref module))
        {
            CollectRetired();
        }
    }

    public void DestroyBindGroupLayout(ref BindGroupLayoutHandle layout)
    {
        if (m_tables.BindGroupLayouts.Retire(ref layout))
        {
            CollectRetired();
        }
    }

    public void DestroyBindGroup(ref BindGroupHandle group)
    {
        if (m_tables.BindGroups.Retire(ref group))
        {
            CollectRetired();
        }
    }

    public void DestroyPipelineLayout(ref PipelineLayoutHandle layout)
    {
        if (m_tables.PipelineLayouts.Retire(ref layout))
        {
            CollectRetired();
        }
    }

    public void DestroyPipelineCache(ref PipelineCacheHandle cache)
    {
        if (m_tables.PipelineCaches.Retire(ref cache))
        {
            CollectRetired();
        }
    }

    public void DestroyRenderPipeline(ref RenderPipelineHandle pipeline)
    {
        if (m_tables.RenderPipelines.Retire(ref pipeline))
        {
            CollectRetired();
        }
    }

    public void DestroyComputePipeline(ref ComputePipelineHandle pipeline)
    {
        if (m_tables.ComputePipelines.Retire(ref pipeline))
        {
            CollectRetired();
        }
    }

    public void DestroyCommandPool(ref ICommandPool? pool)
    {
        if (pool is VulkanCommandPool vulkanPool)
        {
            vulkanPool.Cleanup();
        }

        pool = null;
    }

    public void DestroyFence(ref IFence? fence)
    {
        if (fence is VulkanFence resource)
        {
            resource.Cleanup(m_device);
        }

        fence = null;
    }

    public void DestroyQuerySet(ref QuerySetHandle querySet)
    {
        if (m_tables.QuerySets.Retire(ref querySet))
        {
            CollectRetired();
        }
    }

    public void DestroySwapChain(ref ISwapChain? swapChain)
    {
        if (swapChain is VulkanSwapChain vulkanChain)
        {
            vulkanChain.Cleanup();
        }

        swapChain = null;
    }

    public void DestroySurface(ref ISurface? surface)
    {
    }

    // ---- extensions ----
    //
    // These OVERRIDE the interface defaults, which refuse. Leaving the defaults in place
    // would make an unported path and an unsupported device look identical, and the whole
    // point of the loud refusal is that they do not.

    /// Sized from a build estimate rather than by the caller: how much room a structure
    /// needs depends on the geometry AND the driver, so Vulkan is asked.
    public Result<AccelStructHandle> CreateAccelStruct(AccelStructDesc desc)
    {
        if (!m_rayTracingEnabled)
        {
            RhiLog.Error("Diligent.RHI.Vulkan: CreateAccelStruct needs a device created with "
                + "ray tracing enabled");
            return ErrorCode.Unknown;
        }

        // A FLAT allocation, with no build sizes query.
        //
        // The query cannot be asked here: AccelStructDesc carries no geometry, and asking
        // with a geometry count of zero is invalid for a top level structure and useless for
        // a bottom level one. So the size is a fixed ceiling instead, large enough for the
        // structures the engine builds.
        //
        // KNOWN LIMIT: a structure whose build needs more than this FAILS, and the build call
        // is where that surfaces. Closing it needs a sizing query on the RHI surface and a
        // size on the descriptor, which touches every backend.
        const ulong AccelStructSize = 256 * 1024;

        VulkanAccelStruct accelStruct = new VulkanAccelStruct();
        if (accelStruct.Initialize(m_device, m_adapter!, desc, AccelStructSize).IsError)
        {
            return ErrorCode.Unknown;
        }

        return m_tables.AccelStructs.AddOrFree(accelStruct, desc.Label);
    }

    public void DestroyAccelStruct(ref AccelStructHandle accelStruct)
    {
        if (m_tables.AccelStructs.Retire(ref accelStruct))
        {
            CollectRetired();
        }
    }

    public Result<MeshPipelineHandle> CreateMeshPipeline(MeshPipelineDesc desc)
    {
        if (!m_meshEnabled)
        {
            RhiLog.Error("Diligent.RHI.Vulkan: CreateMeshPipeline needs a device created with "
                + "mesh shaders enabled");
            return ErrorCode.Unknown;
        }

        VulkanMeshPipeline pipeline = new VulkanMeshPipeline();
        pipeline.Tables = m_tables;
        if (pipeline.Initialize(m_device, desc).IsError)
        {
            return ErrorCode.Unknown;
        }

        return m_tables.MeshPipelines.AddOrFree(pipeline, desc.Label);
    }

    public void DestroyMeshPipeline(ref MeshPipelineHandle pipeline)
    {
        if (m_tables.MeshPipelines.Retire(ref pipeline))
        {
            CollectRetired();
        }
    }

    public Result<RayTracingPipelineHandle> CreateRayTracingPipeline(
        RayTracingPipelineDesc desc)
    {
        if (!m_rayTracingEnabled)
        {
            RhiLog.Error("Diligent.RHI.Vulkan: CreateRayTracingPipeline needs a device "
                + "created with ray tracing enabled");
            return ErrorCode.Unknown;
        }

        VulkanRayTracingPipeline pipeline = new VulkanRayTracingPipeline();
        pipeline.Tables = m_tables;
        if (pipeline.Initialize(m_device, desc).IsError)
        {
            return ErrorCode.Unknown;
        }

        return m_tables.RayTracingPipelines.AddOrFree(pipeline, desc.Label);
    }

    public void DestroyRayTracingPipeline(ref RayTracingPipelineHandle pipeline)
    {
        if (m_tables.RayTracingPipelines.Retire(ref pipeline))
        {
            CollectRetired();
        }
    }

    /// Copies out the group handles a shader binding table is built from.
    ///
    /// The caller sizes its buffer from ShaderGroupHandleSize times the group count, and
    /// aligns the table entries by ShaderGroupHandleAlignment.
    public Result GetShaderGroupHandles(RayTracingPipelineHandle pipeline, uint firstGroup,
        uint groupCount, Span<byte> outData)
    {
        VulkanRayTracingPipeline? impl = m_tables.RayTracingPipelines.Get(pipeline);
        if ((impl == null) || outData.IsEmpty)
        {
            return ErrorCode.Unknown;
        }

        fixed (byte* data = outData)
        {
            if (VulkanNative.vkGetRayTracingShaderGroupHandlesKHR(m_device, impl.Handle,
                firstGroup, groupCount, (nuint)outData.Length, data) != VkResult.VK_SUCCESS)
            {
                return ErrorCode.Unknown;
            }
        }

        return Result.Ok;
    }
}
