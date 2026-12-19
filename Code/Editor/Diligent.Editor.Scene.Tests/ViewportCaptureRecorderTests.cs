using System.Diagnostics;
using Diligent.RHI;
using Diligent.RHI.Null;
using Diligent.Core.IO;
using TextureHandle = Diligent.Core.Handle<Diligent.RHI.TextureTag>;
using Xunit;

namespace Diligent.Editor.Scene.Tests;

/// A viewport capture holds no frame of the page's: it reads its copy back once the frame's fence
/// says the GPU has run it, and writes the PNG off the page's thread.
public class ViewportCaptureRecorderTests
{
    [Fact]
    public void ACaptureWaitsForItsFramesFenceWithoutHoldingTheUpdate()
    {
        IBackend backend = NullRhi.CreateBackend();
        try
        {
            IDevice device = backend.EnumerateAdapters()[0].CreateDevice(new DeviceDesc()).Value;
            Assert.True(device.CreateTexture(TextureDesc.RenderTarget(TextureFormat.RGBA8Unorm, 8, 4))
                .TryGetValue(out TextureHandle target));
            Assert.True(device.CreateCommandPool(QueueType.Graphics).TryGetValue(out ICommandPool? pool));
            Assert.True(pool!.CreateEncoder().TryGetValue(out ICommandEncoder? encoder));
            NullFence fence = new NullFence();

            string path = "viewport_capture_recorder_probe.png";
            _ = FileSystem.DeleteFile(path);
            ViewportCaptureRecorder recorder = new ViewportCaptureRecorder();
            recorder.Request(path);
            recorder.Record(device, encoder, target, TextureFormat.RGBA8Unorm, 8, 4,
                ResourceState.ShaderRead, fence, 1);
            Assert.False(recorder.Armed);

            // The GPU is still on the frame: the update goes on, and the request waits.
            Assert.True(recorder.Recorded);
            recorder.Complete(device);
            recorder.Complete(device);
            Assert.True(recorder.Recorded, "the copy is not read before its frame is done");
            Assert.Equal(ViewportCaptureState.Pending, recorder.State.State);

            // A request meanwhile does not record over the copy in flight.
            Assert.False(recorder.Armed);

            // The frame done: the copy is read back and the file written by a worker, which the
            // updates after it see settle.
            fence.Signal(1);
            recorder.Complete(device);
            Assert.False(recorder.Recorded);
            Stopwatch clock = Stopwatch.StartNew();
            while ((recorder.State.State == ViewportCaptureState.Pending) && (clock.ElapsedMilliseconds < 10000))
            {
                recorder.Complete(device);
                System.Threading.Thread.Sleep(1);
            }

            Assert.Equal(ViewportCaptureState.Written, recorder.State.State);
            Assert.Equal(8u, recorder.State.Width);
            Assert.Equal(4u, recorder.State.Height);
            Assert.True(FileSystem.FileExists(path));

            recorder.Finish(device);
            recorder.Release(device);
            _ = FileSystem.DeleteFile(path);
        }
        finally
        {
            backend.Destroy();
        }
    }

    /// A newer request replaces an older one whose PNG is still being written: the older write
    /// does not settle the newer request.
    [Fact]
    public void AnOlderWriteDoesNotSettleANewerRequest()
    {
        IBackend backend = NullRhi.CreateBackend();
        try
        {
            IDevice device = backend.EnumerateAdapters()[0].CreateDevice(new DeviceDesc()).Value;
            Assert.True(device.CreateTexture(TextureDesc.RenderTarget(TextureFormat.RGBA8Unorm, 8, 4))
                .TryGetValue(out TextureHandle target));
            Assert.True(device.CreateCommandPool(QueueType.Graphics).TryGetValue(out ICommandPool? pool));
            Assert.True(pool!.CreateEncoder().TryGetValue(out ICommandEncoder? encoder));
            NullFence fence = new NullFence();
            fence.Signal(1);

            string first = "viewport_capture_recorder_first.png";
            string second = "viewport_capture_recorder_second.png";
            ViewportCaptureRecorder recorder = new ViewportCaptureRecorder();
            recorder.Request(first);
            recorder.Record(device, encoder, target, TextureFormat.RGBA8Unorm, 8, 4,
                ResourceState.ShaderRead, fence, 1);
            recorder.Complete(device); // read back; the write is a worker's
            recorder.Request(second);
            recorder.Finish(device); // the first write done
            Assert.Equal(ViewportCaptureState.Pending, recorder.State.State);
            Assert.Equal(second, recorder.State.Path);

            recorder.Release(device);
            _ = FileSystem.DeleteFile(first);
        }
        finally
        {
            backend.Destroy();
        }
    }
}
