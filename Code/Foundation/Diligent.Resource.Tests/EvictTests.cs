using System;
using System.Threading;
using Diligent.Content;
using Diligent.Core;
using Xunit;

namespace Diligent.Resource.Tests;

/// An evicted resource reads unbound: its handle stays, Failed and empty, its product waits out
/// the frames in flight, and a reload of the identity revives the same handle. Every change of a
/// handle's product moves the manager's product generation, and nothing else does. A factory taken
/// out (its plugin unloading) takes what it made with it, parked products included, at once.
[Collection("Resource")]
public class EvictTests
{
    [Fact]
    public void AHeldReferenceReadsUnboundAndTheProductWaitsOutTheFrames()
    {
        using ResourceFixture fixture = new ResourceFixture("scratch_resource_evict");
        fixture.Manager.AddFactory(new TestProductFactory());

        Guid id = fixture.Author("mesh", 3, 3);
        Ref<TestProduct> held = new Ref<TestProduct>(id);
        held.Bind(fixture.Manager);
        Assert.Equal(9, held.Get!.Area);

        ResourceHandle? handle = fixture.Manager.FindHandle(id);
        int destroyedBefore = TestProduct.Destroyed;

        fixture.Manager.Evict(id);
        Assert.Null(held.Get); // the held reference reads nothing
        Assert.Equal(ResourceState.Failed, held.State);
        Assert.Same(handle, fixture.Manager.FindHandle(id)); // the handle stays registered
        Assert.Equal(1, fixture.Manager.HandleCount);

        // Parked, not released: a frame in flight may still read it.
        Assert.Equal(1, fixture.Manager.GraveyardCount);
        Assert.Equal(destroyedBefore, TestProduct.Destroyed);

        for (int frame = 0; frame < 7; frame++)
        {
            fixture.Manager.CollectGarbage();
            Assert.Equal(destroyedBefore, TestProduct.Destroyed);
        }

        fixture.Manager.CollectGarbage();
        Assert.Equal(0, fixture.Manager.GraveyardCount);
        Assert.Equal(destroyedBefore + 1, TestProduct.Destroyed); // and then released
    }

    /// The record deleted, the resource evicted, the record back under the same identity: a reload
    /// rebuilds into the handle the held reference has watched all along.
    [Fact]
    public void AReloadRevivesTheSameHandle()
    {
        using ResourceFixture fixture = new ResourceFixture("scratch_resource_evict_revive");
        fixture.Manager.AddFactory(new TestProductFactory());

        Guid id = fixture.Author("mesh", 2, 5);
        Proxy<TestProduct> proxy = fixture.Manager.Bind<TestProduct>(id);
        ResourceHandle? handle = proxy.Handle;
        Assert.Equal(10, proxy.Get!.Area);

        Assert.True(fixture.Database.DeleteInstance(id).IsOk);
        fixture.Manager.Evict(id);
        Assert.Null(proxy.Get);

        fixture.Manager.Reload(id);

        // Nothing to rebuild from while the record is gone.
        Assert.Equal(ResourceState.Failed, proxy.State);

        Instance back = fixture.Database.RootGroup.CreateInstanceWithId(id, "mesh",
            "Diligent.Resource.Tests.TestSource")!;

        TestSource source = new TestSource { Width = 4, Height = 5 };
        Assert.True(back.WriteObject(source).IsOk);

        fixture.Manager.Reload(id);
        Assert.Equal(ResourceState.Ready, proxy.State);
        Assert.Equal(20, proxy.Get!.Area); // the record that came back
        Assert.Same(handle, fixture.Manager.FindHandle(id)); // into the same handle
    }

    /// A load still decoding is finished before the eviction, so its product cannot land after it.
    [Fact]
    public void AnEvictionDuringALoadStays()
    {
        using ResourceFixture fixture = new ResourceFixture("scratch_resource_evict_pending");
        using AsyncProductFactory factory = new AsyncProductFactory();
        using TaskPool tasks = new TaskPool(2);
        using ResourceManager manager = new ResourceManager(fixture.Database, tasks);

        factory.Gate = new ManualResetEventSlim(false);
        manager.AddFactory(factory);

        Guid id = fixture.Author("mesh", 4, 4);
        Proxy<TestProduct> proxy = manager.BindAsync<TestProduct>(id);
        Assert.Equal(ResourceState.Pending, proxy.State);

        factory.Gate.Set();
        manager.Evict(id);
        Assert.Equal(ResourceState.Failed, proxy.State); // finished, then evicted

        manager.WaitAll();
        Assert.Equal(ResourceState.Failed, proxy.State);
        Assert.Null(proxy.Get);
        Assert.Equal(0, manager.PendingCount);

        // The product the load made, parked.
        Assert.Equal(1, manager.GraveyardCount);
    }

    [Fact]
    public void EvictingAnUnknownIdentityDoesNothing()
    {
        using ResourceFixture fixture = new ResourceFixture("scratch_resource_evict_unknown");
        fixture.Manager.AddFactory(new TestProductFactory());

        Guid id = fixture.Author("mesh", 1, 1);
        Proxy<TestProduct> proxy = fixture.Manager.Bind<TestProduct>(id);

        fixture.Manager.Evict(Guid.NewGuid());
        fixture.Manager.Evict(Guid.Empty);

        Assert.Equal(1, fixture.Manager.HandleCount); // no handle made for it
        Assert.Equal(0, fixture.Manager.GraveyardCount);
        Assert.Equal(ResourceState.Ready, proxy.State);
        Assert.Equal(1, proxy.Get!.Area);
    }
}
