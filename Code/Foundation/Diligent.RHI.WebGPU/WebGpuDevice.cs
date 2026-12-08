using System;
using System.Runtime.InteropServices;
using Diligent.Core;
using Wgpu;

namespace Diligent.RHI.WebGPU;

/// The device.
///
/// Handles the device and queue lifecycle (creation, the loss latch, WaitIdle, fences,
/// destruction) and is the factory for everything else. A factory WebGPU cannot support
/// returns an HONEST error: callers get failures, never silent fakes.
public sealed unsafe class WebGpuDevice : IDevice, IDisposable
{
    private readonly WGPUInstance* m_instance;
    private readonly WGPUAdapter* m_adapter;
    private WGPUDevice* m_device;
    private DeviceFeatures m_features = new DeviceFeatures();

    private readonly WebGpuBlitHelper m_blitHelper = new WebGpuBlitHelper();
    private readonly WebGpuBufferRegistry m_bufferRegistry = new WebGpuBufferRegistry();

    /// What its encoders recorded and its resources hold (IDevice.Counters).
    private readonly DeviceCounterBlock m_counters = new DeviceCounterBlock();

    /// The tracker its buffer table retires through. No recordings are registered: what an
    /// encoder recorded and what a submission uses hold their own references, so a destroyed
    /// buffer is freed at once (see DestroyBuffer).
    private readonly SubmissionTracker m_tracker = new SubmissionTracker();

    /// Its buffers by handle; encoders, bind groups and transfer batches look their handles up
    /// in it as they record.
    private readonly WebGpuTables m_tables;

    // ONE WebGPU queue, three RHI typed views of it. See WebGpuQueue.
    private readonly WebGpuQueue m_graphicsQueue = new WebGpuQueue();
    private readonly WebGpuQueue m_computeQueue = new WebGpuQueue();
    private readonly WebGpuQueue m_transferQueue = new WebGpuQueue();

    /// The adapter's lost callback record and the handle keeping it alive for the callback.
    /// OWNED from AdoptLostRoute onward.
    private WebGpuDeviceLostRoute? m_lostRoute;
    private GCHandle m_lostRouteHandle;

    private bool m_lost;
    private bool m_immediatesSupported;
    private bool m_forceUniformPushConstants;

    /// ENV_WEBGPU_WGSL: take the browser's WGSL path on desktop.
    private readonly bool m_forceWgsl;
    private bool m_destroyed;

    public WGPUDevice* Handle => m_device;

    public WGPUInstance* Instance => m_instance;

    public WebGpuBlitHelper BlitHelper => m_blitHelper;

    /// Its tables: the swapchain's images join them while it holds them.
    public WebGpuTables Tables => m_tables;

    public WebGpuDevice(WGPUInstance* instance, WGPUAdapter* adapter, WGPUDevice* device)
    {
        m_instance = instance;
        m_adapter = adapter;
        m_device = device;

        // The free functions are INSTANCE methods, so the `void* context` the Beef carried
        // beside each one is gone: a C# delegate closes over this device, which is what
        // VulkanTables does too.
        m_tables = new WebGpuTables(m_tracker, FreeBuffer, FreeTexture, FreeObject);

        WGPUQueue* queue = WgpuNative.wgpuDeviceGetQueue(m_device);
        m_graphicsQueue.Initialize(instance, device, queue, QueueType.Graphics,
            m_bufferRegistry);
        m_computeQueue.Initialize(instance, device, queue, QueueType.Compute, m_bufferRegistry);
        m_transferQueue.Initialize(instance, device, queue, QueueType.Transfer,
            m_bufferRegistry);
        m_graphicsQueue.Counters = m_counters;
        m_computeQueue.Counters = m_counters;
        m_transferQueue.Counters = m_counters;
        m_graphicsQueue.Tables = m_tables;
        m_computeQueue.Tables = m_tables;
        m_transferQueue.Tables = m_tables;
        m_blitHelper.Initialize(device);

        // DEBUG: force the FULL browser shader path on desktop wgpu-native, WGSL text AND
        // push constant emulation. See PreferredShaderFormat. The WGSL cook always emulates
        // push constants, browsers rejecting var<push_constant>, so the layout has to emulate
        // too or the emulated group N binding zero block mismatches a layout built for native
        // immediates.
        m_forceWgsl = Environment.GetEnvironmentVariable("ENV_WEBGPU_WGSL") != null;
        if (m_forceWgsl)
        {
            m_forceUniformPushConstants = true;
        }

        // Said out loud, the way the swapchain names its format: which shader path a run took
        // is otherwise invisible.
        //
        // This is what the device PREFERS, which is not always what it is handed. The shader
        // system honours it only on the cooked pack path; its on demand compile emits SPIR-V
        // for anything that is not DX12, whatever this says. So a forced WGSL run with no pack
        // present still runs SPIR-V, and only works because ingestion is available, which it
        // will not be in a browser.
        string prefers = m_forceWgsl
            ? "WGSL with push constants emulated (ENV_WEBGPU_WGSL)"
            : ((PreferredShaderFormat == ShaderFormat.SpirV) ? "SPIR-V" : "WGSL");
        string ingestion = WebGpuApi.SpirvIngestion ? "available" : "unavailable";
        Console.WriteLine($"[webgpu] shaders: prefers {prefers} (SPIR-V ingestion {ingestion})");
    }

