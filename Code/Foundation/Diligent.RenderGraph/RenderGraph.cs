using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Profiling;
using Diligent.RHI;

namespace Diligent.RenderGraph;

/// The orchestrator.
///
/// Work is DECLARED as passes with their resource accesses; the graph then works out the
/// dependencies from those declarations, culls whatever nothing consumes, sorts what is left,
/// allocates and pools the transient resources, inserts the barriers, and runs the pass bodies
/// into a command encoder.
///
/// Compile works with NO ENCODER, which is what makes the whole of the graph's logic testable
/// headless: culling, ordering and allocation are decided before a single command is recorded.
///
/// IDisposable where the Beef had a destructor: it owns the transient pool's GPU textures and the
/// deferred deletions, both of which have to go back to the device while it is alive.
public sealed class RenderGraph : IDisposable
{
    private readonly IDevice? m_device;

    private readonly List<RenderGraphResource?> m_resources = [];

    /// Names the resources; a handle's slot is its resource's place in m_resources.
    private readonly HandlePool<RGResourceTag, RenderGraphResource> m_handles = new();
    private readonly List<RenderGraphPass> m_passes = [];

    /// The records of the passes and resources let go at a reset, for the next frame's: a graph is
    /// declared anew every frame, and records made anew each time would be garbage every frame.
    private readonly List<RenderGraphPass> m_freePasses = [];
    private readonly List<RenderGraphResource> m_freeResources = [];

    /// The one builder every pass is declared through; a pass declared inside another's setup gets
    /// its own.
    private PassBuilder? m_builder;
    private bool m_declaringPass;
    private readonly List<int> m_executionOrder = [];

    /// Per resource: the execution position it takes its final state after, or -1.
    private readonly List<int> m_finalAfter = [];

    // What compiling works in, kept between frames: a graph is compiled every frame, and lists made
    // anew each time would be garbage every frame.

    /// Per pass: what it reads, and what it writes.
    private readonly List<List<RGResourceAccess>> m_inputs = [];
    private readonly List<List<RGResourceAccess>> m_outputs = [];
    private readonly ReadCoverage m_coverage = new ReadCoverage();

    /// Per pass: the passes that wait for it, and how many it still waits for.
    private readonly List<List<int>> m_dependents = [];
    private readonly List<int> m_waitingFor = [];
    private readonly List<int> m_ready = [];

    private readonly BarrierSolver m_barrierSolver = new BarrierSolver();
    private readonly TransientTexturePool? m_texturePool;
    private readonly TransientBufferPool? m_bufferPool;

    /// One list per buffering slot: a deletion waits a whole cycle before it happens.
    private readonly List<List<DeferredDeletion>> m_deferredDeletions = [];

    /// The per subresource views made this frame, which live only as long as the pass that wanted
    /// them.
    private readonly List<TextureViewHandle> m_subresourceViews = [];

    /// A bundle pass's bundles while it records, kept for the next one's.
    private readonly List<IRenderBundle> m_bundles = [];

    /// Pass names as the profiler's ids, interned once each (a graph names the same passes every
    /// frame), for the profiler they were interned in.
    private readonly Dictionary<string, uint> m_profileNames = [];

    private bool m_isCompiled;

    /// Made the first frame the profiler is armed; never, where the device has no timestamps.
    private GraphProfiler? m_gpuProfiler;
    private bool m_gpuProfilerUnavailable;
    private Profiler? m_profileNamesOwner;

    private int m_frameIndex;
    private uint m_outputWidth = 1920;
    private uint m_outputHeight = 1080;

    /// Stamped on each freshly created transient texture, so a consumer can tell one physical
    /// texture from the next even when the address comes back around.
    private ulong m_nextTransientGeneration;

    /// The device is BORROWED and may be null, which is the headless path: everything compiles and
    /// nothing is allocated.
    public RenderGraph(IDevice? device)
        : this(device, new RenderGraphConfig())
    {
    }

    public RenderGraph(IDevice? device, RenderGraphConfig config)
    {
        m_device = device;
        Config = config;

        if (device != null)
        {
            m_texturePool = new TransientTexturePool(device);
            m_bufferPool = new TransientBufferPool(device);
        }

        int slots = (config.FrameBufferCount > 0) ? config.FrameBufferCount : 1;
        for (int i = 0; i < slots; i++)
        {
            m_deferredDeletions.Add([]);
        }
    }

    /// How the graph was set up. Both source trees STORE this and read only FrameBufferCount, in
    /// the constructor; a private field nothing reads is a build error here, so it is published,
    /// which a consumer asking how many slots the graph buffers over wants anyway.
    public RenderGraphConfig Config { get; }

    // ---- the output size, which the relative size modes resolve against ----

    public uint OutputWidth => m_outputWidth;

    public uint OutputHeight => m_outputHeight;

    // ---- queries ----

    public int PassCount => m_passes.Count;

    public int ResourceCount
    {
        get
        {
            int count = 0;
            foreach (RenderGraphResource? resource in m_resources)
            {
                if (resource != null)
                {
                    count++;
                }
            }

            return count;
        }
    }

    public int CulledPassCount
    {
        get
        {
            int count = 0;
            foreach (RenderGraphPass pass in m_passes)
            {
                if (pass.IsCulled)
                {
                    count++;
                }
            }

            return count;
        }
    }

    public ReadOnlySpan<int> ExecutionOrder => CollectionsMarshal.AsSpan(m_executionOrder);

    public ReadOnlySpan<RenderGraphPass> Passes => CollectionsMarshal.AsSpan(m_passes);

    public ReadOnlySpan<RenderGraphResource?> Resources => ResourceSpan();

    public void SetOutputSize(uint width, uint height)
    {
        m_outputWidth = width;
        m_outputHeight = height;
    }

    // ---- the frame ----

    public void BeginFrame(int frameIndex)
    {
        m_frameIndex = frameIndex;
        FlushDeferred(frameIndex);
        ClearPasses();
        RecycleNonPersistent();
        m_isCompiled = false;
    }

    /// Culls, orders and allocates. Safe with NO encoder, which is how the tests reach it.
    public Result Compile()
    {
        if (m_passes.Count == 0)
        {
            return Result.Ok;
        }

        BuildResourceReferences();
        GatherAccesses();
        CullPasses();
        BuildDependencies();
        if (TopologicalSort().IsError)
        {
            return ErrorCode.Unknown;
        }

        AllocateTransientResources();
        m_isCompiled = true;
        return Result.Ok;
    }

