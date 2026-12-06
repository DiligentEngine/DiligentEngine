using System;
using Diligent.Profiling;
using Diligent.RHI;
using Diligent.RHI.Null;
using Xunit;

namespace Diligent.RenderGraph.Tests;

/// The render graph's half of the profiler, without a GPU: on the Null device (no timestamps) a
/// graph's passes show as CPU scopes of the frame and no GPU lane is made. The GPU path is probed
/// on Vulkan in the backend's own suites.
///
/// Serialized: these install the PROCESS WIDE global profiler, which the graph reads to decide
/// whether to measure, so two of them at once would each see the other's.
[Collection("GlobalProfiler")]
public class RGProfilerTests
{
    /// A device without timestamps gets no GPU profiler, and nothing breaks: one never initialised
    /// measures nothing.
    [Fact]
    public void ADeviceWithoutTimestampsGetsNoGpuProfilerAndNothingBreaks()
    {
        using NullDevice device = new NullDevice();
        Assert.False(device.Device.Features.TimestampQueries);

        using GraphProfiler gpu = new GraphProfiler();
        Assert.True(gpu.Init(device.Device, 2).IsError);

        ICommandPool pool = device.Device.CreateCommandPool(QueueType.Graphics).Value;
        ICommandEncoder? encoder = pool.CreateEncoder().Value;
        try
        {
            Profiler profiler = new Profiler();
            profiler.Arm();
            Assert.False(gpu.BeginFrame(encoder, 0, profiler));
            gpu.BeginPass(encoder, 0);
            gpu.EndPass(encoder);
            gpu.EndFrame(encoder);
            gpu.Destroy();
        }
        finally
        {
            ICommandPool? doomedPool = pool;
            pool.DestroyEncoder(ref encoder);
            device.Device.DestroyCommandPool(ref doomedPool);
        }
    }

    /// While armed, each executed pass is a CPU scope of the frame under its name, interned in the
    /// profiler's own table; a device without timestamps leaves the GPU lane empty.
    [Fact]
    public void WhileArmedEachExecutedPassIsACpuScopeOfTheFrame()
    {
        using NullDevice device = new NullDevice();
        TextureHandle target = device.MakeTexture(16, 16, "RGProfilerTests.target");
        TextureViewHandle view = device.MakeView(target, "RGProfilerTests.target");

        ICommandPool pool = device.Device.CreateCommandPool(QueueType.Graphics).Value;
        ICommandEncoder? encoder = pool.CreateEncoder().Value;
        try
        {
            Profiler profiler = new Profiler();
            profiler.Arm();
            GlobalProfiler.Init(profiler);
            try
            {
                profiler.BeginFrame();
                using (RenderGraph graph = new RenderGraph(device.Device))
                {
                    graph.SetOutputSize(16, 16);
                    graph.BeginFrame(0);
                    RGHandle output = graph.ImportTarget("Out", target, view,
                        ResourceState.Present);
                    _ = graph.AddRenderPass("rg.profiler.pass", builder =>
                    {
                        _ = builder.SetColorTarget(0, output, LoadOp.Clear, StoreOp.Store);
                        _ = builder.NeverCull();
                        _ = builder.SetExecute(passEncoder => { });
                    });
                    Assert.True(graph.Execute(encoder).IsOk);
                    graph.EndFrame();
                }

                profiler.EndFrame();

                FrameRecord? frame = profiler.LatestFrame;
                Assert.NotNull(frame);
                int found = 0;
                foreach (ThreadFrame thread in frame!.Threads)
                {
                    foreach (ScopeEvent recorded in thread.Scopes)
                    {
                        if (string.Equals(profiler.NameOf(recorded.Name), "rg.profiler.pass",
                            StringComparison.Ordinal))
                        {
                            found++;
                        }
                    }
                }

                Assert.Equal(1, found);
                Assert.False(frame.GpuValid, "no timestamps on this device: no GPU lane");
                Assert.True(profiler.InternName("rg.profiler.pass") < profiler.NameCount,
                    "interned once, in this profiler's table");
            }
            finally
            {
                GlobalProfiler.Shutdown();
            }
        }
        finally
        {
            ICommandPool? doomedPool = pool;
            pool.DestroyEncoder(ref encoder);
            device.Device.DestroyCommandPool(ref doomedPool);
        }
    }
}

/// The global profiler is process wide, so the suites that install one do not run beside anything
/// that reads it.
[CollectionDefinition("GlobalProfiler", DisableParallelization = true)]
public sealed class GlobalProfilerCollection
{
}
