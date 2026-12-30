using System;
using System.Collections.Generic;
using Diligent.RHI;
using Diligent.RHI.Null;
using Xunit;

namespace Diligent.RenderGraph.Tests;

/// Executing a graph against a device: allocation, pooling, the transient identities, and the
/// bundle path.
public class RGExecutionTests
{
    /// A null device, a command pool, an encoder, and an imported back buffer to draw into.
    private sealed class Harness : IDisposable
    {
        private IBackend? m_backend;
        private ICommandPool? m_pool;
        private ICommandEncoder? m_encoder;

        public Harness()
        {
            IBackend backend = NullRhi.CreateBackend();
            m_backend = backend;
            Device = backend.EnumerateAdapters()[0].CreateDevice(new DeviceDesc()).Value;
            m_pool = Device.CreateCommandPool(QueueType.Graphics).Value;
            m_encoder = m_pool.CreateEncoder().Value;

            TextureDesc textureDesc =
                TextureDesc.RenderTarget(TextureFormat.RGBA8Unorm, 64, 64);
            textureDesc.Label = "RGExecutionTests.Harness.this";
            Backbuffer = Device.CreateTexture(textureDesc).Value;

            TextureViewDesc viewDesc = new TextureViewDesc();
            viewDesc.Label = "RGExecutionTests.Harness.this";
            BackbufferView = Device.CreateTextureView(Backbuffer, viewDesc).Value;
        }

        public IDevice Device { get; }

        public ICommandEncoder Encoder => m_encoder!;

        public TextureHandle Backbuffer { get; private set; }

        public TextureViewHandle BackbufferView { get; private set; }

        public void Dispose()
        {
            TextureViewHandle view = BackbufferView;
            Device.DestroyTextureView(ref view);
            BackbufferView = view;

            TextureHandle texture = Backbuffer;
            Device.DestroyTexture(ref texture);
            Backbuffer = texture;

            if (m_pool != null)
            {
                m_pool.DestroyEncoder(ref m_encoder);
                Device.DestroyCommandPool(ref m_pool);
            }

            Device.Destroy();
            if (m_backend != null)
            {
                m_backend.Destroy();
                m_backend = null;
            }
        }
    }

    /// One frame: a transient written and then read into the back buffer, answering the
    /// transient's identity and view.
    private static void RunFrame(RenderGraph graph, Harness harness, int frameIndex,
        out ulong outGeneration, out TextureViewHandle outView)
    {
        ulong generation = 0;
        TextureViewHandle view = TextureViewHandle.Invalid;

        graph.SetOutputSize(64, 64);
        graph.BeginFrame(frameIndex);

        RGHandle backbuffer = graph.ImportTarget("Backbuffer", harness.Backbuffer,
            harness.BackbufferView, ResourceState.Present);
        RGHandle scene = graph.CreateTransient("Scene",
            new RGTextureDesc(TextureFormat.RGBA16Float, 64, 64));

        _ = graph.AddRenderPass("Scene", builder =>
        {
            _ = builder.SetColorTarget(0, scene, LoadOp.Clear, StoreOp.Store);
            _ = builder.SetExecute(encoder =>
            {
                generation = graph.GetTextureGeneration(scene);
                view = graph.GetTextureView(scene);
            });
        });
        _ = graph.AddRenderPass("Present", builder =>
        {
            _ = builder.ReadTexture(scene);
            _ = builder.SetColorTarget(0, backbuffer, LoadOp.Clear, StoreOp.Store);
            _ = builder.NeverCull();
            _ = builder.SetExecute(encoder => { });
        });

        Assert.True(graph.Execute(harness.Encoder).IsOk);
        graph.EndFrame();

        outGeneration = generation;
        outView = view;
    }

