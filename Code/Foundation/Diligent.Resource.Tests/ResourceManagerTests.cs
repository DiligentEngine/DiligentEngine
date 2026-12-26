using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Core.Serialization;
using Xunit;

namespace Diligent.Resource.Tests;

/// Binding, caching, reloading, the dependency edges a build records, and what each kind of
/// failure answers.
[Collection("Resource")]
public class ResourceManagerTests
{
    private const string SourceType = "Diligent.Resource.Tests.TestSource";

    [Fact]
    public void BindBuildsAProductFromASource()
    {
        TestProductFactory.Builds = 0;

        using ResourceFixture fixture = new ResourceFixture("scratch_resource_bind");
        TestProductFactory factory = new TestProductFactory();
        fixture.Manager.AddFactory(factory);

        Guid id = fixture.Author("mesh", 4, 5);
        Proxy<TestProduct> proxy = fixture.Manager.Bind<TestProduct>(id);

        Assert.Equal(ResourceState.Ready, proxy.State);
        Assert.NotNull(proxy.Get);
        Assert.Equal(20, proxy.Get.Area); // the product was built from the source
        Assert.Equal(1, TestProductFactory.Builds);
    }

    /// A game names content by the path the project shows: the path finds the product its factory
    /// makes, the same handle a bind by id gets, and a path that names nothing, or content of
    /// another kind, finds an empty proxy rather than a fault.
    [Fact]
    public void APathFindsWhatItsContentMakes()
    {
        using ResourceFixture fixture = new ResourceFixture("scratch_resource_find");
        fixture.Manager.AddFactory(new TestProductFactory());
        Guid id = fixture.Author("mesh", 4, 5);

        Assert.Equal(id, fixture.Manager.IdAt("mesh"));
        Assert.Equal(Guid.Empty, fixture.Manager.IdAt("missing"));
        Assert.True(fixture.Manager.Makes<TestProduct>("mesh"));
        Proxy<TestProduct> found = fixture.Manager.Find<TestProduct>("mesh");
        Assert.NotNull(found.Get);
        Assert.Equal(20, found.Get.Area);
        Assert.Same(fixture.Manager.Bind<TestProduct>(id).Handle, found.Handle);

        // Nothing there.
        Assert.False(fixture.Manager.Makes<TestProduct>("missing"));
        Assert.True(fixture.Manager.Find<TestProduct>("missing").IsNull);

        // Something else is made there.
        Assert.False(fixture.Manager.Makes<TestComponent>("mesh"));
        Assert.True(fixture.Manager.Find<TestComponent>("mesh").IsNull);
    }

    /// Editor-only data lives on the SOURCE and never reaches the product. That is the whole
    /// reason the two are different objects.
    [Fact]
    public void EditorDataStaysOnTheSource()
    {
        using ResourceFixture fixture = new ResourceFixture("scratch_resource_split");
        fixture.Manager.AddFactory(new TestProductFactory());

        Guid id = fixture.Author("mesh", 2, 3);

        // The source has it.
        ISerializable? source = fixture.Database.ReadObject(id);
        Assert.NotNull(source);
        Assert.Equal(99, ((TestSource)source).EditorNotePosition);

        // The product has nowhere to put it: it is a different type entirely.
        TestProduct? product = fixture.Manager.Bind<TestProduct>(id).Get;
        Assert.NotNull(product);
        Assert.Equal(6, product.Area);
    }

    /// Binding the same identity twice shares one product rather than building it again.
    [Fact]
    public void HandlesAreCachedByIdentity()
    {
        TestProductFactory.Builds = 0;

        using ResourceFixture fixture = new ResourceFixture("scratch_resource_cache");
        fixture.Manager.AddFactory(new TestProductFactory());

        Guid id = fixture.Author("mesh", 2, 2);
        Proxy<TestProduct> first = fixture.Manager.Bind<TestProduct>(id);
        Proxy<TestProduct> second = fixture.Manager.Bind<TestProduct>(id);

        Assert.Equal(1, TestProductFactory.Builds); // built once
        Assert.Same(first.Handle, second.Handle); // and shared
        Assert.Same(first.Get, second.Get);
    }

    /// Everything holds the HANDLE, not the product, so a reload is seen by every holder without
    /// anyone being told.
    [Fact]
    public void ReloadIsSeenByEveryHolder()
    {
        TestProductFactory.Builds = 0;

        using ResourceFixture fixture = new ResourceFixture("scratch_resource_reload");
        fixture.Manager.AddFactory(new TestProductFactory());

        Guid id = fixture.Author("mesh", 3, 3);
        Proxy<TestProduct> a = fixture.Manager.Bind<TestProduct>(id);
        Proxy<TestProduct> b = a;

        Assert.Equal(1, a.Get!.BuildCount);

        fixture.Manager.Reload(id);
        Assert.Equal(2, TestProductFactory.Builds);
        Assert.Equal(2, a.Get!.BuildCount); // the proxy that bound it
        Assert.Equal(2, b.Get!.BuildCount); // and its copy
    }

