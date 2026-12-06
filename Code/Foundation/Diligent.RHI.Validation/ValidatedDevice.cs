using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Core;

namespace Diligent.RHI.Validation;

/// Watches a device: what it is asked to create, what it still owns, and whether it is used after
/// it is destroyed.
///
/// It TRACKS every resource it hands out. That is what turns three silent mistakes into reported
/// ones: destroying something twice, destroying it through the wrong device, and letting the device
/// go while it still owns things.
public sealed unsafe class ValidatedDevice : IDevice
{
    private readonly IDevice m_inner;

    private readonly List<ValidatedQueue> m_queues = [];
    private readonly List<ValidatedCommandPool> m_pools = [];
    private readonly List<ValidatedFence> m_fences = [];
    private readonly List<ValidatedSwapChain> m_swapChains = [];

    private readonly List<TrackedResources> m_tracked = [];

    /// Resources by handle: a destroyed one's label is kept a while, so a stale use names it.
    private readonly TrackedHandles<BufferTag> m_buffers = new("Buffer");
    private readonly TrackedHandles<TextureTag> m_textures = new("Texture");
    private readonly TrackedHandles<TextureViewTag> m_textureViews = new("TextureView");
    private readonly TrackedHandles<SamplerTag> m_samplers = new("Sampler");
    private readonly TrackedHandles<ShaderModuleTag> m_shaderModules = new("ShaderModule");
    private readonly TrackedHandles<BindGroupLayoutTag> m_bindGroupLayouts =
        new("BindGroupLayout");
    private readonly TrackedHandles<BindGroupTag> m_bindGroups = new("BindGroup");
    private readonly TrackedHandles<PipelineLayoutTag> m_pipelineLayouts = new("PipelineLayout");
    private readonly TrackedHandles<PipelineCacheTag> m_pipelineCaches = new("PipelineCache");
    private readonly TrackedHandles<RenderPipelineTag> m_renderPipelines = new("RenderPipeline");
    private readonly TrackedHandles<ComputePipelineTag> m_computePipelines =
        new("ComputePipeline");
    private readonly TrackedHandles<QuerySetTag> m_querySets = new("QuerySet");
    private readonly TrackedHandles<MeshPipelineTag> m_meshPipelines = new("MeshPipeline");
    private readonly TrackedHandles<AccelStructTag> m_accelStructs = new("AccelStruct");
    private readonly TrackedHandles<RayTracingPipelineTag> m_rayTracingPipelines =
        new("RayTracingPipeline");

    /// Every kind tracked by handle, for the leak report and LiveCount.
    private readonly List<ITrackedHandles> m_handleKinds = [];

    private readonly TrackedResources m_commandPools;
    private readonly TrackedResources m_liveFences;
    private readonly TrackedResources m_liveSwapChains;

    private bool m_destroyed;

    public ValidatedDevice(IDevice inner)
    {
        m_inner = inner;
        m_handleKinds.Add(m_buffers);
        m_handleKinds.Add(m_textures);
        m_handleKinds.Add(m_textureViews);
        m_handleKinds.Add(m_samplers);
        m_handleKinds.Add(m_shaderModules);
        m_handleKinds.Add(m_bindGroupLayouts);
        m_handleKinds.Add(m_bindGroups);
        m_handleKinds.Add(m_pipelineLayouts);
        m_handleKinds.Add(m_pipelineCaches);
        m_handleKinds.Add(m_renderPipelines);
        m_handleKinds.Add(m_computePipelines);
        m_handleKinds.Add(m_querySets);
        m_handleKinds.Add(m_meshPipelines);
        m_handleKinds.Add(m_accelStructs);
        m_handleKinds.Add(m_rayTracingPipelines);

        m_commandPools = Track("CommandPool");
        m_liveFences = Track("Fence");
        m_liveSwapChains = Track("SwapChain");
    }

    public IDevice Inner => m_inner;

    /// Whether Destroy has run. Every operation refuses past that point, so a caller tidying up
    /// afterwards has to reach the inner device instead of being told no.
    public bool IsDestroyed => m_destroyed;

    public DeviceType Type => m_inner.Type;

    public DeviceFeatures Features => m_inner.Features;

    public ShaderFormat PreferredShaderFormat => m_inner.PreferredShaderFormat;

    public bool NeedsClipSpaceYFlip => m_inner.NeedsClipSpaceYFlip;

    public uint MaxColorDepthSampleCount => m_inner.MaxColorDepthSampleCount;

    public uint ShaderGroupHandleSize => m_inner.ShaderGroupHandleSize;

    public uint ShaderGroupHandleAlignment => m_inner.ShaderGroupHandleAlignment;

    public uint ShaderGroupBaseAlignment => m_inner.ShaderGroupBaseAlignment;

    public bool SupportsSampleCount(uint count) => m_inner.SupportsSampleCount(count);

    public DeviceCounters Counters() => m_inner.Counters();