    /// A colour target drawn through its sRGB or UNORM twin: an imported one through the view its
    /// owner gave, a transient made with an alternate format through a view made for the frame,
    /// and neither has one unless it was given or made so.
    [Fact]
    public void APassDrawsThroughATargetsTwinView()
    {
        using Harness harness = new Harness();
        using RenderGraph graph = new RenderGraph(harness.Device);
        TextureViewDesc twinDesc = new TextureViewDesc();
        twinDesc.Format = TextureFormat.RGBA8UnormSrgb;
        TextureViewHandle twin = harness.Device.CreateTextureView(harness.Backbuffer, twinDesc).Value;

        graph.SetOutputSize(64, 64);
        graph.BeginFrame(0);
        RGHandle backbuffer = graph.ImportTarget("Backbuffer", harness.Backbuffer,
            harness.BackbufferView, ResourceState.Present);
        Assert.False(graph.HasAlternateView(backbuffer));
        graph.SetAlternateView(backbuffer, twin);
        Assert.True(graph.HasAlternateView(backbuffer));

        RGHandle plain = graph.CreateTransient("Plain",
            new RGTextureDesc(TextureFormat.RGBA8UnormSrgb, 64, 64));
        RGTextureDesc twinned = new RGTextureDesc(TextureFormat.RGBA8UnormSrgb, 64, 64);
        twinned.AlternateViewFormat = TextureFormat.RGBA8Unorm;
        RGHandle scene = graph.CreateTransient("Scene", twinned);
        Assert.False(graph.HasAlternateView(plain));
        Assert.True(graph.HasAlternateView(scene));

        TextureViewHandle sceneOwn = TextureViewHandle.Invalid;
        TextureViewHandle sceneTwin = TextureViewHandle.Invalid;
        _ = graph.AddRenderPass("Scene", builder =>
        {
            _ = builder.SetColorTarget(0, scene, LoadOp.Clear, StoreOp.Store, alternateView: true);
            _ = builder.SetExecute(encoder =>
            {
                sceneOwn = graph.GetTextureView(scene);
                sceneTwin = graph.GetAlternateView(scene);
            });
        });
        _ = graph.AddRenderPass("Present", builder =>
        {
            _ = builder.ReadTexture(scene);
            _ = builder.SetColorTarget(0, backbuffer, LoadOp.Load, StoreOp.Store, alternateView: true);
            _ = builder.NeverCull();
            _ = builder.SetExecute(encoder => { });
        });

        RecordingEncoder recording = new RecordingEncoder { Inner = harness.Encoder };
        Assert.True(graph.Execute(recording).IsOk);
        graph.EndFrame();

        Assert.Equal(2, recording.RenderPasses.Count);
        Assert.True(sceneTwin.IsValid);
        Assert.NotEqual(sceneOwn, sceneTwin);
        Assert.Equal(sceneTwin, recording.RenderPasses[0].ColorAttachments[0].View);
        Assert.Equal(twin, recording.RenderPasses[1].ColorAttachments[0].View);

        harness.Device.DestroyTextureView(ref twin);
    }

    /// A pooled texture keeps its identity, which is what lets a bind group cache over the view
    /// stay valid rather than being rebuilt every frame.
    [Fact]
    public void APooledTransientKeepsItsIdentity()
    {
        using Harness harness = new Harness();
        using RenderGraph graph = new RenderGraph(harness.Device);

        RunFrame(graph, harness, 0, out ulong firstGeneration,
            out TextureViewHandle firstView);
        RunFrame(graph, harness, 1, out ulong secondGeneration,
            out TextureViewHandle secondView);

        Assert.NotEqual(0ul, firstGeneration);
        Assert.True(firstView.IsValid);
        Assert.Equal(firstGeneration, secondGeneration);
        Assert.Equal(firstView, secondView);
    }

