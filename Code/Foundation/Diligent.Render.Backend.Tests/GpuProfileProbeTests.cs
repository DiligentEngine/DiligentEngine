using System;
using Diligent.Core;
using Diligent.Geometry;
using Diligent.Materials;
using Diligent.Materials.PipelineCache;
using Diligent.Profiling;
using Diligent.RenderGraph;
using Diligent.RHI;
using Diligent.RHI.TestSupport;
using Diligent.Shaders;
using Xunit;

namespace Diligent.Render.Backend.Tests;

/// The profiler's GPU lane on real devices, through the whole RenderFrame: with the profiler
/// armed, a frame's passes come back a frame or two later tagged with that frame, on the CPU's
/// clock (inside the CPU span that recorded and waited for them), in order, under the names the
/// CPU lane gives the same passes; where the device counts pipeline statistics, the passes
/// drawing a cube count its twelve triangles. Vulkan aligns the clocks by calibrated timestamps,
/// WebGPU by one sync point, and has no statistics.
public sealed class GpuProfileProbeTests
{
    private const uint Size = 128;

    private const uint Frames = 8;

    private readonly ITestOutputHelper m_output;

    public GpuProfileProbeTests(ITestOutputHelper output) => m_output = output;

    [Theory]
    [InlineData(ProbeBackend.Vulkan)]
    [InlineData(ProbeBackend.WebGpu)]
    [InlineData(ProbeBackend.Dx12)]
    public void AFramesGpuPassesComeBackTaggedInOrderOnTheCpusClock(ProbeBackend kind)
    {
        using BackendProbeFixture fixture = new BackendProbeFixture(kind);
        if (!fixture.Ready)
        {
            Assert.Skip(fixture.NotReady());
            return;
        }

        if (!fixture.Device!.Features.TimestampQueries)
        {
            Assert.Skip($"{kind}: no encoder timestamps, the GPU lane is absent");
            return;
        }

        Profiler profiler = new Profiler();
        GlobalProfiler.Init(profiler);

        try
        {
            bool built = Run(fixture, profiler, out Measure m);
            Assert.True(built, $"{kind}: the frames rendered");

            m_output.WriteLine($"{kind}: {m.FramesWithGpu} frames with GPU passes, "
                + $"{m.Passes} passes, {m.OutsideFrame} outside their frame, "
                + $"{m.OutOfOrder} out of order, {m.WithCounts} with counts; one frame: "
                + $"{m.Primitives} primitives, {m.Fragments} fragments; the device counts at "
                + $"least {m.FewestDraws} draws and {m.FewestPasses} render passes a frame, "
                + $"{m.TargetBytes >> 10} KiB of render targets");

            Assert.True(m.FramesWithGpu == Frames - 2,
                $"{kind}: {m.FramesWithGpu} frames with GPU passes");
            Assert.True(m.Passes >= m.FramesWithGpu);
            Assert.True(m.OutsideFrame == 0,
                $"{kind}: {m.OutsideFrame} passes outside their frame");
            Assert.True(m.OutOfOrder == 0, $"{kind}: {m.OutOfOrder} passes out of order");
            Assert.True(m.UnnamedOnCpu == 0,
                $"{kind}: {m.UnnamedOnCpu} passes the CPU lane does not name");

            // The depth prepass and the forward pass draw the cube, the tonemap its triangle.
            Assert.True(m.FewestDraws >= 3, $"{kind}: {m.FewestDraws} draws a frame");
            Assert.True(m.FewestPasses >= 3,
                $"{kind}: {m.FewestPasses} render passes a frame");
            Assert.True(m.TargetBytes >= Size * Size * 4,
                "the probe's own target, at least");

            if (fixture.Device.Features.PipelineStatisticsQueries)
            {
                Assert.True(m.WithCounts == m.Passes);
                Assert.True(m.Primitives >= 12,
                    $"{kind}: {m.Primitives} primitives, the cube's twelve triangles at "
                    + "least once");
                Assert.True(m.Fragments > 0);
            }
            else
            {
                Assert.True(m.WithCounts == 0);
            }
        }
        finally
        {
            GlobalProfiler.Shutdown();
        }
    }