    public bool MemoryBudget(out ulong budgetBytes, out ulong usedBytes) =>
        m_inner.MemoryBudget(out budgetBytes, out usedBytes);

    public uint QueryResultSize(QueryType type) => m_inner.QueryResultSize(type);

    public PipelineStatistics DecodePipelineStatistics(ReadOnlySpan<byte> result) =>
        m_inner.DecodePipelineStatistics(result);

    public FormatSupport GetFormatSupport(TextureFormat format) =>
        m_inner.GetFormatSupport(format);

    public uint GetQueueCount(QueueType type) => m_inner.GetQueueCount(type);

    /// Wrapped on first access and kept, so the same queue always answers with the same wrapper
    /// and its fence bookkeeping is continuous.
    public IQueue GetQueue(QueueType type, uint index = 0)
    {
        IQueue inner = m_inner.GetQueue(type, index);
        if (inner == null)
        {
            return null!;
        }

        foreach (ValidatedQueue existing in m_queues)
        {
            if (ReferenceEquals(existing.Inner, inner))
            {
                return existing;
            }
        }

        ValidatedQueue wrapper = new ValidatedQueue(inner);
        m_queues.Add(wrapper);
        return wrapper;
    }

    // ---- creation ----

    public Result<BufferHandle> CreateBuffer(BufferDesc desc)
    {
        if (Destroyed("CreateBuffer"))
        {
            return ErrorCode.Unknown;
        }

        if (desc.Size == 0)
        {
            ValidationLog.Error("Device.CreateBuffer: size is zero");
            return ErrorCode.Unknown;
        }

        // A DX12 upload heap cannot allow unordered access, so read write storage on CPU visible
        // memory fails there while working elsewhere. StorageRead is the way to have a mappable
        // buffer a shader reads.
        if ((desc.Memory == MemoryLocation.CpuToGpu) && desc.Usage.HasFlag(BufferUsage.Storage))
        {
            ValidationLog.Error(
                "Device.CreateBuffer: Storage usage is not compatible with CpuToGpu memory. Use StorageRead for a read only buffer, or GpuOnly with a staging copy.");
            return ErrorCode.Unknown;
        }

        if ((desc.Memory == MemoryLocation.GpuToCpu) && desc.Usage.HasFlag(BufferUsage.Storage))
        {
            ValidationLog.Error(
                "Device.CreateBuffer: Storage usage is not compatible with GpuToCpu memory. A DX12 readback heap cannot allow unordered access.");
            return ErrorCode.Unknown;
        }

        Result<BufferHandle> created = m_inner.CreateBuffer(desc);
        if (created.TryGetValue(out BufferHandle buffer))
        {
            m_buffers.Add(buffer, desc.Label);
        }

        return created;
    }

    public Result<TextureHandle> CreateTexture(TextureDesc desc)
    {
        if (Destroyed("CreateTexture"))
        {
            return ErrorCode.Unknown;
        }

        if ((desc.Width == 0) || (desc.Height == 0))
        {
            ValidationLog.Error("Device.CreateTexture: width or height is zero");
            return ErrorCode.Unknown;
        }

        // The one alternate view format a backend can honour is the format's sRGB or UNORM twin.
        if ((desc.AlternateViewFormat != TextureFormat.Undefined)
            && (desc.AlternateViewFormat != TextureFormats.SrgbTwin(desc.Format)))
        {
            ValidationLog.Error(
                "Device.CreateTexture: AlternateViewFormat must be the format's sRGB or UNORM twin");
            return ErrorCode.Unknown;
        }

        Result<TextureHandle> created = m_inner.CreateTexture(desc);
        if (created.TryGetValue(out TextureHandle texture))
        {
            m_textures.Add(texture, desc.Label);
        }

        return created;
    }

    /// The use after destroy check: a texture the device does not know about was either already
    /// destroyed or came from somewhere else. A swap chain's images are not tracked here, so the
    /// inner device decides for them.
    public Result<TextureViewHandle> CreateTextureView(TextureHandle texture,
        TextureViewDesc desc)
    {
        if (Destroyed("CreateTextureView"))
        {
            return ErrorCode.Unknown;
        }

        if (!texture.IsValid)
        {
            ValidationLog.Error("Device.CreateTextureView: texture is null");
            return ErrorCode.Unknown;
        }

        TextureDesc? ownDesc = m_inner.Describe(texture);
        if (ownDesc == null)
        {
            string label = m_textures.LabelOf(texture);
            ValidationLog.Error(string.Create(CultureInfo.InvariantCulture,
                $"Device.CreateTextureView: the texture was destroyed, or was not created by this device (last created as '{label}')"));
            return ErrorCode.Unknown;
        }

        // A view in the texture's sRGB or UNORM twin needs the texture to have declared it.
        if (desc.Format != TextureFormat.Undefined)
        {
            TextureDesc own = ownDesc.Value;
            if ((desc.Format != own.Format)
                && (desc.Format == TextureFormats.SrgbTwin(own.Format))
                && (own.AlternateViewFormat != desc.Format))
            {
                ValidationLog.Error(
                    "Device.CreateTextureView: a view in the texture's sRGB or UNORM twin needs TextureDesc.AlternateViewFormat");
                return ErrorCode.Unknown;
            }
        }

        // A view is named after its texture, so a leaked view says whose it is.
        string owner = m_textures.Contains(texture)
            ? m_textures.LabelOf(texture)
            : TrackedResources.Unlabelled;

        Result<TextureViewHandle> created = m_inner.CreateTextureView(texture, desc);
        if (created.TryGetValue(out TextureViewHandle view))
        {
            m_textureViews.Add(view, string.Create(CultureInfo.InvariantCulture,
                $"{owner}/view"));
        }

        return created;
    }