    /// Compiles if it has not been, then records into the encoder. A null encoder compiles and
    /// stops.
    public Result Execute(ICommandEncoder? encoder)
    {
        if (!m_isCompiled && Compile().IsError)
        {
            return ErrorCode.Unknown;
        }

        if (encoder == null)
        {
            return Result.Ok;
        }

        m_barrierSolver.Reset(ResourceSpan());

        // While the profiler is armed, every executed pass is a CPU scope (its recording) and,
        // where the device has timestamps, a GPU pass of this frame (GraphProfiler).
        Profiler? cpuProfiler = null;
        bool profiling = false;
        GraphProfiler? gpuProfiler = null;
#if DILIGENT_PROFILING
        cpuProfiler = GlobalProfiler.Current;
        profiling = (cpuProfiler != null) && cpuProfiler.Armed;
        gpuProfiler = BeginGpuProfiling(encoder, cpuProfiler);
#endif

        // Where each imported texture with a final state is used for the last time, as a position
        // in the execution order: it takes its final state right after that pass.
        m_finalAfter.Clear();
        for (int i = 0; i < m_resources.Count; i++)
        {
            m_finalAfter.Add(-1);
        }

        for (int position = 0; position < m_executionOrder.Count; position++)
        {
            RenderGraphPass pass = m_passes[m_executionOrder[position]];
            if (pass.IsCulled)
            {
                continue;
            }

            foreach (RGResourceAccess access in pass.Accesses)
            {
                if (access.Handle.IsValid && (access.Handle.Index < (uint)m_finalAfter.Count))
                {
                    m_finalAfter[(int)access.Handle.Index] = position;
                }
            }
        }

        for (int position = 0; position < m_executionOrder.Count; position++)
        {
            RenderGraphPass pass = m_passes[m_executionOrder[position]];
            if (pass.IsCulled)
            {
                continue;
            }

            if ((pass.Condition != null) && !pass.Condition())
            {
                continue;
            }

            // A pass's CPU cost (barriers and record or execute, any bundle build or wait
            // included) as a scope under its name: the graph's execute is often CPU bound while
            // the GPU is idle.
            bool passScope = false;
#if DILIGENT_PROFILING
            if (profiling)
            {
                uint passName = ProfileNameFor(cpuProfiler!, pass.Name);
                passScope = cpuProfiler!.BeginScope(passName);
                gpuProfiler?.BeginPass(encoder, passName);
            }
#endif
            encoder.BeginDebugLabel(pass.Name);

            m_barrierSolver.EmitBarriers(pass, ResourceSpan(), encoder);

            switch (pass.Type)
            {
                case RGPassType.Render:
                    ExecuteRenderPass(pass, encoder);
                    break;

                case RGPassType.Compute:
                    ExecuteComputePass(pass, encoder);
                    break;

                case RGPassType.Copy:
                    ExecuteCopyPass(pass, encoder);
                    break;

                default:
                    break;
            }

            m_barrierSolver.EmitReadableAfterWriteBarriers(pass, ResourceSpan(), encoder);
            foreach (RGResourceAccess access in pass.Accesses)
            {
                if (access.Handle.IsValid && (access.Handle.Index < (uint)m_finalAfter.Count)
                    && (m_finalAfter[(int)access.Handle.Index] == position))
                {
                    m_barrierSolver.EmitFinalTransition((int)access.Handle.Index, ResourceSpan(),
                        encoder);

                    // Once, however many accesses.
                    m_finalAfter[(int)access.Handle.Index] = -1;
                }
            }

            encoder.EndDebugLabel();
#if DILIGENT_PROFILING
            gpuProfiler?.EndPass(encoder);
            if (passScope)
            {
                cpuProfiler!.EndScope();
            }
#else
            _ = passScope;
#endif
        }

#if DILIGENT_PROFILING
        gpuProfiler?.EndFrame(encoder);
#else
        _ = profiling;
        _ = gpuProfiler;
        _ = cpuProfiler;
#endif

        m_barrierSolver.EmitFinalTransitions(ResourceSpan(), encoder);
        m_barrierSolver.UpdatePersistentStates(ResourceSpan());

        // The per subresource views made this frame go on the deferred list: the commands that
        // reference them have not run yet.
        if (m_subresourceViews.Count > 0)
        {
            List<DeferredDeletion> deletions = DeferredSlot();
            foreach (TextureViewHandle view in m_subresourceViews)
            {
                DeferredDeletion deletion = new DeferredDeletion();
                deletion.View = view;
                deletions.Add(deletion);
            }

            m_subresourceViews.Clear();
        }

        ReturnTransientResources();
        return Result.Ok;
    }

    public void EndFrame()
    {
        m_isCompiled = false;
        m_texturePool?.EndFrame();
        m_bufferPool?.EndFrame();
    }

    /// Clears the passes while KEEPING the persistent resources' state, which is what a second
    /// view rendered in the same frame needs.
    public void Reset()
    {
        ReturnTransientResources();
        ClearPasses();
        RecycleNonPersistent();
        m_isCompiled = false;
    }

    public void Dispose()
    {
        foreach (List<DeferredDeletion> list in m_deferredDeletions)
        {
            for (int i = 0; i < list.Count; i++)
            {
                DeferredDeletion deletion = list[i];
                deletion.Execute(m_device);
                list[i] = deletion;
            }

            list.Clear();
        }

        // The pool's GPU textures were the Beef destructor's too, through the pool's own.
        m_texturePool?.Dispose();
        m_bufferPool?.Dispose();
        m_gpuProfiler?.Dispose();
        m_gpuProfiler = null;
        m_passes.Clear();
        m_resources.Clear();
        m_handles.Dispose();
    }

    // ---- declaring resources ----

    public RGHandle CreateTransient(string name, RGTextureDesc desc)
    {
        RenderGraphResource resource = NewResource(name, RGResourceType.Texture,
            RGResourceLifetime.Transient);
        RGTextureDesc resolved = desc;
        resolved.Resolve(m_outputWidth, m_outputHeight);
        resource.TextureDesc = resolved;
        return AddResource(resource);
    }

    public RGHandle CreateTransientBuffer(string name, RGBufferDesc desc)
    {
        RenderGraphResource resource = NewResource(name, RGResourceType.Buffer,
            RGResourceLifetime.Transient);
        resource.BufferDesc = desc;
        return AddResource(resource);
    }

    /// Registers a texture that survives frames. NOT OWNED: the caller made it and keeps it.
    public RGHandle RegisterPersistent(string name, TextureHandle texture, TextureViewHandle view)
    {
        RenderGraphResource resource = NewResource(name, RGResourceType.Texture,
            RGResourceLifetime.Persistent);
        resource.Texture = texture;
        resource.TakeExtent(m_device);
        resource.TextureView = view;
        resource.PersistentData = new PersistentResource(texture, view);
        return AddResource(resource);
    }

