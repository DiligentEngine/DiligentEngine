using System;
using System.Text;
using Diligent.Content;
using Xunit;

namespace Diligent.Pipeline.Cook.Tests;

/// What a plan decides needs cooking, and what a cook leaves behind.
[Collection(CookCollection.Name)]
public sealed class CookPlanTests
{
    [Fact]
    public void AFullCookThenACleanPlan()
    {
        using CookFixture fixture = new CookFixture("scratch_cook_full");
        fixture.WriteSourceFile("a.txt", "12345");
        Guid a = fixture.AddWidget("A", 10, "a.txt");
        Guid b = fixture.AddWidget("B", 20);

        CookDriver driver = fixture.MakeDriver();

        CookPlan plan = new CookPlan();
        driver.Plan(plan);
        Assert.Equal(2, plan.Dirty.Count);
        Assert.Equal(0, plan.UpToDate);

        CookStats stats = new CookStats();
        driver.Execute(plan, stats);
        Assert.Equal(2, stats.Cooked);
        Assert.Equal(0, stats.Failed);

        // The hot reload handoff lists exactly what was rebuilt.
        Assert.Equal(2, stats.CookedProducts.Count);
        Assert.Contains(a, stats.CookedProducts);
        Assert.Contains(b, stats.CookedProducts);

        // A product carries its SOURCE's identity and the builder's product type, and its content
        // is what the bake produced.
        Instance? productA = fixture.CookedDb.GetInstance(a);
        Assert.NotNull(productA);
        Assert.Equal("Diligent.Pipeline.Cook.Tests.CookWidgetProduct", productA.TypeName);
        Assert.Equal(15, fixture.CookedValue(a));
        Assert.Equal(20, fixture.CookedValue(b));

        // And the next plan finds nothing to do.
        CookPlan again = new CookPlan();
        driver.Plan(again);
        Assert.Empty(again.Dirty);
        Assert.Equal(2, again.UpToDate);
    }

    [Fact]
    public void AnEditDirtiesExactlyItsConsumer()
    {
        using CookFixture fixture = new CookFixture("scratch_cook_edit");
        fixture.WriteSourceFile("a.txt", "12345");
        Guid a = fixture.AddWidget("A", 10, "a.txt");
        _ = fixture.AddWidget("B", 20);

        CookDriver driver = fixture.MakeDriver();
        {
            CookPlan plan = new CookPlan();
            driver.Plan(plan);
            driver.Execute(plan, new CookStats());
        }

        Assert.Equal(0, CookFixture.PlanDirty(driver));

        // The FILE changes. A different size, so the stat memo cannot answer for it.
        fixture.WriteSourceFile("a.txt", "1234567");
        {
            CookPlan plan = new CookPlan();
            driver.Plan(plan);
            Assert.Single(plan.Dirty);
            Assert.Equal(a, plan.Dirty[0].Source);
            driver.Execute(plan, new CookStats());
        }

        Assert.Equal(17, fixture.CookedValue(a));

        // The SETTINGS change, which moves the envelope's hash rather than a file's.
        {
            Instance instance = fixture.SourceDb.GetInstance(a)!;
            CookWidgetAsset asset = new CookWidgetAsset
            {
                Quality = 11,
            };
            asset.FileName.Set("a.txt");
            Assert.True(instance.WriteObject(asset).IsOk);
        }

        {
            CookPlan plan = new CookPlan();
            driver.Plan(plan);
            Assert.Single(plan.Dirty);
            driver.Execute(plan, new CookStats());
        }

        Assert.Equal(18, fixture.CookedValue(a));

        // And a BUILDER version bump re-cooks every product of that builder, which is what makes a
        // cook logic change safe to ship. The two switches stay set until the case ENDS, as the
        // Beef's defer kept them: the clean check below has to see the recipe they cooked against.
        try
        {
            CookWidgetBuilder.CurrentVersion = 2;
            {
                CookPlan plan = new CookPlan();
                driver.Plan(plan);
                Assert.Equal(2, plan.Dirty.Count);
                driver.Execute(plan, new CookStats());
            }

            // So does a change of what the builder compiles against (a script cook's surface).
            CookWidgetBuilder.CurrentEnvironment = 0x5EED;
            {
                CookPlan plan = new CookPlan();
                driver.Plan(plan);
                Assert.Equal(2, plan.Dirty.Count);
                driver.Execute(plan, new CookStats());
            }

            {
                CookPlan plan = new CookPlan();
                driver.Plan(plan);
                Assert.Empty(plan.Dirty);
            }
        }
        finally
        {
            CookWidgetBuilder.CurrentVersion = 1;
            CookWidgetBuilder.CurrentEnvironment = 0;
        }
    }

