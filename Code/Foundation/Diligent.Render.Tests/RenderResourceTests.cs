using System;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.RHI;
using Xunit;

namespace Diligent.Render.Tests;

/// The shared GPU resources: the buffer pool and the per frame ring.
public sealed class RenderResourceTests
{
    /// A ring that runs out says so once, by its label. A fixed ring that ran out dropped what did
    /// not fit without a word.
    [Fact]
    public void ARingThatRunsOutSaysSoOnceByItsLabel()
    {
        using RenderHarness harness = new RenderHarness();
        using DynamicUniformRing ring =
            new DynamicUniformRing(harness.Device, 2, 256, BufferUsage.Uniform, "test.objects");
        Assert.True(ring.Reserve(2));

        RingLogger log = new RingLogger(32, LogLevel.Warning, "Ring");
        ILogger? previous = GlobalLogger.Detach();
        GlobalLogger.Init(log);
        try
        {
            for (uint frame = 0; frame < 3; frame++)
            {
                ring.BeginFrame(frame);
                Assert.True(ring.Allocate().Ok);
                Assert.True(ring.Allocate().Ok);

                // Every frame drops the third.
                Assert.False(ring.Allocate().Ok);
                ring.EndFrame();
            }
        }
        finally
        {
            _ = GlobalLogger.Detach();
            if (previous != null)
            {
                GlobalLogger.Init(previous);
            }
        }

        // The first time only.
        Assert.Equal(1, log.Count);
        Assert.Contains("test.objects", log.GetMessage(0).ToString(), StringComparison.Ordinal);
    }

    /// One slot per distinct view a frame, and a frame of more views grows the next. A renderer
    /// resolves several runs per view, and a slot per run spent a ring of eight within one view,
    /// after which the view's remaining runs were dropped.
    [Fact]
    public unsafe void AViewRingGivesOneSlotPerViewAndGrowsForTheNextFrame()
    {
        using RenderHarness harness = new RenderHarness();
        using ViewUniformRing ring = new ViewUniformRing(harness.Device, 2, 256, 2, "test.view");
        Float4x4[] views =
        [
            Float4x4.Identity(),
            Float4x4.Translation(new Float3(1, 0, 0)),
            Float4x4.Translation(new Float3(2, 0, 0)),
        ];
        uint size = (uint)sizeof(Float4x4);

        Assert.True(ring.BeginFrame(0));
        Assert.Equal(2u, ring.SlotsPerFrame);

        fixed (Float4x4* p = views)
        {
            Assert.True(ring.SlotFor(p, size, out uint first));

            // Twenty runs of one view: one slot.
            for (int run = 0; run < 20; run++)
            {
                Assert.True(ring.SlotFor(p, size, out uint again));
                Assert.Equal(first, again);
            }

            Assert.True(ring.SlotFor(p + 1, size, out uint second));
            Assert.NotEqual(first, second);
            Assert.Equal(2u, ring.FrameSlots);

            // A third view: none this frame.
            Assert.False(ring.SlotFor(p + 2, size, out _));
            ring.EndFrame();

            // The next frame holds the three, in a new buffer (the bind group over it is rebuilt).
            uint generation = ring.Generation;
            Assert.True(ring.BeginFrame(1));
            Assert.Equal(3u, ring.SlotsPerFrame);
            Assert.NotEqual(generation, ring.Generation);
            for (int v = 0; v < 3; v++)
            {
                Assert.True(ring.SlotFor(p + v, size, out _));
            }

            Assert.Equal(3u, ring.FrameSlots);
            ring.EndFrame();
        }
    }

    [Fact]
    public void ThePoolSubAllocatesWithinAChunk()
    {
        using RenderHarness harness = new RenderHarness();
        using GpuBufferPool pool = new GpuBufferPool(harness.Device,
            BufferUsage.Vertex | BufferUsage.CopyDst, 4096, "test");

        GpuBufferAlloc first = pool.Allocate(256, 16);
        GpuBufferAlloc second = pool.Allocate(256, 16);

        Assert.True(first.Ok && second.Ok);
        Assert.Equal(first.Buffer, second.Buffer);
        Assert.True(second.Offset >= first.Offset + 256);
        Assert.Equal(0ul, second.Offset % 16);
        Assert.Equal(1, pool.ChunkCount);
    }

    /// Growing ADDS a chunk rather than reallocating, so a range already handed out keeps the
    /// buffer it was given.
    [Fact]
    public void GrowingAddsAChunkAndLeavesTheOldRangesAlone()
    {
        using RenderHarness harness = new RenderHarness();
        using GpuBufferPool pool = new GpuBufferPool(harness.Device,
            BufferUsage.Vertex | BufferUsage.CopyDst, 512, "test");

        GpuBufferAlloc first = pool.Allocate(384, 16);
        GpuBufferAlloc second = pool.Allocate(384, 16);

        Assert.True(first.Ok && second.Ok);
        Assert.Equal(2, pool.ChunkCount);
        Assert.NotEqual(first.Buffer, second.Buffer);
    }