    /// The ping pong variant, which is what a temporal effect reads its history out of.
    public RGHandle RegisterPersistentPingPong(string name, TextureHandle first,
        TextureHandle second, TextureViewHandle firstView, TextureViewHandle secondView)
    {
        RenderGraphResource resource = NewResource(name, RGResourceType.Texture,
            RGResourceLifetime.Persistent);
        resource.Texture = first;
        resource.TakeExtent(m_device);
        resource.TextureView = firstView;
        resource.PersistentData = new PersistentResource(first, second, firstView, secondView);
        return AddResource(resource);
    }

    /// Imports a texture the caller owns, such as the swap chain's image.
    ///
    /// The CURRENT state says what it is in now, and without one the texture's own initial state
    /// is assumed; the FINAL state is what the graph leaves it in, which is how a presentable
    /// image is handed back ready to present.
    public RGHandle ImportTarget(string name, TextureHandle texture, TextureViewHandle view,
        ResourceState? finalState = null, ResourceState? currentState = null)
    {
        RenderGraphResource resource = NewResource(name, RGResourceType.Texture,
            RGResourceLifetime.Imported);
        resource.Texture = texture;
        resource.TakeExtent(m_device);
        resource.TextureView = view;
        resource.FinalState = finalState;
        resource.LastKnownState = (currentState != null)
            ? currentState.Value : ResourceState.Undefined;
        return AddResource(resource);
    }

    /// The depth variant, carrying the depth only view a sampler needs.
    public RGHandle ImportTarget(string name, TextureHandle texture, TextureViewHandle view,
        TextureViewHandle depthOnlyView, ResourceState? finalState = null,
        ResourceState? currentState = null)
    {
        RGHandle handle = ImportTarget(name, texture, view, finalState, currentState);
        if (Resolve(handle).TryGetValue(out RenderGraphResource? resource))
        {
            resource.DepthOnlyView = depthOnlyView;
        }

        return handle;
    }

    /// Gives an imported target the view of it in its sRGB or UNORM twin format, which only its
    /// owner can make (a swap chain's image, a viewport's colour), so a pass can draw through it
    /// (PassBuilder.SetColorTarget's alternateView).
    public void SetAlternateView(RGHandle handle, TextureViewHandle view)
    {
        if (Resolve(handle).TryGetValue(out RenderGraphResource? resource))
        {
            resource.AlternateView = view;
        }
    }

    /// Whether a pass can draw into this texture through its sRGB or UNORM twin view: an
    /// imported target given one, or a transient made with an AlternateViewFormat.
    public bool HasAlternateView(RGHandle handle)
    {
        if (!Resolve(handle).TryGetValue(out RenderGraphResource? resource))
        {
            return false;
        }

        return resource.AlternateView.IsValid
            || ((resource.Lifetime == RGResourceLifetime.Transient)
                && (resource.TextureDesc.AlternateViewFormat != TextureFormat.Undefined));
    }

    public RGHandle ImportBuffer(string name, BufferHandle buffer)
    {
        RenderGraphResource resource = NewResource(name, RGResourceType.Buffer,
            RGResourceLifetime.Imported);
        resource.Buffer = buffer;
        return AddResource(resource);
    }

    /// Asks that this resource end up readable by a shader after whatever writes it, so something
    /// OUTSIDE the graph can sample it without knowing the graph's business.
    public void RequireReadableAfterWrite(RGHandle handle)
    {
        if (Resolve(handle).TryGetValue(out RenderGraphResource? resource))
        {
            resource.ReadableAfterWrite = true;
        }
    }

    // ---- declaring passes ----

    /// The setup delegate is called IMMEDIATELY with the builder and is not retained.
    public PassHandle AddRenderPass(string name, Action<PassBuilder> setup) =>
        AddPassOfType(name, RGPassType.Render, setup);

    public PassHandle AddComputePass(string name, Action<PassBuilder> setup) =>
        AddPassOfType(name, RGPassType.Compute, setup);

    public PassHandle AddCopyPass(string name, Action<PassBuilder> setup) =>
        AddPassOfType(name, RGPassType.Copy, setup);

    // ---- reaching resources, which is what an execute body does ----

    public TextureHandle GetTexture(RGHandle handle)
    {
        if (!ResolveChecked(handle).TryGetValue(out RenderGraphResource? resource))
        {
            return TextureHandle.Invalid;
        }

        return (resource.PersistentData != null)
            ? resource.PersistentData.CurrentTexture : resource.Texture;
    }

    public TextureViewHandle GetTextureView(RGHandle handle)
    {
        if (!ResolveChecked(handle).TryGetValue(out RenderGraphResource? resource))
        {
            return TextureViewHandle.Invalid;
        }

        return (resource.PersistentData != null)
            ? resource.PersistentData.CurrentView : resource.TextureView;
    }

    /// The texture viewed in its sRGB or UNORM twin, or an invalid view when it has none. A
    /// transient's is made the first time it is asked for in a frame and lives for the frame.
    public TextureViewHandle GetAlternateView(RGHandle handle)
    {
        if (!ResolveChecked(handle).TryGetValue(out RenderGraphResource? resource))
        {
            return TextureViewHandle.Invalid;
        }

        if (resource.AlternateView.IsValid || (m_device == null)
            || (resource.Lifetime != RGResourceLifetime.Transient)
            || (resource.TextureDesc.AlternateViewFormat == TextureFormat.Undefined)
            || !resource.Texture.IsValid)
        {
            return resource.AlternateView;
        }

        TextureViewDesc desc = new TextureViewDesc();
        desc.Format = resource.TextureDesc.AlternateViewFormat;
        desc.Label = "RGAlternateView";
        if (m_device.CreateTextureView(resource.Texture, desc).TryGetValue(out TextureViewHandle view))
        {
            m_subresourceViews.Add(view);
            resource.AlternateView = view;
        }

        return resource.AlternateView;
    }

    /// The view a colour target draws through: the texture's own, or its twin.
    private TextureViewHandle TargetView(RGColorTarget target) =>
        target.AlternateView ? GetAlternateView(target.Handle) : GetTextureView(target.Handle);

    /// The identity of whatever physically backs this handle now.
    ///
    /// For a transient it CHANGES when the graph allocates a different texture, on a resize say,
    /// even if the new view reuses a freed address. A bind group cache over the view has to key on
    /// this as well, or it serves a stale, destroyed texture. Zero when unresolved.
    public ulong GetTextureGeneration(RGHandle handle)
    {
        if (ResolveChecked(handle).TryGetValue(out RenderGraphResource? resource))
        {
            return resource.TextureGeneration;
        }

        return 0;
    }

