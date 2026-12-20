using System;
using Diligent.Core;
using Diligent.RHI;

namespace Diligent.RHI.Null;

/// A device that creates real objects holding no GPU state.
///
/// Everything it hands out is heap allocated and freed through the matching Destroy, so a headless
/// test exercises the same create and destroy pairing a real backend needs and a leak shows up as
/// a leak.
public sealed unsafe class NullDevice : IDevice, IDisposable
{
    private readonly NullQueue m_graphicsQueue = new NullQueue();
    private readonly NullQueue m_computeQueue = new NullQueue();
    private readonly NullQueue m_transferQueue = new NullQueue();

    /// What its encoders recorded and its resources hold, though nothing reaches a GPU: the
    /// profiler's counters read the same on the headless backend.
    private readonly DeviceCounterBlock m_counters = new DeviceCounterBlock();

    /// When a destroyed buffer may be freed: once nothing recorded before its destroy is still
    /// open. A submission completes as it is made here.
    private readonly SubmissionTracker m_tracker = new SubmissionTracker();

    private readonly ResourceTable<BufferTag, NullBuffer> m_buffers;
    private readonly ResourceTable<TextureTag, NullTexture> m_textures;
    private readonly ResourceTable<TextureViewTag, NullTextureView> m_views;
    private readonly ResourceTable<SamplerTag, NullSampler> m_samplers;
    private readonly ResourceTable<ShaderModuleTag, NullShaderModule> m_shaderModules;
    private readonly ResourceTable<BindGroupLayoutTag, NullBindGroupLayout> m_bindGroupLayouts;
    private readonly ResourceTable<BindGroupTag, NullBindGroup> m_bindGroups;
    private readonly ResourceTable<PipelineLayoutTag, NullPipelineLayout> m_pipelineLayouts;
    private readonly ResourceTable<PipelineCacheTag, NullPipelineCache> m_pipelineCaches;
    private readonly ResourceTable<RenderPipelineTag, NullRenderPipeline> m_renderPipelines;
    private readonly ResourceTable<ComputePipelineTag, NullComputePipeline> m_computePipelines;
    private readonly ResourceTable<MeshPipelineTag, NullMeshPipeline> m_meshPipelines;
    private readonly ResourceTable<QuerySetTag, NullQuerySet> m_querySets;
    private readonly ResourceTable<AccelStructTag, NullAccelStruct> m_accelStructs;
    private readonly ResourceTable<RayTracingPipelineTag, NullRayTracingPipeline>
        m_rayTracingPipelines;

    /// The turn its display presents at, as a phone's surface reports one held away from its
    /// natural orientation (a test sets it): a swap chain asked to pre-rotate takes it, its images
    /// the window's size turned; one not asked is drawn as the window stands.
    public ContentRotation DisplayTurn = ContentRotation.None;

    /// A present mode the device refuses a swap chain in, as a surface without it (or a driver
    /// without tearing) would. A test sets it; off, every mode is taken.
    public bool RefusePresentMode;
    public PresentMode RefusedPresentMode = PresentMode.Immediate;