    /// The device lost callback, registered at creation by the adapter, lands here.
    public void MarkLost() => m_lost = true;

    /// Takes ownership of the adapter's lost callback record and the handle that keeps it
    /// reachable from native code. Released in Destroy, after the wgpu device is released and
    /// pending callbacks are flushed; see the ordering note there.
    public void AdoptLostRoute(WebGpuDeviceLostRoute route, GCHandle handle)
    {
        m_lostRoute = route;
        m_lostRouteHandle = handle;
    }

    /// Set by the adapter: whether the device carries the Immediates feature, which is push
    /// constant support. A pipeline layout with ranges fails without it.
    public void SetImmediatesSupported(bool supported) => m_immediatesSupported = supported;

    /// Set by the adapter, which stamps what the adapter reported.
    public void SetFeatures(DeviceFeatures features) => m_features = features;

    /// Forces the uniform buffer push constant fallback even where immediates exist. Web
    /// always emulates, Dawn having no immediates, and this lets a desktop test exercise the
    /// same path against a real GPU. See WebGpuPipelineLayout and the pass encoders.
    public void SetForceUniformPushConstants(bool force) =>
        m_forceUniformPushConstants = force;

    /// Whether push constants are emulated as a bound uniform buffer on this device (no
    /// immediates, or the fallback forced) rather than issued through SetImmediates.
    public bool EmulatesPushConstants => m_forceUniformPushConstants || !m_immediatesSupported;

    public DeviceType Type => DeviceType.WebGPU;

    public DeviceFeatures Features => m_features;

    /// SPIR-V ingestion is a wgpu-native instance feature that a browser never exposes, so
    /// there the cook has to feed WGSL text instead.
    ///
    /// DEBUG override: ENV_WEBGPU_WGSL forces the WGSL path on desktop wgpu-native, so a
    /// desktop run exercises the EXACT browser shaders, WGSL through naga's frontend, instead
    /// of SPIR-V ingestion. A faithful, fast repro for a web render bug. Needs a WGSL shader
    /// pack.
    public ShaderFormat PreferredShaderFormat => m_forceWgsl
        ? ShaderFormat.WGSL
        : (WebGpuApi.SpirvIngestion ? ShaderFormat.SpirV : ShaderFormat.WGSL);

    /// False: WebGPU's raster orientation matches Vulkan's on BOTH shader paths, which the
    /// render backend probes prove. wgpu's runtime SPIR-V frontend applies no clip space
    /// adjustment, and the WGSL cook passes naga --keep-coordinate-space so the cooked WGSL
    /// carries the same convention. No pass needs a Y compensation on this backend.
    public bool NeedsClipSpaceYFlip => false;

    public DeviceCounters Counters() => m_counters.Snapshot();

    /// WebGPU has no way to ask the driver.
    public bool MemoryBudget(out ulong budgetBytes, out ulong usedBytes)
    {
        budgetBytes = 0;
        usedBytes = 0;
        return false;
    }

    /// No pipeline statistics on WebGPU: a statistics result takes no room and reads as
    /// nought.
    public uint QueryResultSize(QueryType type) =>
        (type == QueryType.PipelineStatistics) ? 0u : 8u;

    public PipelineStatistics DecodePipelineStatistics(ReadOnlySpan<byte> result) =>
        new PipelineStatistics();