    /// GPU work recorded outside any graph, timed by GpuPassTimer: a clear of a small target as
    /// `gui.window` once a frame, and as `gui.screen` twice a frame by two timers (two views of a
    /// game). Each frame's passes come back under those names, inside the frame's CPU span.
    [Theory]
    [InlineData(ProbeBackend.Vulkan)]
    [InlineData(ProbeBackend.WebGpu)]
    [InlineData(ProbeBackend.Dx12)]
    public void WorkTimedOutsideAGraphComesBackUnderItsNameOnceForEachTimer(ProbeBackend kind)
    {
        using BackendProbeFixture fixture = new BackendProbeFixture(kind);
        if (!fixture.Ready)
        {
            Assert.Skip(fixture.NotReady());
            return;
        }

        IDevice device = fixture.Device!;
        if (!device.Features.TimestampQueries)
        {
            Assert.Skip($"{kind}: no encoder timestamps, the timers measure nothing");
            return;
        }

        TextureHandle target = device.CreateTexture(new TextureDesc
        {
            Format = TextureFormat.RGBA8Unorm,
            Width = 16,
            Height = 16,
            Usage = TextureUsage.RenderTarget,
            Label = "gputimer.target",
        }).Value;
        TextureViewHandle view = device.CreateTextureView(target, new TextureViewDesc
        {
            Format = TextureFormat.RGBA8Unorm,
        }).Value;
        ICommandPool? pool = device.CreateCommandPool(QueueType.Graphics).Value;
        IFence? fence = device.CreateFence(0).Value;
        IQueue queue = device.GetQueue(QueueType.Graphics, 0);

        Profiler profiler = new Profiler();
        GlobalProfiler.Init(profiler);
        try
        {
            using GpuPassTimer window = new GpuPassTimer("gui.window");
            using GpuPassTimer screenA = new GpuPassTimer("gui.screen");
            using GpuPassTimer screenB = new GpuPassTimer("gui.screen");
            profiler.Arm();
            ulong firstFrame = 0;
            for (uint i = 0; i < Frames; i++)
            {
                profiler.BeginFrame();
                if (i == 0)
                {
                    firstFrame = profiler.CurrentFrameNumber;
                }

                ICommandEncoder? encoder = pool.CreateEncoder().Value;
                if (i == 0)
                {
                    encoder.TransitionTexture(target, ResourceState.Undefined,
                        ResourceState.RenderTarget);
                }

                foreach (GpuPassTimer timer in (GpuPassTimer[])[window, screenA, screenB])
                {
                    timer.Begin(device, encoder, i % 2, 2);
                    RenderPassDesc pass = new RenderPassDesc();
                    pass.ColorAttachments.Add(new ColorAttachment
                    {
                        View = view,
                        LoadOp = LoadOp.Clear,
                        StoreOp = StoreOp.Store,
                    });
                    encoder.BeginRenderPass(pass)?.End();
                    timer.End(encoder);
                }

                ICommandBuffer[] buffers = [encoder.Finish()];
                queue.Submit(buffers, fence, (ulong)i + 1);
                _ = fence.Wait((ulong)i + 1, ulong.MaxValue);
                pool.DestroyEncoder(ref encoder);
                profiler.EndFrame();
            }

            profiler.Disarm();

            // A slot's passes arrive when it comes round, two frames on.
            long slack = ProfileClock.TicksPerSecond / 500; // 2 ms
            uint framesWithGpu = 0;
            uint windows = 0;
            uint screens = 0;
            for (ulong k = firstFrame; k < firstFrame + Frames - 2; k++)
            {
                FrameRecord? record = profiler.Frame(k);
                Assert.NotNull(record);
                framesWithGpu += record.GpuValid ? 1u : 0u;
                foreach (GpuPassEvent pass in record.Gpu)
                {
                    windows += (pass.Name == profiler.InternName("gui.window")) ? 1u : 0u;
                    screens += (pass.Name == profiler.InternName("gui.screen")) ? 1u : 0u;
                    Assert.True(pass.BeginTick + slack >= record.BeginTick);
                    Assert.True(pass.EndTick <= record.EndTick + slack);
                }
            }

            Assert.Equal(Frames - 2, framesWithGpu);
            Assert.Equal(Frames - 2, windows);
            Assert.Equal(2 * (Frames - 2), screens);
        }
        finally
        {
            GlobalProfiler.Shutdown();
            device.WaitIdle();
            device.DestroyFence(ref fence);
            device.DestroyCommandPool(ref pool);
            device.DestroyTextureView(ref view);
            device.DestroyTexture(ref target);
        }
    }

