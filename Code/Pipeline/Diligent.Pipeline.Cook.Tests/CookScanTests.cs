using System;
using Diligent.Content;
using Xunit;

namespace Diligent.Pipeline.Cook.Tests;

/// A plan reads only the assets that changed: a record keeps an asset's scan with its envelope, and
/// a builder whose scan reads only the asset has it taken again while the envelope holds.
[Collection(CookCollection.Name)]
public sealed class CookScanTests
{
    /// Every recook read and scanned every asset, so one import in a project of thousands of assets
    /// waited tens of seconds for the cook.
    [Fact]
    public void AScanItsBuilderKeepsIsTakenAgainWhileTheAssetsEnvelopeIsUnchanged()
    {
        using CookFixture fixture = new CookFixture("scratch_cook_kept_scan");
        ChainBuilder.ReadsOnlyTheAsset = true;
        Guid w = fixture.AddWidget("W", 1);
        Guid c = fixture.AddChain("C", w);
        CookFixture.NextSecond();
        {
            CookDriver first = fixture.MakeDriver();
            CookPlan plan = new CookPlan();
            first.Plan(plan);
            Assert.Equal(2, plan.Dirty.Count);
            first.Execute(plan, new CookStats());

            ChainBuilder.Scans = 0;
            Assert.Equal(0, CookFixture.PlanDirty(first));
            Assert.Equal(0, ChainBuilder.Scans);
        }

        // A new session takes it from the cook db.
        fixture.Reopen();
        CookDriver driver = fixture.MakeDriver();
        Assert.Equal(0, CookFixture.PlanDirty(driver));
        Assert.Equal(0, ChainBuilder.Scans);

        // What it reads changing still recooks it: the read's recipe is chained as before.
        Instance? widget = fixture.SourceDb.GetInstance(w);
        Assert.NotNull(widget);
        Assert.True(widget.WriteObject(new CookWidgetAsset { Quality = 2 }).IsOk);
        {
            CookPlan reread = new CookPlan();
            driver.Plan(reread);
            Assert.Equal(2, reread.Dirty.Count);
            Assert.Equal(0, ChainBuilder.Scans);
            driver.Execute(reread, new CookStats());
        }

        // Its own envelope changing reads and scans it again.
        Instance? chain = fixture.SourceDb.GetInstance(c);
        Assert.NotNull(chain);
        ChainAsset moved = new ChainAsset
        {
            ReadDep = w,
            RefDep = w,
        };
        Assert.True(chain.WriteObject(moved).IsOk);
        CookPlan rescanned = new CookPlan();
        driver.Plan(rescanned);
        Assert.Equal(1, ChainBuilder.Scans);
        Assert.Single(rescanned.Dirty);
        Assert.Equal(c, rescanned.Dirty[0].Source);
        Assert.Single(rescanned.Dirty[0].Deps.References);
        Assert.NotNull(rescanned.Dirty[0].AssetObject);
    }

    /// A builder that does not say its scan reads only the asset is scanned every plan, and one
    /// whose answer changes is taken at its word on the next plan: a clean plan keeps the scan it
    /// made, and nothing kept is taken once the builder stops saying so.
    [Fact]
    public void ABuilderThatDoesNotKeepItsScanScansEveryPlan()
    {
        using CookFixture fixture = new CookFixture("scratch_cook_rescan");
        Guid w = fixture.AddWidget("W", 1);
        _ = fixture.AddChain("C", w);
        CookFixture.NextSecond();
        CookDriver driver = fixture.MakeDriver();
        CookPlan plan = new CookPlan();
        driver.Plan(plan);
        driver.Execute(plan, new CookStats());
        ChainBuilder.Scans = 0;
        Assert.Equal(0, CookFixture.PlanDirty(driver));
        Assert.Equal(1, ChainBuilder.Scans);

        // Now it says so: the clean plan scans once more and keeps that scan, the next takes it.
        ChainBuilder.ReadsOnlyTheAsset = true;
        Assert.Equal(0, CookFixture.PlanDirty(driver));
        Assert.Equal(2, ChainBuilder.Scans);
        Assert.Equal(0, CookFixture.PlanDirty(driver));
        Assert.Equal(2, ChainBuilder.Scans);

        // And no longer: what was kept is not taken.
        ChainBuilder.ReadsOnlyTheAsset = false;
        Assert.Equal(0, CookFixture.PlanDirty(driver));
        Assert.Equal(3, ChainBuilder.Scans);
    }

    /// A declared stream's sidecar is kept by its size and last write as the envelope is: an
    /// unchanged one is not hashed again, and a rewrite of it recooks the asset while its scan is
    /// still taken from the record.
    [Fact]
    public void ADeclaredStreamIsKeptByItsSidecarAndARewriteRecooks()
    {
        using CookFixture fixture = new CookFixture("scratch_cook_kept_stream");
        ChainBuilder.ReadsOnlyTheAsset = true;
        Instance? instance = fixture.SourceDb.RootGroup.CreateInstance("S",
            "Diligent.Pipeline.Cook.Tests.ChainAsset");
        Assert.NotNull(instance);
        Assert.True(instance.WriteObject(new ChainAsset { Streamed = true }).IsOk);
        Assert.True(instance.WriteData("payload", new byte[] { 1, 2, 3 }).IsOk);
        CookFixture.NextSecond();
        CookDriver driver = fixture.MakeDriver();
        CookPlan plan = new CookPlan();
        driver.Plan(plan);
        Assert.Single(plan.Dirty);
        driver.Execute(plan, new CookStats());
        Assert.Single(driver.Db.Find(instance.Id)!.Scan.StreamMemos);
        ChainBuilder.Scans = 0;
        Assert.Equal(0, CookFixture.PlanDirty(driver));

        // The same size, a later write.
        Assert.True(instance.WriteData("payload", new byte[] { 4, 5, 6 }).IsOk);
        Assert.Equal(1, CookFixture.PlanDirty(driver));
        Assert.Equal(0, ChainBuilder.Scans);
    }
}
