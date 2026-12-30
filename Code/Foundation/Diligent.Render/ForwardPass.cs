using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.RenderGraph;
using Diligent.RHI;

namespace Diligent.Render;

/// The forward passes: it declares a view's opaque, blended and post tone mapping work into
/// the frame graph and, when the graph executes, resolves and emits that view's draws.
///
/// The pass body is a BUNDLE the graph replays. Resolving happens on one thread, since that
/// is where the uploads and allocations are; emitting touches nothing shared, so above a
/// threshold it fans out across the job system into a bundle per chunk.
///
/// DISPOSABLE where the Beef had a destructor: it owns the per worker command pools.
public sealed class ForwardPass : IDisposable
{
    /// Above this many resolved draws the emission fans out; below it, one bundle on the
    /// calling thread. Recording in parallel only pays with many DISTINCT draws, and an
    /// instanced batch collapses to one resolved draw.
    private const int ParallelEmitThreshold = 256;

    private readonly IDevice m_device;
    private readonly uint m_framesInFlight;

    /// Reused, and drained by each pass.
    private readonly List<ResolvedDraw> m_resolved = [];

    /// The per chunk bundles, kept in draw order.
    private readonly List<IRenderBundle?> m_bundles = [];

    /// One command pool per frame slot AND chunk, for the parallel emit.
    private readonly List<ICommandPool?> m_workerPools = [];

    /// The depth target is a graph transient.
    private readonly TextureFormat m_depthFormat = TextureFormat.Depth32Float;

    private int m_workerSlots;

    /// Per frame: whether any temporal effect reads the velocity this frame.
    private bool m_motionNeeded = true;

    /// The WIND sway's clock: this frame's seconds and last frame's.
    private float m_timeSeconds;
    private float m_prevTimeSeconds;

    public ForwardPass(IDevice device, uint framesInFlight)
    {
        ArgumentNullException.ThrowIfNull(device);

        m_device = device;
        m_framesInFlight = (framesInFlight < 1) ? 1 : framesInFlight;
    }

    public TextureFormat DepthFormat => m_depthFormat;

    /// Whether any temporal effect consumes the motion vectors this frame. When it does not,
    /// the resolve skips the per instance previous world lookup and the velocity is nought.
    public void SetMotionNeeded(bool needed) => m_motionNeeded = needed;

    /// The frame's clock, this frame's seconds and last frame's, which is the WIND sway's
    /// phase. Set once per frame.
    public void SetTime(float seconds, float prevSeconds)
    {
        m_timeSeconds = seconds;
        m_prevTimeSeconds = prevSeconds;
    }

    /// Once per frame, before composing: provisions and resets the per worker pools.
    ///
    /// The reset happens ONCE per frame, not per view: a worker's bundle has to outlive the
    /// submission that executes it, so it cannot be freed between views.
    public void BeginFrame(uint frameIndex)
    {
        if (!GlobalJobSystem.Has)
        {
            return;
        }

        if (!EnsureWorkerPools(GlobalJobSystem.Current!.SlotCount))
        {
            return;
        }

        int poolBase = (int)frameIndex * m_workerSlots;
        for (int s = 0; s < m_workerSlots; s++)
        {
            m_workerPools[poolBase + s]?.Reset();
        }
    }