    public Result<SamplerHandle> CreateSampler(SamplerDesc desc)
    {
        if (Destroyed("CreateSampler"))
        {
            return ErrorCode.Unknown;
        }

        Result<SamplerHandle> created = m_inner.CreateSampler(desc);
        if (created.TryGetValue(out SamplerHandle sampler))
        {
            m_samplers.Add(sampler, desc.Label);
        }

        return created;
    }

    public Result<ShaderModuleHandle> CreateShaderModule(ShaderModuleDesc desc)
    {
        if (Destroyed("CreateShaderModule"))
        {
            return ErrorCode.Unknown;
        }

        if (desc.Code.IsEmpty)
        {
            ValidationLog.Error("Device.CreateShaderModule: code is empty");
            return ErrorCode.Unknown;
        }

        return TrackHandle(m_inner.CreateShaderModule(desc), m_shaderModules, desc.Label);
    }

    public Result<BindGroupLayoutHandle> CreateBindGroupLayout(BindGroupLayoutDesc desc)
    {
        if (Destroyed("CreateBindGroupLayout"))
        {
            return ErrorCode.Unknown;
        }

        return TrackHandle(m_inner.CreateBindGroupLayout(desc), m_bindGroupLayouts, desc.Label);
    }

    /// The entries are POSITIONAL against the layout's non bindless slots, so a count mismatch
    /// silently binds every resource one slot out.
    public Result<BindGroupHandle> CreateBindGroup(BindGroupDesc desc)
    {
        if (Destroyed("CreateBindGroup"))
        {
            return ErrorCode.Unknown;
        }

        if (!desc.Layout.IsValid)
        {
            ValidationLog.Error("Device.CreateBindGroup: layout is null");
            return ErrorCode.Unknown;
        }

        ReadOnlySpan<BindGroupLayoutEntry> layoutEntries = m_inner.LayoutEntries(desc.Layout);
        int regularCount = 0;
        foreach (BindGroupLayoutEntry entry in layoutEntries)
        {
            if (!IsBindless(entry.Type))
            {
                regularCount++;
            }
        }

        ReadOnlySpan<BindGroupEntry> entries = desc.Entries.Span;
        if (entries.Length != regularCount)
        {
            ValidationLog.Error(string.Create(CultureInfo.InvariantCulture,
                $"Device.CreateBindGroup: entry count ({entries.Length}) does not match the layout's non bindless entry count ({regularCount})"));
            return ErrorCode.Unknown;
        }

        int entryIndex = 0;
        for (int i = 0; (i < layoutEntries.Length) && (entryIndex < entries.Length); i++)
        {
            BindGroupLayoutEntry layoutEntry = layoutEntries[i];
            if (IsBindless(layoutEntry.Type))
            {
                continue;
            }

            BindGroupEntry entry = entries[entryIndex];
            switch (layoutEntry.Type)
            {
                case BindingType.UniformBuffer:
                case BindingType.StorageBufferReadOnly:
                case BindingType.StorageBufferReadWrite:
                    if (!entry.Buffer.IsValid)
                    {
                        ValidationLog.Error(string.Create(CultureInfo.InvariantCulture,
                            $"Device.CreateBindGroup: entry [{entryIndex}] expects a buffer but it is null"));
                    }

                    break;

                case BindingType.SampledTexture:
                case BindingType.StorageTextureReadOnly:
                case BindingType.StorageTextureReadWrite:
                    if (!entry.TextureView.IsValid)
                    {
                        ValidationLog.Error(string.Create(CultureInfo.InvariantCulture,
                            $"Device.CreateBindGroup('{desc.Label}'): entry [{entryIndex}] expects a texture view but it is null"));
                    }

                    break;

                case BindingType.Sampler:
                case BindingType.ComparisonSampler:
                    if (!entry.Sampler.IsValid)
                    {
                        ValidationLog.Error(string.Create(CultureInfo.InvariantCulture,
                            $"Device.CreateBindGroup: entry [{entryIndex}] expects a sampler but it is null"));
                    }

                    break;

                case BindingType.AccelerationStructure:
                    if (!entry.AccelStruct.IsValid)
                    {
                        ValidationLog.Error(string.Create(CultureInfo.InvariantCulture,
                            $"Device.CreateBindGroup: entry [{entryIndex}] expects an acceleration structure but it is null"));
                    }

                    break;

                default:
                    break;
            }

            entryIndex++;
        }

        return TrackHandle(m_inner.CreateBindGroup(desc), m_bindGroups, desc.Label);
    }