    public NullDevice()
    {
        // The free functions are closures over this device, where the Beef passed its address as a
        // context pointer because its function pointers could not capture.
        m_buffers = new ResourceTable<BufferTag, NullBuffer>(m_tracker, FreeBuffer, "Buffer");
        m_textures = new ResourceTable<TextureTag, NullTexture>(m_tracker, FreeTexture,
            "Texture");
        m_views = new ResourceTable<TextureViewTag, NullTextureView>(m_tracker, FreeObject,
            "TextureView");
        m_samplers = new ResourceTable<SamplerTag, NullSampler>(m_tracker, FreeObject,
            "Sampler");
        m_shaderModules = new ResourceTable<ShaderModuleTag, NullShaderModule>(m_tracker,
            FreeObject, "ShaderModule");
        m_bindGroupLayouts = new ResourceTable<BindGroupLayoutTag, NullBindGroupLayout>(
            m_tracker, FreeObject, "BindGroupLayout");
        m_bindGroups = new ResourceTable<BindGroupTag, NullBindGroup>(m_tracker, FreeObject,
            "BindGroup");
        m_pipelineLayouts = new ResourceTable<PipelineLayoutTag, NullPipelineLayout>(m_tracker,
            FreeObject, "PipelineLayout");
        m_pipelineCaches = new ResourceTable<PipelineCacheTag, NullPipelineCache>(m_tracker,
            FreeObject, "PipelineCache");
        m_renderPipelines = new ResourceTable<RenderPipelineTag, NullRenderPipeline>(m_tracker,
            FreeObject, "RenderPipeline");
        m_computePipelines = new ResourceTable<ComputePipelineTag, NullComputePipeline>(m_tracker,
            FreeObject, "ComputePipeline");
        m_meshPipelines = new ResourceTable<MeshPipelineTag, NullMeshPipeline>(m_tracker,
            FreeObject, "MeshPipeline");
        m_querySets = new ResourceTable<QuerySetTag, NullQuerySet>(m_tracker, FreeObject,
            "QuerySet");
        m_accelStructs = new ResourceTable<AccelStructTag, NullAccelStruct>(m_tracker, FreeObject,
            "AccelStruct");
        m_rayTracingPipelines = new ResourceTable<RayTracingPipelineTag, NullRayTracingPipeline>(
            m_tracker, FreeObject, "RayTracingPipeline");

        m_graphicsQueue.Track(this, m_tracker, m_tracker.AddQueue());
        m_computeQueue.Track(this, m_tracker, m_tracker.AddQueue());
        m_transferQueue.Track(this, m_tracker, m_tracker.AddQueue());
        m_graphicsQueue.Initialize(QueueType.Graphics, m_counters);
        m_computeQueue.Initialize(QueueType.Compute, m_counters);
        m_transferQueue.Initialize(QueueType.Transfer, m_counters);
    }

    /// Its textures and views by handle; a swap chain's images join them while it holds them.
    public ResourceTable<TextureTag, NullTexture> Textures => m_textures;

    public ResourceTable<TextureViewTag, NullTextureView> Views => m_views;

    /// How many destroyed buffers wait to be freed.
    public int RetiredCount => m_tracker.RetiredCount;

    /// How many of each are live: a destroyed one leaves its table at once.
    public uint LiveRenderPipelineCount => m_renderPipelines.Count;

    public uint LiveBufferCount => m_buffers.Count;

    public uint LiveBindGroupCount => m_bindGroups.Count;

    public DeviceType Type => DeviceType.Null;

    public DeviceFeatures Features { get; set; } = new DeviceFeatures();

    /// SPIR-V, matching Vulkan, so a cooked shader set built for the null backend is the one
    /// Vulkan would take.
    public ShaderFormat PreferredShaderFormat => ShaderFormat.SpirV;

    /// False: there is no viewport to flip, and reporting true would make every screen space
    /// reconstruction test negate a Y it did not need to.
    public bool NeedsClipSpaceYFlip => false;

    /// No MSAA: views clamp to single sample.
    public uint MaxColorDepthSampleCount => 1;

    public uint ShaderGroupHandleSize => 32;

    public uint ShaderGroupHandleAlignment => 32;

    public uint ShaderGroupBaseAlignment => 64;

    /// How many times WaitIdle was called: for tests that something never waits for the GPU.
    public int WaitCount { get; private set; }

    /// Everything submitted is complete: frees what no open recording can still use.
    public void CollectRetired()
    {
        Span<ulong> completed = stackalloc ulong[SubmissionTracker.MaxQueues];
        for (int queue = 0; queue < SubmissionTracker.MaxQueues; queue++)
        {
            completed[queue] = m_tracker.LastSubmission(queue);
        }

        m_tracker.Collect(completed);
    }

    /// No statistics: a statistics result takes no room and reads as nought.
    public uint QueryResultSize(QueryType type) =>
        (type == QueryType.PipelineStatistics) ? 0u : 8u;

    public PipelineStatistics DecodePipelineStatistics(ReadOnlySpan<byte> result) => default;

    public DeviceCounters Counters() => m_counters.Snapshot();

    /// No driver to ask.
    public bool MemoryBudget(out ulong budgetBytes, out ulong usedBytes)
    {
        budgetBytes = 0;
        usedBytes = 0;
        return false;
    }

    public IQueue GetQueue(QueueType type, uint index = 0) => type switch
    {
        QueueType.Graphics => m_graphicsQueue,
        QueueType.Compute => m_computeQueue,
        QueueType.Transfer => m_transferQueue,
        _ => throw new ArgumentOutOfRangeException(nameof(type), type,
            "the null device has a graphics, a compute and a transfer queue"),
    };