    public TextureViewHandle GetDepthOnlyTextureView(RGHandle handle)
    {
        if (ResolveChecked(handle).TryGetValue(out RenderGraphResource? resource))
        {
            return resource.DepthOnlyView;
        }

        return TextureViewHandle.Invalid;
    }

    public BufferHandle GetBuffer(RGHandle handle)
    {
        if (ResolveChecked(handle).TryGetValue(out RenderGraphResource? resource))
        {
            return resource.Buffer;
        }

        return BufferHandle.Invalid;
    }

    /// Swaps a ping pong resource's slots, so what was written last frame is now the history.
    public void SwapPingPong(RGHandle handle)
    {
        if (!Resolve(handle).TryGetValue(out RenderGraphResource? resource))
        {
            return;
        }

        if (resource.PersistentData == null)
        {
            return;
        }

        resource.PersistentData.Swap();
        resource.Texture = resource.PersistentData.CurrentTexture;
        resource.TakeExtent(m_device);
        resource.TextureView = resource.PersistentData.CurrentView;
    }

    public RGHandle GetResource(string name)
    {
        for (int i = 0; i < m_resources.Count; i++)
        {
            RenderGraphResource? resource = m_resources[i];
            if ((resource != null) && string.Equals(resource.Name, name, StringComparison.Ordinal))
            {
                return resource.Handle;
            }
        }

        return RGHandle.Invalid;
    }

    public ResourceState GetResourceState(RGHandle handle)
    {
        if (ResolveChecked(handle).TryGetValue(out RenderGraphResource? resource))
        {
            return resource.LastKnownState;
        }

        return ResourceState.Undefined;
    }

    // ---- internals ----

    private static void AddDependencyIfNew(RenderGraphPass pass, PassHandle dependency)
    {
        foreach (PassHandle existing in pass.Dependencies)
        {
            if (existing == dependency)
            {
                return;
            }
        }

        pass.Dependencies.Add(dependency);
    }

    private ReadOnlySpan<RenderGraphResource?> ResourceSpan() =>
        CollectionsMarshal.AsSpan(m_resources);

    /// This frame's GPU profiler, made when first needed; null when nothing is measured. The slot
    /// the frame's queries go in is the frame's own (the deferred deletions' slot), so a slot's
    /// results are read when it comes round, its GPU work done.
    private GraphProfiler? BeginGpuProfiling(ICommandEncoder encoder, Profiler? profiler)
    {
        if (m_gpuProfiler == null)
        {
            if (m_gpuProfilerUnavailable || (m_device == null) || (profiler == null)
                || !profiler.Armed)
            {
                return null;
            }

            GraphProfiler created = new GraphProfiler();
            if (created.Init(m_device, (uint)m_deferredDeletions.Count).IsError)
            {
                created.Dispose();

                // No timestamps here (a browser): CPU scopes only.
                m_gpuProfilerUnavailable = true;
                return null;
            }

            m_gpuProfiler = created;
        }

        uint slot = (uint)m_frameIndex % (uint)m_deferredDeletions.Count;
        return m_gpuProfiler.BeginFrame(encoder, slot, profiler) ? m_gpuProfiler : null;
    }

    /// A pass name's id in `profiler`, interned once.
    private uint ProfileNameFor(Profiler profiler, string name)
    {
        if (m_profileNamesOwner != profiler)
        {
            m_profileNames.Clear();
            m_profileNamesOwner = profiler;
        }

        if (m_profileNames.TryGetValue(name, out uint known))
        {
            return known;
        }

        uint id = profiler.InternName(name);
        m_profileNames[name] = id;
        return id;
    }

    private List<DeferredDeletion> DeferredSlot() =>
        m_deferredDeletions[m_frameIndex % m_deferredDeletions.Count];

    private void FlushDeferred(int frameIndex)
    {
        List<DeferredDeletion> deletions =
            m_deferredDeletions[frameIndex % m_deferredDeletions.Count];
        for (int i = 0; i < deletions.Count; i++)
        {
            DeferredDeletion deletion = deletions[i];
            deletion.Execute(m_device);
            deletions[i] = deletion;
        }

        deletions.Clear();
    }

    /// Through the pool, which is what tells a live handle from one whose slot has since been
    /// reused, or another graph's.
    private Result<RenderGraphResource> ResolveChecked(RGHandle handle)
    {
        if (!m_handles.TryGet(handle, out RenderGraphResource? resource) || (resource == null))
        {
            return ErrorCode.Unknown;
        }

        return resource;
    }

    /// Bounds only, for the mutators: a caller changing a resource it just declared should not
    /// have to have kept the generation straight.
    private Result<RenderGraphResource> Resolve(RGHandle handle)
    {
        if (!handle.IsValid || (handle.Index >= (uint)m_resources.Count))
        {
            return ErrorCode.Unknown;
        }

        RenderGraphResource? resource = m_resources[(int)handle.Index];
        if (resource == null)
        {
            return ErrorCode.Unknown;
        }

        return resource;
    }

    /// The pool names the resource; its slot is the resource's place in m_resources, so the compile
    /// walks a dense list and a handle kept past a recycle resolves to nothing.
    private RGHandle AddResource(RenderGraphResource resource)
    {
        RGHandle handle = m_handles.Allocate(resource);
        if (!handle.IsValid)
        {
            // Every slot taken: the declaration fails as a missing resource does.
            return RGHandle.Invalid;
        }

        while (m_resources.Count <= (int)handle.Index)
        {
            m_resources.Add(null);
        }

        m_resources[(int)handle.Index] = resource;
        resource.Handle = handle;
        return handle;
    }

    private PassHandle AddPassOfType(string name, RGPassType type, Action<PassBuilder> setup)
    {
        ArgumentNullException.ThrowIfNull(setup);

        RenderGraphPass pass;
        if (m_freePasses.Count > 0)
        {
            pass = m_freePasses[^1];
            m_freePasses.RemoveAt(m_freePasses.Count - 1);
            pass.Begin(name, type);
        }
        else
        {
            pass = new RenderGraphPass(name, type);
        }

        if (m_declaringPass)
        {
            setup(new PassBuilder(pass));
        }
        else
        {
            if (m_builder == null)
            {
                m_builder = new PassBuilder(pass);
            }
            else
            {
                m_builder.Bind(pass);
            }

            m_declaringPass = true;
            try
            {
                setup(m_builder);
            }
            finally
            {
                m_declaringPass = false;
            }
        }

        uint index = (uint)m_passes.Count;
        m_passes.Add(pass);
        return new PassHandle(index);
    }