    /// Declares one view's OPAQUE pass: the shaded colour and the auxiliary targets, against
    /// the depth the prepass wrote.
    ///
    /// The three bindings are NULLABLE where the Beef defaulted them to a constructed value: a
    /// C# default argument has to be a constant, and none of these is.
    public void DeclarePass(RenderView view, RendererRegistry registry,
        Diligent.RenderGraph.RenderGraph graph, uint frameIndex, uint viewIndex, RGHandle color,
        RGHandle depth, bool clearColor, TextureFormat colorFormat, RGHandle normal,
        RGHandle velocity, RGHandle material, RGHandle albedo, Float4x4 prevViewProj,
        Float2 jitter, Float2 prevJitter, ClusterBinding? cluster = null,
        ShadowBinding? shadow = null, IblBinding? ibl = null, LoadOp depthLoad = LoadOp.Load,
        RGSubresourceRange colorSub = default, RGHandle probeHandle = default,
        bool probeValid = false, uint probeBase = 0, uint probeCount = 0)
    {
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(graph);

        if ((view.Width == 0) || (view.Height == 0))
        {
            return;
        }

        ClusterBinding clusterBinding = cluster ?? new ClusterBinding();
        ShadowBinding shadowBinding = shadow ?? new ShadowBinding();
        IblBinding iblBinding = ibl ?? new IblBinding();

        LoadOp colorLoad = clearColor ? LoadOp.Clear : LoadOp.Load;
        Float4x4 drawViewProj = view.Camera.ViewProjection;

        _ = graph.AddRenderPass("forward", builder =>
        {
            // The sub range targets ONE LAYER when capturing into a cube face; empty is
            // the whole target.
            _ = builder.SetColorTarget(0, color, colorLoad, StoreOp.Store, view.Settings.Clear,
                colorSub);

            // The auxiliary targets, cleared per view: the view space normal, the motion
            // vector, the roughness and metallic the reflections read, and the diffuse
            // albedo screen space GI tints its gathered bounce by.
            _ = builder.SetColorTarget(1, normal, LoadOp.Clear, StoreOp.Store,
                ClearColor.Black);
            _ = builder.SetColorTarget(2, velocity, LoadOp.Clear, StoreOp.Store,
                ClearColor.Black);
            _ = builder.SetColorTarget(3, material, LoadOp.Clear, StoreOp.Store,
                ClearColor.Black);
            _ = builder.SetColorTarget(4, albedo, LoadOp.Clear, StoreOp.Store,
                ClearColor.Black);

            // Loaded after the prepass, for the early rejection; a capture, having no
            // prepass, clears instead.
            _ = builder.SetDepthTarget(depth, depthLoad, StoreOp.Store);
            _ = builder.SetViewport(view.ViewportX, view.ViewportY, view.ViewportWidth,
                view.ViewportHeight);

            if (clusterBinding.Valid)
            {
                _ = builder.ReadBuffer(clusterBinding.OffsetsHandle);
                _ = builder.ReadBuffer(clusterBinding.IndicesHandle);
            }

            // The WHOLE cascade array, which orders every cascade pass ahead of this one
            // and barriers every layer readable. The shading binds the full array view, so
            // the descriptor spans every layer, and each must be readable when this pass's
            // bundle samples it, INCLUDING the layers belonging to other views.
            if (shadowBinding.MapBound)
            {
                _ = builder.SampleDepth(shadowBinding.Handle);
            }

            // One atlas is shared by every view, so the whole texture is the dependency.
            if (shadowBinding.AtlasValid)
            {
                _ = builder.SampleDepth(shadowBinding.AtlasHandle);
            }

            if (iblBinding.Valid)
            {
                _ = builder.ReadTexture(iblBinding.PrefilterHandle);
                _ = builder.ReadTexture(iblBinding.BrdfHandle);
                _ = builder.ReadBuffer(iblBinding.ShHandle);
            }

            // The captured probe array, which orders the capture ahead of this pass and
            // barriers the WHOLE array readable, the uncaptured slices included.
            if (probeValid)
            {
                _ = builder.ReadTexture(probeHandle);
            }

            _ = builder.NeverCull();

            _ = builder.SetBundleExecute((encoder, bundles) =>
                ResolveAndEmit(view, registry, encoder, frameIndex, viewIndex, colorFormat,
                    drawViewProj, prevViewProj, jitter, prevJitter, PassAffinity.Opaque,
                    clusterBinding, shadowBinding, iblBinding, bundles,
                    TextureViewHandle.Invalid, probeValid, probeBase, probeCount));
        });
    }