    /// A factory that binds a child records the edge without being asked, so reloading the child
    /// reloads whatever was built from it.
    [Fact]
    public void DependencyEdgesArePropagatedByReload()
    {
        using ResourceFixture fixture = new ResourceFixture("scratch_resource_deps");

        Guid childId = fixture.Author("child", 2, 2);
        Guid parentId = fixture.Author("parent", 3, 3);

        CompositeFactory composite = new CompositeFactory(childId);
        fixture.Manager.AddFactory(composite);

        Proxy<CompositeProduct> parent = fixture.Manager.Bind<CompositeProduct>(parentId);
        Assert.NotNull(parent.Get);
        Assert.Equal(1, composite.Builds);

        // The edge was recorded during the build.
        List<Guid> dependencies = [];
        fixture.Manager.GetDependencies(parentId, dependencies);
        Assert.Equal([childId], dependencies);

        List<Guid> dependents = [];
        fixture.Manager.GetDependents(childId, dependents);
        Assert.Equal([parentId], dependents);

        // Reloading the CHILD rebuilds the parent too.
        fixture.Manager.Reload(childId);
        Assert.Equal(2, composite.Builds);
    }

    /// A reference that names nothing fails rather than crashing, and says so.
    [Fact]
    public void ABrokenReferenceFailsHonestly()
    {
        using ResourceFixture fixture = new ResourceFixture("scratch_resource_broken");
        fixture.Manager.AddFactory(new TestProductFactory());

        Proxy<TestProduct> proxy = fixture.Manager.Bind<TestProduct>(Guid.NewGuid());
        Assert.Null(proxy.Get);

        // Tried and failed, which is not the same as never tried.
        Assert.Equal(ResourceState.Failed, proxy.State);
    }

    /// A product type with no registered factory is a HOST wiring error, and is reported as a
    /// failure rather than as missing data.
    [Fact]
    public void AMissingFactoryFails()
    {
        using ResourceFixture fixture = new ResourceFixture("scratch_resource_nofactory");

        Guid id = fixture.Author("mesh", 1, 1);
        Proxy<TestProduct> proxy = fixture.Manager.Bind<TestProduct>(id);

        Assert.Null(proxy.Get);
        Assert.Equal(ResourceState.Failed, proxy.State);
    }

    /// A factory that is registered, given a real instance, and still declines. Distinct from both
    /// cases above: this one reaches the factory and comes back empty handed.
    [Fact]
    public void AFactoryThatRefusesToBuildFails()
    {
        using ResourceFixture fixture = new ResourceFixture("scratch_resource_refused");
        fixture.Manager.AddFactory(new TestProductFactory { Refuse = true });

        Proxy<TestProduct> proxy = fixture.Manager.Bind<TestProduct>(
            fixture.Author("mesh", 2, 2));

        Assert.Null(proxy.Get);

        // A null product is a failure, not a ready nothing.
        Assert.Equal(ResourceState.Failed, proxy.State);
    }

    /// Flush drops the product but keeps the handle, so proxies survive and the next bind rebuilds
    /// in place.
    [Fact]
    public void FlushKeepsTheHandleSoProxiesRecover()
    {
        TestProductFactory.Builds = 0;

        using ResourceFixture fixture = new ResourceFixture("scratch_resource_flush");
        fixture.Manager.AddFactory(new TestProductFactory());

        Guid id = fixture.Author("mesh", 2, 2);
        Proxy<TestProduct> proxy = fixture.Manager.Bind<TestProduct>(id);
        Assert.NotNull(proxy.Get);

        fixture.Manager.Flush(id);
        Assert.Null(proxy.Get); // the product went
        Assert.False(proxy.IsNull); // but the handle stayed

        Proxy<TestProduct> rebound = fixture.Manager.Bind<TestProduct>(id);
        Assert.Same(proxy.Handle, rebound.Handle); // rebuilt in place
        Assert.NotNull(proxy.Get); // so the proxy that survived recovered
        Assert.Equal(2, TestProductFactory.Builds);
    }

    /// Purge releases what nothing outside the cache is holding, and refuses what something is.
    [Fact]
    public void PurgeReleasesOnlyWhatNothingHolds()
    {
        using ResourceFixture fixture = new ResourceFixture("scratch_resource_purge");
        fixture.Manager.AddFactory(new TestProductFactory());

        Guid heldId = fixture.Author("held", 1, 1);
        Guid looseId = fixture.Author("loose", 1, 1);

        Proxy<TestProduct> held = fixture.Manager.Bind<TestProduct>(heldId);
        held.Retain();

        try
        {
            _ = fixture.Manager.Bind<TestProduct>(looseId);
            Assert.Equal(2, fixture.Manager.HandleCount);

            Assert.False(fixture.Manager.Purge(heldId)); // something is holding it
            Assert.True(fixture.Manager.Purge(looseId)); // and nothing is holding this
            Assert.Equal(1, fixture.Manager.HandleCount);

            // The stored proxy is still good.
            Assert.NotNull(held.Get);
        }
        finally
        {
            held.Forget();
        }
    }