    /// A record for a new resource: one let go at a reset, made new again, or a fresh one.
    private RenderGraphResource NewResource(string name, RGResourceType type,
        RGResourceLifetime lifetime)
    {
        if (m_freeResources.Count == 0)
        {
            return new RenderGraphResource(name, type, lifetime);
        }

        RenderGraphResource resource = m_freeResources[^1];
        m_freeResources.RemoveAt(m_freeResources.Count - 1);
        resource.Begin(name, type, lifetime);
        return resource;
    }

    private void ClearPasses()
    {
        foreach (RenderGraphPass pass in m_passes)
        {
            pass.Release();
            m_freePasses.Add(pass);
        }

        m_passes.Clear();
        m_executionOrder.Clear();
    }

    /// Frees everything but the persistent resources, whose slots and state carry over.
    private void RecycleNonPersistent()
    {
        for (int i = 0; i < m_resources.Count; i++)
        {
            RenderGraphResource? resource = m_resources[i];
            if (resource == null)
            {
                continue;
            }

            if (resource.Lifetime != RGResourceLifetime.Persistent)
            {
                _ = m_handles.Free(resource.Handle);
                m_resources[i] = null;
                m_freeResources.Add(resource);
                continue;
            }

            resource.ResetTracking();
        }
    }

    // ---- compilation ----

    /// Counts the references and works out each resource's live range, which is what culling and
    /// allocation both read.
    private void BuildResourceReferences()
    {
        for (int passIndex = 0; passIndex < m_passes.Count; passIndex++)
        {
            RenderGraphPass pass = m_passes[passIndex];
            PassHandle passHandle = new PassHandle((uint)passIndex);

            foreach (RGResourceAccess access in pass.Accesses)
            {
                if (!access.Handle.IsValid
                    || (access.Handle.Index >= (uint)m_resources.Count))
                {
                    continue;
                }

                RenderGraphResource? resource = m_resources[(int)access.Handle.Index];
                if (resource == null)
                {
                    continue;
                }

                resource.RefCount++;
                if ((resource.FirstUsePass < 0) || (passIndex < resource.FirstUsePass))
                {
                    resource.FirstUsePass = passIndex;
                }

                if (passIndex > resource.LastUsePass)
                {
                    resource.LastUsePass = passIndex;
                }

                if (access.IsWrite)
                {
                    resource.FirstWriter = passHandle;
                }

                if (access.IsRead)
                {
                    resource.LastReader = passHandle;
                }
            }
        }
    }

    /// Each pass's reads and writes, gathered once for the culling and the ordering.
    private void GatherAccesses()
    {
        ClearEach(m_inputs, m_passes.Count);
        ClearEach(m_outputs, m_passes.Count);
        for (int i = 0; i < m_passes.Count; i++)
        {
            m_passes[i].GetInputs(m_inputs[i]);
            m_passes[i].GetOutputs(m_outputs[i]);
        }
    }

    /// Empties the first `count` lists, adding those missing; each keeps its capacity.
    private static void ClearEach<T>(List<List<T>> lists, int count)
    {
        while (lists.Count < count)
        {
            lists.Add([]);
        }

        for (int i = 0; i < count; i++)
        {
            lists[i].Clear();
        }
    }

    /// Culls everything, then keeps what has to live: passes that said so, passes writing an
    /// imported resource with a final state, and then everything a live pass reads from,
    /// propagated backward until it settles.
    private void CullPasses()
    {
        foreach (RenderGraphPass pass in m_passes)
        {
            pass.IsCulled = true;
        }

        foreach (RenderGraphPass pass in m_passes)
        {
            if (pass.ShouldSurviveCulling)
            {
                pass.IsCulled = false;
            }
        }

        // A pass writing an imported resource that was promised a final state stays: the promise
        // is to whoever owns that resource, not to the graph.
        for (int passIndex = 0; passIndex < m_passes.Count; passIndex++)
        {
            RenderGraphPass pass = m_passes[passIndex];
            if (!pass.IsCulled)
            {
                continue;
            }

            foreach (RGResourceAccess output in m_outputs[passIndex])
            {
                if (!output.Handle.IsValid
                    || (output.Handle.Index >= (uint)m_resources.Count))
                {
                    continue;
                }

                RenderGraphResource? resource = m_resources[(int)output.Handle.Index];
                if ((resource != null) && (resource.FinalState != null))
                {
                    pass.IsCulled = false;
                    break;
                }
            }
        }

        // Backward propagation: a live pass keeps alive whichever upstream writers produced what
        // it reads, and those keep their own upstreams, until nothing changes.
        bool changed = true;
        while (changed)
        {
            changed = false;
            for (int passIndex = 0; passIndex < m_passes.Count; passIndex++)
            {
                if (m_passes[passIndex].IsCulled)
                {
                    continue;
                }

                foreach (RGResourceAccess input in m_inputs[passIndex])
                {
                    if (!input.Handle.IsValid
                        || (input.Handle.Index >= (uint)m_resources.Count))
                    {
                        continue;
                    }

                    for (int i = m_passes.Count - 1; i >= 0; i--)
                    {
                        RenderGraphPass candidate = m_passes[i];
                        if (!candidate.IsCulled)
                        {
                            continue;
                        }

                        // The resource's own mip and layer counts: a range's count of 0 means "to
                        // the end", which the default of one mip read as nothing past mip 0.
                        if (AnyOverlap(m_outputs[i], input))
                        {
                            candidate.IsCulled = false;
                            changed = true;
                        }
                    }
                }
            }
        }
    }

    /// Turns the declared accesses into edges, so each pass waits for what it must follow on every
    /// resource it touches: a read waits for every earlier writer that last wrote some part of
    /// what it reads, nearest first (read after write); a write waits for the nearest earlier
    /// writer (write after write) and for every earlier reader since that writer (write after
    /// read). Edges only point back in declaration order, so the declared order always satisfies
    /// them: the sort may move independent passes, never one hazard past another.
    private void BuildDependencies()
    {
        int passCount = m_passes.Count;

        for (int passIndex = 0; passIndex < passCount; passIndex++)
        {
            RenderGraphPass pass = m_passes[passIndex];
            if (pass.IsCulled)
            {
                continue;
            }

            foreach (RGResourceAccess read in m_inputs[passIndex])
            {
                if (!IsTrackedAccess(read))
                {
                    continue;
                }

                // Every writer it reads from, nearest first, until each subresource it reads has
                // its last one: a range written in parts by several passes (a cascade per layer, a
                // mip each) orders the reader after all of them, not after the nearest alone.
                CoverageOf(read, m_coverage);
                for (int j = passIndex - 1; (j >= 0) && (m_coverage.Left > 0); j--)
                {
                    if (!m_passes[j].IsCulled && Cover(m_coverage, m_outputs[j], read))
                    {
                        AddDependencyIfNew(pass, new PassHandle((uint)j));
                    }
                }
            }

            foreach (RGResourceAccess write in m_outputs[passIndex])
            {
                if (!IsTrackedAccess(write))
                {
                    continue;
                }

                for (int j = passIndex - 1; j >= 0; j--)
                {
                    if (m_passes[j].IsCulled)
                    {
                        continue;
                    }

                    bool wrote = AnyOverlap(m_outputs[j], write);
                    if (wrote || AnyOverlap(m_inputs[j], write))
                    {
                        AddDependencyIfNew(pass, new PassHandle((uint)j));
                    }

                    // Readers before it are ordered before it already.
                    if (wrote)
                    {
                        break;
                    }
                }
            }
        }
    }

