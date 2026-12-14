using System;
using System.Diagnostics;
using Diligent.RHI;
using Diligent.RHI.Vulkan;
using Xunit;

namespace Diligent.RHI.Vulkan.Tests;

/// What the profiler needs from queries: a queue reads its timestamp and the profiler's clock
/// together (calibrated timestamps), and a pipeline statistics query resolves to a record as
/// wide as the device says, decoded into the RHI's counters. On a real adapter; each case
/// skips without one.
///
/// The Beef gave each case its own device through a `WithDevice` closure. A fixture is the
/// same thing with the lifetime owned by the runner, and these do not mutate the device, so
/// they share one. The last case keeps its own: it needs the VALIDATION LAYERS on, which is
/// a property of the backend rather than of the device.
[Collection("Vulkan")]
public unsafe class VulkanQueryTests : IClassFixture<VulkanDeviceFixture>
{
    private readonly VulkanDeviceFixture m_fixture;

    public VulkanQueryTests(VulkanDeviceFixture fixture) => m_fixture = fixture;

    /// A calibration reads the GPU's timestamp beside the profiler's clock: the CPU side lies
    /// between two reads of that clock, and over a while the GPU's ticks track it.
    [Fact]
    public void ACalibrationReadsTheGpusTimestampBesideTheProfilersClock()
    {
        IDevice device = m_fixture.Require();

        IQueue queue = device.GetQueue(QueueType.Graphics);
        Assert.NotNull(queue);
        if (!device.Features.TimestampCalibration)
        {
            Assert.False(queue.CalibrateTimestamps(out ulong _, out long _));
            Assert.Skip("no calibrated timestamps on this adapter, only the refusal checked");
        }

        long before = Stopwatch.GetTimestamp();
        Assert.True(queue.CalibrateTimestamps(out ulong gpu0, out long cpu0));
        long after = Stopwatch.GetTimestamp();

        if (!OperatingSystem.IsWindows())
        {
            // On POSIX Stopwatch reads the same absolute CLOCK_MONOTONIC the profiler does
            // (on Windows it counts from its own start, so the bracket cannot be checked). The
            // calibration answers in microseconds and Stopwatch counts at its Frequency, which is
            // nanoseconds on Linux: the Beef's Stopwatch counted microseconds, so its bracket
            // compared like with like and this one has to convert.
            long beforeMicroseconds = (long)(before * (1.0e6 / Stopwatch.Frequency));
            long afterMicroseconds = (long)Math.Ceiling(after * (1.0e6 / Stopwatch.Frequency));
            Assert.True((cpu0 >= beforeMicroseconds) && (cpu0 <= afterMicroseconds),
                $"{cpu0} outside [{beforeMicroseconds}, {afterMicroseconds}]");
        }

        // Over a while, the GPU's ticks times its period track the CPU's time. Each
        // calibration reads the two clocks within the driver's deviation, a few tenths of a
        // millisecond on a phone's Mali (where 30 ms between them missed by 1.2%), so the
        // while is long enough for that to stay well inside the 1%.
        // 200 ms, in THIS Stopwatch's ticks. The Beef added a flat 200,000 because its
        // Stopwatch counted microseconds; .NET's counts at Stopwatch.Frequency, which is
        // 10 MHz on Windows, so the same literal waited 20 ms and the case failed on the
        // 199 ms floor below. Derived from the frequency rather than written out.
        long until = Stopwatch.GetTimestamp() + (Stopwatch.Frequency / 5);
        while (Stopwatch.GetTimestamp() < until)
        {
        }

        Assert.True(queue.CalibrateTimestamps(out ulong gpu1, out long cpu1));
        double cpuMs = (cpu1 - cpu0) / 1000.0;
        double gpuMs = (gpu1 - gpu0) * (double)queue.TimestampPeriod() / 1.0e6;
        Assert.True(cpuMs >= 199.0, $"the wait took {cpuMs} ms");
        Assert.True(Math.Abs(gpuMs - cpuMs) <= 0.01 * cpuMs,
            $"GPU {gpuMs} ms against CPU {cpuMs} ms");
    }