    /// Declares one view's BLENDED pass: colour only, over the already lit image, depth tested
    /// against the opaque depth but never writing it, and drawn back to front.
    public void DeclareTransparent(RenderView view, RendererRegistry registry,
        Diligent.RenderGraph.RenderGraph graph, uint frameIndex, uint viewIndex, RGHandle color,
        RGHandle depth, TextureFormat colorFormat, Float4x4 drawViewProj, Float4x4 prevViewProj,
        Float2 jitter, Float2 prevJitter, ClusterBinding? cluster = null,
        ShadowBinding? shadow = null, IblBinding? ibl = null, uint probeBase = 0,
        uint probeCount = 0)
    {
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(graph);

        if ((view.Width == 0) || (view.Height == 0))
        {
            return;
        }

        ClusterBinding clusterBinding = cluster ?? new ClusterBinding();
        ShadowBinding shadowBinding = shadow ?? new ShadowBinding();
        IblBinding iblBinding = ibl ?? new IblBinding();

        _ = graph.AddRenderPass("transparent", builder =>
        {
            _ = builder.SetColorTarget(0, color, LoadOp.Load, StoreOp.Store,
                view.Settings.Clear);
            _ = builder.SetReadOnlyDepthTarget(depth);
            _ = builder.SetViewport(view.ViewportX, view.ViewportY, view.ViewportWidth,
                view.ViewportHeight);

            if (clusterBinding.Valid)
            {
                _ = builder.ReadBuffer(clusterBinding.OffsetsHandle);
                _ = builder.ReadBuffer(clusterBinding.IndicesHandle);
            }

            if (shadowBinding.MapBound)
            {
                _ = builder.SampleDepth(shadowBinding.Handle);
            }

            if (shadowBinding.AtlasValid)
            {
                _ = builder.SampleDepth(shadowBinding.AtlasHandle);
            }

            if (iblBinding.Valid)
            {
                _ = builder.ReadTexture(iblBinding.PrefilterHandle);
                _ = builder.ReadTexture(iblBinding.BrdfHandle);
                _ = builder.ReadBuffer(iblBinding.ShHandle);
            }

            _ = builder.NeverCull();

            _ = builder.SetBundleExecute((encoder, bundles) =>
            {
                // The opaque depth is readable now, being a read only target, so its
                // view is resolved and handed to the renderers for a soft particle to
                // sample. Nothing changes in the graph: it is already in that state.
                TextureViewHandle sceneDepth = graph.GetTextureView(depth);
                ResolveAndEmit(view, registry, encoder, frameIndex, viewIndex, colorFormat,
                    drawViewProj, prevViewProj, jitter, prevJitter, PassAffinity.Blended,
                    clusterBinding, shadowBinding, iblBinding, bundles, sceneDepth, true,
                    probeBase, probeCount);
            });
        });
    }

    /// World space interface, drawn AFTER the tone map into the final image and depth tested
    /// against the opaque depth: a panel keeps its authored colours, exactly as the screen
    /// tier's do, yet is still occluded by the scene in front of it. Unlit by design.
    ///
    /// <paramref name="encoded"/> draws through the colour target's UNORM twin view, so the pass
    /// blends the values the target stores (ViewSettings.EncodedBlending); the renderers then
    /// write encoded colour. A plain UNORM target stores encoded values already, so its draws
    /// write encoded colour too.
    public void DeclarePostTonemapUI(RenderView view, RendererRegistry registry,
        Diligent.RenderGraph.RenderGraph graph, uint frameIndex, uint viewIndex, RGHandle color,
        RGHandle depth, TextureFormat colorFormat, Float4x4 drawViewProj, Float4x4 prevViewProj,
        bool encoded = false)
    {
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(graph);

        if ((view.Width == 0) || (view.Height == 0))
        {
            return;
        }

        bool any = false;
        foreach (DrawItem item in view.DrawList)
        {
            if (CategoryRegistry.Instance.Affinity(item.Data!.Category)
                == PassAffinity.PostTonemap)
            {
                any = true;
                break;
            }
        }

        if (!any)
        {
            return;
        }

        encoded = encoded && (TextureFormats.SrgbTwin(colorFormat) != TextureFormat.Undefined);
        TextureFormat drawFormat = encoded ? TextureFormats.SrgbTwin(colorFormat) : colorFormat;
        bool encodedOutput = encoded
            || (!TextureFormats.IsSrgb(colorFormat) && !TextureFormats.IsFloat(colorFormat));
        _ = graph.AddRenderPass("worldui", builder =>
        {
            _ = builder.SetColorTarget(0, color, LoadOp.Load, StoreOp.Store,
                view.Settings.Clear, alternateView: encoded);
            _ = builder.SetReadOnlyDepthTarget(depth);
            _ = builder.SetViewport(view.ViewportX, view.ViewportY, view.ViewportWidth,
                view.ViewportHeight);
            _ = builder.NeverCull();

            // The depth is a read only target here, as in the transparent pass: its view softens
            // the particles drawn after tonemap.
            _ = builder.SetBundleExecute((encoder, bundles) =>
                ResolveAndEmit(view, registry, encoder, frameIndex, viewIndex, drawFormat,
                    drawViewProj, prevViewProj, new Float2(0, 0), new Float2(0, 0),
                    PassAffinity.PostTonemap, new ClusterBinding(), new ShadowBinding(),
                    new IblBinding(), bundles, graph.GetTextureView(depth), false, 0, 0,
                    encodedOutput));
        });
    }