    private bool IsTrackedAccess(RGResourceAccess access) =>
        access.Handle.IsValid && (access.Handle.Index < (uint)m_resources.Count);

    /// Sets `outCoverage` to the cells `read` covers, every one still open.
    private void CoverageOf(RGResourceAccess read, ReadCoverage outCoverage)
    {
        RenderGraphResource? resource = m_resources[(int)read.Handle.Index];
        uint totalMips = (resource != null) ? resource.TotalMipLevels : 1;
        uint totalLayers = (resource != null) ? resource.TotalArrayLayers : 1;
        RGSubresourceRange range = read.Subresource;
        outCoverage.BaseMip = range.BaseMipLevel;
        outCoverage.Mips = (range.MipLevelCount != 0)
            ? range.MipLevelCount
            : ((totalMips > range.BaseMipLevel) ? (totalMips - range.BaseMipLevel) : 1);
        outCoverage.BaseLayer = range.BaseArrayLayer;
        outCoverage.Layers = (range.ArrayLayerCount != 0)
            ? range.ArrayLayerCount
            : ((totalLayers > range.BaseArrayLayer) ? (totalLayers - range.BaseArrayLayer) : 1);
        outCoverage.Left = (int)outCoverage.Mips * (int)outCoverage.Layers;
        outCoverage.Open.Clear();
        for (int i = 0; i < outCoverage.Left; i++)
        {
            outCoverage.Open.Add(true);
        }
    }

    /// Marks the cells of `coverage` that `outputs` write (the read's resource); true when it found
    /// any still open, that is, this pass is the last writer of some of what is read.
    private bool Cover(ReadCoverage coverage, List<RGResourceAccess> outputs,
        RGResourceAccess read)
    {
        RenderGraphResource? resource = m_resources[(int)read.Handle.Index];
        uint totalMips = (resource != null) ? resource.TotalMipLevels : 1;
        uint totalLayers = (resource != null) ? resource.TotalArrayLayers : 1;
        bool any = false;
        foreach (RGResourceAccess written in outputs)
        {
            if (written.Handle != read.Handle)
            {
                continue;
            }

            RGSubresourceRange range = written.Subresource;
            uint mipEnd = (range.MipLevelCount == 0)
                ? totalMips : (range.BaseMipLevel + range.MipLevelCount);
            uint layerEnd = (range.ArrayLayerCount == 0)
                ? totalLayers : (range.BaseArrayLayer + range.ArrayLayerCount);
            bool all = range.IsAll;
            for (uint m = 0; m < coverage.Mips; m++)
            {
                uint mip = coverage.BaseMip + m;
                if (!all && ((mip < range.BaseMipLevel) || (mip >= mipEnd)))
                {
                    continue;
                }

                for (uint l = 0; l < coverage.Layers; l++)
                {
                    uint layer = coverage.BaseLayer + l;
                    if (!all && ((layer < range.BaseArrayLayer) || (layer >= layerEnd)))
                    {
                        continue;
                    }

                    int cell = ((int)m * (int)coverage.Layers) + (int)l;
                    if (coverage.Open[cell])
                    {
                        coverage.Open[cell] = false;
                        coverage.Left--;
                        any = true;
                    }
                }
            }
        }

        return any;
    }

    /// Whether any of `accesses` touches the resource and subresources `access` does.
    private bool AnyOverlap(List<RGResourceAccess> accesses, RGResourceAccess access)
    {
        RenderGraphResource? resource = m_resources[(int)access.Handle.Index];
        uint totalMips = (resource != null) ? resource.TotalMipLevels : 1;
        uint totalLayers = (resource != null) ? resource.TotalArrayLayers : 1;
        foreach (RGResourceAccess other in accesses)
        {
            if (other.Handle != access.Handle)
            {
                continue;
            }

            if (access.Subresource.IsAll || other.Subresource.IsAll
                || access.Subresource.Overlaps(other.Subresource, totalMips, totalLayers))
            {
                return true;
            }
        }

        return false;
    }

    /// Kahn's algorithm over the live passes. An order shorter than the live pass count means a
    /// CYCLE, which is a declaration error rather than something to run anyway.
    private Result TopologicalSort()
    {
        m_executionOrder.Clear();
        int passCount = m_passes.Count;

        ClearEach(m_dependents, passCount);
        m_waitingFor.Clear();
        for (int i = 0; i < passCount; i++)
        {
            m_waitingFor.Add(0);
        }

        for (int i = 0; i < passCount; i++)
        {
            RenderGraphPass pass = m_passes[i];
            if (pass.IsCulled)
            {
                continue;
            }

            foreach (PassHandle dependency in pass.Dependencies)
            {
                if (dependency.IsValid && (dependency.Index < (uint)passCount))
                {
                    m_dependents[(int)dependency.Index].Add(i);
                    m_waitingFor[i]++;
                }
            }
        }

        m_ready.Clear();
        for (int i = 0; i < passCount; i++)
        {
            if (!m_passes[i].IsCulled && (m_waitingFor[i] == 0))
            {
                m_ready.Add(i);
            }
        }

        while (m_ready.Count > 0)
        {
            int node = m_ready[0];
            m_ready.RemoveAt(0);

            m_executionOrder.Add(node);
            m_passes[node].ExecutionOrder = m_executionOrder.Count - 1;

            foreach (int neighbour in m_dependents[node])
            {
                if (--m_waitingFor[neighbour] == 0)
                {
                    m_ready.Add(neighbour);
                }
            }
        }

        int liveCount = 0;
        foreach (RenderGraphPass pass in m_passes)
        {
            if (!pass.IsCulled)
            {
                liveCount++;
            }
        }

        return (m_executionOrder.Count == liveCount) ? Result.Ok : ErrorCode.Unknown;
    }

