using System;
using Diligent.Content;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Diligent.Pipeline.Core;
using Diligent.VFS;
using Xunit;
using static Diligent.Core.IO.FileSystem;

namespace Diligent.Pipeline.Cook.Tests;

/// The variant axis: one source, two targets, and only what actually differs cooking twice.
[Collection(CookCollection.Name)]
public sealed class CookVariantTests
{
    [Fact]
    public void AVariantProductCooksPerTargetAndAnInvariantOneIsCarried()
    {
        using CookFixture fixture = new CookFixture("scratch_cook_variant");
        fixture.WriteSourceFile("a.txt", "12345");
        Guid invariantWithFile = fixture.AddWidget("Inv1", 10, "a.txt");
        Guid invariantPlain = fixture.AddWidget("Inv2", 20);
        Guid variant = fixture.AddVariant("Var");

        // The HOST cook, which is the always warm desktop database.
        CookDriver host = fixture.MakeDriver();
        {
            CookPlan plan = new CookPlan();
            host.Plan(plan);
            Assert.Equal(3, plan.Dirty.Count);

            CookStats stats = new CookStats();
            host.Execute(plan, stats);
            Assert.Equal(3, stats.Cooked);
            Assert.Equal(0, stats.CopiedForward);
        }

        Assert.Equal(100, fixture.CookedValue(variant));

        // The TARGET cook into a database of its own.
        TargetOutput output = new TargetOutput(fixture);
        CookDriver target = new CookDriver(fixture.SourceDb, output.Database, fixture.Builders,
            fixture.SourcesFs, output.CacheFs)
        {
            Target = new CookTarget("web-astc", false, true, false),
        };
        target.SetCopyForwardSource(fixture.CookedDb, host.Db);

        CookPlan targetPlan = new CookPlan();
        target.Plan(targetPlan);
        Assert.Equal(3, targetPlan.Dirty.Count);

        CookStats targetStats = new CookStats();
        target.Execute(targetPlan, targetStats);

        // THE property this whole axis exists for: exactly the variant product cooked, and the two
        // invariant ones were carried over rather than rebuilt.
        Assert.Equal(1, targetStats.Cooked);
        Assert.Equal(2, targetStats.CopiedForward);
        Assert.Equal(0, targetStats.Failed);

        Assert.Equal(999, CookFixture.ValueIn(output.Database, variant));
        Assert.Equal(fixture.CookedValue(invariantWithFile),
            CookFixture.ValueIn(output.Database, invariantWithFile));
        Assert.Equal(fixture.CookedValue(invariantPlain),
            CookFixture.ValueIn(output.Database, invariantPlain));

        // And a SIDECAR comes across with a carried product, not just its envelope.
        IStream? sidecar = output.Database.GetInstance(variant)!.ReadData("data");
        Assert.NotNull(sidecar);
        try
        {
            Assert.Equal(1, sidecar.Size());
        }
        finally
        {
            (sidecar as IDisposable)?.Dispose();
        }

        // A second target cook does nothing at all: neither cooking nor copying again.
        CookPlan after = new CookPlan();
        target.Plan(after);
        Assert.Empty(after.Dirty);
    }

    [Fact]
    public void AnInvariantProductThatReadsVariantContentCooksPerTarget()
    {
        // The salt has to propagate THROUGH a read: an invariant builder whose product reads a
        // variant one's content is variant in effect, so its recipe differs per target, the copy
        // forward declines, and it cooks again. Otherwise the target database would inherit bytes
        // derived from the host's profile.
        using CookFixture fixture = new CookFixture("scratch_cook_readchain");
        Guid variant = fixture.AddVariant("Var");
        _ = fixture.AddChain("Reader", variant);
        Guid plain = fixture.AddWidget("Plain", 7);

        CookDriver host = fixture.MakeDriver();
        {
            CookPlan plan = new CookPlan();
            host.Plan(plan);
            CookStats stats = new CookStats();
            host.Execute(plan, stats);
            Assert.Equal(0, stats.Failed);
            Assert.Equal(3, stats.Cooked);
        }

        TargetOutput output = new TargetOutput(fixture);
        CookDriver target = new CookDriver(fixture.SourceDb, output.Database, fixture.Builders,
            fixture.SourcesFs, output.CacheFs)
        {
            Target = new CookTarget("web-astc", false, true, false),
        };
        target.SetCopyForwardSource(fixture.CookedDb, host.Db);

        CookPlan plan2 = new CookPlan();
        target.Plan(plan2);
        CookStats stats2 = new CookStats();
        target.Execute(plan2, stats2);

        // The variant and its reader both cook; only the one with no variant input is carried.
        Assert.Equal(2, stats2.Cooked);
        Assert.Equal(1, stats2.CopiedForward);
        Assert.Equal(0, stats2.Failed);
        Assert.Equal(fixture.CookedValue(plain), CookFixture.ValueIn(output.Database, plain));
    }

    /// A second cooked database and cache beside the fixture's, standing in for a per target
    /// output.
    private sealed class TargetOutput
    {
        public TargetOutput(CookFixture fixture)
        {
            string cookedRoot = fixture.SubPath("Cooked-astc");
            string cacheRoot = fixture.SubPath("Cache-astc");
            _ = CreateDirectory(cookedRoot);
            _ = CreateDirectory(cacheRoot);

            CookedFs = new NativeFileSystem(cookedRoot);
            CacheFs = new NativeFileSystem(cacheRoot);
            Factory = (stream, mode) => new BinarySerializerContext(stream, mode);
            Database = new ContentDatabase(CookedFs, Factory, "rasset");
        }

        public NativeFileSystem CookedFs { get; }

        public NativeFileSystem CacheFs { get; }

        public SerializerFactory Factory { get; }

        public ContentDatabase Database { get; }
    }
}
