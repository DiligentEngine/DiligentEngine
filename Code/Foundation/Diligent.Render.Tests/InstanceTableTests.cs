using System;
using System.Runtime.CompilerServices;
using Diligent.Core;
using Diligent.RHI;
using Diligent.RHI.Null;
using Xunit;

namespace Diligent.Render.Tests;

/// The instance table: each mesh's record written once per frame at most, and only when it changed;
/// slots found by scene and entity, freed when the entity is no longer drawn; the copy into the
/// table recorded between two transitions.
///
/// The Beef suite has three more cases, which drive a whole frame through a MeshRenderer. They land
/// with that renderer.
///
/// IN THE GLOBAL JOB SYSTEM'S COLLECTION: ManyChangesStagedInPiecesEachReachTheirSlot brackets that
/// process-wide pool, and a class in that collection runs alone, so no other suite's Shutdown takes
/// the pool from under its jobs.
[Collection(GlobalJobs.Name)]
public sealed class InstanceTableTests
{
    private const ulong SceneA = 11;
    private const ulong SceneB = 12;

    private static readonly Color White = new Color(1, 1, 1, 1);

    private static ulong Entity(uint index, uint generation) => ((ulong)generation << 32) | index;

    private static Float4x4 At(float x) => Float4x4.Translation(new Float3(x, 0, 0));

    /// The Beef compared the bytes with MemCmp; a matrix carries structural equality here.
    private static bool Same(Float4x4 a, Float4x4 b) => a.Equals(b);

    /// What the table's buffer holds at `slot`, after the copies.
    private static unsafe MeshInstanceData Uploaded(Bed bed, uint slot)
    {
        MeshInstanceData* records = (MeshInstanceData*)bed.Device.Map(bed.Table.Buffer);
        return records[slot];
    }

    /// Whether the table's buffer holds the mirror's record for each of the first `count` slots.
    private static bool TableHoldsTheMirror(Bed bed, uint count)
    {
        for (uint slot = 0; slot < count; slot++)
        {
            MeshInstanceData held = Uploaded(bed, slot);
            MeshInstanceData kept = bed.Table.Record(slot);
            if (!Same(held.World, kept.World) || !Same(held.PrevWorld, kept.PrevWorld)
                || !held.Tint.Equals(kept.Tint))
            {
                return false;
            }
        }

        return true;
    }

    [Fact]
    public void ARecordAtRestUploadsNothingAndRecordsNoTransition()
    {
        using Bed bed = new Bed();
        bed.Begin();
        uint slot = bed.Table.Write(SceneA, Entity(0, 1), At(1), White);
        InstanceTableFrameStats first = bed.End();
        Assert.Equal(1u, first.Written);
        Assert.Equal(1u, first.Copies);
        Assert.Equal(2u, first.Transitions);
        Assert.True(Same(bed.Table.Record(slot).PrevWorld, At(1)),
            "a new slot: no motion on its first frame");

        for (int i = 0; i < 3; i++)
        {
            bed.Begin();
            Assert.Equal(slot, bed.Table.Write(SceneA, Entity(0, 1), At(1), White));
            InstanceTableFrameStats rest = bed.End();
            Assert.Equal(0u, rest.Written);
            Assert.Equal(0u, rest.Copies);
            Assert.Equal(0u, rest.Transitions);
        }
    }

    [Fact]
    public void AMovedRecordUploadsOnItsFrameAndOnceMoreAsItsPreviousCatchesUp()
    {
        using Bed bed = new Bed();
        bed.Begin();
        uint slot = bed.Table.Write(SceneA, Entity(3, 1), At(1), White);
        _ = bed.End();

        bed.Begin();
        _ = bed.Table.Write(SceneA, Entity(3, 1), At(2), White);
        Assert.Equal(1u, bed.End().Written);
        Assert.True(Same(bed.Table.Record(slot).World, At(2)));
        Assert.True(Same(bed.Table.Record(slot).PrevWorld, At(1)));

        bed.Begin();
        _ = bed.Table.Write(SceneA, Entity(3, 1), At(2), White);
        Assert.Equal(1u, bed.End().Written);
        Assert.True(Same(bed.Table.Record(slot).PrevWorld, At(2)));

        bed.Begin();
        _ = bed.Table.Write(SceneA, Entity(3, 1), At(2), White);
        Assert.Equal(0u, bed.End().Written);
    }