    public Result<PipelineLayoutHandle> CreatePipelineLayout(PipelineLayoutDesc desc)
    {
        if (Destroyed("CreatePipelineLayout"))
        {
            return ErrorCode.Unknown;
        }

        return TrackHandle(m_inner.CreatePipelineLayout(desc), m_pipelineLayouts, desc.Label);
    }

    public Result<PipelineCacheHandle> CreatePipelineCache(PipelineCacheDesc desc)
    {
        if (Destroyed("CreatePipelineCache"))
        {
            return ErrorCode.Unknown;
        }

        return TrackHandle(m_inner.CreatePipelineCache(desc), m_pipelineCaches, desc.Label);
    }

    public Result<RenderPipelineHandle> CreateRenderPipeline(RenderPipelineDesc desc)
    {
        if (Destroyed("CreateRenderPipeline"))
        {
            return ErrorCode.Unknown;
        }

        if (!desc.Layout.IsValid)
        {
            ValidationLog.Error("Device.CreateRenderPipeline: layout is null");
            return ErrorCode.Unknown;
        }

        if (!desc.Vertex.Shader.Module.IsValid)
        {
            ValidationLog.Error("Device.CreateRenderPipeline: the vertex shader module is null");
            return ErrorCode.Unknown;
        }

        if (string.IsNullOrEmpty(desc.Vertex.Shader.ResolvedEntryPoint(m_inner))
            || ((desc.Fragment != null) && desc.Fragment.Value.Shader.Module.IsValid
                && string.IsNullOrEmpty(desc.Fragment.Value.Shader.ResolvedEntryPoint(m_inner))))
        {
            ValidationLog.Error(
                "Device.CreateRenderPipeline: a stage names no entry point and its module declares none");
            return ErrorCode.Unknown;
        }

        return TrackHandle(m_inner.CreateRenderPipeline(desc), m_renderPipelines, desc.Label);
    }

    public Result<ComputePipelineHandle> CreateComputePipeline(ComputePipelineDesc desc)
    {
        if (Destroyed("CreateComputePipeline"))
        {
            return ErrorCode.Unknown;
        }

        if (!desc.Layout.IsValid)
        {
            ValidationLog.Error("Device.CreateComputePipeline: layout is null");
            return ErrorCode.Unknown;
        }

        if (!desc.Compute.Module.IsValid)
        {
            ValidationLog.Error("Device.CreateComputePipeline: the compute shader module is null");
            return ErrorCode.Unknown;
        }

        if (string.IsNullOrEmpty(desc.Compute.ResolvedEntryPoint(m_inner)))
        {
            ValidationLog.Error(
                "Device.CreateComputePipeline: the stage names no entry point and its module declares none");
            return ErrorCode.Unknown;
        }

        return TrackHandle(m_inner.CreateComputePipeline(desc), m_computePipelines, desc.Label);
    }

    public Result<QuerySetHandle> CreateQuerySet(QuerySetDesc desc)
    {
        if (Destroyed("CreateQuerySet"))
        {
            return ErrorCode.Unknown;
        }

        if (desc.Count == 0)
        {
            ValidationLog.Error("Device.CreateQuerySet: count is zero");
            return ErrorCode.Unknown;
        }

        return TrackHandle(m_inner.CreateQuerySet(desc), m_querySets, desc.Label);
    }

    public Result<ICommandPool> CreateCommandPool(QueueType queueType)
    {
        if (Destroyed("CreateCommandPool"))
        {
            return ErrorCode.Unknown;
        }

        if (m_inner.CreateCommandPool(queueType).TryGetValue(out ICommandPool? inner))
        {
            ValidatedCommandPool wrapper = new ValidatedCommandPool(inner, m_inner);
            m_pools.Add(wrapper);
            m_commandPools.Add(wrapper);
            return wrapper;
        }

        return ErrorCode.Unknown;
    }

    public Result<IFence> CreateFence(ulong initialValue)
    {
        if (Destroyed("CreateFence"))
        {
            return ErrorCode.Unknown;
        }

        if (m_inner.CreateFence(initialValue).TryGetValue(out IFence? inner))
        {
            ValidatedFence wrapper = new ValidatedFence(inner);
            m_fences.Add(wrapper);
            m_liveFences.Add(wrapper);
            return wrapper;
        }

        return ErrorCode.Unknown;
    }