    // Ray tracing has no WebGPU shape at all, so the handle sizes are zero and every creation
    // path takes IDevice's refusing default.
    public uint ShaderGroupHandleSize => 0;

    public uint ShaderGroupHandleAlignment => 0;

    public uint ShaderGroupBaseAlignment => 0;

    // ---- queries ----
    /// The interface declares this non-nullable, so an index past the first answers the
    /// graphics queue rather than null: there is only ever one, and the Beef's null would not
    /// satisfy the C# contract.
    public IQueue GetQueue(QueueType type, uint index = 0) => type switch
    {
        QueueType.Compute => m_computeQueue,
        QueueType.Transfer => m_transferQueue,
        _ => m_graphicsQueue,
    };

    public uint GetQueueCount(QueueType type) => 1;

    /// WebGPU guarantees 4x for the colour and depth formats the renderer uses; 8x is not a
    /// WebGPU capability. So the engine's ceiling is always available here.
    public uint MaxColorDepthSampleCount => 4;

    /// WebGPU guarantees ONLY 1 and 4 for the renderer's colour and depth formats. 2x is NOT
    /// guaranteed (it needs the adapter specific format features, which are not enabled) so
    /// creating a 2 sample texture or pipeline aborts the device. Callers snap 2x to 1x off
    /// this.
    public bool SupportsSampleCount(uint count) => (count == 1) || (count == 4);

    public FormatSupport GetFormatSupport(TextureFormat format)
    {
        // WebGPU's per format capabilities are SPEC tables rather than driver queries, so this
        // encodes the classes the renderer asks about.
        switch (format)
        {
            case TextureFormat.Undefined:
                return FormatSupport.Unsupported;

            // Depth and stencil family.
            case TextureFormat.Depth16Unorm:
            case TextureFormat.Depth24Plus:
            case TextureFormat.Depth24PlusStencil8:
            case TextureFormat.Depth32Float:
            case TextureFormat.Depth32FloatStencil8:
            case TextureFormat.Stencil8:
                return FormatSupport.Texture | FormatSupport.DepthStencil;

            // BC block formats: sampled only, feature gated.
            case TextureFormat.BC1RGBAUnorm:
            case TextureFormat.BC1RGBAUnormSrgb:
            case TextureFormat.BC2RGBAUnorm:
            case TextureFormat.BC2RGBAUnormSrgb:
            case TextureFormat.BC3RGBAUnorm:
            case TextureFormat.BC3RGBAUnormSrgb:
            case TextureFormat.BC4RUnorm:
            case TextureFormat.BC4RSnorm:
            case TextureFormat.BC5RGUnorm:
            case TextureFormat.BC5RGSnorm:
            case TextureFormat.BC6HRGBUfloat:
            case TextureFormat.BC6HRGBFloat:
            case TextureFormat.BC7RGBAUnorm:
            case TextureFormat.BC7RGBAUnormSrgb:
                return m_features.TextureCompressionBC
                    ? (FormatSupport.Texture | FormatSupport.LinearFilter)
                    : FormatSupport.Unsupported;

            // ASTC block formats, which is the mobile browser family: sampled only, feature
            // gated.
            case TextureFormat.ASTC4x4Unorm:
            case TextureFormat.ASTC4x4UnormSrgb:
            case TextureFormat.ASTC5x5Unorm:
            case TextureFormat.ASTC5x5UnormSrgb:
            case TextureFormat.ASTC6x6Unorm:
            case TextureFormat.ASTC6x6UnormSrgb:
            case TextureFormat.ASTC8x8Unorm:
            case TextureFormat.ASTC8x8UnormSrgb:
                return m_features.TextureCompressionASTC
                    ? (FormatSupport.Texture | FormatSupport.LinearFilter)
                    : FormatSupport.Unsupported;

            // 16 bit norm formats have no core WebGPU equivalent at all.
            case TextureFormat.RGBA16Unorm:
            case TextureFormat.RGBA16Snorm:
                return FormatSupport.Unsupported;

            // 32 bit float family: renderable and storage, NOT filterable in core.
            case TextureFormat.R32Float:
            case TextureFormat.RG32Float:
            case TextureFormat.RGBA32Float:
                return FormatSupport.Texture | FormatSupport.ColorAttachment
                    | FormatSupport.StorageTexture;

            // Integer formats: renderable, never blendable or filterable.
            case TextureFormat.R8Uint:
            case TextureFormat.R8Sint:
            case TextureFormat.R16Uint:
            case TextureFormat.R16Sint:
            case TextureFormat.R32Uint:
            case TextureFormat.R32Sint:
            case TextureFormat.RG8Uint:
            case TextureFormat.RG8Sint:
            case TextureFormat.RG16Uint:
            case TextureFormat.RG16Sint:
            case TextureFormat.RG32Uint:
            case TextureFormat.RG32Sint:
            case TextureFormat.RGBA8Uint:
            case TextureFormat.RGBA8Sint:
            case TextureFormat.RGBA16Uint:
            case TextureFormat.RGBA16Sint:
            case TextureFormat.RGBA32Uint:
            case TextureFormat.RGBA32Sint:
            case TextureFormat.RGB10A2Uint:
                return FormatSupport.Texture | FormatSupport.ColorAttachment;

            // Snorm, shared exponent and packed float oddballs: sampled and filterable.
            // RG11B10 is additionally renderable through a feature on some runtimes, so this
            // stays conservatively sampled only.
            case TextureFormat.R8Snorm:
            case TextureFormat.RG8Snorm:
            case TextureFormat.RGBA8Snorm:
            case TextureFormat.RGB9E5Float:
            case TextureFormat.RG11B10Float:
                return FormatSupport.Texture | FormatSupport.LinearFilter;

            // Everything else in the RHI's list is the classic filterable, renderable,
            // blendable colour family.
            default:
                return FormatSupport.Texture | FormatSupport.ColorAttachment
                    | FormatSupport.BlendableColor | FormatSupport.LinearFilter;
        }
    }