    private bool Run(BackendProbeFixture fixture, Profiler profiler, out Measure result)
    {
        result = default;
        IDevice device = fixture.Device!;
        ShaderSystem shaders = fixture.Shaders!;

        using PipelineStateCache psoCache = new PipelineStateCache(shaders, device);
        using MaterialSystem materials = new MaterialSystem();
        if (materials.Initialize(device).IsError)
        {
            return false;
        }

        using MeshRenderer meshRenderer = new MeshRenderer(device, shaders, psoCache,
            materials, 2);
        if (meshRenderer.Initialize().IsError)
        {
            return false;
        }

        RendererRegistry registry = new RendererRegistry();
        registry.Register(meshRenderer);

        using TonemapPass tonemap = new TonemapPass(device, shaders, 2);
        if (tonemap.Initialize().IsError)
        {
            return false;
        }

        using RenderFrame frame = new RenderFrame(device, registry, 2, null, tonemap);

        StaticMesh cube = Primitives.Cube(1.0f);
        Material grey = MaterialPresets.CreatePbr("gpuprofile.grey",
            new Float4(0.6f, 0.6f, 0.6f, 1.0f), 0.0f, 0.8f);

        using ExtractedScene scene = new ExtractedScene();
        scene.SetAmbient(new Float3(0.3f, 0.3f, 0.3f));

        MeshRenderData cubeData = scene.Add<MeshRenderData>();
        cubeData.EntityId = 1;
        cubeData.World = Float4x4.Identity();
        cubeData.WorldRadius = 1.0f;
        cubeData.Mesh = cube;
        cubeData.Material = grey;
        cubeData.Category = RenderCategories.Opaque;

        TextureDesc textureDesc = new TextureDesc
        {
            Format = TextureFormat.RGBA8Unorm,
            Width = Size,
            Height = Size,
            Usage = TextureUsage.RenderTarget | TextureUsage.CopySrc,
            Label = "gpuprofile.target",
        };

        if (!device.CreateTexture(textureDesc).TryGetValue(out TextureHandle target))
        {
            return false;
        }

        try
        {
            if (!device.CreateTextureView(target, new TextureViewDesc
            {
                Format = TextureFormat.RGBA8Unorm,
            }).TryGetValue(out TextureViewHandle targetView))
            {
                return false;
            }

            if (!device.CreateCommandPool(QueueType.Graphics).TryGetValue(
                out ICommandPool? pool))
            {
                return false;
            }

            if (!device.CreateFence(0).TryGetValue(out IFence? fence))
            {
                return false;
            }

            IQueue queue = device.GetQueue(QueueType.Graphics, 0);

            ViewSettings settings = new ViewSettings
            {
                Clear = ClearColor.Black,
                TargetTexture = target,
                TargetFinalState = ResourceState.CopySrc,
            };

            settings.Post.BloomEnabled = false;
            settings.Post.TaaEnabled = false;

            ViewCamera camera = new ViewCamera
            {
                Position = new Float3(2.0f, 1.5f, 3.0f),
            };

            camera.View = Float4x4.LookAtRH(camera.Position, new Float3(0, 0, 0),
                new Float3(0, 1, 0));
            camera.Projection = Float4x4.PerspectiveFovRH(1.0472f, 1.0f, 0.1f, 100.0f);

            // Each profiler frame records, submits and waits for its GPU work, so every GPU
            // pass of frame k lies inside frame k's CPU span.
            profiler.Arm();
            ulong firstFrame = 0;
            result.FewestDraws = ulong.MaxValue;
            result.FewestPasses = ulong.MaxValue;

            for (uint i = 0; i < Frames; i++)
            {
                profiler.BeginFrame();
                if (i == 0)
                {
                    firstFrame = profiler.CurrentFrameNumber;
                }

                if (!pool!.CreateEncoder().TryGetValue(out ICommandEncoder? encoder))
                {
                    return false;
                }

                settings.TargetCurrentState = (i == 0) ? ResourceState.Undefined
                    : ResourceState.CopySrc;
                DeviceCounters before = device.Counters();
                frame.Begin(encoder!, i % 2);
                _ = frame.AddView(scene, camera, settings, targetView,
                    TextureFormat.RGBA8Unorm, Size, Size);
                frame.End();
                DeviceCounters after = device.Counters();
                result.FewestDraws = System.Math.Min(result.FewestDraws,
                    after.Draws - before.Draws);
                result.FewestPasses = System.Math.Min(result.FewestPasses,
                    after.RenderPasses - before.RenderPasses);
                result.TargetBytes = after.RenderTargetBytes;

                ICommandBuffer[] buffers = [encoder.Finish()];
                queue.Submit(buffers, fence!, (ulong)i + 1);
                _ = fence!.Wait((ulong)i + 1, ulong.MaxValue);
                pool.DestroyEncoder(ref encoder);
                profiler.EndFrame();
            }

            profiler.Disarm();

            // A slot's passes arrive when it comes round, two frames on: frames first to
            // first + 5 have theirs by now. The clocks may disagree by a sync point's half
            // round trip.
            //
            // 2 ms.
            long slack = ProfileClock.TicksPerSecond / 500;

            for (ulong k = firstFrame; k < firstFrame + Frames - 2; k++)
            {
                FrameRecord? record = profiler.Frame(k);
                Assert.True(record != null, $"frame {k} is kept");
                if ((record == null) || !record.GpuValid)
                {
                    continue;
                }

                result.FramesWithGpu++;
                long previousEnd = 0;
                ulong primitives = 0;
                ulong fragments = 0;

                foreach (GpuPassEvent pass in record.Gpu)
                {
                    result.Passes++;
                    if ((pass.BeginTick + slack < record.BeginTick)
                        || (pass.EndTick > record.EndTick + slack))
                    {
                        result.OutsideFrame++;

                        // Where it landed instead, so a failure says which way the clocks are
                        // out: an origin off by its sync's round trip puts every pass the same
                        // way and by the same amount, a frame or more from the frame that drew
                        // it.
                        double ms = 1000.0 / ProfileClock.TicksPerSecond;
                        m_output.WriteLine($"frame {k - firstFrame}'s pass {result.Passes} "
                            + $"begins {(pass.BeginTick - record.BeginTick) * ms} ms and ends "
                            + $"{(pass.EndTick - record.EndTick) * ms} ms from its frame's own "
                            + $"begin and end, a frame of "
                            + $"{(record.EndTick - record.BeginTick) * ms} ms");
                    }

                    if ((previousEnd != 0) && (pass.BeginTick + slack < previousEnd))
                    {
                        result.OutOfOrder++;
                    }

                    previousEnd = pass.EndTick;
                    bool named = false;
                    foreach (ThreadFrame thread in record.Threads)
                    {
                        foreach (ScopeEvent recorded in thread.Scopes)
                        {
                            named |= recorded.Name == pass.Name;
                        }
                    }

                    if (!named)
                    {
                        result.UnnamedOnCpu++;
                    }

                    if (pass.HasCounts)
                    {
                        result.WithCounts++;
                        primitives += pass.Counts.InputPrimitives;
                        fragments += pass.Counts.FragmentInvocations;
                    }
                }

                result.Primitives = System.Math.Max(result.Primitives, primitives);
                result.Fragments = System.Math.Max(result.Fragments, fragments);
            }

            device.WaitIdle();
            device.DestroyFence(ref fence);
            device.DestroyCommandPool(ref pool);
            device.DestroyTextureView(ref targetView);
            return true;
        }
        finally
        {
            device.DestroyTexture(ref target);
        }
    }

    private struct Measure
    {
        /// Frames whose GPU passes arrived, and the passes over them.
        public uint FramesWithGpu;
        public uint Passes;

        /// Passes not inside the CPU span of their frame, and passes that began before the one
        /// before them ended.
        public uint OutsideFrame;
        public uint OutOfOrder;

        /// GPU passes whose name no CPU scope of the frame has.
        public uint UnnamedOnCpu;

        /// Passes carrying pipeline statistics, and one frame's input primitives and fragments.
        public uint WithCounts;
        public ulong Primitives;
        public ulong Fragments;

        /// The device's counts over one frame (IDevice.Counters), fewest, and the render target
        /// memory held during the frames.
        public ulong FewestDraws;
        public ulong FewestPasses;
        public ulong TargetBytes;
    }
}