    public Result<ISwapChain> CreateSwapChain(ISurface surface, SwapChainDesc desc)
    {
        if (Destroyed("CreateSwapChain"))
        {
            return ErrorCode.Unknown;
        }

        if (surface == null)
        {
            ValidationLog.Error("Device.CreateSwapChain: surface is null");
            return ErrorCode.Unknown;
        }

        if ((desc.Width == 0) || (desc.Height == 0))
        {
            ValidationLog.Error("Device.CreateSwapChain: width or height is zero");
            return ErrorCode.Unknown;
        }

        if (m_inner.CreateSwapChain(surface, desc).TryGetValue(out ISwapChain? inner))
        {
            ValidatedSwapChain wrapper = new ValidatedSwapChain(inner);
            m_swapChains.Add(wrapper);
            m_liveSwapChains.Add(wrapper);
            return wrapper;
        }

        return ErrorCode.Unknown;
    }

    public Result<MeshPipelineHandle> CreateMeshPipeline(MeshPipelineDesc desc)
    {
        if (Destroyed("CreateMeshPipeline"))
        {
            return ErrorCode.Unknown;
        }

        return TrackHandle(m_inner.CreateMeshPipeline(desc), m_meshPipelines, desc.Label);
    }

    public Result<AccelStructHandle> CreateAccelStruct(AccelStructDesc desc)
    {
        if (Destroyed("CreateAccelStruct"))
        {
            return ErrorCode.Unknown;
        }

        return TrackHandle(m_inner.CreateAccelStruct(desc), m_accelStructs, desc.Label);
    }

    public Result<RayTracingPipelineHandle> CreateRayTracingPipeline(RayTracingPipelineDesc desc)
    {
        if (Destroyed("CreateRayTracingPipeline"))
        {
            return ErrorCode.Unknown;
        }

        return TrackHandle(m_inner.CreateRayTracingPipeline(desc), m_rayTracingPipelines,
            desc.Label);
    }

    // ---- buffers ----

    public BufferDesc? Describe(BufferHandle buffer)
    {
        BufferDesc? desc = m_inner.Describe(buffer);
        if ((desc == null) && buffer.IsValid)
        {
            ReportStale("Describe", "buffer", m_buffers, buffer);
        }

        return desc;
    }

    public void* Map(BufferHandle buffer) => Live(buffer, "Map") ? m_inner.Map(buffer) : null;

    public void Unmap(BufferHandle buffer)
    {
        if (Live(buffer, "Unmap"))
        {
            m_inner.Unmap(buffer);
        }
    }

    public void FlushRange(BufferHandle buffer, ulong offset, ulong size)
    {
        if (!Live(buffer, "FlushRange"))
        {
            return;
        }

        ulong bufferSize = m_inner.Describe(buffer)!.Value.Size;
        if (offset + size > bufferSize)
        {
            ValidationLog.Error(string.Create(CultureInfo.InvariantCulture,
                $"Device.FlushRange: [{offset}, {offset + size}) is past the buffer's {bufferSize} bytes"));
        }

        m_inner.FlushRange(buffer, offset, size);
    }

    // ---- textures, views and samplers ----

    public TextureDesc? Describe(TextureHandle texture)
    {
        TextureDesc? desc = m_inner.Describe(texture);
        if ((desc == null) && texture.IsValid)
        {
            ReportStale("Describe", "texture", m_textures, texture);
        }

        return desc;
    }

    public TextureViewDesc? Describe(TextureViewHandle view)
    {
        TextureViewDesc? desc = m_inner.Describe(view);
        if ((desc == null) && view.IsValid)
        {
            ReportStale("Describe", "texture view", m_textureViews, view);
        }

        return desc;
    }

    /// Forwarded unchecked: asking is how a cache finds the views gone, not a stale use.
    public bool IsLive(TextureViewHandle view) => m_inner.IsLive(view);

    public TextureHandle TextureOf(TextureViewHandle view)
    {
        if (view.IsValid && (m_inner.Describe(view) == null))
        {
            ReportStale("TextureOf", "texture view", m_textureViews, view);
        }

        return m_inner.TextureOf(view);
    }

    public SamplerDesc? Describe(SamplerHandle sampler)
    {
        SamplerDesc? desc = m_inner.Describe(sampler);
        if ((desc == null) && sampler.IsValid)
        {
            ReportStale("Describe", "sampler", m_samplers, sampler);
        }

        return desc;
    }

    // ---- shaders, bindings, pipelines and queries ----

    public string? EntryPointOf(ShaderModuleHandle module)
    {
        if (module.IsValid && !m_shaderModules.Contains(module))
        {
            ReportStale("EntryPointOf", "shader module", m_shaderModules, module);
        }

        return m_inner.EntryPointOf(module);
    }

    public ReadOnlySpan<BindGroupLayoutEntry> LayoutEntries(BindGroupLayoutHandle layout)
    {
        if (layout.IsValid && !m_bindGroupLayouts.Contains(layout))
        {
            ReportStale("LayoutEntries", "bind group layout", m_bindGroupLayouts, layout);
        }

        return m_inner.LayoutEntries(layout);
    }