    public uint GetQueueCount(QueueType type) => 1;

    /// Claims the uses a render target needs, and nothing more. Not everything: a caller asking
    /// whether a format can be a storage image should get an honest no rather than a yes it cannot
    /// rely on.
    public FormatSupport GetFormatSupport(TextureFormat format) =>
        FormatSupport.Texture | FormatSupport.ColorAttachment | FormatSupport.DepthStencil;

    public bool SupportsSampleCount(uint count) => count <= 1;

    // ---- creation ----

    public Result<BufferHandle> CreateBuffer(BufferDesc desc)
    {
        NullBuffer buffer = new NullBuffer();
        buffer.Initialize(desc);
        BufferHandle handle = m_buffers.Add(buffer, desc.Label);
        if (!handle.IsValid)
        {
            buffer.Dispose();
            return ErrorCode.Unknown;
        }

        m_counters.BufferMade(desc.Size);
        return handle;
    }

    public Result<TextureHandle> CreateTexture(TextureDesc desc)
    {
        NullTexture texture = new NullTexture();
        texture.Initialize(desc);
        TextureHandle handle = m_textures.Add(texture, desc.Label);
        if (!handle.IsValid)
        {
            return ErrorCode.Unknown;
        }

        m_counters.TextureMade(DeviceCounterBlock.EstimateTextureBytes(desc),
            DeviceCounterBlock.CountsAsRenderTarget(desc));
        return handle;
    }

    /// Refused for a texture that is not live: there is nothing to view.
    public Result<TextureViewHandle> CreateTextureView(TextureHandle texture,
        TextureViewDesc desc)
    {
        if (m_textures.Get(texture) == null)
        {
            return ErrorCode.Unknown;
        }

        NullTextureView view = new NullTextureView();
        view.Initialize(texture, desc);
        TextureViewHandle handle = m_views.Add(view, desc.Label);
        if (!handle.IsValid)
        {
            return ErrorCode.Unknown;
        }

        return handle;
    }

    public Result<SamplerHandle> CreateSampler(SamplerDesc desc)
    {
        NullSampler sampler = new NullSampler();
        sampler.Initialize(desc);
        SamplerHandle handle = m_samplers.Add(sampler, desc.Label);
        if (!handle.IsValid)
        {
            return ErrorCode.Unknown;
        }

        return handle;
    }

    public Result<ShaderModuleHandle> CreateShaderModule(ShaderModuleDesc desc) =>
        m_shaderModules.AddOrFree(new NullShaderModule(desc.EntryPoint), desc.Label);

    public Result<BindGroupLayoutHandle> CreateBindGroupLayout(BindGroupLayoutDesc desc) =>
        m_bindGroupLayouts.AddOrFree(new NullBindGroupLayout(desc.Entries.Span), desc.Label);

    /// Refused against a layout that is not live.
    public Result<BindGroupHandle> CreateBindGroup(BindGroupDesc desc)
    {
        if (m_bindGroupLayouts.Get(desc.Layout) == null)
        {
            return ErrorCode.Unknown;
        }

        NullBindGroup group = new NullBindGroup();
        group.Initialize(desc.Entries.Span, desc.Layout);
        return m_bindGroups.AddOrFree(group, desc.Label);
    }

    public Result<PipelineLayoutHandle> CreatePipelineLayout(PipelineLayoutDesc desc) =>
        m_pipelineLayouts.AddOrFree(new NullPipelineLayout(), desc.Label);

    public Result<PipelineCacheHandle> CreatePipelineCache(PipelineCacheDesc desc) =>
        m_pipelineCaches.AddOrFree(new NullPipelineCache(), desc.Label);

    public Result<RenderPipelineHandle> CreateRenderPipeline(RenderPipelineDesc desc)
    {
        NullRenderPipeline pipeline = new NullRenderPipeline
        {
            Layout = m_pipelineLayouts.Get(desc.Layout)!,
            Primitive = desc.Primitive,
            Multisample = desc.Multisample,
            ColorTargets = desc.Fragment?.Targets.ToArray() ?? [],
        };

        return m_renderPipelines.AddOrFree(pipeline, desc.Label);
    }

