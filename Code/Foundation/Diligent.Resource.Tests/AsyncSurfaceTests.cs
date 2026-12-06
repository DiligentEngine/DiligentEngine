using System;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using Diligent.Core;
using Xunit;

namespace Diligent.Resource.Tests;

/// The async surface a loading screen and a scene load are built out of: the ready callback, the
/// bind mode, the batch, and the pump budget.
///
/// Written against what the surface has to offer rather than against what happened to exist, which
/// is how the absence of a piece of it stays visible.
[Collection("Resource")]
public class AsyncSurfaceTests
{
    /// The transition, not the state: a handle that is already ready fires nothing, and a second
    /// pump must not fire it again.
    [Fact]
    public void OnReadyFiresOnceOnTheMainThread()
    {
        using ResourceFixture fixture = new ResourceFixture("scratch_async_onready");
        using AsyncProductFactory factory = new AsyncProductFactory();
        using TaskPool tasks = new TaskPool(2);
        using ResourceManager manager = new ResourceManager(fixture.Database, tasks);

        manager.AddFactory(factory);

        Guid id = fixture.Author("mesh", 3, 1);
        Proxy<TestProduct> proxy = manager.BindAsync<TestProduct>(id);

        int readyCount = 0;
        int readyThread = 0;
        proxy.Handle!.SetOnReady(() =>
        {
            readyCount++;
            readyThread = Environment.CurrentManagedThreadId;
        });

        manager.WaitAll();
        manager.Pump(); // A second pump must NOT fire it again.

        Assert.Equal(1, readyCount);
        Assert.Equal(Environment.CurrentManagedThreadId, readyThread); // the thread that pumps
    }

    /// A callback set on a handle that is already ready never fires, because there is no transition
    /// left to observe.
    [Fact]
    public void OnReadyDoesNotFireForAnAlreadyReadyHandle()
    {
        using ResourceFixture fixture = new ResourceFixture("scratch_async_onready_late");
        using ResourceManager manager = new ResourceManager(fixture.Database);

        manager.AddFactory(new TestProductFactory());

        Guid id = fixture.Author("mesh", 2, 2);
        Proxy<TestProduct> proxy = manager.Bind<TestProduct>(id);
        Assert.Equal(ResourceState.Ready, proxy.State);

        int readyCount = 0;
        proxy.Handle!.SetOnReady(() => readyCount++);

        manager.Pump();
        Assert.Equal(0, readyCount);
    }

    /// A factory that never migrated to the two stage path, and a manager with no pool, both have
    /// to build synchronously rather than leave a load pending forever.
    [Fact]
    public void BindAsyncFallsBackToASynchronousBuild()
    {
        using ResourceFixture fixture = new ResourceFixture("scratch_async_fallback");

        {
            using AsyncProductFactory factory = new AsyncProductFactory
            {
                SupportsAsyncStage = false,
            };

            using TaskPool tasks = new TaskPool(2);
            using ResourceManager manager = new ResourceManager(fixture.Database, tasks);
            manager.AddFactory(factory);

            Guid id = fixture.Author("a", 5, 1);
            Proxy<TestProduct> proxy = manager.BindAsync<TestProduct>(id);

            // Ready immediately, through the synchronous build.
            Assert.NotNull(proxy.Get);
            Assert.Equal(ResourceState.Ready, proxy.State);
            Assert.Equal(5, proxy.Get.Area);
            Assert.Equal(0, manager.PendingCount);
        }

        {
            // Supports async, but there is no pool to run a decode on.
            using AsyncProductFactory factory = new AsyncProductFactory();
            using ResourceManager manager = new ResourceManager(fixture.Database);
            manager.AddFactory(factory);

            Guid id = fixture.Author("b", 6, 1);
            Proxy<TestProduct> proxy = manager.BindAsync<TestProduct>(id);
            Assert.NotNull(proxy.Get);
            Assert.Equal(ResourceState.Ready, proxy.State);
            Assert.Equal(6, proxy.Get.Area);
        }
    }

    /// A frame must not be spent finalizing everything that finished decoding: the budget caps the
    /// work and the rest resumes next tick.
    [Fact]
    public void PumpKeepsToItsBudgetAndResumesNextTick()
    {
        using ResourceFixture fixture = new ResourceFixture("scratch_async_budget");

        // Each finalize costs more than the budget, so at most one fits in a pump.
        using AsyncProductFactory factory = new AsyncProductFactory { FinalizeSleepMs = 5 };
        using TaskPool tasks = new TaskPool(2);
        using ResourceManager manager = new ResourceManager(fixture.Database, tasks);

        manager.AddFactory(factory);

        const int Count = 4;
        for (int i = 0; i < Count; i++)
        {
            _ = manager.BindAsync<TestProduct>(fixture.Author(
                string.Create(CultureInfo.InvariantCulture, $"m{i}"), i + 1, 1));
        }

        // Bounded by the CLOCK, never by a spin count. Pump does not run decodes while there are
        // workers, it only finalizes what they have already decoded, so counting empty pumps
        // measures how fast THIS thread spins rather than how long the workers were given.
        long started = Stopwatch.GetTimestamp();
        double Elapsed() => (double)(Stopwatch.GetTimestamp() - started) / Stopwatch.Frequency;

        while (Volatile.Read(ref factory.DecodesFinished) < Count && Elapsed() < 30.0)
        {
            Thread.Sleep(1);
        }

        Assert.Equal(Count, Volatile.Read(ref factory.DecodesFinished));

        // With every decode already waiting, the budget is the only thing pacing the finalizes, so
        // the count below is the measurement rather than a spin.
        int pumps = 0;
        while (manager.PendingCount > 0 && Elapsed() < 60.0)
        {
            manager.Pump(0.001); // A millisecond, against a five millisecond finalize.
            pumps++;
        }

        Assert.Equal(0, manager.PendingCount);
        Assert.Equal(Count, factory.Finalizes);
        Assert.True(pumps >= Count, $"finalized {Count} in {pumps} pumps: the budget did nothing");
    }