    public BindGroupLayoutHandle LayoutOf(BindGroupHandle group)
    {
        if (group.IsValid && !m_bindGroups.Contains(group))
        {
            ReportStale("LayoutOf", "bind group", m_bindGroups, group);
        }

        return m_inner.LayoutOf(group);
    }

    public void UpdateBindless(BindGroupHandle group, ReadOnlySpan<BindlessUpdateEntry> entries)
    {
        if (!group.IsValid || !m_bindGroups.Contains(group))
        {
            ReportStale("UpdateBindless", "bind group", m_bindGroups, group);
            return;
        }

        m_inner.UpdateBindless(group, entries);
    }

    public uint PipelineCacheDataSize(PipelineCacheHandle cache)
    {
        if (cache.IsValid && !m_pipelineCaches.Contains(cache))
        {
            ReportStale("PipelineCacheDataSize", "pipeline cache", m_pipelineCaches, cache);
        }

        return m_inner.PipelineCacheDataSize(cache);
    }

    public Result PipelineCacheData(PipelineCacheHandle cache, Span<byte> outData)
    {
        if (cache.IsValid && !m_pipelineCaches.Contains(cache))
        {
            ReportStale("PipelineCacheData", "pipeline cache", m_pipelineCaches, cache);
        }

        return m_inner.PipelineCacheData(cache, outData);
    }

    public QuerySetDesc? Describe(QuerySetHandle querySet)
    {
        QuerySetDesc? desc = m_inner.Describe(querySet);
        if ((desc == null) && querySet.IsValid)
        {
            ReportStale("Describe", "query set", m_querySets, querySet);
        }

        return desc;
    }

    public ulong DeviceAddress(AccelStructHandle accelStruct)
    {
        if (accelStruct.IsValid && !m_accelStructs.Contains(accelStruct))
        {
            ReportStale("DeviceAddress", "acceleration structure", m_accelStructs, accelStruct);
        }

        return m_inner.DeviceAddress(accelStruct);
    }

    public Result GetShaderGroupHandles(RayTracingPipelineHandle pipeline, uint firstGroup,
        uint groupCount, Span<byte> outData) =>
        m_inner.GetShaderGroupHandles(pipeline, firstGroup, groupCount, outData);

    // ---- labels ----

    public string GetLabel(BufferHandle buffer) => m_inner.GetLabel(buffer);

    public string GetLabel(TextureHandle texture) => m_inner.GetLabel(texture);

    public string GetLabel(TextureViewHandle view) => m_inner.GetLabel(view);

    public string GetLabel(SamplerHandle sampler) => m_inner.GetLabel(sampler);

    public string GetLabel(ShaderModuleHandle module) => m_inner.GetLabel(module);

    public string GetLabel(BindGroupLayoutHandle layout) => m_inner.GetLabel(layout);

    public string GetLabel(BindGroupHandle group) => m_inner.GetLabel(group);

    public string GetLabel(PipelineLayoutHandle layout) => m_inner.GetLabel(layout);

    public string GetLabel(PipelineCacheHandle cache) => m_inner.GetLabel(cache);

    public string GetLabel(RenderPipelineHandle pipeline) => m_inner.GetLabel(pipeline);

    public string GetLabel(ComputePipelineHandle pipeline) => m_inner.GetLabel(pipeline);

    public string GetLabel(MeshPipelineHandle pipeline) => m_inner.GetLabel(pipeline);

    public string GetLabel(QuerySetHandle querySet) => m_inner.GetLabel(querySet);

    public string GetLabel(AccelStructHandle accelStruct) => m_inner.GetLabel(accelStruct);

    public string GetLabel(RayTracingPipelineHandle pipeline) => m_inner.GetLabel(pipeline);

    // ---- destruction ----

    public void DestroyBuffer(ref BufferHandle buffer) =>
        DestroyHandle(ref buffer, m_buffers, "DestroyBuffer", "buffer", m_inner.DestroyBuffer);

    public void DestroyTexture(ref TextureHandle texture) =>
        DestroyHandle(ref texture, m_textures, "DestroyTexture", "texture",
            m_inner.DestroyTexture);

    public void DestroyTextureView(ref TextureViewHandle view) =>
        DestroyHandle(ref view, m_textureViews, "DestroyTextureView", "texture view",
            m_inner.DestroyTextureView);

    public void DestroySampler(ref SamplerHandle sampler) =>
        DestroyHandle(ref sampler, m_samplers, "DestroySampler", "sampler",
            m_inner.DestroySampler);

    public void DestroyShaderModule(ref ShaderModuleHandle module) =>
        DestroyHandle(ref module, m_shaderModules, "DestroyShaderModule", "shader module",
            m_inner.DestroyShaderModule);