    public Result<ComputePipelineHandle> CreateComputePipeline(ComputePipelineDesc desc)
    {
        NullComputePipeline pipeline = new NullComputePipeline
        {
            Layout = m_pipelineLayouts.Get(desc.Layout)!,
        };

        return m_computePipelines.AddOrFree(pipeline, desc.Label);
    }

    public Result<ICommandPool> CreateCommandPool(QueueType queueType) =>
        Result<ICommandPool>.Ok(new NullCommandPool(m_counters, m_tracker, m_renderPipelines));

    public Result<IFence> CreateFence(ulong initialValue)
    {
        NullFence fence = new NullFence();
        fence.Signal(initialValue);
        return Result<IFence>.Ok(fence);
    }

    public Result<QuerySetHandle> CreateQuerySet(QuerySetDesc desc)
    {
        NullQuerySet querySet = new NullQuerySet();
        querySet.Initialize(desc);
        return m_querySets.AddOrFree(querySet, desc.Label);
    }

    public Result<ISwapChain> CreateSwapChain(ISurface surface, SwapChainDesc desc)
    {
        if (RefusePresentMode && (desc.PresentMode == RefusedPresentMode))
        {
            return ErrorCode.Unknown;
        }

        NullSwapChain swapChain = new NullSwapChain();
        swapChain.Initialize(this, desc,
            desc.PreRotate ? DisplayTurn : ContentRotation.None);
        return Result<ISwapChain>.Ok(swapChain);
    }

    // ---- buffers ----

    public BufferDesc? Describe(BufferHandle buffer) => m_buffers.Get(buffer)?.Desc;

    public void* Map(BufferHandle buffer)
    {
        NullBuffer? held = m_buffers.Get(buffer);
        return (held == null) ? null : held.Map();
    }

    public void Unmap(BufferHandle buffer) => m_buffers.Get(buffer)?.Unmap();

    /// Nothing to flush: the mapping is the buffer's own memory.
    public void FlushRange(BufferHandle buffer, ulong offset, ulong size)
    {
    }

    // ---- textures, views and samplers ----

    public TextureDesc? Describe(TextureHandle texture) => m_textures.Get(texture)?.Desc;

    public TextureViewDesc? Describe(TextureViewHandle view) => m_views.Get(view)?.Desc;

    public bool IsLive(TextureViewHandle view) => m_views.Find(view) != null;

    public TextureHandle TextureOf(TextureViewHandle view)
    {
        NullTextureView? held = m_views.Get(view);
        return (held != null) ? held.Texture : TextureHandle.Invalid;
    }

    public SamplerDesc? Describe(SamplerHandle sampler) => m_samplers.Get(sampler)?.Desc;

    // ---- shaders, bindings, pipelines and queries ----

    public string? EntryPointOf(ShaderModuleHandle module) =>
        m_shaderModules.Get(module)?.EntryPoint;

    public ReadOnlySpan<BindGroupLayoutEntry> LayoutEntries(BindGroupLayoutHandle layout)
    {
        NullBindGroupLayout? held = m_bindGroupLayouts.Get(layout);
        return (held != null) ? held.Entries : default;
    }

    public BindGroupLayoutHandle LayoutOf(BindGroupHandle group)
    {
        NullBindGroup? held = m_bindGroups.Get(group);
        return (held != null) ? held.LayoutHandle : BindGroupLayoutHandle.Invalid;
    }

    public void UpdateBindless(BindGroupHandle group,
        ReadOnlySpan<BindlessUpdateEntry> entries) =>
        m_bindGroups.Get(group)?.UpdateBindless(entries);

    public uint PipelineCacheDataSize(PipelineCacheHandle cache) =>
        m_pipelineCaches.Get(cache)?.GetDataSize() ?? 0;

    public Result PipelineCacheData(PipelineCacheHandle cache, Span<byte> outData)
    {
        NullPipelineCache? held = m_pipelineCaches.Get(cache);
        return (held != null) ? held.GetData(outData) : ErrorCode.Unknown;
    }

    public QuerySetDesc? Describe(QuerySetHandle querySet) => m_querySets.Get(querySet)?.Desc;

    public ulong DeviceAddress(AccelStructHandle accelStruct) =>
        m_accelStructs.Get(accelStruct)?.DeviceAddress ?? 0;

