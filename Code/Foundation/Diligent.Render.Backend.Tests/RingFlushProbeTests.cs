using System;
using Diligent.RHI;
using Diligent.RHI.TestSupport;
using Diligent.RHI.WebGPU;
using Xunit;

namespace Diligent.Render.Backend.Tests;

/// The per frame rings on an EMULATED mapping.
///
/// WebGPU keeps a CPU shadow and compares it against the last upload on Unmap. Before the lazy
/// map and the ranged flush, every ring paid a full buffer compare per frame whether or not
/// anything wrote it: about 145 MB per frame in a scene using none of the skinning, terrain,
/// sprite or particle rings.
///
/// Pinned through the buffer's own upload counter, which is the only place the saving is
/// VISIBLE: an untouched ring never uploads, a written one uploads its window once a frame, and
/// an unchanged rewrite is skipped by the ranged compare.
///
/// WEBGPU ONLY, and deliberately so: it is the one backend whose Map is emulated, so it is the
/// only one where an upload count means anything.
public sealed unsafe class RingFlushProbeTests
{
    /// MakeRoom grows a ring nothing has written this frame, and only then: a ring sized for 13
    /// a frame, as a renderer's starts out, grows to a frame's 746 before its first write, the
    /// range landing in the moved region, and once written it waits for the next frame.
    [Fact]
    public void MakeRoomGrowsARingNothingHasWrittenThisFrameAndOnlyThen()
    {
        using BackendProbeFixture fixture = new BackendProbeFixture(ProbeBackend.WebGpu);
        if (fixture.Device == null)
        {
            Assert.Skip("no usable WebGPU device on this machine");
            return;
        }

        IDevice device = fixture.Device;

        using (DynamicUniformRing ring = new DynamicUniformRing(device, 2, 64,
            BufferUsage.Vertex | BufferUsage.CopyDst, "probe.grow"))
        {
            Assert.True(ring.Reserve(13));
            ring.BeginFrame(1);
            Assert.True(ring.MakeRoom(10), "fits as it is");
            Assert.Equal(13u, ring.SlotsPerFrame);
            Assert.True(ring.MakeRoom(746), "grows: nothing written yet");
            Assert.True(ring.SlotsPerFrame >= 746);

            DynamicUniformRange range = ring.AllocateRange(746);
            Assert.True(range.Ok);

            // The second frame region's first slot: the region moved with the growth.
            Assert.Equal(ring.SlotsPerFrame, range.SlotIndex);
            new Span<byte>(range.Ptr, 746 * 64).Fill(0x5A);

            // Written now: no growth mid frame, the need waits for the next frame.
            Assert.False(ring.MakeRoom(ring.SlotsPerFrame));
            ring.EndFrame();
            Assert.False(device.IsLost());
        }

        device.WaitIdle();
    }

    [Fact]
    public void AnUntouchedRingNeverFlushesAndAUsedOneFlushesItsWindow()
    {
        using BackendProbeFixture fixture = new BackendProbeFixture(ProbeBackend.WebGpu);
        if (fixture.Device == null)
        {
            Assert.Skip("no usable WebGPU device on this machine");
            return;
        }

        IDevice device = fixture.Device;

        // Two frames of 1024 slots at 256 B is 512 KB: big enough that a whole buffer compare
        // would be the wrong shape, small enough for a probe.
        using DynamicUniformRing ring = new DynamicUniformRing(device, 2, 256,
            BufferUsage.Uniform | BufferUsage.CopyDst, "probe.ring");
        Assert.True(ring.Reserve(1024));

        WebGpuBuffer? buffer = ((WebGpuDevice)device).BufferOf(ring.Buffer);
        Assert.NotNull(buffer);

        // Ten idle frames: nothing maps, so nothing uploads.
        for (uint f = 0; f < 10; f++)
        {
            ring.BeginFrame(f);
            Assert.False(ring.IsMappedThisFrame, "an idle frame never mapped");
            ring.EndFrame();
        }

        Assert.Equal(0UL, buffer!.UploadCount);

        // One written slot a frame: exactly one upload per frame, the window, rather than a
        // whole buffer compare deciding it.
        for (uint f = 0; f < 4; f++)
        {
            ring.BeginFrame(f);
            DynamicUniformRange range = ring.Allocate();
            Assert.True(range.Ok);
            new Span<byte>(range.Ptr, 256).Fill((byte)(0x10 + f));
            ring.EndFrame();
            Assert.Equal((ulong)f + 1, buffer.UploadCount);
        }

        // Rewriting a region with the bytes it already holds is a SKIPPED upload. Two frames in
        // flight, so frame four lands in region nought, which frame two last wrote as 0x12.
        ring.BeginFrame(4);
        DynamicUniformRange same = ring.Allocate();
        Assert.True(same.Ok);
        new Span<byte>(same.Ptr, 256).Fill(0x12);
        ring.EndFrame();
        Assert.Equal(4UL, buffer.UploadCount);

        // A real change to that same region uploads again.
        ring.BeginFrame(6);
        DynamicUniformRange changed = ring.Allocate();
        Assert.True(changed.Ok);
        new Span<byte>(changed.Ptr, 256).Fill(0x77);
        ring.EndFrame();
        Assert.Equal(5UL, buffer.UploadCount);

        Assert.False(device.IsLost());
        device.WaitIdle();
    }
}