    /// The format of the offset image a distortion draws into: in red and green how far to move
    /// the picture, in the image's own texture coordinates, added together; in alpha the depth
    /// of the nearest surface that distorts there, kept by a Max blend (reverse Z, so the larger
    /// is nearer), which the apply tests the scene against. Blue is unused. A distortion draw
    /// blends with BlendState.AdditiveMaxAlpha and writes its own depth into alpha.
    public const TextureFormat DistortionOffsetFormat = TextureFormat.RGBA16Float;

    /// The distortion draws: each writes how far to move the picture behind it into a fresh
    /// offset image, cleared to no offset, the depth read only so a distortion behind a wall
    /// writes nothing. Answers the image, or an invalid handle when the view has no distortion
    /// draw, in which case nothing is declared at all: no image, no pass.
    public RGHandle DeclareDistortion(RenderView view, RendererRegistry registry,
        Diligent.RenderGraph.RenderGraph graph, uint frameIndex, uint viewIndex, RGHandle depth,
        Float4x4 drawViewProj, Float4x4 prevViewProj)
    {
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(graph);

        if ((view.Width == 0) || (view.Height == 0) || !HasDistortion(view))
        {
            return RGHandle.Invalid;
        }

        RGHandle offsets = graph.CreateTransient("distortion.offsets",
            new RGTextureDesc(DistortionOffsetFormat, view.Width, view.Height));

        _ = graph.AddRenderPass("distortion", builder =>
        {
            _ = builder.SetColorTarget(0, offsets, LoadOp.Clear, StoreOp.Store,
                new ClearColor(0, 0, 0, 0));
            _ = builder.SetReadOnlyDepthTarget(depth);
            _ = builder.SetViewport(view.ViewportX, view.ViewportY, view.ViewportWidth,
                view.ViewportHeight);
            _ = builder.NeverCull();

            // The depth is a read only target here, as in the transparent pass, so a soft
            // particle that distorts fades against it there too.
            _ = builder.SetBundleExecute((encoder, bundles) =>
                ResolveAndEmit(view, registry, encoder, frameIndex, viewIndex,
                    DistortionOffsetFormat, drawViewProj, prevViewProj, new Float2(0, 0),
                    new Float2(0, 0), PassAffinity.Distortion, new ClusterBinding(),
                    new ShadowBinding(), new IblBinding(), bundles, graph.GetTextureView(depth),
                    false, 0, 0));
        });

        return offsets;
    }

    /// Whether the view draws anything that distorts.
    public static bool HasDistortion(RenderView view)
    {
        ArgumentNullException.ThrowIfNull(view);

        foreach (DrawItem item in view.DrawList)
        {
            if (CategoryRegistry.Instance.Affinity(item.Data!.Category)
                == PassAffinity.Distortion)
            {
                return true;
            }
        }

        return false;
    }

    public void Dispose() => ReleaseWorkerPools();

    /// Whether an item draws in this pass: its category's, and, for a view drawing from a mesh
    /// scene, not one of the meshes the scene's batches draw.
    private static bool InPass(RenderData? data, PassAffinity passAffinity,
        MeshScene? meshScene) =>
        (CategoryRegistry.Instance.Affinity(data!.Category) == passAffinity)
        && ((meshScene == null) || !MeshScene.DrawnFromMeshScene(data));