    /// The null backend's own bind group a handle names, or null: for tests that read what it was
    /// made with.
    public NullBindGroup? BindGroupOf(BindGroupHandle group) => m_bindGroups.Get(group);

    /// The null backend's own render pipeline a handle names, or null: for tests that read what it
    /// was made with.
    public NullRenderPipeline? RenderPipelineOf(RenderPipelineHandle pipeline) =>
        m_renderPipelines.Get(pipeline);

    // ---- labels ----

    public string GetLabel(BufferHandle buffer) => m_buffers.GetLabel(buffer);

    public string GetLabel(TextureHandle texture) => m_textures.GetLabel(texture);

    public string GetLabel(TextureViewHandle view) => m_views.GetLabel(view);

    public string GetLabel(SamplerHandle sampler) => m_samplers.GetLabel(sampler);

    public string GetLabel(ShaderModuleHandle module) => m_shaderModules.GetLabel(module);

    public string GetLabel(BindGroupLayoutHandle layout) => m_bindGroupLayouts.GetLabel(layout);

    public string GetLabel(BindGroupHandle group) => m_bindGroups.GetLabel(group);

    public string GetLabel(PipelineLayoutHandle layout) => m_pipelineLayouts.GetLabel(layout);

    public string GetLabel(PipelineCacheHandle cache) => m_pipelineCaches.GetLabel(cache);

    public string GetLabel(RenderPipelineHandle pipeline) =>
        m_renderPipelines.GetLabel(pipeline);

    public string GetLabel(ComputePipelineHandle pipeline) =>
        m_computePipelines.GetLabel(pipeline);

    public string GetLabel(MeshPipelineHandle pipeline) => m_meshPipelines.GetLabel(pipeline);

    public string GetLabel(QuerySetHandle querySet) => m_querySets.GetLabel(querySet);

    public string GetLabel(AccelStructHandle accelStruct) =>
        m_accelStructs.GetLabel(accelStruct);

    public string GetLabel(RayTracingPipelineHandle pipeline) =>
        m_rayTracingPipelines.GetLabel(pipeline);

    // ---- destruction ----
    //
    // Each nulls the caller's handle as well as freeing, so a stale variable cannot be used again.

    /// Stale at once; freed as soon as no open recording began before it (submissions complete as
    /// they are made).
    public void DestroyBuffer(ref BufferHandle buffer) => Retire(m_buffers, ref buffer);

    public void DestroyTexture(ref TextureHandle texture) => Retire(m_textures, ref texture);

    public void DestroyTextureView(ref TextureViewHandle view) => Retire(m_views, ref view);

    public void DestroySampler(ref SamplerHandle sampler) => Retire(m_samplers, ref sampler);

    public void DestroyShaderModule(ref ShaderModuleHandle module) =>
        Retire(m_shaderModules, ref module);

    public void DestroyBindGroupLayout(ref BindGroupLayoutHandle layout) =>
        Retire(m_bindGroupLayouts, ref layout);

    public void DestroyBindGroup(ref BindGroupHandle group) => Retire(m_bindGroups, ref group);

    public void DestroyPipelineLayout(ref PipelineLayoutHandle layout) =>
        Retire(m_pipelineLayouts, ref layout);

    public void DestroyPipelineCache(ref PipelineCacheHandle cache) =>
        Retire(m_pipelineCaches, ref cache);

    public void DestroyRenderPipeline(ref RenderPipelineHandle pipeline) =>
        Retire(m_renderPipelines, ref pipeline);

    public void DestroyComputePipeline(ref ComputePipelineHandle pipeline) =>
        Retire(m_computePipelines, ref pipeline);

    public void DestroyCommandPool(ref ICommandPool? pool)
    {
        // What the Beef's destructor did: the pool's recordings end with it.
        (pool as NullCommandPool)?.Discard();
        pool = null;
    }

    public void DestroyFence(ref IFence? fence) => fence = null;

    public void DestroyQuerySet(ref QuerySetHandle querySet) => Retire(m_querySets, ref querySet);

    public void DestroySwapChain(ref ISwapChain? swapChain)
    {
        // Its images go back out of this device's tables, which the Beef's destructor did.
        (swapChain as NullSwapChain)?.Release();
        swapChain = null;
    }

    /// A NO-OP, as in Vulkan: the BACKEND owns its surfaces and frees them with itself.
    public void DestroySurface(ref ISurface? surface) => surface = null;

