using System;
using Wgpu;
using Xunit;

namespace Diligent.RHI.WebGPU.Tests;

/// The Map emulation, which is what makes WebGPU keep the RHI's Vulkan shaped contract.
///
/// These go straight at the buffer with a device made here, rather than through the RHI device
/// wrapper, because the behaviour they pin is the buffer's own.
public sealed unsafe class BufferTests
{
    /// A CpuToGpu buffer hands back a CPU shadow, and the pointer STAYS VALID across frames:
    /// that is the persistent half of the contract, and the reason the shadow exists rather
    /// than a real mapping.
    [Fact]
    public void ACpuToGpuMapIsAPersistentShadow()
    {
        WebGpuBackend backend = new WebGpuBackend();
        WGPUDevice* device = RawDevice.Request(backend);
        if (device == null)
        {
            Assert.Skip("no usable WebGPU adapter on this machine");
            return;
        }

        WGPUQueue* queue = WgpuNative.wgpuDeviceGetQueue(device);
        WebGpuBuffer buffer = new WebGpuBuffer();

        try
        {
            BufferDesc desc = new BufferDesc
            {
                Size = 256,
                Usage = BufferUsage.Uniform,
                Memory = MemoryLocation.CpuToGpu,
            };

            Assert.False(buffer.Initialize(backend.Instance, device, queue, desc).IsError);

            void* first = buffer.Map();
            Assert.True(first != null, "a CpuToGpu buffer maps");

            void* second = buffer.Map();
            Assert.True(second == first,
                "and maps to the SAME pointer, being a held shadow");
        }
        finally
        {
            buffer.Destroy();
            WgpuNative.wgpuQueueRelease(queue);
            WgpuNative.wgpuDeviceRelease(device);
            backend.Destroy();
        }
    }

    /// The upload skip. Flushing a shadow the GPU already holds must not issue a queue write,
    /// because on web every one of those marshals a copy across the wasm to JS boundary and
    /// re-sending unchanged persistent buffers every submit was the dominant frame cost.
    [Fact]
    public void FlushingAnUnchangedShadowIssuesNoUpload()
    {
        WebGpuBackend backend = new WebGpuBackend();
        WGPUDevice* device = RawDevice.Request(backend);
        if (device == null)
        {
            Assert.Skip("no usable WebGPU adapter on this machine");
            return;
        }

        WGPUQueue* queue = WgpuNative.wgpuDeviceGetQueue(device);
        WebGpuBuffer buffer = new WebGpuBuffer();

        try
        {
            BufferDesc desc = new BufferDesc
            {
                Size = 256,
                Usage = BufferUsage.Uniform,
                Memory = MemoryLocation.CpuToGpu,
            };

            Assert.False(buffer.Initialize(backend.Instance, device, queue, desc).IsError);

            byte* shadow = (byte*)buffer.Map();
            Assert.True(shadow != null);

            for (int i = 0; i < 256; i++)
            {
                shadow[i] = (byte)i;
            }

            buffer.Unmap();
            ulong afterFirst = buffer.UploadCount;
            Assert.Equal(1UL, afterFirst);

            // Nothing changed, so every later flush is skipped outright.
            _ = buffer.Map();
            buffer.Unmap();
            _ = buffer.Map();
            buffer.Unmap();
            Assert.Equal(afterFirst, buffer.UploadCount);

            // One changed byte is enough to send it.
            byte* again = (byte*)buffer.Map();
            again[0] = 0xFF;
            buffer.Unmap();
            Assert.Equal(afterFirst + 1, buffer.UploadCount);
        }
        finally
        {
            buffer.Destroy();
            WgpuNative.wgpuQueueRelease(queue);
            WgpuNative.wgpuDeviceRelease(device);
            backend.Destroy();
        }
    }