    [Fact]
    public void AReadChainsAndAReferenceDoesNot()
    {
        using CookFixture fixture = new CookFixture("scratch_cook_chain");
        fixture.WriteSourceFile("tex.bin", "xx");
        Guid texture = fixture.AddWidget("Texture", 1, "tex.bin");

        // One asset READS the texture and another only REFERENCES it.
        Guid material = fixture.AddChain("Material", texture);
        Guid scene = fixture.AddChain("Scene", Guid.Empty, texture);

        CookDriver driver = fixture.MakeDriver();

        CookPlan plan = new CookPlan();
        driver.Plan(plan);
        Assert.Equal(3, plan.Dirty.Count);

        // Dependency ORDER: what is read cooks before what reads it.
        int textureIndex = -1;
        int materialIndex = -1;
        for (int i = 0; i < plan.Dirty.Count; i++)
        {
            if (plan.Dirty[i].Source == texture)
            {
                textureIndex = i;
            }

            if (plan.Dirty[i].Source == material)
            {
                materialIndex = i;
            }
        }

        Assert.True((textureIndex >= 0) && (materialIndex >= 0));
        Assert.True(textureIndex < materialIndex);

        driver.Execute(plan, new CookStats());
        Assert.Equal(0, CookFixture.PlanDirty(driver));

        // Editing the texture's file dirties the texture and what READS it, and leaves what only
        // refers to it alone: a reference orders the cook and says nothing about content.
        fixture.WriteSourceFile("tex.bin", "xxxx");
        CookPlan after = new CookPlan();
        driver.Plan(after);
        Assert.Equal(2, after.Dirty.Count);
        foreach (CookItem item in after.Dirty)
        {
            Assert.NotEqual(scene, item.Source);
        }
    }

    /// A source no builder takes is unbuildable, unless its type is staged as it is (scenes and
    /// prefabs), which is counted apart; one with a builder that does not read is unreadable, and
    /// would never cook.
    [Fact]
    public void ASourceWithNoBuilderIsUnbuildableOneThatDoesNotReadIsUnreadable()
    {
        using CookFixture fixture = new CookFixture("scratch_cook_unreadable");
        _ = fixture.AddWidget("good", 1);
        _ = fixture.AddWidget("bad", 1);
        Assert.True(fixture.ContentFs.Save("bad.xasset",
            Encoding.UTF8.GetBytes("this is no widget")).IsOk);
        Instance? loose = fixture.SourceDb.RootGroup.CreateInstance("loose",
            typeof(CookWidgetProduct).FullName!);
        Assert.NotNull(loose);
        Assert.True(loose.WriteObject(new CookWidgetProduct()).IsOk);

        // Two of a type staged as it is: not unbuildable.
        fixture.Builders.RegisterStaged(typeof(CookWidgetProductV2));
        for (int i = 0; i < 2; i++)
        {
            Instance? staged = fixture.SourceDb.RootGroup.CreateInstance($"staged{i}",
                typeof(CookWidgetProductV2).FullName!);
            Assert.NotNull(staged);
            Assert.True(staged.WriteObject(new CookWidgetProductV2()).IsOk);
        }

        CookDriver driver = fixture.MakeDriver();
        CookPlan plan = new CookPlan();
        driver.Plan(plan);
        Assert.Single(plan.Dirty);
        Assert.Equal(1, plan.Unreadable);
        Assert.Equal(1, plan.Unbuildable);
        Assert.Equal(2, plan.Staged);
    }

    private static bool Planned(CookPlan plan, Guid id)
    {
        foreach (CookItem item in plan.Dirty)
        {
            if (item.Source == id)
            {
                return true;
            }
        }

        return false;
    }