    /// Two DIFFERENT transients are two different physical textures, so their identities differ: a
    /// cache keyed on one must not serve the other.
    [Fact]
    public void DistinctTransientsGetDistinctIdentities()
    {
        using Harness harness = new Harness();
        using RenderGraph graph = new RenderGraph(harness.Device);

        ulong firstGeneration = 0;
        ulong secondGeneration = 0;

        graph.SetOutputSize(64, 64);
        graph.BeginFrame(0);

        RGHandle backbuffer = graph.ImportTarget("Backbuffer", harness.Backbuffer,
            harness.BackbufferView, ResourceState.Present);
        RGHandle first = graph.CreateTransient("A",
            new RGTextureDesc(TextureFormat.RGBA16Float, 64, 64));
        RGHandle second = graph.CreateTransient("B",
            new RGTextureDesc(TextureFormat.RGBA8Unorm, 32, 32));

        _ = graph.AddRenderPass("PassA", builder =>
        {
            _ = builder.SetColorTarget(0, first, LoadOp.Clear, StoreOp.Store);
            _ = builder.SetExecute(encoder =>
                firstGeneration = graph.GetTextureGeneration(first));
        });
        _ = graph.AddRenderPass("PassB", builder =>
        {
            _ = builder.SetColorTarget(0, second, LoadOp.Clear, StoreOp.Store);
            _ = builder.SetExecute(encoder =>
                secondGeneration = graph.GetTextureGeneration(second));
        });
        _ = graph.AddRenderPass("Sink", builder =>
        {
            _ = builder.SetColorTarget(0, backbuffer, LoadOp.Clear, StoreOp.Store);
            _ = builder.ReadTexture(first);
            _ = builder.ReadTexture(second);
            _ = builder.NeverCull();
            _ = builder.SetExecute(encoder => { });
        });

        Assert.True(graph.Execute(harness.Encoder).IsOk);

        Assert.NotEqual(0ul, firstGeneration);
        Assert.NotEqual(0ul, secondGeneration);
        Assert.NotEqual(firstGeneration, secondGeneration);
    }

    /// A CULLED pass's body never runs, which is the whole point of culling.
    [Fact]
    public void ACulledPassDoesNotRun()
    {
        using Harness harness = new Harness();
        using RenderGraph graph = new RenderGraph(harness.Device);

        bool orphanRan = false;
        bool keptRan = false;

        graph.SetOutputSize(64, 64);
        graph.BeginFrame(0);
        RGHandle backbuffer = graph.ImportTarget("Backbuffer", harness.Backbuffer,
            harness.BackbufferView, ResourceState.Present);
        RGHandle orphaned = graph.CreateTransient("Orphaned",
            new RGTextureDesc(TextureFormat.RGBA8Unorm, 64, 64));

        _ = graph.AddRenderPass("Orphan", builder =>
        {
            _ = builder.SetColorTarget(0, orphaned, LoadOp.Clear, StoreOp.Store);
            _ = builder.SetExecute(encoder => orphanRan = true);
        });
        _ = graph.AddRenderPass("Kept", builder =>
        {
            _ = builder.SetColorTarget(0, backbuffer, LoadOp.Clear, StoreOp.Store);
            _ = builder.NeverCull();
            _ = builder.SetExecute(encoder => keptRan = true);
        });

        Assert.True(graph.Execute(harness.Encoder).IsOk);
        Assert.False(orphanRan);
        Assert.True(keptRan);
    }

    /// A condition that says no skips the pass for THIS FRAME without rebuilding the graph.
    [Fact]
    public void AFalseConditionSkipsThePass()
    {
        using Harness harness = new Harness();
        using RenderGraph graph = new RenderGraph(harness.Device);

        bool ran = false;
        graph.SetOutputSize(64, 64);
        graph.BeginFrame(0);
        RGHandle backbuffer = graph.ImportTarget("Backbuffer", harness.Backbuffer,
            harness.BackbufferView, ResourceState.Present);

        _ = graph.AddRenderPass("Conditional", builder =>
        {
            _ = builder.SetColorTarget(0, backbuffer, LoadOp.Clear, StoreOp.Store);
            _ = builder.NeverCull();
            _ = builder.EnableIf(() => false);
            _ = builder.SetExecute(encoder => ran = true);
        });

        Assert.True(graph.Execute(harness.Encoder).IsOk);
        Assert.False(ran);
        Assert.False(graph.Passes[0].IsCulled, "skipped rather than culled");
    }

    /// A bundle pass records its bundles BEFORE the pass begins, which is the only time a bundle
    /// can be made, and the graph then replays them inside it.
    [Fact]
    public void ABundlePassRecordsBeforeThePassBegins()
    {
        using Harness harness = new Harness();
        using RenderGraph graph = new RenderGraph(harness.Device);

        bool recorded = false;
        graph.SetOutputSize(64, 64);
        graph.BeginFrame(0);
        RGHandle backbuffer = graph.ImportTarget("Backbuffer", harness.Backbuffer,
            harness.BackbufferView, ResourceState.Present);

        _ = graph.AddRenderPass("Bundled", builder =>
        {
            _ = builder.SetColorTarget(0, backbuffer, LoadOp.Clear, StoreOp.Store);
            _ = builder.NeverCull();
            _ = builder.SetBundleExecute((encoder, bundles) => recorded = true);
        });

        Assert.True(graph.Execute(harness.Encoder).IsOk);
        Assert.True(recorded);
    }