    // ---- creation ----
    public Result<BufferHandle> CreateBuffer(BufferDesc desc)
    {
        WebGpuBuffer buffer = new WebGpuBuffer();
        if (buffer.Initialize(m_instance, m_device, m_graphicsQueue.Handle, desc).IsError)
        {
            buffer.Destroy();
            return Result<BufferHandle>.Fail(ErrorCode.Unknown);
        }

        BufferHandle handle = m_tables.Buffers.Add(buffer, desc.Label);
        if (!handle.IsValid)
        {
            buffer.Destroy();
            return Result<BufferHandle>.Fail(ErrorCode.Unknown);
        }

        m_bufferRegistry.Add(buffer);
        m_counters.BufferMade(desc.Size);
        return Result<BufferHandle>.Ok(handle);
    }

    // ---- buffers ----

    /// The backend's own buffer a handle names, or null: for tests that read its state (its
    /// shadow's uploads).
    public WebGpuBuffer? BufferOf(BufferHandle buffer) => m_tables.Buffers.Get(buffer);

    public BufferDesc? Describe(BufferHandle buffer) => m_tables.Buffers.Get(buffer)?.Desc;

    public void* Map(BufferHandle buffer)
    {
        WebGpuBuffer? held = m_tables.Buffers.Get(buffer);
        return (held != null) ? held.Map() : null;
    }

    public void Unmap(BufferHandle buffer) => m_tables.Buffers.Get(buffer)?.Unmap();

    public void FlushRange(BufferHandle buffer, ulong offset, ulong size) =>
        m_tables.Buffers.Get(buffer)?.FlushRange(offset, size);

    public Result<TextureHandle> CreateTexture(TextureDesc desc)
    {
        WebGpuTexture texture = new WebGpuTexture();
        if (texture.Initialize(m_device, desc).IsError)
        {
            texture.Destroy();
            return Result<TextureHandle>.Fail(ErrorCode.Unknown);
        }

        TextureHandle handle = m_tables.Textures.Add(texture, desc.Label);
        if (!handle.IsValid)
        {
            texture.Destroy();
            return Result<TextureHandle>.Fail(ErrorCode.Unknown);
        }

        m_counters.TextureMade(DeviceCounterBlock.EstimateTextureBytes(desc),
            DeviceCounterBlock.CountsAsRenderTarget(desc));
        return Result<TextureHandle>.Ok(handle);
    }

