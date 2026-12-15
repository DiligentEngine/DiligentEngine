using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Content;
using Diligent.Core.Logging;
using Xunit;

namespace Diligent.Resource.Tests;

/// What the cache can be asked about itself: what failed to resolve, what is resident, and what is
/// only resident because the cache is holding it.
///
/// Unresolved binds are enumerable and heal off the list; the live-product report counts by type
/// and flags cache-only handles.
[Collection("Resource")]
public class DiagnosticsTests
{
    /// A bind against an identity with no backing instance stays cached with no product. That is
    /// an editor page pointing at something not yet cooked, and the list of those IS the cook
    /// queue, so it has to be enumerable and it has to empty as they land.
    [Fact]
    public void UnresolvedBindsAreEnumerableAndHealOffTheList()
    {
        using ResourceFixture fixture = new ResourceFixture("scratch_resource_unresolved");
        fixture.Manager.AddFactory(new TestProductFactory());

        Guid good = fixture.Author("steel", 8, 8);
        Proxy<TestProduct> resolved = fixture.Manager.Bind<TestProduct>(good);
        Assert.NotNull(resolved.Get);

        Guid missing = new Guid(7, 7, 7, [7, 7, 7, 7, 7, 7, 7, 7]);
        Proxy<TestProduct> pending = fixture.Manager.Bind<TestProduct>(missing);
        Assert.Null(pending.Get);

        List<Guid> unresolved = [];
        fixture.Manager.CollectUnresolved(unresolved);
        Assert.Equal([missing], unresolved);
        Assert.DoesNotContain(good, unresolved); // what built is not on the list

        // The instance appears, as though a cook had landed. After the reload the identity
        // resolves, drops off the list, and the ORIGINAL proxy heals through the handle without
        // being rebound.
        Instance? late = fixture.Database.RootGroup.CreateInstanceWithId(missing, "late",
            "Diligent.Resource.Tests.TestSource");
        Assert.NotNull(late);

        TestSource source = new TestSource { Width = 4, Height = 4 };
        Assert.True(late.WriteObject(source).IsOk);

        fixture.Manager.Reload(missing);
        Assert.NotNull(pending.Get); // the proxy that was held all along
        Assert.Equal(16, pending.Get.Area);

        unresolved.Clear();
        fixture.Manager.CollectUnresolved(unresolved);
        Assert.Empty(unresolved);
    }

    /// The unresolved under some roots are what their builds bound, in turn, that has no
    /// product: a reference only a product names (a terrain's splat weights) is among them, and
    /// an unresolved bind nothing under the roots made is not.
    [Fact]
    public void TheUnresolvedUnderSomeRootsAreThoseTheirBuildsBound()
    {
        using ResourceFixture fixture = new ResourceFixture("scratch_resource_unresolved_under");
        fixture.Manager.AddFactory(new TestProductFactory());

        Guid parentId = fixture.Author("parent", 3, 3);
        Guid childId = new Guid(7, 1, 7, [1, 7, 1, 7, 1, 7, 1, 7]); // not built
        Guid elsewhereId = new Guid(8, 1, 8, [1, 8, 1, 8, 1, 8, 1, 8]);
        fixture.Manager.AddFactory(new CompositeFactory(childId));

        Assert.NotNull(fixture.Manager.Bind<CompositeProduct>(parentId).Get);
        Assert.Null(fixture.Manager.Bind<TestProduct>(elsewhereId).Get);

        List<Guid> under = [];
        fixture.Manager.CollectUnresolvedUnder([parentId], under);
        Assert.Equal([childId], under);

        // A root that was never bound reaches nothing.
        under.Clear();
        fixture.Manager.CollectUnresolvedUnder([new Guid(9, 1, 9, [1, 9, 1, 9, 1, 9, 1, 9])], under);
        Assert.Empty(under);
    }

    /// A bind of a type no factory builds is a host wiring error, logged; a manager that only
    /// collects references (a scene's reference scan, factory less by design) says nothing, the
    /// bind landing unresolved all the same. The scan of an imported model's prefab logged a line
    /// per reference.
    [Fact]
    public void AMissingFactoryIsLoggedUnlessTheManagerOnlyCollects()
    {
        CountingLogger log = new CountingLogger("no factory registered");
        GlobalLogger.Init(log);

        try
        {
            using ResourceFixture fixture =
                new ResourceFixture("scratch_resource_missing_factory");

            Guid authored = fixture.Author("steel", 8, 8);
            Assert.Null(fixture.Manager.Bind<TestProduct>(authored).Get);
            Assert.Equal(1, log.Lines); // a host with no factory for it: logged

            using ResourceManager collector = new ResourceManager(fixture.Database)
            {
                ReportsMissingFactories = false,
            };

            Assert.Null(collector.Bind<TestProduct>(authored).Get);

            List<Guid> unresolved = [];
            collector.CollectUnresolved(unresolved);
            Assert.Equal([authored], unresolved); // still unresolved
            Assert.Equal(1, log.Lines); // a collector: nothing more logged
        }
        finally
        {
            GlobalLogger.Shutdown();
        }
    }

