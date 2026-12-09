using Xunit;

namespace Diligent.GUI.Tests;

/// One GUI's element table: the slots and generations a weak handle to a node resolves through.
///
/// NOT THE BEEF'S CASES, and it has none of its own for this type: all eight of its ElementTests
/// cases build a scene out of SceneRoot and the widget tree, so they come with those. This is the
/// first stage of Node.bf, so what is asserted here is the whole of what landed.
///
/// A NODE CANNOT BE MADE YET, the rest of Node.bf being unported, so every case works with the
/// null node. That is not a gap in the cases: a slot does not hold its node for liveness, and
/// what the table decides is whether a slot and generation still NAME the thing that took them,
/// which is answered without ever dereferencing it.
public class ElementTableTests
{
    [Fact]
    public void ASlotIsCountedFromOneSoAZeroedHandleNeverResolves()
    {
        ElementTable table = new ElementTable();

        uint slot = table.Take(null!);
        Assert.Equal(1u, slot);

        // A generation starts at 1, so a reference left at zero names nothing.
        Assert.Equal(1u, table.Generation(slot));
        Assert.Null(table.Resolve(0, 0));
        Assert.Null(table.Resolve(slot, 0));

        // Nor does a slot past the end, or a generation that was never handed out.
        Assert.Null(table.Resolve(99, 1));
        Assert.Equal(0u, table.Generation(0));
        Assert.Equal(0u, table.Generation(99));
    }

    [Fact]
    public void FreeingASlotRaisesItsGenerationSoOldHandlesStopResolving()
    {
        ElementTable table = new ElementTable();
        uint slot = table.Take(null!);
        uint generation = table.Generation(slot);

        table.Free(slot);

        // The slot is still there, under a new generation; the old handle is stale.
        Assert.Equal(generation + 1, table.Generation(slot));
        Assert.Null(table.Resolve(slot, generation));

        // Freeing what was never taken, or twice, changes nothing and does not throw.
        table.Free(0);
        table.Free(99);
        Assert.Equal(generation + 1, table.Generation(slot));
    }

    [Fact]
    public void AFreedSlotIsReusedUnderANewGenerationRatherThanGrowingTheTable()
    {
        ElementTable table = new ElementTable();
        uint first = table.Take(null!);
        uint second = table.Take(null!);
        Assert.Equal(1u, first);
        Assert.Equal(2u, second);

        table.Free(first);
        uint reused = table.Take(null!);

        // The same slot comes back, and its generation has moved on, so a handle to the node that
        // held it before does not resolve to the one that holds it now.
        Assert.Equal(first, reused);
        Assert.Equal(2u, table.Generation(reused));
        Assert.Null(table.Resolve(reused, 1));

        // The other slot was untouched by any of it.
        Assert.Equal(1u, table.Generation(second));
    }

    [Fact]
    public void ClosingTheTableStopsEveryHandleAndKeepsTheSlotsOutOfTheFreeList()
    {
        ElementTable table = new ElementTable();
        uint slot = table.Take(null!);
        Assert.False(table.IsClosed);

        table.Close();
        Assert.True(table.IsClosed);

        // Every handle reads as gone, whatever its generation.
        Assert.Null(table.Resolve(slot, table.Generation(slot)));
        Assert.Null(table.Resolve(slot, 1));

        // Generation still answers: the table is closed, not emptied.
        Assert.Equal(1u, table.Generation(slot));

        // A slot freed after the close is NOT offered again, so a table being torn down does not
        // hand the same slot to a node made during the teardown.
        table.Free(slot);
        uint next = table.Take(null!);
        Assert.Equal(2u, next);
    }

    [Fact]
    public void ResolveWeakIsResolveThroughTheUntypedSeam()
    {
        ElementTable table = new ElementTable();
        uint slot = table.Take(null!);

        // The Beef had this for IScriptWeakTable, which the no-scripting decision dropped; the
        // method stays because it is the table's own untyped answer, and it must agree with
        // Resolve in every case.
        Assert.Null(table.ResolveWeak(slot, table.Generation(slot)));
        Assert.Null(table.ResolveWeak(slot, 0));

        table.Close();
        Assert.Null(table.ResolveWeak(slot, 1));
    }
}