    [Fact]
    public void TheSlotOfAnEntityNoLongerDrawnIsFreedAndReused()
    {
        using Bed bed = new Bed();
        bed.Begin();
        uint gone = bed.Table.Write(SceneA, Entity(0, 1), At(1), White);
        _ = bed.Table.Write(SceneA, Entity(1, 1), At(2), White);
        _ = bed.End();
        Assert.Equal(2u, bed.Table.LiveSlots);

        bed.Begin();

        // Entity 0 not drawn.
        _ = bed.Table.Write(SceneA, Entity(1, 1), At(2), White);
        _ = bed.End();
        Assert.Equal(1u, bed.Table.LiveSlots);

        bed.Begin();
        _ = bed.Table.Write(SceneA, Entity(1, 1), At(2), White);
        Assert.Equal(gone, bed.Table.Write(SceneA, Entity(5, 1), At(3), White));
        _ = bed.End();
    }

    [Fact]
    public void AnEntityTakingAFreedIndexGetsItsOwnSlotWithoutTheOldMotion()
    {
        using Bed bed = new Bed();
        bed.Begin();
        _ = bed.Table.Write(SceneA, Entity(4, 1), At(1), White);
        _ = bed.End();

        // The same frame destroyed the entity and made another at its index (a new generation).
        bed.Begin();
        uint fresh = bed.Table.Write(SceneA, Entity(4, 2), At(9), White);
        _ = bed.End();
        Assert.True(Same(bed.Table.Record(fresh).PrevWorld, At(9)), "not the old entity's matrix");
        Assert.Equal(1u, bed.Table.LiveSlots);
    }

    [Fact]
    public void TheItemsOneEntityIsSplitIntoShareItsSlotAndFirstWrite()
    {
        using Bed bed = new Bed();
        bed.Begin();
        _ = bed.Table.Write(SceneA, Entity(2, 1), At(1), White);
        _ = bed.End();

        bed.Begin();
        uint frame = bed.Table.Write(SceneA, Entity(2, 1), At(2), White);
        uint glass = bed.Table.Write(SceneA, Entity(2, 1), At(2), White);
        Assert.Equal(frame, glass);
        _ = bed.End();
        Assert.True(Same(bed.Table.Record(frame).PrevWorld, At(1)),
            "the second write kept the true previous");
    }

    [Fact]
    public void TwoScenesWithTheSameEntityIndexStayApart()
    {
        using Bed bed = new Bed();
        bed.Begin();
        uint a = bed.Table.Write(SceneA, Entity(0, 1), At(1), White);
        uint b = bed.Table.Write(SceneB, Entity(0, 1), At(2), White);
        _ = bed.End();
        Assert.NotEqual(a, b);
        Assert.True(Same(bed.Table.Record(a).World, At(1)));
        Assert.True(Same(bed.Table.Record(b).World, At(2)));
    }

    [Fact]
    public void ASceneNotDrawnKeepsItsSlotsAndOneGoneLongEnoughDropsThem()
    {
        using Bed bed = new Bed();
        bed.Begin();
        _ = bed.Table.Write(SceneA, Entity(0, 1), At(1), White);
        uint hidden = bed.Table.Write(SceneB, Entity(0, 1), At(2), White);
        _ = bed.End();

        // Scene B is a hidden editor page: frames go by without it.
        for (int i = 0; i < 3; i++)
        {
            bed.Begin();
            _ = bed.Table.Write(SceneA, Entity(0, 1), At(1), White);
            _ = bed.End();
        }

        Assert.Equal(2u, bed.Table.LiveSlots);
        bed.Begin();
        Assert.Equal(hidden, bed.Table.Write(SceneB, Entity(0, 1), At(2), White));
        Assert.Equal(0u, bed.End().Written);

        for (uint i = 0; i <= InstanceTable.SceneDropFrames + 1; i++)
        {
            bed.Begin();
            _ = bed.Table.Write(SceneA, Entity(0, 1), At(1), White);
            _ = bed.End();
        }

        Assert.Equal(1u, bed.Table.LiveSlots);
    }

    [Fact]
    public void GrowthMakesTheTableAgainAndFillsItWhole()
    {
        using Bed bed = new Bed
        {
            Copying = true,
        };
        uint count = InstanceTable.InitialSlots + 10;
        bed.Begin();
        for (uint i = 0; i < count; i++)
        {
            _ = bed.Table.Write(SceneA, Entity(i, 1), At(i), White);
        }

        InstanceTableFrameStats grown = bed.End();
        Assert.True(grown.Grew);
        Assert.True(bed.Table.Capacity >= count);
        Assert.Equal(count * (ulong)Unsafe.SizeOf<MeshInstanceData>(), grown.Bytes);
        Assert.True(TableHoldsTheMirror(bed, count));
        uint generation = bed.Table.Generation;

        bed.Begin();
        uint last = 0;
        for (uint i = 0; i < count; i++)
        {
            last = bed.Table.Write(SceneA, Entity(i, 1), At(i), White);
        }

        InstanceTableFrameStats steady = bed.End();
        Assert.False(steady.Grew);
        Assert.Equal(0u, steady.Written);
        Assert.Equal(generation, bed.Table.Generation);
        Assert.True(Same(bed.Table.Record(last).World, At(count - 1)));
    }

