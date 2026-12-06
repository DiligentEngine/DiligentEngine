using System;
using System.Collections.Generic;
using System.Globalization;
using Xunit;

namespace Diligent.Resource.Tests;

/// A rebuild parks the outgoing product instead of releasing it.
///
/// A GPU product owns views and buffers that frames already recorded may still reference.
/// Releasing it the instant a hot reload lands is a use after free on the GPU side, which
/// surfaces as a driver crash somewhere unrelated. So it waits out a few frames.
///
/// Garbage collection also survives a release that re-enters the manager.
[Collection("Resource")]
public class GraveyardTests
{
    [Fact]
    public void ARebuildParksTheOutgoingProductRatherThanReleasingIt()
    {
        using ResourceFixture fixture = new ResourceFixture("scratch_resource_grave");
        fixture.Manager.AddFactory(new TestProductFactory());

        Guid id = fixture.Author("mesh", 4, 4);
        Proxy<TestProduct> proxy = fixture.Manager.Bind<TestProduct>(id);
        TestProduct? first = proxy.Get;
        Assert.NotNull(first);
        Assert.Equal(0, fixture.Manager.GraveyardCount);

        fixture.Manager.Reload(id);
        Assert.NotNull(proxy.Get);
        Assert.NotSame(first, proxy.Get); // a new product
        Assert.Equal(1, fixture.Manager.GraveyardCount); // the old one is parked, not released
    }

    /// It survives exactly as many frames as it was given, and no more: parking forever is a leak,
    /// and releasing early is the bug this exists to prevent.
    [Fact]
    public void AParkedProductIsReleasedAfterItsFramesRunOut()
    {
        using ResourceFixture fixture = new ResourceFixture("scratch_resource_grave_age");
        fixture.Manager.AddFactory(new TestProductFactory());

        Guid id = fixture.Author("mesh", 2, 2);
        _ = fixture.Manager.Bind<TestProduct>(id);
        fixture.Manager.Reload(id);
        Assert.Equal(1, fixture.Manager.GraveyardCount);

        // Several frames of collection: it stays parked while any frame could still hold it.
        for (int frame = 0; frame < 7; frame++)
        {
            fixture.Manager.CollectGarbage();
            Assert.Equal(1, fixture.Manager.GraveyardCount);
        }

        fixture.Manager.CollectGarbage();
        Assert.Equal(0, fixture.Manager.GraveyardCount); // and then it goes
    }

    /// The failure this is written against: releasing a product runs its Dispose, which can
    /// re-enter the manager and park something new. Walking the list while it is being appended to
    /// is a use after free in the Beef, and it is what a mass reload produces, when hundreds of
    /// products age out in the same collection.
    [Fact]
    public void CollectionSurvivesAReleaseThatParksMore()
    {
        using ResourceFixture fixture = new ResourceFixture("scratch_resource_grave_reentry");
        fixture.Manager.AddFactory(new ReentrantProductFactory());

        ReentrantProduct.Destroyed = 0;

        List<Guid> ids = [];
        for (int i = 0; i < 8; i++)
        {
            ids.Add(fixture.Author(
                string.Create(CultureInfo.InvariantCulture, $"mesh{i}"), i + 1, 1));
        }

        foreach (Guid id in ids)
        {
            _ = fixture.Manager.Bind<ReentrantProduct>(id);
        }

        // Everything reloads at once, so everything ages out together.
        foreach (Guid id in ids)
        {
            fixture.Manager.Reload(id);
        }

        Assert.Equal(ids.Count, fixture.Manager.GraveyardCount);

        // The dying products re-enter the manager as they go.
        ReentrantProduct.Manager = fixture.Manager;
        try
        {
            for (int frame = 0; frame < 10; frame++)
            {
                fixture.Manager.CollectGarbage();
            }
        }
        finally
        {
            ReentrantProduct.Manager = null;
        }

        Assert.Equal(0, fixture.Manager.GraveyardCount);
        Assert.Equal(ids.Count, ReentrantProduct.Destroyed);
    }
}