    /// Refused for a texture that is not live.
    public Result<TextureViewHandle> CreateTextureView(TextureHandle texture,
        TextureViewDesc desc)
    {
        WebGpuTexture? wgpuTexture = m_tables.Textures.Get(texture);
        if (wgpuTexture == null)
        {
            return Result<TextureViewHandle>.Fail(ErrorCode.Unknown);
        }

        WebGpuTextureView view = new WebGpuTextureView();
        if (view.Initialize(wgpuTexture.Handle, texture, wgpuTexture.Desc, desc).IsError)
        {
            view.Destroy();
            return Result<TextureViewHandle>.Fail(ErrorCode.Unknown);
        }

        TextureViewHandle handle = m_tables.Views.Add(view, desc.Label);
        if (!handle.IsValid)
        {
            view.Destroy();
            return Result<TextureViewHandle>.Fail(ErrorCode.Unknown);
        }

        return Result<TextureViewHandle>.Ok(handle);
    }

    public Result<SamplerHandle> CreateSampler(SamplerDesc desc)
    {
        WebGpuSampler sampler = new WebGpuSampler();
        if (sampler.Initialize(m_device, desc).IsError)
        {
            sampler.Destroy();
            return Result<SamplerHandle>.Fail(ErrorCode.Unknown);
        }

        SamplerHandle handle = m_tables.Samplers.Add(sampler, desc.Label);
        if (!handle.IsValid)
        {
            sampler.Destroy();
            return Result<SamplerHandle>.Fail(ErrorCode.Unknown);
        }

        return Result<SamplerHandle>.Ok(handle);
    }

    // ---- shaders, bindings, pipelines and queries ----

    public string? EntryPointOf(ShaderModuleHandle module) =>
        m_tables.ShaderModules.Get(module)?.EntryPoint;

    public ReadOnlySpan<BindGroupLayoutEntry> LayoutEntries(BindGroupLayoutHandle layout)
    {
        WebGpuBindGroupLayout? held = m_tables.BindGroupLayouts.Get(layout);
        return (held != null) ? held.Entries : default;
    }

    public BindGroupLayoutHandle LayoutOf(BindGroupHandle group)
    {
        WebGpuBindGroup? held = m_tables.BindGroups.Get(group);
        return (held != null) ? held.LayoutHandle : BindGroupLayoutHandle.Invalid;
    }

    public void UpdateBindless(BindGroupHandle group,
        ReadOnlySpan<BindlessUpdateEntry> entries) =>
        m_tables.BindGroups.Get(group)?.UpdateBindless(entries);

    public uint PipelineCacheDataSize(PipelineCacheHandle cache)
    {
        WebGpuPipelineCache? held = m_tables.PipelineCaches.Get(cache);
        return (held != null) ? held.GetDataSize() : 0;
    }

    public Result PipelineCacheData(PipelineCacheHandle cache, Span<byte> outData)
    {
        WebGpuPipelineCache? held = m_tables.PipelineCaches.Get(cache);
        return (held != null) ? held.GetData(outData) : Result.Fail(ErrorCode.Unknown);
    }

    public QuerySetDesc? Describe(QuerySetHandle querySet) =>
        m_tables.QuerySets.Get(querySet)?.Desc;

    /// No acceleration structures here.
    public ulong DeviceAddress(AccelStructHandle accelStruct) => 0;

    // ---- textures, views and samplers ----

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

    /// None made here.
    public string GetLabel(MeshPipelineHandle pipeline) => string.Empty;

    public string GetLabel(QuerySetHandle querySet) => m_tables.QuerySets.GetLabel(querySet);

    /// None made here.
    public string GetLabel(AccelStructHandle accelStruct) => string.Empty;

    /// None made here.
    public string GetLabel(RayTracingPipelineHandle pipeline) => string.Empty;

    public TextureHandle TextureOf(TextureViewHandle view)
    {
        WebGpuTextureView? held = m_tables.Views.Get(view);
        return (held != null) ? held.Texture : TextureHandle.Invalid;
    }

    public SamplerDesc? Describe(SamplerHandle sampler) =>
        m_tables.Samplers.Get(sampler)?.Desc;

    public Result<ShaderModuleHandle> CreateShaderModule(ShaderModuleDesc desc)
    {
        WebGpuShaderModule module = new WebGpuShaderModule();
        if (module.Initialize(m_device, desc).IsError)
        {
            module.Destroy();
            return Result<ShaderModuleHandle>.Fail(ErrorCode.Unknown);
        }

        return m_tables.ShaderModules.AddOrFree(module, desc.Label);
    }

