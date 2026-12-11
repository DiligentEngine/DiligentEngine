using System;
using System.Collections.Generic;
using Diligent.Content;
using Diligent.Core;
using Diligent.Pipeline.Cook;
using Xunit;

namespace Diligent.ModelImporter.Tests;

/// An imported model through the incremental cook, which is the real pipeline path.
[Collection("ModelImporter")]
public sealed class ModelCookDriverTests
{
    /// Every asset the fan out wrote cooks, and each product lands under its SOURCE's identity,
    /// which is what lets the manifest's recorded ids bind the cooked products.
    [Fact]
    public void TheWholeFanOutCooksAndProductsKeepTheSourceIdentities()
    {
        using ImportFixture fixture = new ImportFixture("scratch_model_cook_driver");
        Instance manifestInstance = ImportCharacter(fixture);
        Group group = manifestInstance.OwningGroup;

        CookEverything(fixture, group.Instances.Count);

        foreach (Instance instance in group.Instances)
        {
            Assert.True(fixture.CookedDb.GetInstance(instance.Id) != null, instance.Name);
        }

        ModelManifestAsset? manifest = ImportFixture.ReadManifest(manifestInstance);
        Assert.NotNull(manifest);

        // The mesh the manifest names is readable as a cooked product.
        Assert.NotNull(fixture.CookedDb.ReadObject(manifest.Manifest.MeshGuid[1]));
    }

    /// Delete the model's group, drop the file again, cook again.
    ///
    /// The regression this pins: the second cook adopted a SAME NAMED product left behind by the
    /// first generation, which broke the rule that a product carries its source's identity, and the
    /// editor then read one product's bytes as another's type.
    [Fact]
    public void DeletingTheGroupAndReImportingKeepsTheIdentitiesClean()
    {
        using ImportFixture fixture = new ImportFixture("scratch_model_recook");
        Instance first = ImportCharacter(fixture);
        CookEverything(fixture, first.OwningGroup.Instances.Count);

        Assert.True(fixture.Db.DeleteGroup(first.OwningGroup).IsOk);

        Instance second = ImportCharacter(fixture);
        Group group = second.OwningGroup;
        CookEverything(fixture, group.Instances.Count);

        // EVERY cooked product answers to a source that still exists, and every source has one: a
        // product adopted from the previous generation would show up as either a product with no
        // source or a source whose product carries the wrong identity.
        List<Guid> sources = [];
        foreach (Instance instance in group.Instances)
        {
            sources.Add(instance.Id);
            Assert.True(fixture.CookedDb.GetInstance(instance.Id) != null, instance.Name);
        }

        List<Instance> products = [];
        CollectInstances(fixture.CookedDb.RootGroup, products);
        foreach (Instance product in products)
        {
            Assert.True(sources.Contains(product.Id), product.Name);
        }
    }

    /// The cook mirrors the source group tree, so the products are not all in one place.
    private static void CollectInstances(Group group, List<Instance> outInstances)
    {
        foreach (Instance instance in group.Instances)
        {
            outInstances.Add(instance);
        }

        foreach (Group child in group.Groups)
        {
            CollectInstances(child, outInstances);
        }
    }

    private static Instance ImportCharacter(ImportFixture fixture)
    {
        string dropped = fixture.WriteDroppedFile("character.glb", "x");

        LoadedModel prepared = new LoadedModel();
        ModelFixture.Character(prepared.Model);

        ModelFileImporter importer = new ModelFileImporter();
        Result<Instance> imported = importer.Import(dropped, fixture.Context, fixture.RootGroup,
            null, prepared, null);
        Assert.True(imported.IsOk);
        return imported.Value;
    }

    private static void CookEverything(ImportFixture fixture, int expectAtLeast)
    {
        CookDriver driver = new CookDriver(fixture.Db, fixture.CookedDb, fixture.Builders,
            fixture.SourcesFs, fixture.CacheFs);

        CookPlan plan = new CookPlan();
        driver.Plan(plan);
        Assert.True(plan.Dirty.Count >= expectAtLeast, $"planned {plan.Dirty.Count}");

        CookStats stats = new CookStats();
        driver.Execute(plan, stats);
        Assert.True(stats.Failed == 0, $"{stats.Failed} failed");
        Assert.Equal(plan.Dirty.Count, stats.Cooked);

        // Incremental: a second plan over the same sources finds nothing left to do.
        CookPlan again = new CookPlan();
        driver.Plan(again);
        Assert.Empty(again.Dirty);
    }
}
