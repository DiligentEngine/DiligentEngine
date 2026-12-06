using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using Diligent.Core;
using Xunit;

namespace Diligent.Resource.Tests;

/// The two stage path: decode on a worker, finalize on the main thread.
[Collection("Resource")]
public class AsyncResourceTests
{
    [Fact]
    public void BindAsyncIsPendingUntilPumped()
    {
        using ResourceFixture fixture = new ResourceFixture("scratch_async_pending");
        using AsyncProductFactory factory = new AsyncProductFactory();
        using TaskPool tasks = new TaskPool(2);
        using ResourceManager manager = new ResourceManager(fixture.Database, tasks);

        factory.Gate = new ManualResetEventSlim(false);
        manager.AddFactory(factory);

        Guid id = fixture.Author("mesh", 4, 5);
        Proxy<TestProduct> proxy = manager.BindAsync<TestProduct>(id);

        // The handle exists at once, with nothing in it yet.
        Assert.Equal(ResourceState.Pending, proxy.State);
        Assert.Null(proxy.Get); // no product until it has been finalized
        Assert.Equal(1, manager.PendingCount);

        // Let the decode through, then turn it into a product.
        factory.Gate.Set();
        manager.WaitAll();

        Assert.Equal(ResourceState.Ready, proxy.State);
        Assert.NotNull(proxy.Get);
        Assert.Equal(20, proxy.Get.Area);
        Assert.Equal(0, manager.PendingCount); // the record was reaped
    }

    /// The contract the two stages exist for: a decode CAN run on a worker while the main thread
    /// does something else, and everything touching the manager runs on the main one.
    ///
    /// "Can", not "does". Waiting on this pool PARTICIPATES: a caller that waits runs the work
    /// itself rather than blocking, so WaitAll may well decode on the main thread, and that is the
    /// pool being efficient rather than a broken contract. The requirement on DecodeStage is that
    /// it touches nothing shared, not that it lands on a particular thread. So this waits by
    /// POLLING, which does not participate.
    [Fact]
    public void ADecodeCanRunOnAWorkerAndFinalizeOnTheMainThread()
    {
        using ResourceFixture fixture = new ResourceFixture("scratch_async_threads");
        using AsyncProductFactory factory = new AsyncProductFactory();
        using TaskPool tasks = new TaskPool(2);
        using ResourceManager manager = new ResourceManager(fixture.Database, tasks);

        manager.AddFactory(factory);
        int mainThreadId = Environment.CurrentManagedThreadId;

        Proxy<TestProduct> proxy = manager.BindAsync<TestProduct>(fixture.Author("mesh", 2, 2));

        // Polled rather than waited on, so the main thread never picks the work up itself.
        //
        // On the decode having RETURNED, not having started: a decode that is merely under way
        // has not pushed its result to the completed list, and pumping then finalizes nothing.
        for (int attempt = 0; attempt < 2000; attempt++)
        {
            if (Volatile.Read(ref factory.DecodesFinished) > 0)
            {
                break;
            }

            Thread.Sleep(1);
        }

        Assert.Equal(1, factory.Decodes); // a worker ran the decode
        Assert.NotEqual(mainThreadId, factory.DecodeThreadId); // off the main thread
        Assert.Equal(0, factory.Finalizes); // and nothing has been finalized yet

        manager.Pump();
        Assert.Equal(1, factory.Finalizes);
        Assert.Equal(mainThreadId, factory.FinalizeThreadId); // finalize is on the main thread
        Assert.Equal(ResourceState.Ready, proxy.State);
    }

    /// No task pool means no workers to decode on, so it builds synchronously and every caller
    /// keeps working unchanged.
    [Fact]
    public void WithoutATaskPoolItBuildsSynchronously()
    {
        using ResourceFixture fixture = new ResourceFixture("scratch_async_nojobs");
        using AsyncProductFactory factory = new AsyncProductFactory();
        using ResourceManager manager = new ResourceManager(fixture.Database);

        manager.AddFactory(factory);

        Proxy<TestProduct> proxy = manager.BindAsync<TestProduct>(fixture.Author("mesh", 3, 3));
        Assert.Equal(ResourceState.Ready, proxy.State);
        Assert.Equal(9, proxy.Get!.Area);
        Assert.Equal(0, manager.PendingCount);
    }