    public void DestroyBindGroupLayout(ref BindGroupLayoutHandle layout) =>
        DestroyHandle(ref layout, m_bindGroupLayouts, "DestroyBindGroupLayout",
            "bind group layout", m_inner.DestroyBindGroupLayout);

    public void DestroyBindGroup(ref BindGroupHandle group) =>
        DestroyHandle(ref group, m_bindGroups, "DestroyBindGroup", "bind group",
            m_inner.DestroyBindGroup);

    public void DestroyPipelineLayout(ref PipelineLayoutHandle layout) =>
        DestroyHandle(ref layout, m_pipelineLayouts, "DestroyPipelineLayout", "pipeline layout",
            m_inner.DestroyPipelineLayout);

    public void DestroyPipelineCache(ref PipelineCacheHandle cache) =>
        DestroyHandle(ref cache, m_pipelineCaches, "DestroyPipelineCache", "pipeline cache",
            m_inner.DestroyPipelineCache);

    public void DestroyRenderPipeline(ref RenderPipelineHandle pipeline) =>
        DestroyHandle(ref pipeline, m_renderPipelines, "DestroyRenderPipeline",
            "render pipeline", m_inner.DestroyRenderPipeline);

    public void DestroyComputePipeline(ref ComputePipelineHandle pipeline) =>
        DestroyHandle(ref pipeline, m_computePipelines, "DestroyComputePipeline",
            "compute pipeline", m_inner.DestroyComputePipeline);

    public void DestroyQuerySet(ref QuerySetHandle querySet) =>
        DestroyHandle(ref querySet, m_querySets, "DestroyQuerySet", "query set",
            m_inner.DestroyQuerySet);

    public void DestroyMeshPipeline(ref MeshPipelineHandle pipeline) =>
        DestroyHandle(ref pipeline, m_meshPipelines, "DestroyMeshPipeline", "mesh pipeline",
            m_inner.DestroyMeshPipeline);

    public void DestroyAccelStruct(ref AccelStructHandle accelStruct) =>
        DestroyHandle(ref accelStruct, m_accelStructs, "DestroyAccelStruct",
            "acceleration structure", m_inner.DestroyAccelStruct);

    public void DestroyRayTracingPipeline(ref RayTracingPipelineHandle pipeline) =>
        DestroyHandle(ref pipeline, m_rayTracingPipelines, "DestroyRayTracingPipeline",
            "ray tracing pipeline", m_inner.DestroyRayTracingPipeline);

    public void DestroySurface(ref ISurface? surface) => m_inner.DestroySurface(ref surface);

    public void DestroyCommandPool(ref ICommandPool? pool)
    {
        if (pool == null)
        {
            return;
        }

        bool tracked = Untrack(m_commandPools, pool, "DestroyCommandPool");
        if (pool is ValidatedCommandPool validated)
        {
            ICommandPool? inner = validated.Inner;
            if (tracked)
            {
                m_inner.DestroyCommandPool(ref inner);
            }

            _ = m_pools.Remove(validated);
            pool = null;
            return;
        }

        m_inner.DestroyCommandPool(ref pool);
    }

    public void DestroyFence(ref IFence? fence)
    {
        if (fence == null)
        {
            return;
        }

        bool tracked = Untrack(m_liveFences, fence, "DestroyFence");
        if (fence is ValidatedFence validated)
        {
            IFence? inner = validated.Inner;
            if (tracked)
            {
                m_inner.DestroyFence(ref inner);
            }

            _ = m_fences.Remove(validated);
            fence = null;
            return;
        }

        m_inner.DestroyFence(ref fence);
    }

    public void DestroySwapChain(ref ISwapChain? swapChain)
    {
        if (swapChain == null)
        {
            return;
        }

        bool tracked = Untrack(m_liveSwapChains, swapChain, "DestroySwapChain");
        if (swapChain is ValidatedSwapChain validated)
        {
            ISwapChain? inner = validated.Inner;
            if (tracked)
            {
                m_inner.DestroySwapChain(ref inner);
            }

            _ = m_swapChains.Remove(validated);
            swapChain = null;
            return;
        }

        m_inner.DestroySwapChain(ref swapChain);
    }

    // ---- lifecycle ----

    public bool IsLost() => m_inner.IsLost();

    public void WaitIdle() => m_inner.WaitIdle();