    /// A bundle pass that produces NO bundles still runs, so its attachments are still cleared: a
    /// frame where the workers had nothing to draw is not a frame with no pass.
    [Fact]
    public void ABundlePassWithNoBundlesStillRuns()
    {
        using Harness harness = new Harness();
        using RenderGraph graph = new RenderGraph(harness.Device);

        graph.SetOutputSize(64, 64);
        graph.BeginFrame(0);
        RGHandle backbuffer = graph.ImportTarget("Backbuffer", harness.Backbuffer,
            harness.BackbufferView, ResourceState.Present);

        _ = graph.AddRenderPass("Empty", builder =>
        {
            _ = builder.SetColorTarget(0, backbuffer, LoadOp.Clear, StoreOp.Store);
            _ = builder.NeverCull();
            _ = builder.SetBundleExecute((encoder, bundles) => { });
        });

        Assert.True(graph.Execute(harness.Encoder).IsOk);
        Assert.Equal(1, graph.ExecutionOrder.Length);
    }

    /// A compute pass and a copy pass record through their own callbacks.
    [Fact]
    public void ComputeAndCopyPassesRun()
    {
        using Harness harness = new Harness();
        using RenderGraph graph = new RenderGraph(harness.Device);

        bool computeRan = false;
        bool copyRan = false;

        graph.BeginFrame(0);
        _ = graph.AddComputePass("Compute", builder =>
        {
            _ = builder.HasSideEffects();
            _ = builder.SetComputeExecute(encoder => computeRan = true);
        });
        _ = graph.AddCopyPass("Copy", builder =>
        {
            _ = builder.HasSideEffects();
            _ = builder.SetCopyExecute(encoder => copyRan = true);
        });

        Assert.True(graph.Execute(harness.Encoder).IsOk);
        Assert.True(computeRan && copyRan);
    }

    /// A transient nothing references is NEVER ALLOCATED, which is the other half of culling.
    [Fact]
    public void AnUnreferencedTransientIsNotAllocated()
    {
        using Harness harness = new Harness();
        using RenderGraph graph = new RenderGraph(harness.Device);

        graph.SetOutputSize(64, 64);
        graph.BeginFrame(0);
        RGHandle unused = graph.CreateTransient("Unused",
            new RGTextureDesc(TextureFormat.RGBA8Unorm, 64, 64));

        Assert.True(graph.Compile().IsOk);
        Assert.False(graph.GetTexture(unused).IsValid);
    }

    /// The pool ages out what nothing has asked for, so a target that stops being used does not
    /// sit on GPU memory forever.
    [Fact]
    public void ThePoolAgesOutWhatIsUnwanted()
    {
        using Harness harness = new Harness();
        using TransientTexturePool pool = new TransientTexturePool(harness.Device);
        pool.MaxUnusedFrames = 2;

        TextureDesc desc = TextureDesc.RenderTarget(TextureFormat.RGBA8Unorm, 16, 16);
        desc.Label = "RGExecutionTests.ThePoolAgesOutWhatIsUnwanted";
        TextureHandle texture = harness.Device.CreateTexture(desc).Value;

        TextureViewDesc viewDesc = new TextureViewDesc();
        viewDesc.Label = "RGExecutionTests.ThePoolAgesOutWhatIsUnwanted";
        TextureViewHandle view = harness.Device.CreateTextureView(texture, viewDesc).Value;
        pool.ReturnToPool(desc, texture, view, 1);
        Assert.Equal(1, pool.Count);

        pool.EndFrame();
        pool.EndFrame();
        Assert.Equal(1, pool.Count);

        pool.EndFrame();
        Assert.Equal(0, pool.Count);
    }