    /// An id the database lacks is a broken reference, named in a warning, and Failed; one the host
    /// says only waits to be built (an editor's first cook) binds unresolved without one, the host
    /// reporting the wait once instead, and Unbuilt, so a holder can tell it from a fault.
    [Fact]
    public void AnIdWaitingToBeBuiltBindsQuietlyAndUnbuiltABrokenReferenceWarnsAndIsFailed()
    {
        CountingLogger log = new CountingLogger("bind failed, no content instance");
        GlobalLogger.Init(log);

        try
        {
            using ResourceFixture fixture = new ResourceFixture("scratch_resource_awaits_build");
            fixture.Manager.AddFactory(new TestProductFactory());

            Guid waiting = new Guid(3, 1, 3, [1, 3, 1, 3, 1, 3, 1, 3]);
            Guid broken = new Guid(4, 1, 4, [1, 4, 1, 4, 1, 4, 1, 4]);

            bool stillWaits = true;
            fixture.Manager.SetAwaitsBuild(id => stillWaits && (id == waiting));

            Proxy<TestProduct> waited = fixture.Manager.Bind<TestProduct>(waiting);
            Assert.Null(waited.Get);
            Assert.Equal(ResourceState.Unbuilt, waited.State);
            Assert.Equal(0, log.Lines); // waiting for its build: no warning

            List<Guid> unresolved = [];
            fixture.Manager.CollectUnresolved(unresolved);

            // Still unresolved, so the host can ask for its build.
            Assert.Equal([waiting], unresolved);

            Proxy<TestProduct> brokenProxy = fixture.Manager.Bind<TestProduct>(broken);
            Assert.Null(brokenProxy.Get);

            // Not one the host named: a broken reference, warned.
            Assert.Equal(1, log.Lines);
            Assert.Equal(ResourceState.Failed, brokenProxy.State);

            // A reload while it still waits keeps it Unbuilt; once the host no longer says it waits
            // (its source went), the rebuild that finds nothing is Failed.
            fixture.Manager.Reload(waiting);
            Assert.Equal(ResourceState.Unbuilt, waited.State);
            stillWaits = false;
            fixture.Manager.Reload(waiting);
            Assert.Equal(ResourceState.Failed, waited.State);
        }
        finally
        {
            GlobalLogger.Shutdown();
        }
    }

    /// Unreferenced is the column that matters: a product nothing outside the cache holds is
    /// exactly what a purge would release, which is what an eviction policy has to be designed
    /// against rather than guessed at.
    [Fact]
    public void TheLiveProductReportFlagsCacheOnlyHandles()
    {
        using ResourceFixture fixture = new ResourceFixture("scratch_resource_report");
        fixture.Manager.AddFactory(new TestProductFactory());

        Guid id = fixture.Author("steel", 8, 8);

        List<LiveProductRow> rows = [];
        fixture.Manager.ReportLiveProducts(rows);
        Assert.Empty(rows); // nothing bound yet

        Proxy<TestProduct> proxy = fixture.Manager.Bind<TestProduct>(id);
        proxy.Retain();
        try
        {
            Assert.NotNull(proxy.Get);

            fixture.Manager.ReportLiveProducts(rows);
            Assert.Single(rows);
            Assert.Equal(1, rows[0].Live);
            Assert.Equal(0, rows[0].Pending);
            Assert.Equal(0, rows[0].Failed);
            Assert.Equal(0, rows[0].Unreferenced); // something outside the cache holds it
        }
        finally
        {
            proxy.Forget();
        }

        fixture.Manager.ReportLiveProducts(rows);
        Assert.Single(rows);
        Assert.Equal(1, rows[0].Live);
        Assert.Equal(1, rows[0].Unreferenced); // the cache is now the only owner
    }

    /// A handle whose product never built counts as failed rather than live, so the report does
    /// not make a broken reference look resident.
    [Fact]
    public void AFailedHandleIsCountedSeparately()
    {
        using ResourceFixture fixture = new ResourceFixture("scratch_resource_report_failed");
        fixture.Manager.AddFactory(new TestProductFactory());

        _ = fixture.Manager.Bind<TestProduct>(new Guid(9, 9, 9, [9, 9, 9, 9, 9, 9, 9, 9]));

        List<LiveProductRow> rows = [];
        fixture.Manager.ReportLiveProducts(rows);
        Assert.Single(rows);
        Assert.Equal(1, rows[0].Failed);
        Assert.Equal(0, rows[0].Live);
    }

    [Fact]
    public void FactoriesAreCountedAndQueryable()
    {
        using ResourceFixture fixture = new ResourceFixture("scratch_resource_factories");

        Assert.Equal(0, fixture.Manager.FactoryCount);
        Assert.False(fixture.Manager.HasFactory(
            ResourceManager.ProductTypeIdOf<TestProduct>()));

        fixture.Manager.AddFactory(new TestProductFactory());
        Assert.Equal(1, fixture.Manager.FactoryCount);
        Assert.True(fixture.Manager.HasFactory(
            ResourceManager.ProductTypeIdOf<TestProduct>()));
        Assert.False(fixture.Manager.HasFactory(0)); // and nothing else
    }

    /// Counts the log lines that carry one phrase.
    private sealed class CountingLogger : BaseLogger
    {
        private readonly string m_phrase;

        public CountingLogger(string phrase)
            : base(LogLevel.Warning, "Test") => m_phrase = phrase;

        public int Lines { get; private set; }

        protected override void WriteFormatted(LogLevel logLevel, StringBuilder line)
        {
            if (line.ToString().Contains(m_phrase, StringComparison.Ordinal))
            {
                Lines++;
            }
        }
    }
}