    /// A factory that has not opted in is built the old way, even asynchronously.
    [Fact]
    public void AFactoryThatHasNotOptedInBuildsSynchronously()
    {
        using ResourceFixture fixture = new ResourceFixture("scratch_async_optout");
        using TaskPool tasks = new TaskPool(2);
        using ResourceManager manager = new ResourceManager(fixture.Database, tasks);

        // The plain factory: SupportsAsync is the interface default, which is false.
        manager.AddFactory(new TestProductFactory());

        Proxy<TestProduct> proxy = manager.BindAsync<TestProduct>(fixture.Author("mesh", 2, 3));
        Assert.Equal(ResourceState.Ready, proxy.State);
        Assert.Equal(6, proxy.Get!.Area);
    }

    /// A synchronous bind of something still decoding has to hand back a finished product, so it
    /// completes the load inline rather than returning it pending.
    [Fact]
    public void ASynchronousBindCompletesAPendingLoad()
    {
        using ResourceFixture fixture = new ResourceFixture("scratch_async_upgrade");
        using AsyncProductFactory factory = new AsyncProductFactory();
        using TaskPool tasks = new TaskPool(2);
        using ResourceManager manager = new ResourceManager(fixture.Database, tasks);

        factory.Gate = new ManualResetEventSlim(false);
        manager.AddFactory(factory);

        Guid id = fixture.Author("mesh", 5, 5);
        Proxy<TestProduct> async = manager.BindAsync<TestProduct>(id);
        Assert.Equal(ResourceState.Pending, async.State);

        factory.Gate.Set();

        // A synchronous bind of the same identity must not come back empty.
        Proxy<TestProduct> sync = manager.Bind<TestProduct>(id);
        Assert.Equal(ResourceState.Ready, sync.State);
        Assert.NotNull(sync.Get);
        Assert.Equal(25, sync.Get.Area);
        Assert.Same(sync.Get, async.Get); // and the pending proxy sees the same product
    }

    /// Binding the same identity twice while it is in flight shares the one load rather than
    /// decoding it twice.
    [Fact]
    public void ConcurrentBindsShareOneLoad()
    {
        using ResourceFixture fixture = new ResourceFixture("scratch_async_share");
        using AsyncProductFactory factory = new AsyncProductFactory();
        using TaskPool tasks = new TaskPool(2);
        using ResourceManager manager = new ResourceManager(fixture.Database, tasks);

        factory.Gate = new ManualResetEventSlim(false);
        manager.AddFactory(factory);

        Guid id = fixture.Author("mesh", 2, 2);
        Proxy<TestProduct> first = manager.BindAsync<TestProduct>(id);
        Proxy<TestProduct> second = manager.BindAsync<TestProduct>(id);

        Assert.Equal(1, manager.PendingCount); // one load, not two
        Assert.Same(first.Handle, second.Handle);

        factory.Gate.Set();
        manager.WaitAll();

        Assert.Equal(1, factory.Decodes); // decoded once
        Assert.Same(first.Get, second.Get);
    }

    /// A pool with no workers is the single threaded case, and it still has to finish: the pump
    /// drives the queued decode itself, because nothing else will.
    [Fact]
    public void APoolWithNoWorkersStillCompletes()
    {
        using ResourceFixture fixture = new ResourceFixture("scratch_async_zero");
        using TaskPool tasks = new TaskPool(0);
        Assert.Equal(0, tasks.WorkerCount);

        using AsyncProductFactory factory = new AsyncProductFactory();
        using ResourceManager manager = new ResourceManager(fixture.Database, tasks);
        manager.AddFactory(factory);

        Proxy<TestProduct> proxy = manager.BindAsync<TestProduct>(fixture.Author("mesh", 3, 4));
        Assert.Equal(ResourceState.Pending, proxy.State); // nothing has run it yet

        manager.Pump();
        Assert.Equal(ResourceState.Ready, proxy.State); // the pump ran the decode itself
        Assert.Equal(12, proxy.Get!.Area);

        // On this thread, since there is no other.
        Assert.Equal(Environment.CurrentManagedThreadId, factory.DecodeThreadId);
    }

    /// A decode that fails leaves the resource Failed rather than Pending forever.
    [Fact]
    public void AFailedDecodeSettlesAsFailed()
    {
        using ResourceFixture fixture = new ResourceFixture("scratch_async_fail");
        using AsyncProductFactory factory = new AsyncProductFactory();
        using TaskPool tasks = new TaskPool(2);
        using ResourceManager manager = new ResourceManager(fixture.Database, tasks);

        manager.AddFactory(factory);

        // An identity with no instance behind it cannot decode, so it falls back to the
        // synchronous path and fails there.
        Proxy<TestProduct> proxy = manager.BindAsync<TestProduct>(Guid.NewGuid());
        manager.WaitAll();

        Assert.Equal(ResourceState.Failed, proxy.State);
        Assert.Null(proxy.Get);
        Assert.Equal(0, manager.PendingCount);
    }