    public Result<BindGroupLayoutHandle> CreateBindGroupLayout(BindGroupLayoutDesc desc)
    {
        WebGpuBindGroupLayout layout = new WebGpuBindGroupLayout();
        if (layout.Initialize(m_device, desc).IsError)
        {
            layout.Destroy();
            return Result<BindGroupLayoutHandle>.Fail(ErrorCode.Unknown);
        }

        return m_tables.BindGroupLayouts.AddOrFree(layout, desc.Label);
    }

    public Result<BindGroupHandle> CreateBindGroup(BindGroupDesc desc)
    {
        WebGpuBindGroup group = new WebGpuBindGroup
        {
            Tables = m_tables,
        };

        if (group.Initialize(m_device, desc).IsError)
        {
            group.Destroy();
            return Result<BindGroupHandle>.Fail(ErrorCode.Unknown);
        }

        return m_tables.BindGroups.AddOrFree(group, desc.Label);
    }

    public Result<PipelineLayoutHandle> CreatePipelineLayout(PipelineLayoutDesc desc)
    {
        WebGpuPipelineLayout layout = new WebGpuPipelineLayout
        {
            Tables = m_tables,
        };

        if (layout.Initialize(m_device, desc, EmulatesPushConstants).IsError)
        {
            layout.Destroy();
            return Result<PipelineLayoutHandle>.Fail(ErrorCode.Unknown);
        }

        return m_tables.PipelineLayouts.AddOrFree(layout, desc.Label);
    }

    /// No cache object exists in WebGPU, so a benign empty stand in keeps callers happy.
    public Result<PipelineCacheHandle> CreatePipelineCache(PipelineCacheDesc desc) =>
        m_tables.PipelineCaches.AddOrFree(new WebGpuPipelineCache(), desc.Label);

    // WebGPU has no mesh shaders and no ray tracing: each refuses, and a destroy has nothing
    // to let go.
    public Result<MeshPipelineHandle> CreateMeshPipeline(MeshPipelineDesc desc) =>
        Result<MeshPipelineHandle>.Fail(ErrorCode.NotSupported);

    public void DestroyMeshPipeline(ref MeshPipelineHandle pipeline)
    {
    }

    public Result<AccelStructHandle> CreateAccelStruct(AccelStructDesc desc) =>
        Result<AccelStructHandle>.Fail(ErrorCode.NotSupported);

    public void DestroyAccelStruct(ref AccelStructHandle accelStruct)
    {
    }

    public Result<RayTracingPipelineHandle> CreateRayTracingPipeline(
        RayTracingPipelineDesc desc) =>
        Result<RayTracingPipelineHandle>.Fail(ErrorCode.NotSupported);

    public void DestroyRayTracingPipeline(ref RayTracingPipelineHandle pipeline)
    {
    }

    public Result GetShaderGroupHandles(RayTracingPipelineHandle pipeline, uint firstGroup,
        uint groupCount, Span<byte> outData) => Result.Fail(ErrorCode.NotSupported);

    public Result<RenderPipelineHandle> CreateRenderPipeline(RenderPipelineDesc desc)
    {
        WebGpuRenderPipeline pipeline = new WebGpuRenderPipeline
        {
            Tables = m_tables,
        };

        if (pipeline.Initialize(m_device, desc).IsError)
        {
            pipeline.Destroy();
            return Result<RenderPipelineHandle>.Fail(ErrorCode.Unknown);
        }

        return m_tables.RenderPipelines.AddOrFree(pipeline, desc.Label);
    }

    public Result<ComputePipelineHandle> CreateComputePipeline(ComputePipelineDesc desc)
    {
        WebGpuComputePipeline pipeline = new WebGpuComputePipeline
        {
            Tables = m_tables,
        };

        if (pipeline.Initialize(m_device, desc).IsError)
        {
            pipeline.Destroy();
            return Result<ComputePipelineHandle>.Fail(ErrorCode.Unknown);
        }

        return m_tables.ComputePipelines.AddOrFree(pipeline, desc.Label);
    }