    /// A statistics query resolves to a record the device decodes: two queries around no work
    /// read nought in every counter, each in its own record (the resolve once wrote every
    /// query eight bytes apart).
    [Fact]
    public void AStatisticsQueryResolvesToARecordTheDeviceDecodes()
    {
        IDevice device = m_fixture.Require();

        Assert.Equal(8u, device.QueryResultSize(QueryType.Timestamp));
        if (!device.Features.PipelineStatisticsQueries)
        {
            Assert.Equal(0u, device.QueryResultSize(QueryType.PipelineStatistics));
            Assert.Skip("no pipeline statistics on this adapter");
        }

        uint recordSize = device.QueryResultSize(QueryType.PipelineStatistics);
        Assert.True(recordSize >= sizeof(ulong) * 6);

        QuerySetDesc queryDesc = new QuerySetDesc();
        queryDesc.Type = QueryType.PipelineStatistics;
        queryDesc.Count = 2;
        queryDesc.Label = "VulkanQueryTests.statistics";
        Assert.True(device.CreateQuerySet(queryDesc).TryGetValue(out QuerySetHandle set));

        BufferDesc bufferDesc = new BufferDesc();
        bufferDesc.Size = (ulong)recordSize * 2;
        bufferDesc.Usage = BufferUsage.CopyDst;
        bufferDesc.Memory = MemoryLocation.GpuToCpu;
        bufferDesc.Label = "VulkanQueryTests.readback";
        Assert.True(device.CreateBuffer(bufferDesc).TryGetValue(out BufferHandle readback));

        try
        {
            // A pattern, so a resolve that writes nothing would show.
            byte* pattern = (byte*)device.Map(readback);
            if (pattern != null)
            {
                for (ulong i = 0; i < bufferDesc.Size; i++)
                {
                    pattern[i] = 0xAB;
                }

                device.Unmap(readback);
            }

            Assert.True(device.CreateCommandPool(QueueType.Graphics)
                .TryGetValue(out ICommandPool? pool));
            try
            {
                Assert.True(pool!.CreateEncoder().TryGetValue(out ICommandEncoder? encoder));
                encoder!.ResetQuerySet(set, 0, 2);
                encoder.BeginPipelineStatisticsQuery(set, 0);
                encoder.EndPipelineStatisticsQuery(set, 0);
                encoder.BeginPipelineStatisticsQuery(set, 1);
                encoder.EndPipelineStatisticsQuery(set, 1);
                encoder.ResolveQuerySet(set, 0, 2, readback, 0);
                ICommandBuffer commandBuffer = encoder.Finish();
                Assert.NotNull(commandBuffer);

                Assert.True(device.CreateFence(0).TryGetValue(out IFence? fence));
                try
                {
                    ICommandBuffer[] buffers = [commandBuffer];
                    device.GetQueue(QueueType.Graphics).Submit(buffers, fence!, 1);
                    Assert.True(fence!.Wait(1));

                    byte* bytes = (byte*)device.Map(readback);
                    Assert.True(bytes != null);
                    for (uint q = 0; q < 2; q++)
                    {
                        PipelineStatistics statistics = device.DecodePipelineStatistics(
                            new ReadOnlySpan<byte>(bytes + (q * recordSize),
                                (int)recordSize));
                        Assert.Equal(0ul, statistics.InputVertices);
                        Assert.Equal(0ul, statistics.InputPrimitives);
                        Assert.Equal(0ul, statistics.VertexInvocations);
                        Assert.Equal(0ul, statistics.ClippingPrimitives);
                        Assert.Equal(0ul, statistics.FragmentInvocations);
                        Assert.Equal(0ul, statistics.ComputeInvocations);
                    }

                    device.Unmap(readback);
                }
                finally
                {
                    device.DestroyFence(ref fence);
                }

                pool.DestroyEncoder(ref encoder);
            }
            finally
            {
                device.DestroyCommandPool(ref pool);
            }
        }
        finally
        {
            device.DestroyBuffer(ref readback);
            device.DestroyQuerySet(ref set);
        }
    }

    /// Memory held follows the real allocations (the driver's sizes, at least what was
    /// asked), back to where it was once they are freed; and the driver reports its budget
    /// where it can.
    [Fact]
    public void MemoryHeldFollowsRealAllocationsAndTheDriverReportsItsBudget()
    {
        IDevice device = m_fixture.Require();

        DeviceCounters before = device.Counters();
        BufferDesc bufferDesc = new BufferDesc();
        bufferDesc.Size = 1 << 20;
        bufferDesc.Usage = BufferUsage.Storage;
        bufferDesc.Label = "VulkanQueryTests.counters.buffer";
        Assert.True(device.CreateBuffer(bufferDesc).TryGetValue(out BufferHandle buffer));

        TextureDesc targetDesc = TextureDesc.RenderTarget(TextureFormat.RGBA8Unorm, 256, 256);
        targetDesc.Label = "VulkanQueryTests.counters.target";
        Assert.True(device.CreateTexture(targetDesc).TryGetValue(out TextureHandle target));

        DeviceCounters held = device.Counters();
        Assert.True(held.BufferBytes - before.BufferBytes >= bufferDesc.Size);
        Assert.True(held.RenderTargetBytes - before.RenderTargetBytes >= 256 * 256 * 4);
        Assert.Equal(before.Buffers + 1, held.Buffers);
        Assert.Equal(before.Textures + 1, held.Textures);

        device.DestroyTexture(ref target);
        device.DestroyBuffer(ref buffer);
        DeviceCounters after = device.Counters();
        Assert.Equal(before.BufferBytes, after.BufferBytes);
        Assert.Equal(before.RenderTargetBytes, after.RenderTargetBytes);

        if (device.Features.MemoryBudget)
        {
            Assert.True(device.MemoryBudget(out ulong budget, out ulong used));
            Assert.True(budget > 0);
            Assert.True(used <= budget * 2);
        }
        else
        {
            Assert.False(device.MemoryBudget(out ulong _, out ulong _));
        }
    }