    /// A scene load turns async binds on around resolving its resources, so a Ref that would have
    /// blocked decodes on a worker instead.
    [Fact]
    public void ARefBindsAsynchronouslyInsideTheScope()
    {
        using ResourceFixture fixture = new ResourceFixture("scratch_async_scope");
        using AsyncProductFactory factory = new AsyncProductFactory
        {
            // Hold the decode so the pending state is observable.
            Gate = new ManualResetEventSlim(false),
        };

        using TaskPool tasks = new TaskPool(2);
        using ResourceManager manager = new ResourceManager(fixture.Database, tasks);
        manager.AddFactory(factory);

        Guid id = fixture.Author("mesh", 5, 1);
        Ref<TestProduct> reference = new Ref<TestProduct>(id);

        using (AsyncBindScope scope = new AsyncBindScope(manager))
        {
            Assert.True(manager.AsyncBindsEnabled);
            reference.Bind(manager);
        }

        Assert.False(manager.AsyncBindsEnabled); // the scope put the mode back
        Assert.Equal(1, manager.PendingCount); // routed through the async path
        Assert.Null(reference.Get); // null while pending, which Proxy tolerates

        factory.Gate!.Set();
        manager.WaitAll();

        Assert.Equal(0, manager.PendingCount);
        Assert.NotNull(reference.Get); // and the same proxy now resolves
        Assert.Equal(5, reference.Get.Area);

        // Cleared (an inspector's None): bound again, it lets what it named go.
        reference.SetId(Guid.Empty);
        reference.Bind(manager);
        Assert.Null(reference.Get);
        Assert.False(reference.IsBound);
    }

    /// The mode is RESTORED rather than turned off, so a nested scope cannot switch it off for the
    /// outer one on the way out.
    [Fact]
    public void AsyncBindScopesNest()
    {
        using ResourceFixture fixture = new ResourceFixture("scratch_async_nest");
        using ResourceManager manager = new ResourceManager(fixture.Database);

        Assert.False(manager.AsyncBindsEnabled);

        using (AsyncBindScope outer = new AsyncBindScope(manager))
        {
            using (AsyncBindScope inner = new AsyncBindScope(manager))
            {
                Assert.True(manager.AsyncBindsEnabled);
            }

            // The inner scope restored, not cleared.
            Assert.True(manager.AsyncBindsEnabled);
        }

        Assert.False(manager.AsyncBindsEnabled);
    }

    /// What a loading screen reads.
    [Fact]
    public void ABatchReportsProgressAsLoadsFinalize()
    {
        using ResourceFixture fixture = new ResourceFixture("scratch_async_batch");
        using AsyncProductFactory factory = new AsyncProductFactory
        {
            // Hold every decode.
            Gate = new ManualResetEventSlim(false),
        };

        using TaskPool tasks = new TaskPool(3);
        using ResourceManager manager = new ResourceManager(fixture.Database, tasks);
        manager.AddFactory(factory);

        for (int i = 0; i < 3; i++)
        {
            _ = manager.BindAsync<TestProduct>(fixture.Author(
                string.Create(CultureInfo.InvariantCulture, $"m{i}"), i + 1, 1));
        }

        AsyncLoadBatch batch = new AsyncLoadBatch(manager);
        batch.Snapshot();

        Assert.Equal(3, batch.Total);
        Assert.Equal(3, batch.Remaining);
        Assert.Equal(0.0f, batch.Progress);
        Assert.False(batch.IsComplete);

        factory.Gate!.Set();
        batch.WaitComplete();

        Assert.True(batch.IsComplete);
        Assert.Equal(0, batch.Remaining);
        Assert.Equal(1.0f, batch.Progress);
    }

    /// A batch with nothing in it is complete, not divided by zero.
    [Fact]
    public void AnEmptyBatchIsComplete()
    {
        using ResourceFixture fixture = new ResourceFixture("scratch_async_batch_empty");
        using ResourceManager manager = new ResourceManager(fixture.Database);

        AsyncLoadBatch batch = new AsyncLoadBatch(manager);
        batch.Snapshot();

        Assert.Equal(0, batch.Total);
        Assert.True(batch.IsComplete);
        Assert.Equal(1.0f, batch.Progress);
        Assert.True(batch.Step()); // stepping an empty batch reports it done
    }
}