    [Fact]
    public void ScatteredChangesCopyAsOneSpanAndNeighboursAsOneRun()
    {
        using Bed bed = new Bed();
        const uint Count = 1000;
        bed.Begin();
        for (uint i = 0; i < Count; i++)
        {
            _ = bed.Table.Write(SceneA, Entity(i, 1), At(0), White);
        }

        _ = bed.End();

        // Nothing moved: no writes.
        bed.Begin();
        for (uint i = 0; i < Count; i++)
        {
            _ = bed.Table.Write(SceneA, Entity(i, 1), At(0), White);
        }

        Assert.Equal(0u, bed.End().Written);

        // Ten neighbours move: one run, one copy.
        bed.Begin();
        for (uint i = 0; i < Count; i++)
        {
            _ = bed.Table.Write(SceneA, Entity(i, 1), At(((i >= 100) && (i < 110)) ? 1 : 0), White);
        }

        InstanceTableFrameStats run = bed.End();
        Assert.Equal(10u, run.Written);
        Assert.Equal(1u, run.Copies);

        // Every other slot moves: more runs than MaxCopyRuns, one span.
        bed.Begin();
        for (uint i = 0; i < Count; i++)
        {
            _ = bed.Table.Write(SceneA, Entity(i, 1), At(((i % 2) == 0) ? 3 : 0), White);
        }

        InstanceTableFrameStats scattered = bed.End();
        Assert.Equal(1u, scattered.Copies);
        Assert.Equal(999 * (ulong)Unsafe.SizeOf<MeshInstanceData>(), scattered.Bytes);
    }

    [Fact]
    public void ChangesInSlotOrderCopyAsOneRunAndATintAloneWritesOnce()
    {
        using Bed bed = new Bed
        {
            Copying = true,
        };
        const uint Count = 300;

        // Made, then the previous worlds catch up.
        for (int f = 0; f < 2; f++)
        {
            bed.Begin();
            for (uint i = 0; i < Count; i++)
            {
                _ = bed.Table.Write(SceneA, Entity(i, 1), At(0), White);
            }

            _ = bed.End();
        }

        // Everything moves: one run, one copy.
        bed.Begin();
        uint last = 0;
        for (uint i = 0; i < Count; i++)
        {
            last = bed.Table.Write(SceneA, Entity(i, 1), At(2), White);
        }

        InstanceTableFrameStats moved = bed.End();
        Assert.Equal(Count, moved.Written);
        Assert.Equal(1u, moved.Copies);
        Assert.Equal(Count * (ulong)Unsafe.SizeOf<MeshInstanceData>(), moved.Bytes);
        Assert.True(Same(bed.Table.Record(last).PrevWorld, At(0)));
        Assert.True(TableHoldsTheMirror(bed, Count));

        // A tint alone changes: written, its previous world already equal to its world.
        bed.Begin();
        for (uint i = 0; i < Count; i++)
        {
            _ = bed.Table.Write(SceneA, Entity(i, 1), At(2), White);
        }

        // The catch up.
        _ = bed.End();

        Color red = new Color(1, 0, 0, 1);
        bed.Begin();
        for (uint i = 0; i < Count; i++)
        {
            _ = bed.Table.Write(SceneA, Entity(i, 1), At(2), (i == 7) ? red : White);
        }

        Assert.Equal(1u, bed.End().Written);
        Assert.Equal(red, bed.Table.Record(7).Tint);
        Assert.Equal(red, Uploaded(bed, 7).Tint);
        Assert.True(TableHoldsTheMirror(bed, Count));

        bed.Begin();
        for (uint i = 0; i < Count; i++)
        {
            _ = bed.Table.Write(SceneA, Entity(i, 1), At(2), (i == 7) ? red : White);
        }

        Assert.Equal(0u, bed.End().Written);
    }