    /// Allocates whatever the live passes actually reference, out of the pool where it can be.
    private void AllocateTransientResources()
    {
        int allocationFailures = 0;
        string? firstFailure = null;

        foreach (RenderGraphResource? resource in m_resources)
        {
            if ((resource == null) || (resource.Lifetime != RGResourceLifetime.Transient)
                || (resource.RefCount == 0))
            {
                continue;
            }

            if (m_device == null)
            {
                continue;
            }

            if (resource.ResourceType == RGResourceType.Texture)
            {
                TextureDesc desc = resource.TextureDesc.ToTextureDesc(resource.Name);

                if ((m_texturePool != null)
                    && m_texturePool.TryAcquire(desc, out TextureHandle texture,
                        out TextureViewHandle view, out ulong generation))
                {
                    resource.Texture = texture;
                    resource.TakeExtent(m_device);
                    resource.TextureView = view;

                    // A reused physical texture keeps the identity it had.
                    resource.TextureGeneration = generation;
                    CreateDepthOnlyView(resource);
                    continue;
                }

                if (resource.AllocateTexture(m_device).IsError)
                {
                    allocationFailures++;
                    firstFailure ??= resource.Name;
                }

                // Freshly created, so a new identity whatever address it landed on.
                resource.TextureGeneration = ++m_nextTransientGeneration;
            }
            else if (resource.ResourceType == RGResourceType.Buffer)
            {
                if ((m_bufferPool != null)
                    && m_bufferPool.TryAcquire(resource.BufferDesc, out BufferHandle buffer))
                {
                    resource.Buffer = buffer;
                    continue;
                }

                _ = resource.AllocateBuffer(m_device);
            }
        }

        // One line per frame that had any failure. Sustained firing is a GPU memory leak somewhere
        // rather than a graph that asked for too much this once.
        if (allocationFailures > 0)
        {
            Console.Error.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"RenderGraph: {allocationFailures} transient texture allocation(s) failed, first '{firstFailure}'"));
        }
    }

    /// The depth ONLY view of a pooled combined format texture, which the pool does not carry.
    private void CreateDepthOnlyView(RenderGraphResource resource)
    {
        if (!TextureFormats.IsDepthFormat(resource.TextureDesc.Format)
            || !TextureFormats.HasStencil(resource.TextureDesc.Format))
        {
            return;
        }

        TextureViewDesc desc = new TextureViewDesc();
        desc.Aspect = TextureAspect.DepthOnly;
        desc.Label = "RGDepthOnlyView";
        if (m_device!.CreateTextureView(resource.Texture, desc)
            .TryGetValue(out TextureViewHandle view))
        {
            resource.DepthOnlyView = view;
        }
    }

    /// Hands the transient textures back to the pool, or to the deferred deletions.
    ///
    /// ONLY A FULLY VALID texture is pooled. One with a null view, which is a partial or failed
    /// allocation, must never re-enter: a later acquire would hand it out, the render pass would
    /// drop that attachment, and the pass signature would then disagree with the pipelines
    /// recorded against it, permanently and keyed by size.
    private void ReturnTransientResources()
    {
        List<DeferredDeletion> deletions = DeferredSlot();

        foreach (RenderGraphResource? resource in m_resources)
        {
            if ((resource == null) || (resource.Lifetime != RGResourceLifetime.Transient))
            {
                continue;
            }

            if ((resource.ResourceType == RGResourceType.Texture) && resource.Texture.IsValid)
            {
                if ((m_texturePool != null) && resource.TextureView.IsValid)
                {
                    TextureDesc desc = resource.TextureDesc.ToTextureDesc(resource.Name);
                    m_texturePool.ReturnToPool(desc, resource.Texture, resource.TextureView,
                        resource.TextureGeneration);

                    // The depth only view is not pooled with it: the next acquirer makes its own
                    // from whichever format it asked for.
                    if (resource.DepthOnlyView.IsValid)
                    {
                        DeferredDeletion deletion = new DeferredDeletion();
                        deletion.View = resource.DepthOnlyView;
                        deletions.Add(deletion);
                    }
                }
                else
                {
                    DeferredDeletion deletion = new DeferredDeletion();
                    deletion.Texture = resource.Texture;
                    deletion.View = resource.TextureView;
                    deletion.SecondView = resource.DepthOnlyView;
                    deletions.Add(deletion);
                }

                resource.Texture = TextureHandle.Invalid;
                resource.TextureView = TextureViewHandle.Invalid;
                resource.DepthOnlyView = TextureViewHandle.Invalid;
            }
            else if ((resource.ResourceType == RGResourceType.Buffer) && resource.Buffer.IsValid)
            {
                if (m_bufferPool != null)
                {
                    m_bufferPool.ReturnToPool(resource.BufferDesc, resource.Buffer);
                }
                else
                {
                    DeferredDeletion deletion = new DeferredDeletion();
                    deletion.Buffer = resource.Buffer;
                    deletions.Add(deletion);
                }

                resource.Buffer = BufferHandle.Invalid;
            }
        }
    }

    // ---- executing ----

    /// A view of one slice of a texture, for an attachment that named a subresource. It lives for
    /// the frame and is then deferred like anything else.
    private TextureViewHandle CreateSubresourceView(RGHandle handle,
        RGSubresourceRange subresource)
    {
        if (m_device == null)
        {
            return TextureViewHandle.Invalid;
        }

        TextureHandle texture = GetTexture(handle);
        if (!texture.IsValid)
        {
            return TextureViewHandle.Invalid;
        }

        TextureViewDesc desc = new TextureViewDesc();
        desc.BaseMipLevel = subresource.BaseMipLevel;
        desc.MipLevelCount = (subresource.MipLevelCount == 0) ? 1 : subresource.MipLevelCount;
        desc.BaseArrayLayer = subresource.BaseArrayLayer;
        desc.ArrayLayerCount = (subresource.ArrayLayerCount == 0)
            ? 1 : subresource.ArrayLayerCount;
        desc.Dimension = (desc.ArrayLayerCount == 1)
            ? TextureViewDimension.Texture2D : TextureViewDimension.Texture2DArray;

        if (!m_device.CreateTextureView(texture, desc).TryGetValue(out TextureViewHandle view))
        {
            return TextureViewHandle.Invalid;
        }

        m_subresourceViews.Add(view);
        return view;
    }

    /// The full render area of a pass, from whichever attachment can say.
    ///
    /// Bundles INHERIT the viewport and scissor from the pass they run in, since neither backend
    /// lets a bundle set them, so the pass has to.
    private bool PassRenderArea(RenderGraphPass pass, out uint outWidth, out uint outHeight)
    {
        foreach (RGColorTarget target in pass.ColorTargets)
        {
            if (AreaOf(target.Handle, out outWidth, out outHeight))
            {
                return true;
            }
        }

        if (pass.DepthTarget != null
            && AreaOf(pass.DepthTarget.Value.Handle, out outWidth, out outHeight))
        {
            return true;
        }

        outWidth = 0;
        outHeight = 0;
        return false;
    }

    /// The declared size first, then the backing texture's: a transient knows its dimensions
    /// before anything is allocated.
    private bool AreaOf(RGHandle handle, out uint outWidth, out uint outHeight)
    {
        outWidth = 0;
        outHeight = 0;

        if (Resolve(handle).TryGetValue(out RenderGraphResource? resource)
            && (resource.TextureDesc.Width > 0) && (resource.TextureDesc.Height > 0))
        {
            outWidth = resource.TextureDesc.Width;
            outHeight = resource.TextureDesc.Height;
            return true;
        }

        TextureViewHandle view = GetTextureView(handle);
        TextureDesc? desc = (view.IsValid && (m_device != null))
            ? m_device.Describe(m_device.TextureOf(view))
            : null;
        if ((desc == null) || (desc.Value.Width == 0) || (desc.Value.Height == 0))
        {
            return false;
        }

        outWidth = desc.Value.Width;
        outHeight = desc.Value.Height;
        return true;
    }

    private void ExecuteRenderPass(RenderGraphPass pass, ICommandEncoder encoder)
    {
        bool hasBundles = pass.BundleCallback != null;
        if ((pass.ExecuteCallback == null) && !hasBundles)
        {
            return;
        }

        // If ANY declared attachment failed to resolve to a view, which a transient allocation
        // failure during a rapid resize produces, the WHOLE PASS is skipped. Beginning it with
        // only the survivors would change the attachment count and formats away from the fixed
        // signature the pipelines and bundles were recorded against. Dropping one frame's pass
        // beats corrupting every frame after it.
        foreach (RGColorTarget target in pass.ColorTargets)
        {
            if (!TargetView(target).IsValid)
            {
                return;
            }
        }

        if ((pass.DepthTarget != null)
            && !GetTextureView(pass.DepthTarget.Value.Handle).IsValid)
        {
            return;
        }

        // A bundle pass records its bundles NOW, while the encoder is still recording and before
        // the pass begins, because that is the only time a bundle can be made.
        List<IRenderBundle> bundles = m_bundles;
        bundles.Clear();
        if (hasBundles)
        {
            pass.BundleCallback!(encoder, bundles);
        }

        RenderPassDesc desc = new RenderPassDesc();
        desc.Label = pass.Name;
        if (hasBundles)
        {
            desc.Contents = RenderPassContents.SecondaryCommandBuffers;
        }

        foreach (RGColorTarget target in pass.ColorTargets)
        {
            TextureViewHandle view = TargetView(target);
            if (!view.IsValid)
            {
                continue;
            }

            if (!target.Subresource.IsAll)
            {
                TextureViewHandle subView = CreateSubresourceView(target.Handle,
                    target.Subresource);
                if (subView.IsValid)
                {
                    view = subView;
                }
            }

            ColorAttachment attachment = new ColorAttachment();
            attachment.View = view;
            attachment.LoadOp = target.LoadOp;
            attachment.StoreOp = target.StoreOp;
            attachment.ClearValue = target.ClearValue;

            // The hardware resolve, over the whole subresource: resolving a slice is not something
            // the scene pass needs.
            if (target.ResolveHandle.IsValid)
            {
                TextureViewHandle resolveView = GetTextureView(target.ResolveHandle);
                if (resolveView.IsValid)
                {
                    attachment.ResolveTarget = resolveView;
                }
            }

            desc.ColorAttachments.Add(attachment);
        }

        if (pass.DepthTarget != null)
        {
            RGDepthTarget depth = pass.DepthTarget.Value;
            TextureViewHandle view = GetTextureView(depth.Handle);
            if (view.IsValid)
            {
                if (!depth.Subresource.IsAll)
                {
                    TextureViewHandle subView = CreateSubresourceView(depth.Handle,
                        depth.Subresource);
                    if (subView.IsValid)
                    {
                        view = subView;
                    }
                }

                DepthStencilAttachment attachment = new DepthStencilAttachment();
                attachment.View = view;
                attachment.DepthLoadOp = depth.DepthLoadOp;
                attachment.DepthStoreOp = depth.DepthStoreOp;
                attachment.DepthClearValue = depth.DepthClearValue;
                attachment.DepthReadOnly = depth.ReadOnly;
                attachment.StencilLoadOp = depth.StencilLoadOp;
                attachment.StencilStoreOp = depth.StencilStoreOp;
                attachment.StencilClearValue = depth.StencilClearValue;
                desc.DepthStencilAttachment = attachment;
            }
        }

        IRenderPassEncoder renderPass = encoder.BeginRenderPass(desc);

        // The pass's own viewport if it set one, else the whole attachment.
        int viewportX = 0;
        int viewportY = 0;
        uint viewportWidth = 0;
        uint viewportHeight = 0;
        if (pass.HasViewport)
        {
            viewportX = pass.ViewportX;
            viewportY = pass.ViewportY;
            viewportWidth = pass.ViewportWidth;
            viewportHeight = pass.ViewportHeight;
        }
        else
        {
            _ = PassRenderArea(pass, out viewportWidth, out viewportHeight);
        }

        if ((viewportWidth > 0) && (viewportHeight > 0))
        {
            renderPass.SetViewport(viewportX, viewportY, viewportWidth, viewportHeight);
            renderPass.SetScissor(viewportX, viewportY, viewportWidth, viewportHeight);
        }

        if (hasBundles)
        {
            if (bundles.Count > 0)
            {
                renderPass.ExecuteBundles(CollectionsMarshal.AsSpan(bundles));
                bundles.Clear(); // the pass's owner keeps them, not this list
            }
        }
        else
        {
            pass.ExecuteCallback!(renderPass);
        }

        renderPass.End();
    }

    private static void ExecuteComputePass(RenderGraphPass pass, ICommandEncoder encoder)
    {
        if (pass.ComputeCallback == null)
        {
            return;
        }

        IComputePassEncoder computePass = encoder.BeginComputePass(pass.Name);
        pass.ComputeCallback(computePass);
        computePass.End();
    }

    /// A copy pass records straight into the encoder: there is no pass to begin.
    private static void ExecuteCopyPass(RenderGraphPass pass, ICommandEncoder encoder)
    {
        if (pass.CopyCallback == null)
        {
            return;
        }

        pass.CopyCallback(encoder);
    }

    /// The (mip, layer) cells a read covers, and which of them have no writer found yet.
    private sealed class ReadCoverage
    {
        public uint BaseMip;
        public uint Mips;
        public uint BaseLayer;
        public uint Layers;

        /// One per cell, mip major: true while no writer covers it.
        public List<bool> Open { get; } = [];

        public int Left;
    }
}
