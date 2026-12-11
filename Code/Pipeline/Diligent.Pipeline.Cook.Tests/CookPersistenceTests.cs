using System;
using Diligent.Core;
using Xunit;
using Path = Diligent.Core.IO.Path;

namespace Diligent.Pipeline.Cook.Tests;

/// What survives a session, what a failure leaves behind, and what a corrupt cache does.
[Collection(CookCollection.Name)]
public sealed class CookPersistenceTests
{
    /// A builder that says what it needs is not here (a script whose language's plugin is not
    /// loaded): the item is skipped, not failed, and is not cooked again while its recipe holds;
    /// what the builder waits for is in its recipe (its version here), so it cooks once that
    /// arrives.
    [Fact]
    public void AnItemWhoseBuilderIsUnavailableIsSkippedAndCooksOnceItIsAvailable()
    {
        using CookFixture fixture = new CookFixture("scratch_cook_skipped");
        Guid a = fixture.AddWidget("A", 5);
        CookDriver driver = fixture.MakeDriver();

        CookWidgetBuilder.Unavailable = true;
        try
        {
            CookPlan plan = new CookPlan();
            driver.Plan(plan);
            CookStats stats = new CookStats();

            // The progress hook says the item was skipped, so a console line says skipped, not
            // FAILED.
            CookItemOutcome said = CookItemOutcome.Built;
            CookProgress progress = new CookProgress
            {
                OnItem = (done, total, path, outcome) => said = outcome,
            };
            driver.Execute(plan, stats, progress);
            Assert.Equal(CookItemOutcome.Skipped, said);
            Assert.Equal(1, stats.Skipped);
            Assert.Equal(0, stats.Failed);
            Assert.Equal(0, stats.Cooked);
            Assert.Empty(stats.CookedProducts);
        }
        finally
        {
            CookWidgetBuilder.Unavailable = false;
        }

        CookRecord? record = driver.Db.Find(a);
        Assert.NotNull(record);
        Assert.True(record.Skipped);
        Assert.False(record.Failed);
        Assert.Equal(0, CookFixture.PlanDirty(driver));

        // Nor once its empty product is gone (a cleared Cooked folder): a skip makes none to keep.
        Assert.True(fixture.CookedDb.DeleteInstance(a).IsOk);
        Assert.Equal(0, CookFixture.PlanDirty(driver));

        // The plugin arrives, which changes the builder's version. It stays changed until the case
        // ENDS, as the Beef's defer kept it: the clean check below has to see the recipe the cook
        // ran against.
        int version = CookWidgetBuilder.CurrentVersion;
        CookWidgetBuilder.CurrentVersion = version + 1;
        try
        {
            {
                CookPlan plan = new CookPlan();
                driver.Plan(plan);
                CookStats stats = new CookStats();
                driver.Execute(plan, stats);
                Assert.Equal(1, stats.Cooked);
            }

            Assert.False(driver.Db.Find(a)!.Skipped);
            Assert.Equal(0, CookFixture.PlanDirty(driver));
            Assert.Equal(5, fixture.CookedValue(a));
        }
        finally
        {
            CookWidgetBuilder.CurrentVersion = version;
        }
    }

    [Fact]
    public void AFailureStaysDirtyAndAnOrphanIsSwept()
    {
        using CookFixture fixture = new CookFixture("scratch_cook_failure");
        Guid a = fixture.AddWidget("A", 5);

        CookDriver driver = fixture.MakeDriver();

        CookWidgetBuilder.ShouldFail = true;
        try
        {
            CookPlan plan = new CookPlan();
            driver.Plan(plan);
            CookStats stats = new CookStats();
            driver.Execute(plan, stats);
            Assert.Equal(1, stats.Failed);
        }
        finally
        {
            CookWidgetBuilder.ShouldFail = false;
        }

        // A FAILED record never reads clean, so the next plan still wants it.
        Assert.Equal(1, CookFixture.PlanDirty(driver));

        {
            CookPlan plan = new CookPlan();
            driver.Plan(plan);
            driver.Execute(plan, new CookStats());
        }

        Assert.Equal(0, CookFixture.PlanDirty(driver));
        Assert.Equal(5, fixture.CookedValue(a));

        // An ORPHAN: the source is deleted, so the plan sweeps its product and its record.
        Assert.True(fixture.SourceDb.DeleteInstance(a).IsOk);
        {
            CookPlan plan = new CookPlan();
            driver.Plan(plan);
            Assert.Single(plan.Orphans);
            Assert.Equal(a, plan.Orphans[0]);

            CookStats stats = new CookStats();
            driver.Execute(plan, stats);
            Assert.Equal(1, stats.OrphansSwept);
        }

        Assert.Null(fixture.CookedDb.GetInstance(a));

        CookPlan after = new CookPlan();
        driver.Plan(after);
        Assert.Empty(after.Orphans);
    }

