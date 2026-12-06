using System;
using Xunit;

namespace Diligent.Resource.Tests;

/// Releasing what nothing holds: a loaded resource unheld for UnusedFrames collections is
/// released, its product parked and its handle kept, so a reference to it reads null and a later
/// bind builds it again; one held by a stored proxy, a holder, or a loaded dependent stays; 0
/// never releases.
[Collection("Resource")]
public class ReleaseTests
{
    [Fact]
    public void AResourceNothingHoldsIsReleasedAfterItsFramesAndBuildsAgainWhenBound()
    {
        using ResourceFixture fixture = new ResourceFixture("scratch_resource_release");
        fixture.Manager.AddFactory(new TestProductFactory());
        fixture.Manager.SetUnusedFrames(3);

        Guid id = fixture.Author("mesh", 3, 3);

        // Bound and not stored: nothing holds it.
        Proxy<TestProduct> proxy = fixture.Manager.Bind<TestProduct>(id);
        ResourceHandle? handle = proxy.Handle;
        Assert.Equal(9, proxy.Get!.Area);
        Assert.Equal(1, fixture.Manager.LoadedCount);

        fixture.Manager.CollectGarbage();
        fixture.Manager.CollectGarbage();
        Assert.NotNull(proxy.Get); // still loaded before its frames

        fixture.Manager.CollectGarbage();
        Assert.Null(proxy.Get); // released on the third collection
        Assert.Equal(ResourceState.Unloaded, proxy.State);
        Assert.Same(handle, fixture.Manager.FindHandle(id)); // the handle is kept
        Assert.Equal(0, fixture.Manager.LoadedCount);

        // The product waits out the frames in flight.
        Assert.Equal(1, fixture.Manager.GraveyardCount);

        // A later bind builds it again into the same handle.
        Proxy<TestProduct> again = fixture.Manager.Bind<TestProduct>(id);
        Assert.Same(handle, again.Handle);
        Assert.NotNull(again.Get);
        Assert.Equal(9, again.Get.Area);
        Assert.Same(again.Get, proxy.Get); // the old reference sees it too
    }

    [Fact]
    public void AStoredProxyAHolderOrALoadedDependentKeepsItLoaded()
    {
        using ResourceFixture fixture = new ResourceFixture("scratch_resource_release_held");

        Guid childId = fixture.Author("child", 2, 2);
        Guid parentId = fixture.Author("parent", 3, 3);
        Guid otherId = fixture.Author("other", 4, 4);
        Guid heldId = fixture.Author("held", 5, 5);

        fixture.Manager.AddFactory(new TestProductFactory());
        fixture.Manager.AddFactory(new CompositeFactory(childId));
        fixture.Manager.SetUnusedFrames(2);

        // A stored proxy: retained.
        Proxy<TestProduct> stored = fixture.Manager.Bind<TestProduct>(heldId);
        stored.Retain();

        // A holder that names an id.
        ulong holderId = fixture.Manager.AddHolder(outHeld => outHeld.Add(otherId));
        Proxy<TestProduct> other = fixture.Manager.Bind<TestProduct>(otherId);

        // A composite whose build bound the child; the composite itself is retained.
        Proxy<CompositeProduct> parent = fixture.Manager.Bind<CompositeProduct>(parentId);
        parent.Retain();

        ResourceHandle? child = fixture.Manager.FindHandle(childId);
        Assert.NotNull(child);
        Assert.NotNull(child.Product);

        for (int i = 0; i < 5; i++)
        {
            fixture.Manager.CollectGarbage();
        }

        Assert.NotNull(stored.Get); // a stored proxy holds it
        Assert.NotNull(other.Get); // a holder that names it holds it
        Assert.NotNull(child.Product); // a loaded dependent holds it

        // Let go of each: each is released after its frames.
        stored.Forget();
        fixture.Manager.RemoveHolder(holderId);
        parent.Forget();

        fixture.Manager.CollectGarbage();
        fixture.Manager.CollectGarbage();

        Assert.Null(fixture.Manager.FindHandle(heldId)!.Product);
        Assert.Null(other.Get);
        Assert.Null(fixture.Manager.FindHandle(parentId)!.Product);

        // The child was held by the composite until it went; it follows in later collections.
        Assert.NotNull(child.Product);

        fixture.Manager.CollectGarbage();
        fixture.Manager.CollectGarbage();
        Assert.Null(child.Product); // and then released
    }

    [Fact]
    public void ZeroFramesNeverReleases()
    {
        using ResourceFixture fixture = new ResourceFixture("scratch_resource_release_never");
        fixture.Manager.AddFactory(new TestProductFactory());

        Assert.Equal(0u, fixture.Manager.UnusedFrames); // off by default

        Guid id = fixture.Author("mesh", 3, 3);
        Proxy<TestProduct> proxy = fixture.Manager.Bind<TestProduct>(id);

        for (int i = 0; i < 100; i++)
        {
            fixture.Manager.CollectGarbage();
        }

        Assert.NotNull(proxy.Get);
    }

    /// The application's figure is about ten seconds at sixty frames, so a spawn by id that holds
    /// nothing between spawns still finds its resource loaded.
    [Fact]
    public void TheApplicationsFigureIsTenSecondsOfFrames()
    {
        Assert.Equal(600u, ResourceManager.ApplicationUnusedFrames);
    }
}