    /// Every queue type funnels into the ONE WebGPU queue, so a pool is bookkeeping.
    public Result<ICommandPool> CreateCommandPool(QueueType queueType)
    {
        WebGpuCommandPool pool = new WebGpuCommandPool();
        pool.Initialize(m_device, m_blitHelper);
        pool.Counters = m_counters;
        pool.Tables = m_tables;
        return Result<ICommandPool>.Ok(pool);
    }

    public Result<IFence> CreateFence(ulong initialValue) =>
        Result<IFence>.Ok(new WebGpuFence(m_instance, m_device, initialValue));

    public Result<QuerySetHandle> CreateQuerySet(QuerySetDesc desc)
    {
        WebGpuQuerySet querySet = new WebGpuQuerySet();
        if (querySet.Initialize(m_device, desc).IsError)
        {
            querySet.Destroy();
            return Result<QuerySetHandle>.Fail(ErrorCode.Unknown);
        }

        return m_tables.QuerySets.AddOrFree(querySet, desc.Label);
    }

    public Result<ISwapChain> CreateSwapChain(ISurface surface, SwapChainDesc desc)
    {
        if (surface is not WebGpuSurface wgpuSurface)
        {
            return Result<ISwapChain>.Fail(ErrorCode.Unknown);
        }

        WebGpuSwapChain swapChain = new WebGpuSwapChain
        {
            Tables = m_tables,
        };

        if (swapChain.Initialize(m_adapter, m_device, m_graphicsQueue, wgpuSurface, desc)
            .IsError)
        {
            swapChain.Cleanup();
            return Result<ISwapChain>.Fail(ErrorCode.Unknown);
        }

        return Result<ISwapChain>.Ok(swapChain);
    }

    // ---- destruction ----
    //
    // Every path tolerates the null a failed creation handed out.

    /// WebGPU frees by releasing a reference: what an encoder recorded and what a submission
    /// uses hold their own, so a destroyed buffer goes at once, nothing recorded or submitted
    /// losing it.
    public void DestroyBuffer(ref BufferHandle buffer)
    {
        if (m_tables.Buffers.Retire(ref buffer))
        {
            m_tracker.Collect(default);
        }
    }

    /// As DestroyBuffer: freed at once, since what recorded or submitted work uses holds a
    /// reference of its own.
    public void DestroyTexture(ref TextureHandle texture)
    {
        if (m_tables.Textures.Retire(ref texture))
        {
            m_tracker.Collect(default);
        }
    }

    public void DestroyTextureView(ref TextureViewHandle view)
    {
        if (m_tables.Views.Retire(ref view))
        {
            m_tracker.Collect(default);
        }
    }

    public void DestroySampler(ref SamplerHandle sampler)
    {
        if (m_tables.Samplers.Retire(ref sampler))
        {
            m_tracker.Collect(default);
        }
    }

    public void DestroyShaderModule(ref ShaderModuleHandle module)
    {
        if (m_tables.ShaderModules.Retire(ref module))
        {
            m_tracker.Collect(default);
        }
    }

    public void DestroyBindGroupLayout(ref BindGroupLayoutHandle layout)
    {
        if (m_tables.BindGroupLayouts.Retire(ref layout))
        {
            m_tracker.Collect(default);
        }
    }

    public void DestroyBindGroup(ref BindGroupHandle group)
    {
        if (m_tables.BindGroups.Retire(ref group))
        {
            m_tracker.Collect(default);
        }
    }

    public void DestroyPipelineLayout(ref PipelineLayoutHandle layout)
    {
        if (m_tables.PipelineLayouts.Retire(ref layout))
        {
            m_tracker.Collect(default);
        }
    }

    public void DestroyPipelineCache(ref PipelineCacheHandle cache)
    {
        if (m_tables.PipelineCaches.Retire(ref cache))
        {
            m_tracker.Collect(default);
        }
    }

    public void DestroyRenderPipeline(ref RenderPipelineHandle pipeline)
    {
        if (m_tables.RenderPipelines.Retire(ref pipeline))
        {
            m_tracker.Collect(default);
        }
    }

    public void DestroyComputePipeline(ref ComputePipelineHandle pipeline)
    {
        if (m_tables.ComputePipelines.Retire(ref pipeline))
        {
            m_tracker.Collect(default);
        }
    }

    public void DestroyCommandPool(ref ICommandPool? pool)
    {
        if (pool is WebGpuCommandPool resource)
        {
            resource.Cleanup();
        }

        pool = null;
    }