    /// A salt of 0 folds nothing: the editor's cook, whose salt answers 0 for the project's own
    /// records, and a tool's, given no salt, compute one recipe, so neither cooks the project
    /// again after the other.
    [Fact]
    public void ASaltOfZeroFoldsNothingSoACookWithASaltAndOneWithoutAgree()
    {
        using CookFixture fixture = new CookFixture("scratch_cook_zero_salt");
        Guid lamp = fixture.AddWidget("lamp", 1);

        CookDriver editor = fixture.MakeDriver();
        editor.SetRecipeSalt(_ => 0);
        CookPlan first = new CookPlan();
        editor.Plan(first);
        Assert.True(Planned(first, lamp));
        editor.Execute(first, new CookStats());

        CookDriver tool = fixture.MakeDriver();
        CookPlan after = new CookPlan();
        tool.Plan(after);
        Assert.Empty(after.Dirty);

        CookDriver editorAgain = fixture.MakeDriver();
        editorAgain.SetRecipeSalt(_ => 0);
        CookPlan again = new CookPlan();
        editorAgain.Plan(again);
        Assert.Empty(again.Dirty);

        // A salt that is not 0 still cooks again.
        CookDriver salted = fixture.MakeDriver();
        salted.SetRecipeSalt(_ => 7);
        CookPlan resalted = new CookPlan();
        salted.Plan(resalted);
        Assert.True(Planned(resalted, lamp));
    }

    /// A plugin's content in the editor's cook: held back until what is planned reaches it, cooked
    /// when shown (a scoped plan asks for it) and kept fresh after, cooked again when its salt (its
    /// plugin's version) changes, and swept when it goes (the plugin turned off).
    [Fact]
    public void AHeldBackRecordCooksWhenReachedOrOnceShownAgainOnANewSaltAndIsSweptWhenGone()
    {
        using CookFixture fixture = new CookFixture("scratch_cook_held_back");
        Guid glass = fixture.AddWidget("heldGlass", 1);
        Guid lonely = fixture.AddWidget("heldLonely", 1);

        // Nothing refers to it; a setting names it.
        Guid named = fixture.AddWidget("heldNamed", 1);

        // The project's own, referring to the plugin's glass.
        Guid lamp = fixture.AddChain("lamp", Guid.Empty, glass);

        CookDriver driver = fixture.MakeDriver();
        driver.SetHeldBack(instance => instance.Name.StartsWith("held", StringComparison.Ordinal));
        ulong salt = 1;
        driver.SetRecipeSalt(instance =>
            instance.Name.StartsWith("held", StringComparison.Ordinal) ? salt : 0);
        driver.SetHeldBackRoots([named]);

        CookPlan first = new CookPlan();
        driver.Plan(first);
        Assert.True(Planned(first, lamp));
        Assert.True(Planned(first, glass), "reached through the lamp's reference");
        Assert.False(Planned(first, lonely));
        Assert.True(Planned(first, named), "a root of the held-back plan");
        Assert.Equal(1, first.HeldBack);
        driver.Execute(first, new CookStats());
        Assert.Equal(1, fixture.CookedValue(glass));
        Assert.Equal(-1, fixture.CookedValue(lonely));

        // Shown: a scoped plan cooks it, and from then on the whole plan keeps it fresh.
        CookPlan shown = new CookPlan();
        driver.PlanFor([lonely], shown);
        Assert.True(Planned(shown, lonely));
        driver.Execute(shown, new CookStats());
        CookPlan settled = new CookPlan();
        driver.Plan(settled);
        Assert.Empty(settled.Dirty);
        Assert.Equal(0, settled.HeldBack);
        Assert.Equal(4, settled.UpToDate);

        // A new plugin version cooks its content again, and nothing of the project's.
        salt = 2;
        CookPlan updated = new CookPlan();
        driver.Plan(updated);
        Assert.True(Planned(updated, glass));
        Assert.True(Planned(updated, lonely));
        Assert.False(Planned(updated, lamp));
        driver.Execute(updated, new CookStats());

        // The plugin turned off: its records leave the sources, and their products are swept.
        Assert.True(fixture.SourceDb.DeleteInstance(glass).IsOk);
        Assert.True(fixture.SourceDb.DeleteInstance(lonely).IsOk);
        Assert.True(fixture.SourceDb.DeleteInstance(named).IsOk);
        CookPlan off = new CookPlan();
        driver.Plan(off);
        Assert.Equal(3, off.Orphans.Count);
    }
}
