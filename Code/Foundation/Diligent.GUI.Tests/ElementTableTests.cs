using Xunit;

namespace Diligent.GUI.Tests;

/// One GUI's element table: the slots and generations a weak handle to a node resolves through.
///
/// NOT THE BEEF'S CASES, and it has none of its own for this type: all eight of its ElementTests
/// cases build a scene out of SceneRoot and the widget tree, so they come with those. This is the
/// first stage of Node.bf, so what is asserted here is the whole of what landed.
///
/// THESE CASES NOW HOLD REAL NODES. They were written against the null node, since Node.bf had
/// not started; its second stage makes the type instantiable, so what a slot resolves to can be
/// checked by identity rather than only for null. A slot still does not hold its node for
/// liveness: what the table decides is whether a slot and generation still NAME the thing that
/// took them.
public class ElementTableTests
{
    [Fact]
    public void ASlotIsCountedFromOneSoAZeroedHandleNeverResolves()
    {
        ElementTable table = new ElementTable();
        Node node = new Node();

        uint slot = table.Take(node);
        Assert.Equal(1u, slot);

        // The slot and the generation it was handed name the node that took them.
        Assert.Same(node, table.Resolve(slot, table.Generation(slot)));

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
        Node node = new Node();
        uint slot = table.Take(node);
        uint generation = table.Generation(slot);
        Assert.Same(node, table.Resolve(slot, generation));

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
        Node one = new Node();
        Node two = new Node();
        uint first = table.Take(one);
        uint second = table.Take(two);
        Assert.Equal(1u, first);
        Assert.Equal(2u, second);

        table.Free(first);
        Node three = new Node();
        uint reused = table.Take(three);

        // The same slot comes back under a new generation, so a handle to the node that held it
        // before does not resolve to the one that holds it now. This is the case the generation
        // exists for, and it can only be stated with two real nodes.
        Assert.Equal(first, reused);
        Assert.Equal(2u, table.Generation(reused));
        Assert.Null(table.Resolve(reused, 1));
        Assert.Same(three, table.Resolve(reused, 2));

        // The other slot was untouched by any of it.
        Assert.Equal(1u, table.Generation(second));
        Assert.Same(two, table.Resolve(second, 1));
    }

    [Fact]
    public void ClosingTheTableStopsEveryHandleAndKeepsTheSlotsOutOfTheFreeList()
    {
        ElementTable table = new ElementTable();
        Node node = new Node();
        uint slot = table.Take(node);
        Assert.False(table.IsClosed);
        Assert.Same(node, table.Resolve(slot, 1));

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
        uint next = table.Take(new Node());
        Assert.Equal(2u, next);
    }

    [Fact]
    public void ResolveWeakIsResolveThroughTheUntypedSeam()
    {
        ElementTable table = new ElementTable();
        Node node = new Node();
        uint slot = table.Take(node);

        // The Beef had this for IScriptWeakTable, which the no-scripting decision dropped; the
        // method stays because it is the table's own untyped answer, and it must agree with
        // Resolve in every case.
        Assert.Same(node, table.ResolveWeak(slot, table.Generation(slot)));
        Assert.Null(table.ResolveWeak(slot, 0));

        table.Close();
        Assert.Null(table.ResolveWeak(slot, 1));
    }
}