    /// Changes out of slot order (items arriving in another order than their slots) are copied in
    /// the order they were marked while they make few runs, else sorted into slot order; each
    /// record arrives as the frame left it.
    [Fact]
    public void ChangesOutOfSlotOrderCopyEachRecordAsTheFrameLeftIt()
    {
        using Bed bed = new Bed
        {
            Copying = true,
        };
        const uint Count = 200;
        for (int f = 0; f < 2; f++)
        {
            bed.Begin();
            for (uint i = 0; i < Count; i++)
            {
                _ = bed.Table.Write(SceneA, Entity(i, 1), At(0), White);
            }

            _ = bed.End();
        }

        // Every third mesh moves, written from the last back: more runs than MaxCopyRuns.
        bed.Begin();
        for (int i = (int)Count - 1; i >= 0; i--)
        {
            _ = bed.Table.Write(SceneA, Entity((uint)i, 1), At(((i % 3) == 0) ? 5 : 0), White);
        }

        InstanceTableFrameStats scattered = bed.End();
        Assert.Equal(1u, scattered.Copies);
        Assert.Equal(199 * (ulong)Unsafe.SizeOf<MeshInstanceData>(), scattered.Bytes);
        Assert.True(Same(bed.Table.Record(198).World, At(5)));
        Assert.True(TableHoldsTheMirror(bed, Count));

        // Back at rest, then caught up.
        for (int f = 0; f < 2; f++)
        {
            bed.Begin();
            for (uint i = 0; i < Count; i++)
            {
                _ = bed.Table.Write(SceneA, Entity(i, 1), At(0), White);
            }

            _ = bed.End();
        }

        // A few out of order: within MaxCopyRuns, each its own run, copied from its own place in
        // staging. Each moves somewhere of its own, so a run copied from another's record shows.
        bed.Begin();
        for (int i = (int)Count - 1; i >= 0; i--)
        {
            _ = bed.Table.Write(SceneA, Entity((uint)i, 1),
                At(((i % 50) == 0) ? (7 + (i / 50)) : 0), White);
        }

        InstanceTableFrameStats few = bed.End();
        Assert.Equal(4u, few.Written);
        Assert.Equal(4u, few.Copies);
        Assert.True(Same(Uploaded(bed, 150).World, At(10)));
        Assert.True(TableHoldsTheMirror(bed, Count));
    }

    [Fact]
    public void AnItemWithNoEntityHasASlotForItsFrameAlone()
    {
        using Bed bed = new Bed();
        bed.Begin();
        uint slot = bed.Table.Write(SceneA, 0, At(5), White);
        Assert.True(Same(bed.Table.Record(slot).PrevWorld, At(5)));
        _ = bed.End();
        Assert.Equal(1u, bed.Table.LiveSlots);

        // The next frame frees it before anything is written.
        bed.Begin();
        Assert.Equal(0u, bed.Table.LiveSlots);
        Assert.Equal(slot, bed.Table.Write(SceneA, 0, At(6), White));
        _ = bed.End();
    }

    /// A frame staging more than one piece per run: the pieces are copied across the job system, so
    /// each record still reaches its own slot.
    [Fact]
    public void ManyChangesStagedInPiecesEachReachTheirSlot()
    {
        GlobalJobSystem.Init(4);
        try
        {
            using Bed bed = new Bed
            {
                Copying = true,
            };
            const uint Count = 20000;
            for (int f = 0; f < 2; f++)
            {
                bed.Begin();
                for (uint i = 0; i < Count; i++)
                {
                    _ = bed.Table.Write(SceneA, Entity(i, 1), At(0), White);
                }

                _ = bed.End();
            }

            // Two runs, so the second's pieces start part way into the staging.
            bed.Begin();
            for (uint i = 0; i < Count; i++)
            {
                _ = bed.Table.Write(SceneA, Entity(i, 1), (i == 9000) ? At(0) : At(i + 1), White);
            }

            InstanceTableFrameStats moved = bed.End();
            Assert.Equal(Count - 1, moved.Written);
            Assert.Equal(2u, moved.Copies);
            Assert.True(Same(Uploaded(bed, 19999).World, At(20000)));
            Assert.True(TableHoldsTheMirror(bed, Count));
        }
        finally
        {
            GlobalJobSystem.Shutdown();
        }
    }

    /// A Null device, the table, and one encoder each frame records into: a copying one when
    /// `Copying` is set.
    private sealed class Bed : IDisposable
    {
        private ICommandPool? m_pool;
        private ICommandEncoder? m_encoder;
        private uint m_frame;

        public Bed()
        {
            Device = new NullDevice();
            Table = new InstanceTable(Device, 2);
            m_pool = Device.CreateCommandPool(QueueType.Graphics).Value;
        }

        public bool Copying { get; set; }

        public NullDevice Device { get; }

        public InstanceTable Table { get; }

        public void Begin()
        {
            m_encoder = Copying ? new CopyingEncoder(Device) : m_pool!.CreateEncoder().Value;
            Table.BeginFrame(m_frame % 2);
        }

        /// Ends the frame's writes and records the upload.
        public InstanceTableFrameStats End()
        {
            Table.EndScenes();
            Table.Upload(m_encoder!);
            if (Copying)
            {
                m_encoder = null;
            }
            else
            {
                m_pool!.DestroyEncoder(ref m_encoder);
            }

            m_frame++;
            return Table.FrameStats;
        }

        public void Dispose()
        {
            Table.Dispose();
            Device.DestroyCommandPool(ref m_pool);
            Device.Dispose();
        }
    }
}