    /// FlushRange is the RING's shape: a large buffer of which one frame writes a small window.
    /// It uploads THAT window and nothing else, and the Unmap that follows must not then walk
    /// the whole shadow and send it all over again.
    [Fact]
    public void FlushRangeUploadsOnlyItsWindowAndUnmapAddsNothing()
    {
        WebGpuBackend backend = new WebGpuBackend();
        IDevice? device = WebGpuTestDevice.TryCreate(backend);
        if (device == null)
        {
            Assert.Skip("no usable WebGPU adapter on this machine");
            return;
        }

        try
        {
            // A "ring": 1 KB, of which one frame writes 64 bytes at offset 512.
            BufferDesc ringDesc = new BufferDesc
            {
                Size = 1024,
                Usage = BufferUsage.Uniform | BufferUsage.CopySrc,
                Memory = MemoryLocation.CpuToGpu,
            };

            Assert.True(device.CreateBuffer(ringDesc).TryGetValue(out BufferHandle ring));
            WebGpuBuffer? webgpuRing = ((WebGpuDevice)device).BufferOf(ring);
            Assert.NotNull(webgpuRing);

            BufferDesc readbackDesc = new BufferDesc
            {
                Size = 1024,
                Usage = BufferUsage.CopyDst,
                Memory = MemoryLocation.GpuToCpu,
            };

            Assert.True(device.CreateBuffer(readbackDesc).TryGetValue(
                out BufferHandle readback));

            Assert.True(device.CreateCommandPool(QueueType.Graphics).TryGetValue(
                out ICommandPool? pool));
            Assert.True(device.CreateFence(0).TryGetValue(out IFence? fence));
            IQueue queue = device.GetQueue(QueueType.Graphics, 0);

            void SubmitCopy(ulong frame)
            {
                Assert.True(pool!.CreateEncoder().TryGetValue(
                    out ICommandEncoder? encoder));
                encoder!.CopyBufferToBuffer(ring, 0, readback, 0, 1024);
                ICommandBuffer[] buffers = [encoder.Finish()];
                queue.Submit(buffers, fence!, frame);
                Assert.True(fence!.Wait(frame, ulong.MaxValue));
                pool.DestroyEncoder(ref encoder);
            }

            // Frame one: map, write the window, flush the window, unmap. Exactly ONE upload,
            // and the Unmap after a ranged flush must not add a whole buffer one.
            byte* mapped = (byte*)device.Map(ring);
            Assert.True(mapped != null);
            new Span<byte>(mapped + 512, 64).Fill(0x5A);
            device.FlushRange(ring, 512, 64);
            Assert.Equal(1UL, webgpuRing.UploadCount);
            device.Unmap(ring);
            Assert.Equal(1UL, webgpuRing.UploadCount);
            SubmitCopy(1);
            Assert.Equal(1UL, webgpuRing.UploadCount);

            byte* bytes = (byte*)device.Map(readback);
            Assert.True(bytes != null);
            Assert.Equal(0x00, bytes[0]);
            Assert.Equal(0x00, bytes[511]);
            Assert.Equal(0x5A, bytes[512]);
            Assert.Equal(0x5A, bytes[575]);
            Assert.Equal(0x00, bytes[576]);
            device.Unmap(readback);

            // Frame two: the same bytes flushed again are a SKIPPED upload, by the ranged
            // compare.
            _ = device.Map(ring);
            device.FlushRange(ring, 512, 64);
            device.Unmap(ring);
            Assert.Equal(1UL, webgpuRing.UploadCount);

            // Frame three: a different window uploads once more and lands BESIDE the first.
            mapped = (byte*)device.Map(ring);
            new Span<byte>(mapped + 128, 32).Fill(0xA5);
            device.FlushRange(ring, 128, 32);
            device.Unmap(ring);
            Assert.Equal(2UL, webgpuRing.UploadCount);
            SubmitCopy(2);

            bytes = (byte*)device.Map(readback);
            Assert.True(bytes != null);
            Assert.Equal(0xA5, bytes[128]);
            Assert.Equal(0xA5, bytes[159]);
            Assert.Equal(0x00, bytes[160]);
            Assert.Equal(0x5A, bytes[512]);
            device.Unmap(readback);

            // A plain Map and Unmap with no writes costs at most the whole shadow compare and
            // never an upload: the GPU provably holds these exact bytes.
            _ = device.Map(ring);
            device.Unmap(ring);
            Assert.Equal(2UL, webgpuRing.UploadCount);

            Assert.False(device.IsLost());

            device.DestroyFence(ref fence);
            device.DestroyCommandPool(ref pool);
            device.DestroyBuffer(ref readback);
            device.DestroyBuffer(ref ring);
            device.Destroy();
        }
        finally
        {
            backend.Destroy();
        }
    }

    /// The registry is what re-flushes a mapping left OPEN before a submit, which is the
    /// coherent half of the contract. A buffer whose Unmap was paired is not outstanding and
    /// must not be re-sent.
    [Fact]
    public void TheRegistryOnlyReflushesAnOpenMapping()
    {
        WebGpuBackend backend = new WebGpuBackend();
        WGPUDevice* device = RawDevice.Request(backend);
        if (device == null)
        {
            Assert.Skip("no usable WebGPU adapter on this machine");
            return;
        }

        WGPUQueue* queue = WgpuNative.wgpuDeviceGetQueue(device);
        WebGpuBuffer held = new WebGpuBuffer();
        WebGpuBuffer paired = new WebGpuBuffer();

        try
        {
            BufferDesc desc = new BufferDesc
            {
                Size = 64,
                Usage = BufferUsage.Uniform,
                Memory = MemoryLocation.CpuToGpu,
            };

            Assert.False(held.Initialize(backend.Instance, device, queue, desc).IsError);
            Assert.False(paired.Initialize(backend.Instance, device, queue, desc).IsError);

            WebGpuBufferRegistry registry = new WebGpuBufferRegistry();
            registry.Add(held);
            registry.Add(paired);

            // One keeps its mapping open, the way a persistently mapped caller does.
            byte* heldPtr = (byte*)held.Map();
            heldPtr[0] = 1;

            // The other pairs its Unmap, so it has already paid its upload.
            byte* pairedPtr = (byte*)paired.Map();
            pairedPtr[0] = 1;
            paired.Unmap();

            ulong pairedBefore = paired.UploadCount;
            Assert.Equal(1UL, pairedBefore);

            // A submit. The open one flushes; the closed one is not outstanding.
            heldPtr[1] = 2;
            registry.FlushOutstanding();

            Assert.Equal(1UL, held.UploadCount);
            Assert.Equal(pairedBefore, paired.UploadCount);

            registry.Remove(held);
            registry.Remove(paired);
        }
        finally
        {
            held.Destroy();
            paired.Destroy();
            WgpuNative.wgpuQueueRelease(queue);
            WgpuNative.wgpuDeviceRelease(device);
            backend.Destroy();
        }
    }
}