    /// Resolves this view's draws for one pass and emits them into bundles.
    private void ResolveAndEmit(RenderView view, RendererRegistry registry,
        ICommandEncoder encoder, uint frameIndex, uint viewIndex, TextureFormat colorFormat,
        Float4x4 drawViewProj, Float4x4 prevViewProj, Float2 jitter, Float2 prevJitter,
        PassAffinity passAffinity, ClusterBinding cluster, ShadowBinding shadow,
        IblBinding ibl, List<IRenderBundle> outBundles, TextureViewHandle sceneDepthView,
        bool probesEnabled, uint probeBase, uint probeCount, bool encodedTarget = false)
    {
        RenderRecordContext context = RenderRecordContext.ForCamera(view, m_timeSeconds,
            m_prevTimeSeconds);

        // The opaque pass draws jittered, for the temporal resolve; the blended one draws
        // unjittered, being composited after it.
        context.ViewProj = drawViewProj;
        context.PrevViewProj = prevViewProj;
        context.Jitter = jitter;
        context.PrevJitter = prevJitter;
        context.Ambient = (view.Scene != null)
            ? view.Scene.Ambient : new Float3(0.03f, 0.03f, 0.03f);

        if (view.Scene != null)
        {
            context.IblDiffuseIntensity = view.Scene.Sky.IblDiffuseIntensity;
            context.IblSpecularIntensity = view.Scene.Sky.IblSpecularIntensity;
            context.Lights = view.Scene.LightsMemory;
        }

        context.Cascades = shadow.Cascades;
        context.CascadeLayerBase = shadow.LayerBase;
        context.LocalShadowEntryBase = shadow.LocalShadowEntryBase;
        context.Cluster = cluster;
        context.FrameIndex = frameIndex;
        context.ViewIndex = viewIndex;
        context.ColorFormat = colorFormat;
        context.EncodedTarget = encodedTarget;
        context.DepthFormat = m_depthFormat;

        // ONLY the opaque pass renders into the multisampled target, so it and the renderers
        // it dispatches build multisampled pipelines and bundles. The blended pass and the
        // world interface run on the resolved image, so they stay single sampled.
        byte passSamples = ((passAffinity == PassAffinity.Opaque)
            && (view.Settings.Post.MsaaSamples > 1))
            ? view.Settings.Post.MsaaSamples
            : (byte)1;
        context.SampleCount = passSamples;

        context.SceneDepthView = sceneDepthView;
        context.ProbesEnabled = probesEnabled;
        context.ProbeBase = probeBase;
        context.ProbeCount = probeCount;
        context.Ibl = ibl;
        context.NeedsMotion = view.Settings.Post.NeedsMotion;
        context.DebugSemantic = (view.Settings.Debug != null)
            ? (byte)view.Settings.Debug.Semantic
            : (byte)0;

        // RESOLVE, on one thread. The list is category sorted, so this pass's items are
        // contiguous; within them, runs of the SAME RENDERER are handed to their owner. The
        // dispatch is per item rather than per category, so blended meshes and sprites
        // interleave by depth and each run still batches within one renderer.
        // A camera view that draws from a retained mesh scene leaves out the items its batches
        // draw, and has its renderers draw the batches after the items.
        MeshScene? meshScene = (passAffinity == PassAffinity.Opaque)
            ? view.MeshSceneToDraw : null;
        m_resolved.Clear();
        ReadOnlySpan<DrawItem> items = view.DrawList;
        int i = 0;
        while (i < items.Length)
        {
            if (!InPass(items[i].Data, passAffinity, meshScene))
            {
                i++;
                continue;
            }

            ushort rendererId = items[i].Data!.RendererId;
            int j = i + 1;
            while ((j < items.Length) && InPass(items[j].Data, passAffinity, meshScene)
                && (items[j].Data!.RendererId == rendererId))
            {
                j++;
            }

            Renderer? renderer = registry.ById(rendererId);
            renderer?.Resolve(context, items[i..j], m_resolved);

            i = j;
        }

        if (meshScene != null)
        {
            foreach (Renderer renderer in registry.Unique)
            {
                renderer.ResolveMeshScene(context, meshScene, m_resolved);
            }
        }

        // EMIT. The bundle records its own viewport up front, this view's sub rectangle rather
        // than the whole target, since a secondary buffer cannot inherit it.
        RenderBundleDesc desc = new RenderBundleDesc();
        desc.ColorFormats[0] = colorFormat;
        if (passAffinity != PassAffinity.Opaque)
        {
            desc.ColorFormatCount = 1;
        }
        else
        {
            desc.ColorFormats[1] = RenderFormats.GNormal;
            desc.ColorFormats[2] = RenderFormats.GVelocity;
            desc.ColorFormats[3] = RenderFormats.GMaterial;
            desc.ColorFormats[4] = RenderFormats.GAlbedo;
            desc.ColorFormatCount = 5;
        }

        desc.DepthStencilFormat = m_depthFormat;

        // A bundle's read only flags MUST match the pass that executes it, one backend
        // validating exactly that. Only the opaque pass writes depth; the others run over the
        // prepass depth read only. The engine's depth format carries no stencil, so the graph
        // never marks stencil read only and the bundle must not either.
        desc.DepthReadOnly = passAffinity != PassAffinity.Opaque;
        desc.StencilReadOnly = false;
        desc.SampleCount = passSamples;
        desc.ViewportX = view.ViewportX;
        desc.ViewportY = view.ViewportY;
        desc.Width = view.ViewportWidth;
        desc.Height = view.ViewportHeight;
        desc.Label = "forward.bundle";

        m_bundles.Clear();
        int total = m_resolved.Count;
        if (GlobalJobSystem.Has && (total >= ParallelEmitThreshold))
        {
            EmitParallel(desc, frameIndex);
        }
        else
        {
            IRenderBundleEncoder? bundleEncoder = encoder.CreateRenderBundleEncoder(desc);
            if (bundleEncoder != null)
            {
                DrawEmitState state = default;
                foreach (ResolvedDraw draw in CollectionsMarshal.AsSpan(m_resolved))
                {
                    DrawEmitter.EmitDraw(bundleEncoder, draw, ref state);
                }

                m_bundles.Add(bundleEncoder.Finish());
            }
        }

        foreach (IRenderBundle? bundle in m_bundles)
        {
            if (bundle != null)
            {
                outBundles.Add(bundle);
            }
        }
    }