    [Fact]
    public void PurgeUnreferencedSweepsTheCache()
    {
        using ResourceFixture fixture = new ResourceFixture("scratch_resource_sweep");
        fixture.Manager.AddFactory(new TestProductFactory());

        for (int i = 0; i < 3; i++)
        {
            _ = fixture.Manager.Bind<TestProduct>(fixture.Author(
                string.Create(CultureInfo.InvariantCulture, $"a{i}"), 1, 1));
        }

        Assert.Equal(3, fixture.Manager.HandleCount);
        Assert.Equal(3, fixture.Manager.PurgeUnreferenced());
        Assert.Equal(0, fixture.Manager.HandleCount);
    }

    /// A holder that outlives the manager reports the loss rather than reading a corpse.
    ///
    /// This is what the whole design is for: the manager is torn down while a component still has
    /// a reference, and the reference SAYS the resource is gone instead of handing back memory
    /// that was freed. Under a collector the handle would still be reachable through the proxy, so
    /// the manager DISPOSES its handles and a disposed handle reads as gone: the answer is the
    /// Beef's, at the same moment.
    [Fact]
    public void AHolderThatOutlivesTheManagerIsToldRatherThanDangling()
    {
        using ResourceFixture fixture = new ResourceFixture("scratch_resource_outlive");
        TestProductFactory factory = new TestProductFactory();

        Proxy<TestProduct> proxy = default;
        try
        {
            // A manager with a shorter life than the reference taken from it.
            using (ResourceManager manager = new ResourceManager(fixture.Database))
            {
                manager.AddFactory(factory);
                Guid id = fixture.Author("mesh", 2, 2);
                proxy = manager.Bind<TestProduct>(id);

                // Retained, because this reference is being STORED past the call that made it.
                proxy.Retain();
                Assert.NotNull(proxy.Get);
                Assert.Equal(ResourceState.Ready, proxy.State);
            }

            // The manager released every handle on the way out.
            Assert.Null(proxy.Handle); // the handle is gone
            Assert.Null(proxy.Get); // and the product with it
            Assert.Equal(ResourceState.Unloaded, proxy.State); // asked without crashing
        }
        finally
        {
            proxy.Forget();
        }
    }

    /// A reload cascade must survive the handle map GROWING underneath it.
    ///
    /// The classic crash here is holding a raw pointer into the map across the recursive rebuild:
    /// the rebuild's own child binds grow the map, a rehash moves the slots, and the pointer then
    /// reads freed memory. The manager looks up a handle OBJECT rather than a slot, so the shape
    /// cannot recur, but the cascade is the only place the map grows mid walk and nothing held
    /// that.
    [Fact]
    public void ReloadSurvivesTheHandleMapGrowingMidCascade()
    {
        using ResourceFixture fixture = new ResourceFixture("scratch_resource_rehash");

        Guid childId = fixture.Author("child", 2, 2);
        Guid parentId = fixture.Author("parent", 3, 3);

        // The children need a factory of their own, or every bind below yields a handle with no
        // product and the area this asserts on could never be anything but nought.
        fixture.Manager.AddFactory(new TestProductFactory());

        CompositeFactory composite = new CompositeFactory(childId);

        // Enough to force several growths of whatever the map started at.
        for (int i = 0; i < 64; i++)
        {
            composite.ExtraChildren.Add(fixture.Author(
                string.Create(CultureInfo.InvariantCulture, $"extra{i:00}"), i + 1, 1));
        }

        fixture.Manager.AddFactory(composite);

        Proxy<CompositeProduct> parent = fixture.Manager.Bind<CompositeProduct>(parentId);
        Assert.NotNull(parent.Get);
        Assert.Equal(1, composite.Builds);

        // Reloading the child cascades into the parent, whose rebuild binds all sixty five
        // children again while the cascade is still walking.
        fixture.Manager.Reload(childId);
        Assert.Equal(2, composite.Builds); // the parent rebuilt
        Assert.NotNull(parent.Get); // and the proxy still resolves
        Assert.Equal(4, parent.Get.ChildArea); // to a product built from a live child
    }

    /// The source type a fixture stores is named once, here, so a rename of the test type is a
    /// compile error rather than a run of unresolved binds.
    [Fact]
    public void TheFixturesStoredTypeNameIsTheSourcesOwn()
    {
        Assert.Equal(SourceType, typeof(TestSource).FullName);
    }
}