    /// Matching is EXACT: a target that differs in any of its description is a different target,
    /// and handing back a near miss gives a pass the wrong shape.
    [Fact]
    public void ThePoolMatchesExactly()
    {
        using Harness harness = new Harness();
        using TransientTexturePool pool = new TransientTexturePool(harness.Device);

        TextureDesc desc = TextureDesc.RenderTarget(TextureFormat.RGBA8Unorm, 16, 16);
        desc.Label = "RGExecutionTests.ThePoolMatchesExactly";
        TextureHandle texture = harness.Device.CreateTexture(desc).Value;

        TextureViewDesc viewDesc = new TextureViewDesc();
        viewDesc.Label = "RGExecutionTests.ThePoolMatchesExactly";
        TextureViewHandle view = harness.Device.CreateTextureView(texture, viewDesc).Value;
        pool.ReturnToPool(desc, texture, view, 7);

        TextureDesc different = desc;
        different.Width = 32;
        Assert.False(pool.TryAcquire(different, out TextureHandle missTexture,
            out TextureViewHandle missView, out ulong missGeneration));
        Assert.False(missTexture.IsValid);
        Assert.False(missView.IsValid);
        Assert.Equal(0ul, missGeneration);

        Assert.True(pool.TryAcquire(desc, out TextureHandle hitTexture,
            out TextureViewHandle hitView, out ulong hitGeneration));
        Assert.Equal(texture, hitTexture);
        Assert.Equal(7ul, hitGeneration);
        Assert.Equal(0, pool.Count);

        // Acquiring took it out of the pool, so the pool will not free it.
        harness.Device.DestroyTextureView(ref hitView);
        harness.Device.DestroyTexture(ref hitTexture);
    }

    /// A camera's render texture: written by one view, then sampled later in the same frame by a
    /// pass that does not declare it (a sprite, a UI image). It must be shader readable by then,
    /// not only at the end of the graph, where its final state used to be applied.
    [Fact]
    public void AnImportedTargetTakesItsFinalStateRightAfterItsLastPass()
    {
        using Harness harness = new Harness();
        TextureDesc desc = TextureDesc.RenderTarget(TextureFormat.RGBA8Unorm, 32, 32);
        desc.Label = "RGExecutionTests.Minimap";
        TextureHandle target = harness.Device.CreateTexture(desc).Value;

        TextureViewDesc viewDesc = new TextureViewDesc();
        viewDesc.Label = "RGExecutionTests.Minimap";
        TextureViewHandle targetView =
            harness.Device.CreateTextureView(target, viewDesc).Value;

        try
        {
            List<string> log = [];
            RecordingEncoder encoder = new RecordingEncoder();
            encoder.Inner = harness.Encoder;
            encoder.Log = log;

            using RenderGraph graph = new RenderGraph(harness.Device);
            graph.SetOutputSize(64, 64);
            graph.BeginFrame(0);
            RGHandle minimap = graph.ImportTarget("Minimap", target, targetView,
                ResourceState.ShaderRead, ResourceState.ShaderRead);
            RGHandle backbuffer = graph.ImportTarget("Backbuffer", harness.Backbuffer,
                harness.BackbufferView, ResourceState.Present);
            _ = graph.AddRenderPass("DrawMinimap", builder =>
            {
                _ = builder.SetColorTarget(0, minimap, LoadOp.Clear, StoreOp.Store);
                _ = builder.NeverCull();
                _ = builder.SetExecute(pass => log.Add("draw minimap"));
            });
            _ = graph.AddRenderPass("DrawWorld", builder =>
            {
                _ = builder.SetColorTarget(0, backbuffer, LoadOp.Clear, StoreOp.Store);
                _ = builder.NeverCull();
                _ = builder.SetExecute(pass => log.Add("draw world"));
            });
            Assert.True(graph.Execute(encoder).IsOk);
            graph.EndFrame();

            Assert.Equal(3, log.Count);
            Assert.Equal("draw minimap", log[0]);
            Assert.Equal("target->shader-read", log[1]);
            Assert.Equal("draw world", log[2]);
        }
        finally
        {
            harness.Device.DestroyTextureView(ref targetView);
            harness.Device.DestroyTexture(ref target);
        }
    }