    /// Reports whatever is still outstanding before going. A resource outliving its device is a
    /// leak on every backend and a crash on some.
    public void Destroy()
    {
        if (m_destroyed)
        {
            ValidationLog.Error("Device.Destroy: already destroyed");
            return;
        }

        foreach (ITrackedHandles handles in m_handleKinds)
        {
            if (handles.Count == 0)
            {
                continue;
            }

            ValidationLog.Warn(string.Create(CultureInfo.InvariantCulture,
                $"Device destroyed with {handles.Count} live {handles.Name}(s)"));
            for (int i = 0; i < handles.Count; i++)
            {
                ValidationLog.Warn(string.Create(CultureInfo.InvariantCulture,
                    $"  live {handles.Name}: {handles.LabelAt(i)}"));
            }
        }

        foreach (TrackedResources tracker in m_tracked)
        {
            if (tracker.Count == 0)
            {
                continue;
            }

            ValidationLog.Warn(string.Create(CultureInfo.InvariantCulture,
                $"Device destroyed with {tracker.Count} live {tracker.Name}(s)"));

            // And WHICH ones: a count alone cannot be chased, a label can be grepped.
            for (int i = 0; i < tracker.Count; i++)
            {
                ValidationLog.Warn(string.Create(CultureInfo.InvariantCulture,
                    $"  live {tracker.Name}: {tracker.LabelAt(i)}"));
            }
        }

        m_destroyed = true;
        m_inner.Destroy();
    }

    public int LiveCount(string kind)
    {
        foreach (ITrackedHandles handles in m_handleKinds)
        {
            if (string.Equals(handles.Name, kind, StringComparison.Ordinal))
            {
                return handles.Count;
            }
        }

        foreach (TrackedResources tracker in m_tracked)
        {
            if (string.Equals(tracker.Name, kind, StringComparison.Ordinal))
            {
                return tracker.Count;
            }
        }

        return -1;
    }

    // ---- helpers ----

    private static bool IsBindless(BindingType type) => type switch
    {
        BindingType.BindlessTextures or BindingType.BindlessSamplers
            or BindingType.BindlessStorageBuffers
            or BindingType.BindlessStorageTextures => true,
        _ => false,
    };

    private static Result<Handle<TTag>> TrackHandle<TTag>(Result<Handle<TTag>> result,
        TrackedHandles<TTag> tracked, string? label)
    {
        if (result.TryGetValue(out Handle<TTag> handle))
        {
            tracked.Add(handle, label);
        }

        return result;
    }

    /// A stale handle of any kind, named by the label its resource was created with.
    private static void ReportStale<TTag>(string method, string kind,
        TrackedHandles<TTag> tracked, Handle<TTag> handle)
    {
        string label = tracked.LabelOf(handle);
        ValidationLog.Error(string.Create(CultureInfo.InvariantCulture,
            $"Device.{method}: stale {kind} handle (slot {handle.Index}, count {handle.Count}), last created as '{label}'"));
    }

    /// Every DestroyX does the same three things, which the Beef wrote out fifteen times. The
    /// inner device's own destroy comes in as the delegate, so each one still names its own
    /// method and kind in the message.
    private static void DestroyHandle<TTag>(ref Handle<TTag> handle,
        TrackedHandles<TTag> tracked, string method, string kind, DestroyAction<TTag> destroy)
    {
        if (!handle.IsValid)
        {
            return;
        }

        if (!tracked.Remove(handle))
        {
            ValidationLog.Error(string.Create(CultureInfo.InvariantCulture,
                $"Device.{method}: stale or foreign {kind} handle (slot {handle.Index}, count {handle.Count})"));
        }

        destroy(ref handle);
        handle = Handle<TTag>.Invalid;
    }

    /// Takes a resource out of tracking, and says whether the destroy should go through.
    ///
    /// An untracked object is a double destroy, or one from another device. The destroy is then
    /// NOT forwarded: freeing it again is a double free, and turning a mistake this layer just
    /// detected into a crash is the opposite of its job. Forwarding and relying on the allocator
    /// to survive it would be the other read of the rule; refusing is safer.
    private static bool Untrack(TrackedResources tracker, object? resource, string operation)
    {
        if (resource == null)
        {
            return false;
        }

        if (tracker.Remove(resource))
        {
            return true;
        }

        ValidationLog.Warn(string.Create(CultureInfo.InvariantCulture,
            $"Device.{operation}: the resource was not tracked, so it is a double destroy or belongs to another device"));
        return false;
    }

    private TrackedResources Track(string name)
    {
        TrackedResources tracker = new TrackedResources(name);
        m_tracked.Add(tracker);
        return tracker;
    }

    /// Whether buffer names a live buffer; reported when it does not.
    private bool Live(BufferHandle buffer, string method)
    {
        if (!buffer.IsValid)
        {
            ValidationLog.Error(string.Create(CultureInfo.InvariantCulture,
                $"Device.{method}: buffer handle is invalid"));
            return false;
        }

        if (m_inner.Describe(buffer) == null)
        {
            ReportStale(method, "buffer", m_buffers, buffer);
            return false;
        }

        return true;
    }

    private bool Destroyed(string operation)
    {
        if (!m_destroyed)
        {
            return false;
        }

        ValidationLog.Error(string.Create(CultureInfo.InvariantCulture,
            $"Device.{operation}: the device is destroyed"));
        return true;
    }
}

/// The inner device's destroy for one handle kind, so the shared DestroyHandle can call it.
public delegate void DestroyAction<TTag>(ref Handle<TTag> handle);