    public void DestroyFence(ref IFence? fence)
    {
        if (fence is WebGpuFence resource)
        {
            resource.Destroy();
        }

        fence = null;
    }

    public void DestroyQuerySet(ref QuerySetHandle querySet)
    {
        if (m_tables.QuerySets.Retire(ref querySet))
        {
            m_tracker.Collect(default);
        }
    }

    public void DestroySwapChain(ref ISwapChain? swapChain)
    {
        if (swapChain is WebGpuSwapChain resource)
        {
            resource.Cleanup();
        }

        swapChain = null;
    }

    /// Nothing to do, and deliberately so: the BACKEND owns every surface it made and frees
    /// them at its own teardown, the same way the Vulkan backend does. Releasing the surface
    /// here as well is a double free, and a host that calls this before Destroy hits it every
    /// time.
    public void DestroySurface(ref ISurface? surface) => surface = null;

    // ---- lifecycle ----
    public bool IsLost() => m_lost;

    public void WaitIdle()
    {
        // A blocking DevicePoll drains the queue. This is the one place it is allowed to
        // block: WaitIdle waits on everything submitted, so an empty queue returns rather than
        // hanging the way a bare pending map would. On web, where the extension does not
        // exist, the queue wrapper's callback pump does the same job.
        WebGpuApi.NativeOnly.DevicePollWaitIdle(m_device);
    }

    public void Dispose() => Destroy();

    public void Destroy()
    {
        if (m_destroyed)
        {
            return;
        }

        m_destroyed = true;

        // Freed while the WebGPU device still lives.
        m_tables.FreeAll();
        m_tracker.FreeAll();

        m_graphicsQueue.Cleanup();
        m_computeQueue.Cleanup();
        m_transferQueue.Cleanup();

        m_blitHelper.Release();
        WgpuNative.wgpuQueueRelease(m_graphicsQueue.Handle);
        WgpuNative.wgpuDeviceRelease(m_device);

        // The route is released ONLY after the device is released and its pending callbacks
        // are delivered. An orderly release fires the lost callback with reason Destroyed,
        // which never reads the route, and a REAL loss queued before this point is flushed by
        // the pump below, after which no callback can target this device, so the route cannot
        // be read again.
        if (m_lostRoute != null)
        {
            WgpuNative.wgpuInstanceProcessEvents(m_instance);
            m_lostRoute = null;

            if (m_lostRouteHandle.IsAllocated)
            {
                m_lostRouteHandle.Free();
            }
        }

        m_tables.Dispose();
        m_device = null;
    }

    private void FreeBuffer(object held)
    {
        WebGpuBuffer buffer = (WebGpuBuffer)held;
        m_bufferRegistry.Remove(buffer);
        m_counters.BufferFreed(buffer.Desc.Size);
        buffer.Destroy();
    }

    private void FreeTexture(object held)
    {
        WebGpuTexture texture = (WebGpuTexture)held;
        m_counters.TextureFreed(DeviceCounterBlock.EstimateTextureBytes(texture.Desc),
            DeviceCounterBlock.CountsAsRenderTarget(texture.Desc));
        texture.Destroy();
    }

    /// Anything past the first two: each releases its own WebGPU object.
    ///
    /// Beef's counterpart simply `delete`d the object and let its destructor do the release.
    /// Nothing here has a destructor, so the release is called by name, and the type is asked
    /// rather than assumed: one table's free function serves ten kinds.
    private void FreeObject(object held)
    {
        switch (held)
        {
            case WebGpuTextureView view:
                view.Destroy();
                break;

            case WebGpuSampler sampler:
                sampler.Destroy();
                break;

            case WebGpuShaderModule module:
                module.Destroy();
                break;

            case WebGpuBindGroupLayout layout:
                layout.Destroy();
                break;

            case WebGpuBindGroup group:
                group.Destroy();
                break;

            case WebGpuPipelineLayout layout:
                layout.Destroy();
                break;

            case WebGpuRenderPipeline pipeline:
                pipeline.Destroy();
                break;

            case WebGpuComputePipeline pipeline:
                pipeline.Destroy();
                break;

            case WebGpuQuerySet querySet:
                querySet.Destroy();
                break;

            default:
                // A pipeline cache holds nothing to release.
                break;
        }
    }
}