    /// The profiler wraps each pass in a statistics query, and a pass may run render bundles:
    /// Vulkan requires a secondary command buffer to inherit the active query's statistics
    /// flags, or vkCmdExecuteCommands is invalid (the profiler armed in any game that uses
    /// bundles). Under the layers, a bundle run inside a statistics query adds no error.
    ///
    /// Its own backend, because it needs the validation layers ON: the count it reads is only
    /// kept when they are installed and enabled.
    [Fact]
    public void ABundleRunsInsideAStatisticsQueryWithoutAValidationError()
    {
        if (!VulkanRhi.CreateBackend(true).TryGetValue(out IBackend? backend))
        {
            Assert.Skip("no Vulkan");
        }

        try
        {
            ReadOnlySpan<IAdapter> adapters = backend!.EnumerateAdapters();
            if (adapters.IsEmpty)
            {
                Assert.Skip("no Vulkan adapter");
            }

            if (!adapters[0].CreateDevice(new DeviceDesc()).TryGetValue(out IDevice? device))
            {
                Assert.Skip("no Vulkan device");
            }

            try
            {
                if (!device!.Features.PipelineStatisticsQueries)
                {
                    Assert.Skip("no pipeline statistics on this adapter");
                }

                int errorsBefore = VulkanRhi.ValidationErrorCount;

                QuerySetDesc queryDesc = new QuerySetDesc();
                queryDesc.Type = QueryType.PipelineStatistics;
                queryDesc.Count = 1;
                queryDesc.Label = "VulkanQueryTests.bundleStatistics";
                Assert.True(device.CreateQuerySet(queryDesc)
                    .TryGetValue(out QuerySetHandle set));
                Assert.True(device.CreateTexture(
                    TextureDesc.RenderTarget(TextureFormat.RGBA8Unorm, 64, 64))
                    .TryGetValue(out TextureHandle target));
                Assert.True(device.CreateTextureView(target, new TextureViewDesc())
                    .TryGetValue(out TextureViewHandle view));
                Assert.True(device.CreateCommandPool(QueueType.Graphics)
                    .TryGetValue(out ICommandPool? pool));
                Assert.True(pool!.CreateEncoder().TryGetValue(out ICommandEncoder? encoder));

                RenderBundleDesc bundleDesc = new RenderBundleDesc();
                bundleDesc.ColorFormats[0] = TextureFormat.RGBA8Unorm;
                bundleDesc.ColorFormatCount = 1;
                bundleDesc.Width = 64;
                bundleDesc.Height = 64;
                bundleDesc.Label = "VulkanQueryTests.bundle";
                IRenderBundleEncoder? bundleEncoder =
                    encoder!.CreateRenderBundleEncoder(bundleDesc);
                Assert.NotNull(bundleEncoder);
                IRenderBundle bundle = bundleEncoder.Finish();
                Assert.NotNull(bundle);

                encoder.ResetQuerySet(set, 0, 1);
                encoder.TransitionTexture(target, ResourceState.Undefined,
                    ResourceState.RenderTarget);
                encoder.BeginPipelineStatisticsQuery(set, 0);

                ColorAttachment attachment = new ColorAttachment();
                attachment.View = view;
                RenderPassDesc passDesc = new RenderPassDesc();
                passDesc.ColorAttachments.Add(attachment);
                passDesc.Contents = RenderPassContents.SecondaryCommandBuffers;
                IRenderPassEncoder pass = encoder.BeginRenderPass(passDesc);
                IRenderBundle[] bundles = [bundle];
                pass.ExecuteBundles(bundles);
                pass.End();
                encoder.EndPipelineStatisticsQuery(set, 0);

                ICommandBuffer commandBuffer = encoder.Finish();
                Assert.NotNull(commandBuffer);
                Assert.True(device.CreateFence(0).TryGetValue(out IFence? fence));
                ICommandBuffer[] buffers = [commandBuffer];
                device.GetQueue(QueueType.Graphics).Submit(buffers, fence!, 1);
                Assert.True(fence!.Wait(1));
                Assert.Equal(errorsBefore, VulkanRhi.ValidationErrorCount);

                pool.DestroyEncoder(ref encoder);
                device.DestroyFence(ref fence);
                device.DestroyCommandPool(ref pool);
                device.DestroyTextureView(ref view);
                device.DestroyTexture(ref target);
                device.DestroyQuerySet(ref set);
            }
            finally
            {
                device!.Destroy();
            }
        }
        finally
        {
            backend!.Destroy();
        }
    }
}
