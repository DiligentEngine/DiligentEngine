using System;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using Diligent.Core;
using Xunit;
using ThingHandle = Diligent.Core.Handle<Diligent.Core.Tests.HandlePoolTests.Thing>;
using ThingPool = Diligent.Core.HandlePool<Diligent.Core.Tests.HandlePoolTests.Thing, int>;

namespace Diligent.Core.Tests;

/// Handle and HandlePool: a handle names a pooled value until it is freed, and every copy goes
/// stale with it; another pool's handle fails; a worn slot is retired; values never move.
public class HandlePoolTests
{
    public struct Thing
    {
    }

    public struct Other
    {
    }

    /// The Beef asked `pool.Get(h) == null`. Get hands back a reference here, so absence is a null
    /// reference, which is what this says once instead of at every call.
    private static bool Missing(ref int value) => Unsafe.IsNullRef(ref value);

    [Fact]
    public void AHandleNamesItsValueUntilItIsFreedAndEveryCopyGoesStaleWithIt()
    {
        using ThingPool pool = new ThingPool();
        ThingHandle a = pool.Allocate(7);
        ThingHandle b = pool.Allocate(9);
        Assert.True(a.IsValid && b.IsValid);
        Assert.NotEqual(a, b);
        Assert.Equal(7, pool.Get(a));
        Assert.Equal(9, pool.Get(b));
        Assert.Equal(2u, pool.Count);

        ThingHandle copy = a;
        Assert.True(pool.Free(a, out int freed) && freed == 7, "Free hands the value back");
        Assert.True(Missing(ref pool.Get(a)));
        Assert.True(Missing(ref pool.Get(copy)));
        Assert.False(pool.IsLive(copy));
        Assert.False(pool.Free(copy)); // freeing twice does nothing
        Assert.Equal(1u, pool.Count);
        Assert.Equal(9, pool.Get(b)); // the other untouched

        ThingHandle c = pool.Allocate(11); // the freed slot again, a new generation
        Assert.Equal(a.Index, c.Index);
        Assert.NotEqual(a.Generation, c.Generation);
        Assert.True(Missing(ref pool.Get(a)));
        Assert.Equal(11, pool.Get(c));

        Assert.True(Missing(ref pool.Get(ThingHandle.Invalid)));
        Assert.True(Missing(ref pool.Get(new ThingHandle())));

        // Zeroed, as a field, an array element or a default is: invalid, though its slot is 0.
        Assert.False(default(ThingHandle).IsValid);
        Assert.False(ThingHandle.Invalid.IsValid);
        Assert.True(Missing(ref pool.Get(default(ThingHandle))));

        ThingHandle first = pool.Allocate(1);
        Assert.True(Missing(ref pool.Get(new ThingHandle(first.Index, 0))));
        Assert.True(Missing(ref pool.Get(new ThingHandle(c.Index, 0)))); // count 0 is never a live one
    }

    [Fact]
    public void AHandleFromAnotherPoolOfItsTypeFailsThereThoughItsSlotAndCountMatch()
    {
        using ThingPool first = new ThingPool();
        using ThingPool second = new ThingPool();

        Assert.True(first.PoolId != 0 && second.PoolId != 0);
        Assert.NotEqual(first.PoolId, second.PoolId);

        ThingHandle mine = first.Allocate(1);
        ThingHandle theirs = second.Allocate(2);
        Assert.Equal(mine.Index, theirs.Index);
        Assert.Equal(mine.Count, theirs.Count);
        Assert.Equal(first.PoolId, mine.PoolId);
        Assert.True(Missing(ref second.Get(mine)));
        Assert.True(Missing(ref first.Get(theirs)));
        Assert.False(second.Free(mine));
        Assert.Equal(2, second.Get(theirs));
    }

    /// Dispose is what hands the id back, where the Beef had a destructor and scope exit. A pool
    /// that is never disposed holds its id for the life of the process.
    [Fact]
    public void APoolsIdIsFreeAgainOnceItIsDisposedAndEachHandleTypeHasItsOwnIds()
    {
        using ThingPool kept = new ThingPool();

        uint gone;
        using (ThingPool passing = new ThingPool())
        {
            gone = passing.PoolId;
        }

        using ThingPool again = new ThingPool();
        Assert.Equal(gone, again.PoolId); // the lowest free id
        Assert.NotEqual(gone, kept.PoolId);

        using HandlePool<Other, int> other = new HandlePool<Other, int>();
        Assert.Equal(1u, other.PoolId); // another type's ids are its own
    }

    [Fact]
    public void ASlotWhoseCountWouldWrapIsRetiredNeverReused()
    {
        using ThingPool pool = new ThingPool();
        ThingHandle handle = pool.Allocate(0);
        uint index = handle.Index;

        // Free and take the same slot until its count reaches the last one (about 16.7 million
        // times; one assertion at the end, not one per turn).
        bool sameSlot = true;
        while (handle.Count != HandlePoolIds.CountMask && sameSlot)
        {
            sameSlot = pool.Free(handle);
            handle = pool.Allocate(0);
            sameSlot = sameSlot && handle.Index == index;
        }

        Assert.True(sameSlot);
        Assert.True(pool.Free(handle));
        Assert.True(Missing(ref pool.Get(handle)));

        ThingHandle next = pool.Allocate(1);
        Assert.NotEqual(index, next.Index); // the worn slot is not handed out again
        Assert.Equal(1, pool.Get(next));
    }