    /// Failing on the far side of the thread hop. The existing failure cases all fail BEFORE a
    /// factory is reached (no instance, no factory registered); these are the factory itself
    /// declining, at each of the two stages.
    [Fact]
    public void ARefusedDecodeSettlesAsFailed()
    {
        using ResourceFixture fixture = new ResourceFixture("scratch_async_refuse_decode");
        using AsyncProductFactory factory = new AsyncProductFactory { RefuseDecode = true };
        using TaskPool tasks = new TaskPool(2);
        using ResourceManager manager = new ResourceManager(fixture.Database, tasks);

        manager.AddFactory(factory);

        Proxy<TestProduct> proxy = manager.BindAsync<TestProduct>(fixture.Author("mesh", 2, 2));
        manager.WaitAll();

        Assert.Equal(1, factory.Decodes); // the decode ran and declined
        Assert.Equal(0, factory.Finalizes); // so there was nothing to finalize
        Assert.Equal(ResourceState.Failed, proxy.State);
        Assert.Null(proxy.Get);

        // A refusal settles rather than staying in flight.
        Assert.Equal(0, manager.PendingCount);
    }

    [Fact]
    public void ARefusedFinalizeSettlesAsFailed()
    {
        using ResourceFixture fixture = new ResourceFixture("scratch_async_refuse_finalize");
        using AsyncProductFactory factory = new AsyncProductFactory { RefuseFinalize = true };
        using TaskPool tasks = new TaskPool(2);
        using ResourceManager manager = new ResourceManager(fixture.Database, tasks);

        manager.AddFactory(factory);

        Proxy<TestProduct> proxy = manager.BindAsync<TestProduct>(fixture.Author("mesh", 2, 2));
        manager.WaitAll();

        Assert.Equal(1, factory.Decodes);
        Assert.Equal(1, factory.Finalizes); // the finalize ran and declined

        // A null product is a failure, not a ready nothing.
        Assert.Equal(ResourceState.Failed, proxy.State);
        Assert.Null(proxy.Get);
        Assert.Equal(0, manager.PendingCount);
    }

    /// The reason FinalizeCompleted reloads dependents. A composite built while its child was
    /// still decoding sees nothing; when the child settles, the composite is rebuilt through the
    /// dependency edge rather than staying half empty forever.
    [Fact]
    public void AChildSettlingRebuildsTheCompositeThatWaitedOnIt()
    {
        using ResourceFixture fixture = new ResourceFixture("scratch_async_revive");
        using TaskPool tasks = new TaskPool(2);
        using ResourceManager manager = new ResourceManager(fixture.Database, tasks);

        using AsyncProductFactory child = new AsyncProductFactory
        {
            Gate = new ManualResetEventSlim(false),
        };

        manager.AddFactory(child);

        Guid childId = fixture.Author("mesh", 3, 3);
        Guid parentId = fixture.Author("composite", 1, 1);

        CompositeFactory composite = new CompositeFactory(childId) { Async = true };
        manager.AddFactory(composite);

        // The child is held in its decode, so the composite builds against nothing.
        Proxy<CompositeProduct> parent = manager.Bind<CompositeProduct>(parentId);
        Assert.Equal(ResourceState.Ready, parent.State); // the composite itself built
        Assert.Equal(0, parent.Get!.ChildArea); // but its child had not settled
        Assert.Equal(1, manager.PendingCount);

        child.Gate!.Set();
        manager.WaitAll();

        Assert.Equal(9, parent.Get!.ChildArea); // the settled child rebuilt the composite
        Assert.Equal(2, composite.Builds); // which is a rebuild, not the first build
    }

    /// Several loads at once, which is what a scene load looks like.
    [Fact]
    public void ManyLoadsSettleTogether()
    {
        using ResourceFixture fixture = new ResourceFixture("scratch_async_many");
        using AsyncProductFactory factory = new AsyncProductFactory();
        using TaskPool tasks = new TaskPool(4);
        using ResourceManager manager = new ResourceManager(fixture.Database, tasks);

        manager.AddFactory(factory);

        List<Proxy<TestProduct>> proxies = [];
        for (int i = 0; i < 8; i++)
        {
            proxies.Add(manager.BindAsync<TestProduct>(fixture.Author(
                string.Create(CultureInfo.InvariantCulture, $"a{i}"), i + 1, 2)));
        }

        Assert.Equal(8, manager.PendingCount);
        manager.WaitAll();
        Assert.Equal(0, manager.PendingCount);
        Assert.Equal(8, factory.Decodes);

        for (int i = 0; i < 8; i++)
        {
            Assert.Equal(ResourceState.Ready, proxies[i].State);
            Assert.Equal((i + 1) * 2, proxies[i].Get!.Area);
        }
    }