    /// The graph is declared anew every frame. The records of its passes and resources are kept
    /// between frames, and so are its transient textures and buffers, so a steady frame makes no
    /// garbage.
    [Fact]
    public void ASteadyFrameAllocatesNothing()
    {
        using Harness harness = new Harness();
        using RenderGraph graph = new RenderGraph(harness.Device);
        graph.SetOutputSize(64, 64);
        SteadyFrame frame = new SteadyFrame(harness);
        for (int i = 0; i < 4; i++)
        {
            frame.Run(graph, i % 2);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        bool executed = frame.Run(graph, 0);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.True(executed);
        Assert.Equal(0, allocated);
    }

    /// A transient buffer is the same GPU buffer the next frame, as a transient texture is.
    [Fact]
    public void ATransientBufferIsReusedTheNextFrame()
    {
        using Harness harness = new Harness();
        using RenderGraph graph = new RenderGraph(harness.Device);
        graph.SetOutputSize(64, 64);
        SteadyFrame frame = new SteadyFrame(harness);
        BufferHandle first = BufferHandle.Invalid;
        BufferHandle second = BufferHandle.Invalid;
        Assert.True(frame.Run(graph, 0, () => first = BufferOf(graph, "Data")));
        Assert.True(frame.Run(graph, 1, () => second = BufferOf(graph, "Data")));
        Assert.True(first.IsValid);
        Assert.Equal(first, second);
    }

    private static BufferHandle BufferOf(RenderGraph graph, string name)
    {
        foreach (RenderGraphResource? resource in graph.Resources)
        {
            if ((resource != null) && (resource.Name == name))
            {
                return resource.Buffer;
            }
        }

        return BufferHandle.Invalid;
    }

    /// A compute pass filling a transient buffer, a pass drawing into a transient target from it,
    /// and one copying that to the backbuffer. Its setups are made once, so what a frame allocates
    /// is the graph's own.
    private sealed class SteadyFrame
    {
        private static readonly Action<IComputePassEncoder> s_fill = pass => { };
        private static readonly Action<IRenderPassEncoder> s_draw = pass => { };

        private readonly Harness m_harness;
        private readonly Action<PassBuilder> m_fill;
        private readonly Action<PassBuilder> m_draw;
        private readonly Action<PassBuilder> m_present;
        private RGHandle m_data;
        private RGHandle m_target;
        private RGHandle m_backbuffer;

        public SteadyFrame(Harness harness)
        {
            m_harness = harness;
            m_fill = builder =>
            {
                _ = builder.WriteStorage(m_data);
                _ = builder.SetComputeExecute(s_fill);
            };
            m_draw = builder =>
            {
                _ = builder.ReadBuffer(m_data);
                _ = builder.SetColorTarget(0, m_target, LoadOp.Clear, StoreOp.Store);
                _ = builder.SetExecute(s_draw);
            };
            m_present = builder =>
            {
                _ = builder.ReadTexture(m_target);
                _ = builder.SetColorTarget(0, m_backbuffer, LoadOp.Clear, StoreOp.Store);
                _ = builder.NeverCull();
                _ = builder.SetExecute(s_draw);
            };
        }

        /// <paramref name="compiled"/>: called once the frame's transients are allocated, before
        /// the graph records and hands them back.
        public bool Run(RenderGraph graph, int slot, Action? compiled = null)
        {
            graph.BeginFrame(slot);
            m_data = graph.CreateTransientBuffer("Data",
                new RGBufferDesc(256, BufferUsage.Storage));
            m_target = graph.CreateTransient("Target", new RGTextureDesc(TextureFormat.RGBA8Unorm));
            m_backbuffer = graph.ImportTarget("Backbuffer", m_harness.Backbuffer,
                m_harness.BackbufferView, ResourceState.Present);
            _ = graph.AddComputePass("Fill", m_fill);
            _ = graph.AddRenderPass("Draw", m_draw);
            _ = graph.AddRenderPass("Present", m_present);
            bool ok = graph.Compile().IsOk;
            compiled?.Invoke();
            ok &= graph.Execute(m_harness.Encoder).IsOk;
            graph.EndFrame();
            return ok;
        }
    }
}