    /// An allocation LARGER than a chunk gets a chunk sized to it.
    [Fact]
    public void AnOversizedAllocationGetsItsOwnChunk()
    {
        using RenderHarness harness = new RenderHarness();
        using GpuBufferPool pool = new GpuBufferPool(harness.Device,
            BufferUsage.Vertex | BufferUsage.CopyDst, 256, "test");

        GpuBufferAlloc big = pool.Allocate(8192, 16);
        Assert.True(big.Ok);
        Assert.Equal(0ul, big.Offset);
    }

    [Fact]
    public void AllocatingNothingRefuses()
    {
        using RenderHarness harness = new RenderHarness();
        using GpuBufferPool pool = new GpuBufferPool(harness.Device,
            BufferUsage.Vertex | BufferUsage.CopyDst, 256, "test");
        Assert.False(pool.Allocate(0, 16).Ok);
    }

    /// Each frame writes into its OWN region, because the GPU may still be reading the one two
    /// frames back.
    [Fact]
    public void EachFrameGetsItsOwnRegion()
    {
        using RenderHarness harness = new RenderHarness();
        using DynamicUniformRing ring = new DynamicUniformRing(harness.Device, 2, 256);
        Assert.True(ring.Reserve(4));

        ring.BeginFrame(0);
        DynamicUniformRange first = ring.Allocate();
        ring.EndFrame();

        ring.BeginFrame(1);
        DynamicUniformRange second = ring.Allocate();
        ring.EndFrame();

        Assert.True(first.Ok && second.Ok);
        Assert.NotEqual(first.SlotIndex, second.SlotIndex);
        Assert.True(second.ByteOffset >= first.ByteOffset + (256 * 4) - 256);
    }

    /// A frame's region is REUSED once the ring comes round, which is what makes it a ring.
    [Fact]
    public void TheRingComesRound()
    {
        using RenderHarness harness = new RenderHarness();
        using DynamicUniformRing ring = new DynamicUniformRing(harness.Device, 2, 256);
        Assert.True(ring.Reserve(4));

        ring.BeginFrame(0);
        DynamicUniformRange first = ring.Allocate();
        ring.EndFrame();

        ring.BeginFrame(2);
        DynamicUniformRange third = ring.Allocate();
        ring.EndFrame();

        Assert.Equal(first.SlotIndex, third.SlotIndex);
    }

    /// A region that runs out REFUSES rather than growing mid frame, which would move the buffer
    /// out from under the draws already recorded against it.
    [Fact]
    public void AnExhaustedRegionRefuses()
    {
        using RenderHarness harness = new RenderHarness();
        using DynamicUniformRing ring = new DynamicUniformRing(harness.Device, 2, 256);
        Assert.True(ring.Reserve(2));

        ring.BeginFrame(0);
        Assert.True(ring.Allocate().Ok);
        Assert.True(ring.Allocate().Ok);
        Assert.False(ring.Allocate().Ok);
        ring.EndFrame();
    }

    /// A run of slots is contiguous, which is what an instanced draw needs.
    [Fact]
    public void ARunOfSlotsIsContiguous()
    {
        using RenderHarness harness = new RenderHarness();
        using DynamicUniformRing ring = new DynamicUniformRing(harness.Device, 1, 64);
        Assert.True(ring.Reserve(8));

        ring.BeginFrame(0);
        DynamicUniformRange run = ring.AllocateRange(3);
        DynamicUniformRange next = ring.Allocate();
        ring.EndFrame();

        Assert.True(run.Ok && next.Ok);
        Assert.Equal(run.SlotIndex + 3, next.SlotIndex);
    }

    /// A run asked for on an alignment starts on it, the slots skipped to get there unused: an
    /// instanced draw binds its run of offsets as a dynamic storage offset, which must sit on the
    /// device's storage offset alignment. Each frame's region aligns by its absolute offset.
    [Fact]
    public void AnAlignedRunStartsOnItsAlignment()
    {
        using RenderHarness harness = new RenderHarness();
        using DynamicUniformRing ring = new DynamicUniformRing(harness.Device, 2, 16,
            BufferUsage.StorageRead, "test.offsets");
        Assert.True(ring.Reserve(40));

        for (uint frame = 0; frame < 2; frame++)
        {
            ring.BeginFrame(frame);
            DynamicUniformRange first = ring.AllocateRange(3, 64);
            DynamicUniformRange second = ring.AllocateRange(2, 64);
            DynamicUniformRange unaligned = ring.AllocateRange(1);
            DynamicUniformRange third = ring.AllocateRange(1, 64);
            ring.EndFrame();

            Assert.True(first.Ok && second.Ok && unaligned.Ok && third.Ok);
            Assert.Equal(0u, first.ByteOffset % 64);
            Assert.Equal(0u, second.ByteOffset % 64);
            Assert.Equal(first.ByteOffset + 64, second.ByteOffset);
            Assert.Equal(second.ByteOffset + 32, unaligned.ByteOffset);
            Assert.Equal(second.ByteOffset + 64, third.ByteOffset);
        }
    }