    /// Disposing the manager with a decode still in flight must DRAIN it.
    ///
    /// The decode job holds the manager. Tearing it down while a worker is inside one is a use
    /// after free in the Beef that only showed up under load, so Dispose waits the tasks out and
    /// discards their results rather than finalising during teardown.
    [Fact]
    public void DisposingTheManagerDropsADecodeNotYetStartedAndWaitsForOneRunning()
    {
        using ResourceFixture fixture = new ResourceFixture("scratch_async_teardown");
        using AsyncProductFactory factory = new AsyncProductFactory();
        using TaskPool tasks = new TaskPool(2);

        {
            using ResourceManager manager = new ResourceManager(fixture.Database, tasks);
            manager.AddFactory(factory);
            _ = manager.BindAsync<TestProduct>(fixture.Author("mesh", 2, 2));

            // Deliberately never pumped: the decode is left in flight and the dispose at the end
            // of this scope is what has to see it out.
        }

        // Dropped unrun, or run once and waited for.
        Assert.True(Volatile.Read(ref factory.DecodesFinished) <= 1);

        // Ended either way; only its hand back is left.
        Assert.True(tasks.InFlight <= 1);

        tasks.Finish();

        // A manager that went never finalizes.
        Assert.Equal(0, factory.Finalizes);
    }

    /// A synchronous bind of a pending id finalizes THAT id, and the rest keep their turn.
    ///
    /// The unbounded drain this replaced made one sync bind pay for every decode that had
    /// completed so far, GPU uploads included, on the caller's thread: the stall that opening a
    /// large prefab turned into.
    [Fact]
    public void ASyncBindOfAPendingIdFinalizesThatIdAlone()
    {
        using ResourceFixture fixture = new ResourceFixture("scratch_sync_one");
        using AsyncProductFactory factory = new AsyncProductFactory();
        using TaskPool tasks = new TaskPool(3);
        using ResourceManager manager = new ResourceManager(fixture.Database, tasks);

        manager.AddFactory(factory);

        Guid a = fixture.Author("a", 1, 1);
        Guid b = fixture.Author("b", 2, 1);
        Guid c = fixture.Author("c", 3, 1);

        Proxy<TestProduct> pa = manager.BindAsync<TestProduct>(a);
        Proxy<TestProduct> pb = manager.BindAsync<TestProduct>(b);
        Proxy<TestProduct> pc = manager.BindAsync<TestProduct>(c);

        // Let every decode finish on the workers WITHOUT pumping: three completed entries are
        // then queued, none of them finalized.
        while (Volatile.Read(ref factory.DecodesFinished) < 3)
        {
            Thread.Sleep(1);
        }

        Assert.Equal(0, factory.Finalizes); // nothing finalizes without a pump

        // A synchronous bind of b upgrades b ALONE.
        Proxy<TestProduct> sync = manager.Bind<TestProduct>(b);
        Assert.NotNull(sync.Get);
        Assert.Equal(1, factory.Finalizes); // one finalize, not the whole backlog
        Assert.NotNull(pb.Get); // b is ready
        Assert.Null(pa.Get); // a still waits its turn
        Assert.Null(pc.Get); // and so does c

        // The others finalize on the next pump.
        manager.Pump(double.MaxValue);
        Assert.Equal(3, factory.Finalizes);
        Assert.NotNull(pa.Get);
        Assert.NotNull(pc.Get);
    }

    /// BindAsyncAny binds an id as whatever its cooked form makes, asking the instance; nothing
    /// for an id no factory reads.
    [Fact]
    public void BindAsyncAnyBindsAnIdAsWhateverItsCookedFormMakes()
    {
        using ResourceFixture fixture = new ResourceFixture("scratch_async_any");
        using AsyncProductFactory factory = new AsyncProductFactory();
        using TaskPool tasks = new TaskPool(2);
        using ResourceManager manager = new ResourceManager(fixture.Database, tasks);

        manager.AddFactory(factory);

        Guid id = fixture.Author("a", 11, 1);
        Assert.Equal(factory.ProductTypeId, manager.ProductTypeIdFor(id));
        Assert.NotNull(manager.BindAsyncAny(id));

        manager.WaitAll();

        Proxy<TestProduct> product = manager.Bind<TestProduct>(id); // the same handle, ready
        Assert.NotNull(product.Get);
        Assert.Equal(1, factory.Decodes); // decoded on the pool, once

        Assert.Equal(0u, manager.ProductTypeIdFor(Guid.NewGuid())); // no such instance
        Assert.Null(manager.BindAsyncAny(Guid.NewGuid()));
    }
}