    // ---- extensions ----
    //
    // The null backend SUPPORTS these, unlike the interface defaults that refuse. A stub exists so
    // a mesh shader or ray tracing path can be exercised where no hardware does it, and refusing
    // here would make that path untestable.

    public Result<MeshPipelineHandle> CreateMeshPipeline(MeshPipelineDesc desc)
    {
        NullMeshPipeline pipeline = new NullMeshPipeline
        {
            Layout = m_pipelineLayouts.Get(desc.Layout)!,
        };

        return m_meshPipelines.AddOrFree(pipeline, desc.Label);
    }

    public void DestroyMeshPipeline(ref MeshPipelineHandle pipeline) =>
        Retire(m_meshPipelines, ref pipeline);

    public Result<AccelStructHandle> CreateAccelStruct(AccelStructDesc desc)
    {
        NullAccelStruct accelStruct = new NullAccelStruct();
        accelStruct.Initialize(desc);
        return m_accelStructs.AddOrFree(accelStruct, desc.Label);
    }

    public void DestroyAccelStruct(ref AccelStructHandle accelStruct) =>
        Retire(m_accelStructs, ref accelStruct);

    public Result<RayTracingPipelineHandle> CreateRayTracingPipeline(
        RayTracingPipelineDesc desc)
    {
        NullRayTracingPipeline pipeline = new NullRayTracingPipeline
        {
            Layout = m_pipelineLayouts.Get(desc.Layout)!,
        };

        return m_rayTracingPipelines.AddOrFree(pipeline, desc.Label);
    }

    public void DestroyRayTracingPipeline(ref RayTracingPipelineHandle pipeline) =>
        Retire(m_rayTracingPipelines, ref pipeline);

    /// Writes zeroes. A shader binding table built from these addresses nothing, which is right
    /// for a backend that traces no rays, and the caller's sizing arithmetic is still exercised.
    public Result GetShaderGroupHandles(RayTracingPipelineHandle pipeline, uint firstGroup,
        uint groupCount, Span<byte> outData)
    {
        outData.Clear();
        return Result.Ok;
    }

    // ---- lifecycle ----

    /// A null device cannot be lost: there is no driver to reset and no hardware to hang.
    public bool IsLost() => false;

    public void WaitIdle() => WaitCount++;

    /// The adapter that made it owns it, so this does nothing. Freeing itself here would double
    /// free when the backend goes down.
    public void Destroy()
    {
    }

    /// Frees everything left while the counters it reports to are still here; views before the
    /// textures they are of. This is the Beef destructor, which the ADAPTER calls as it goes,
    /// since a C# finalizer may not touch the tables it would free.
    public void Dispose()
    {
        m_rayTracingPipelines.FreeAll();
        m_accelStructs.FreeAll();
        m_querySets.FreeAll();
        m_meshPipelines.FreeAll();
        m_computePipelines.FreeAll();
        m_renderPipelines.FreeAll();
        m_pipelineCaches.FreeAll();
        m_pipelineLayouts.FreeAll();
        m_bindGroups.FreeAll();
        m_bindGroupLayouts.FreeAll();
        m_shaderModules.FreeAll();
        m_samplers.FreeAll();
        m_views.FreeAll();
        m_textures.FreeAll();
        m_buffers.FreeAll();
        m_tracker.FreeAll();
    }

    /// Stale at once; freed as soon as no open recording began before it.
    private void Retire<TTag, TImpl>(ResourceTable<TTag, TImpl> table, ref Handle<TTag> handle)
        where TImpl : class
    {
        if (table.Retire(ref handle))
        {
            CollectRetired();
        }
    }

    private void FreeBuffer(object held)
    {
        NullBuffer buffer = (NullBuffer)held;
        m_counters.BufferFreed(buffer.Desc.Size);
        buffer.Dispose();
    }

    private void FreeTexture(object held)
    {
        NullTexture texture = (NullTexture)held;
        m_counters.TextureFreed(DeviceCounterBlock.EstimateTextureBytes(texture.Desc),
            DeviceCounterBlock.CountsAsRenderTarget(texture.Desc));
    }

    /// Nothing to free: the GC takes it once the table lets go. The Beef deleted it here.
    private static void FreeObject(object held)
    {
    }
}