    /// A ring bound as a dynamic window has one more region at its end, so a window of a whole
    /// region's bytes fits at any run in the last frame's region; without it, no room is added.
    [Fact]
    public void ADynamicWindowRingHasARegionOfRoomAtItsEnd()
    {
        using RenderHarness harness = new RenderHarness();
        using DynamicUniformRing plain = new DynamicUniformRing(harness.Device, 2, 16,
            BufferUsage.StorageRead, "test.plain");
        Assert.True(plain.Reserve(8));
        Assert.Equal(2ul * 8 * 16, Describe(harness, plain.Buffer));

        using DynamicUniformRing windowed = new DynamicUniformRing(harness.Device, 2, 16,
            BufferUsage.StorageRead, "test.windowed");
        windowed.SetDynamicWindow(true);
        Assert.True(windowed.Reserve(8));
        Assert.Equal(8ul * 16, windowed.RegionBytes);
        Assert.Equal(3ul * 8 * 16, Describe(harness, windowed.Buffer));

        // The last run of the last region: a window of a region from its offset is in the buffer.
        windowed.BeginFrame(1);
        DynamicUniformRange run = windowed.AllocateRange(8);
        windowed.EndFrame();
        Assert.True(run.Ok);
        Assert.True(run.ByteOffset + windowed.RegionBytes <= Describe(harness, windowed.Buffer));
    }

    /// Reserving MORE reallocates and bumps the generation, which is what a cache over the buffer
    /// keys on; reserving less or the same does not.
    [Fact]
    public void GrowingTheRingBumpsItsGeneration()
    {
        using RenderHarness harness = new RenderHarness();
        using DynamicUniformRing ring = new DynamicUniformRing(harness.Device, 2, 256);

        Assert.True(ring.Reserve(4));
        uint generation = ring.Generation;
        Assert.Equal(2ul * 4 * 256, ring.ByteCapacity);

        Assert.True(ring.Reserve(2));
        Assert.Equal(generation, ring.Generation);

        Assert.True(ring.Reserve(16));
        Assert.True(ring.Generation > generation);
        Assert.Equal(2ul * 16 * 256, ring.ByteCapacity);
    }

    /// Allocating outside a frame, or before anything is reserved, refuses rather than handing back
    /// a pointer into nothing.
    [Fact]
    public void AllocatingWithoutAMappedFrameRefuses()
    {
        using RenderHarness harness = new RenderHarness();
        using DynamicUniformRing ring = new DynamicUniformRing(harness.Device, 2, 256);

        Assert.False(ring.Allocate().Ok);

        Assert.True(ring.Reserve(4));
        Assert.False(ring.Allocate().Ok);
    }

    /// The ring maps LAZILY: a frame that allocates nothing never maps it, so there is nothing to
    /// flush and, on a mapping a backend emulates with a CPU shadow, nothing to compare.
    [Fact]
    public void AFrameThatWritesNothingNeverMaps()
    {
        using RenderHarness harness = new RenderHarness();
        using DynamicUniformRing ring = new DynamicUniformRing(harness.Device, 2, 256);
        Assert.True(ring.Reserve(4));

        ring.BeginFrame(2);
        Assert.False(ring.IsMappedThisFrame);
        Assert.Equal(0u, ring.FrameAllocatedSlots);

        // And there is nothing to flush.
        ring.EndFrame();

        ring.BeginFrame(2);
        Assert.True(ring.AllocateRange(2).Ok);
        Assert.True(ring.IsMappedThisFrame);
        Assert.Equal(2u, ring.FrameAllocatedSlots);
        ring.EndFrame();
        Assert.False(ring.IsMappedThisFrame);

        // Outside a frame nothing allocates: the region base is undefined.
        Assert.False(ring.Allocate().Ok);
        Assert.Equal(4u, ring.SlotsPerFrame);
    }

    /// The Beef read `Device.Describe(buffer).Size` straight through; the C# Describe answers a
    /// nullable descriptor, so the size comes out through here.
    private static ulong Describe(RenderHarness harness, BufferHandle buffer)
    {
        BufferDesc? desc = harness.Device.Describe(buffer);
        Assert.NotNull(desc);
        return desc.Value.Size;
    }
}
