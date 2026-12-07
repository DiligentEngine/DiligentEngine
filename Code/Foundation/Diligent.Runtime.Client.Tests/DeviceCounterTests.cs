using System;
using Diligent.Profiling;
using Diligent.RHI;
using Diligent.RHI.Null;
using Xunit;

// BufferHandle is a `global using` inside Diligent.RHI, so a consumer names the alias itself.
using BufferHandle = Diligent.Core.Handle<Diligent.RHI.BufferTag>;

namespace Diligent.Runtime.Client.Tests;

/// The device's counts to the profiler once a frame, on the Null device (which counts what it
/// is asked to do): a frame's counters are what that frame recorded (the differences of the
/// device's totals), memory is what is held now, and a device without a driver budget publishes
/// none.
public class DeviceCounterTests
{
    [Fact]
    public void AFramesCountersAreWhatItRecordedMemoryWhatIsHeld()
    {
        IBackend backend = NullRhi.CreateBackend();
        IDevice device = backend.EnumerateAdapters()[0].CreateDevice(new DeviceDesc()).Value;
        Profiler p = new Profiler();
        DeviceCounterPublisher publisher = new DeviceCounterPublisher();
        p.Arm();

        DrawFrame(device, 5); // before the first publish: not any frame's
        p.BeginFrame();
        publisher.Publish(device, p);
        p.EndFrame();
        Assert.Equal(-1.0, CounterIn(p, p.LatestFrame, "Draws"));
        Assert.Equal(0.0, CounterIn(p, p.LatestFrame, "Buffer memory"));

        p.BeginFrame();
        DrawFrame(device, 3);
        BufferDesc bufferDesc = new BufferDesc();
        bufferDesc.Size = 2048;
        BufferHandle buffer = device.CreateBuffer(bufferDesc).Value;
        try
        {
            publisher.Publish(device, p);
            p.EndFrame();
            Assert.Equal(3.0, CounterIn(p, p.LatestFrame, "Draws"));
            Assert.Equal(1.0, CounterIn(p, p.LatestFrame, "Render passes"));
            Assert.Equal(2048.0, CounterIn(p, p.LatestFrame, "Buffer memory"));

            p.BeginFrame();
            publisher.Publish(device, p);
            p.EndFrame();
            Assert.Equal(0.0, CounterIn(p, p.LatestFrame, "Draws"));
            Assert.Equal(2048.0, CounterIn(p, p.LatestFrame, "Buffer memory"));
            Assert.Equal(-1.0, CounterIn(p, p.LatestFrame, "GPU memory budget"));
        }
        finally
        {
            device.DestroyBuffer(ref buffer);
            device.Destroy();
            backend.Destroy();
        }
    }

    /// The value a frame's record holds for the counter named <paramref name="name"/>, or -1
    /// when it holds none.
    private static double CounterIn(Profiler p, FrameRecord? frame, string name)
    {
        Assert.NotNull(frame);
        foreach (CounterValue value in frame.Counters)
        {
            if (string.Equals(p.Counters[(int)value.Counter].Name, name,
                StringComparison.Ordinal))
            {
                return value.Value;
            }
        }

        return -1.0;
    }

    private static void DrawFrame(IDevice device, uint draws)
    {
        ICommandPool? pool = device.CreateCommandPool(QueueType.Graphics).Value;
        ICommandEncoder? encoder = pool.CreateEncoder().Value;
        IRenderPassEncoder pass = encoder.BeginRenderPass(new RenderPassDesc());
        for (uint i = 0; i < draws; i++)
        {
            pass.Draw(3, 1, 0, 0);
        }

        pass.End();
        pool.DestroyEncoder(ref encoder);
        device.DestroyCommandPool(ref pool);
    }
}