    [Fact]
    public void ValuesNeverMoveAsThePoolGrowsAndAFullPoolSaysSo()
    {
        using ThingPool pool = new ThingPool(600);
        ThingHandle first = pool.Allocate(42);

        // The Beef compared the pointer. A reference is the counterpart, and Unsafe.AreSame asks
        // the same question of it: the slot a handle names does not change as the pool grows.
        ref int at = ref pool.Get(first);

        ThingHandle last = ThingHandle.Invalid;
        for (int i = 0; i < 599; i++)
        {
            last = pool.Allocate(i);
            Assert.True(last.IsValid);
        }

        Assert.True(Unsafe.AreSame(ref at, ref pool.Get(first)));
        Assert.Equal(42, pool.Get(first));
        Assert.Equal(600u, pool.Count);

        // Rounded up to whole pages: the rest of the last page is room too.
        while (pool.Count < 768)
        {
            Assert.True(pool.Allocate(0).IsValid);
        }

        Assert.False(pool.Allocate(0).IsValid);
        Assert.True(pool.Free(last));
        Assert.True(pool.Allocate(0).IsValid); // a freed slot is room again
    }

    [Fact]
    public void ForEachVisitsEachStoredValueWithItsHandle()
    {
        using ThingPool pool = new ThingPool();
        ThingHandle a = pool.Allocate(1);
        ThingHandle b = pool.Allocate(2);
        ThingHandle c = pool.Allocate(3);
        Assert.True(pool.Free(b));

        int visits = 0;
        int sum = 0;
        pool.ForEach((handle, value) =>
        {
            visits++;
            sum += value;
            Assert.Equal(value, pool.Get(handle));
        });

        Assert.Equal(2, visits);
        Assert.Equal(4, sum);
        Assert.True(pool.IsLive(a) && pool.IsLive(c));
    }

    [Fact]
    public void LookupsOnAnotherThreadSeeAStoredValueWhileTheOwnerKeepsAllocating()
    {
        using ThingPool pool = new ThingPool(1 << 14);
        ThingHandle first = pool.Allocate(5);
        bool done = false;
        int misses = 0;

        Thread reader = new Thread(() =>
        {
            while (!Volatile.Read(ref done))
            {
                ref int value = ref pool.Get(first);
                if (Unsafe.IsNullRef(ref value) || value != 5)
                {
                    Interlocked.Increment(ref misses);
                }
            }
        });

        reader.Start();
        for (int i = 0; i < (1 << 14) - 1; i++) // every page added while the reader reads
        {
            Assert.True(pool.Allocate(i).IsValid);
        }

        Volatile.Write(ref done, true);
        reader.Join();
        Assert.Equal(0, misses);
    }

    /// HandleLabels: an owner describes a handle of its pool, and a handle of another pool finds
    /// nobody. The Beef paired a function pointer with a void* context; a delegate closes over its
    /// owner, so this also pins that the closure is what carries the context now.
    [Fact]
    public void AnOwnerDescribesTheHandlesOfItsOwnPool()
    {
        using ThingPool pool = new ThingPool();
        ThingHandle handle = pool.Allocate(7);

        HandleLabels.Register("Thing", pool.PoolId, (index, generation, text) =>
        {
            text.Append($"Thing {index}: ");
            text.Append(pool.TryGet(new ThingHandle(index, generation), out int value)
                ? value.ToString(System.Globalization.CultureInfo.InvariantCulture)
                : "freed");
        });

        try
        {
            StringBuilder described = new StringBuilder();
            HandleLabels.Describe("Thing", handle.Index, handle.Generation, described);
            Assert.Equal($"Thing {handle.Index}: 7", described.ToString());

            // A noun nobody registered, and a generation carrying another pool's id: nothing.
            StringBuilder nothing = new StringBuilder();
            HandleLabels.Describe("Buffer", handle.Index, handle.Generation, nothing);
            Assert.Equal(0, nothing.Length);

            HandleLabels.Describe("Thing", handle.Index, handle.Generation + (1u << 24), nothing);
            Assert.Equal(0, nothing.Length);

            // And a freed handle is described as freed rather than failing to be described.
            Assert.True(pool.Free(handle));
            StringBuilder afterFree = new StringBuilder();
            HandleLabels.Describe("Thing", handle.Index, handle.Generation, afterFree);
            Assert.Equal($"Thing {handle.Index}: freed", afterFree.ToString());
        }
        finally
        {
            HandleLabels.Unregister("Thing", pool.PoolId);
        }

        StringBuilder unregistered = new StringBuilder();
        HandleLabels.Describe("Thing", handle.Index, handle.Generation, unregistered);
        Assert.Equal(0, unregistered.Length);
    }
}