    /// Splits the resolved draws into contiguous chunks and records each into its own bundle on
    /// a worker, from that CHUNK's own pool: the pools are indexed by chunk rather than by
    /// worker, so no two threads ever touch one. The bundles stay in draw order.
    private void EmitParallel(RenderBundleDesc desc, uint frameIndex)
    {
        JobSystem jobs = GlobalJobSystem.Current!;
        int slots = jobs.SlotCount;
        if (!EnsureWorkerPools(slots) || (m_workerSlots == 0))
        {
            return;
        }

        int total = m_resolved.Count;
        int grain = (total + slots - 1) / slots;
        int chunks = (grain > 0) ? ((total + grain - 1) / grain) : 1;

        m_bundles.Clear();
        for (int c = 0; c < chunks; c++)
        {
            m_bundles.Add(null);
        }

        int poolBase = (int)frameIndex * m_workerSlots;

        jobs.ParallelFor(chunks, c =>
        {
            // One pool per chunk, so the recording never shares one.
            ICommandPool? pool = m_workerPools[poolBase + c];
            if (pool == null)
            {
                return;
            }

            // The bundle is minted straight from the pool, so the pool never holds an open
            // primary list and its per frame reset stays legal on every backend.
            IRenderBundleEncoder? bundleEncoder = pool.CreateRenderBundleEncoder(desc);
            if (bundleEncoder == null)
            {
                return;
            }

            int first = c * grain;
            int last = System.Math.Min((c + 1) * grain, total);

            // This chunk's bundle's own.
            DrawEmitState state = default;
            for (int k = first; k < last; k++)
            {
                DrawEmitter.EmitDraw(bundleEncoder, m_resolved[k], ref state);
            }

            m_bundles[c] = bundleEncoder.Finish();
        });
    }

    /// Provisions the pool grid, one per frame slot and worker. It only grows.
    private bool EnsureWorkerPools(int slotCount)
    {
        if (slotCount <= m_workerSlots)
        {
            return m_workerSlots > 0;
        }

        ReleaseWorkerPools();

        int count = (int)m_framesInFlight * slotCount;
        for (int i = 0; i < count; i++)
        {
            if (!m_device.CreateCommandPool(QueueType.Graphics)
                .TryGetValue(out ICommandPool? pool))
            {
                ReleaseWorkerPools();
                return false;
            }

            m_workerPools.Add(pool);
        }

        m_workerSlots = slotCount;
        return true;
    }

    private void ReleaseWorkerPools()
    {
        for (int i = 0; i < m_workerPools.Count; i++)
        {
            ICommandPool? pool = m_workerPools[i];
            if (pool != null)
            {
                m_device.DestroyCommandPool(ref pool);
                m_workerPools[i] = pool;
            }
        }

        m_workerPools.Clear();
        m_workerSlots = 0;
    }
}