    [Fact]
    public void TheDatabasePersistsAndCorruptionRePlansEverything()
    {
        using CookFixture fixture = new CookFixture("scratch_cook_persist");
        fixture.WriteSourceFile("a.txt", "123");
        _ = fixture.AddWidget("A", 1, "a.txt");
        _ = fixture.AddWidget("B", 2);

        {
            CookDriver driver = fixture.MakeDriver();
            CookPlan plan = new CookPlan();
            driver.Plan(plan);
            driver.Execute(plan, new CookStats());
        }

        // A FRESH session, meaning a new driver over re-opened databases, finds it all clean.
        fixture.Reopen();
        {
            CookDriver driver = fixture.MakeDriver();
            CookPlan plan = new CookPlan();
            driver.Plan(plan);
            Assert.Empty(plan.Dirty);
            Assert.Equal(2, plan.UpToDate);
        }

        // A CORRUPT cache re-cooks everything rather than crashing or, worse, trusting half of it:
        // a cook that ran too much is slow, and one that ran too little is wrong.
        Assert.True(fixture.CacheFs.Save(CookDb.DefaultName,
            new byte[] { 1, 2, 3, 4, 5, 6, 7 }).IsOk);
        {
            CookDriver driver = fixture.MakeDriver();
            CookPlan plan = new CookPlan();
            driver.Plan(plan);
            Assert.Equal(2, plan.Dirty.Count);

            CookStats stats = new CookStats();
            driver.Execute(plan, stats);
            Assert.Equal(2, stats.Cooked);
        }
    }

    /// The regression a user found as a crash: the first large PARALLEL cook created product
    /// instances on worker threads at the same time, racing the database's group tree and its
    /// identity index. Products are pre-created serially now, and a worker only reads.
    [Fact]
    public void AWideLevelCooksInParallel()
    {
        using CookFixture fixture = new CookFixture("scratch_cook_parallel");
        const int assets = 48;

        Guid[] ids = new Guid[assets];
        for (int i = 0; i < assets; i++)
        {
            string name = $"W{(char)('a' + (i % 26))}{(char)('a' + ((i / 26) % 26))}";
            ids[i] = fixture.AddWidget(name, i);
        }

        using JobSystem jobs = new JobSystem();
        CookDriver driver = fixture.MakeDriver(jobs);

        CookPlan plan = new CookPlan();
        driver.Plan(plan);
        Assert.Equal(assets, plan.Dirty.Count);

        CookStats stats = new CookStats();
        driver.Execute(plan, stats);
        Assert.Equal(assets, stats.Cooked);
        Assert.Equal(0, stats.Failed);

        for (int i = 0; i < assets; i++)
        {
            Assert.Equal(i, fixture.CookedValue(ids[i]));
        }

        CookPlan after = new CookPlan();
        driver.Plan(after);
        Assert.Empty(after.Dirty);
    }

    /// The memo trusted a file with the same size and time, so a rewrite of the same size inside the
    /// second the hash was taken kept the old product on a file system whose times are whole
    /// seconds. And the recipe had the builder's version and not the data version of what it writes,
    /// so a product format change nobody mirrored into the builder's number kept old products.
    [Fact]
    public void ASameSizeRewriteInTheSecondOfTheLastCookRecooksAndAProductDataVersionRecooks()
    {
        using CookFixture fixture = new CookFixture("scratch_cook_racy");

        // One whole second a minute ahead, set on both writes: a pinned time is what makes the
        // rewrite look like the file the memo saw. The Beef pinned it with utimes and left WINDOWS
        // alone, where it had no such call; .NET sets a write time on every platform, so the case
        // now measures the memo's second rule everywhere rather than only on Unix.
        DateTime pinned = DateTime.UtcNow.AddMinutes(1);
        pinned = new DateTime(pinned.Year, pinned.Month, pinned.Day, pinned.Hour, pinned.Minute,
            pinned.Second, DateTimeKind.Utc);
        fixture.WriteSourceFile("a.txt", "12345");
        PinWriteTime(fixture, "a.txt", pinned);
        Guid a = fixture.AddWidget("A", 10, "a.txt");
        CookDriver driver = fixture.MakeDriver();
        {
            CookPlan plan = new CookPlan();
            driver.Plan(plan);
            driver.Execute(plan, new CookStats());
        }

        // The same size, at the same time.
        fixture.WriteSourceFile("a.txt", "54321");
        PinWriteTime(fixture, "a.txt", pinned);
        {
            CookPlan plan = new CookPlan();
            driver.Plan(plan);
            Assert.Single(plan.Dirty);
            Assert.Equal(a, plan.Dirty[0].Source);
            driver.Execute(plan, new CookStats());
        }

        {
            CookPlan settled = new CookPlan();
            driver.Plan(settled);

            // Whatever the last plan left.
            driver.Execute(settled, new CookStats());
        }

        CookWidgetBuilder.CurrentProductType = typeof(CookWidgetProductV2);
        try
        {
            CookPlan plan = new CookPlan();
            driver.Plan(plan);
            Assert.Single(plan.Dirty);
        }
        finally
        {
            CookWidgetBuilder.CurrentProductType = typeof(CookWidgetProduct);
        }
    }

    /// Sets a source file's write time, so a rewrite can be made to look untouched.
    private static void PinWriteTime(CookFixture fixture, string name, DateTime utc) =>
        System.IO.File.SetLastWriteTimeUtc(Path.Join(fixture.SubPath("Sources"), name), utc);
}
