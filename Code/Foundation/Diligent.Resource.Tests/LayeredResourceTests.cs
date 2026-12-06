using System;
using System.Globalization;
using Diligent.Content;
using Xunit;

namespace Diligent.Resource.Tests;

/// A manager reading through a layered database: a cooked database first, the sources beneath it,
/// and the sources answering only for the stored types a registered factory declares authored
/// records.
[Collection("Resource")]
public class LayeredResourceTests
{
    private const string AuthoredType = "Diligent.Resource.Tests.AuthoredRecord";
    private const string SourceType = "Diligent.Resource.Tests.TestSource";

    [Fact]
    public void OnlyAFactoryDeclaringItsRecordAuthoredReadsTheSources()
    {
        using ResourceFixture cooked = new ResourceFixture("scratch_layered_resource_cooked");
        using ResourceFixture sources = new ResourceFixture("scratch_layered_resource_sources");

        LayeredContentDatabase view =
            new LayeredContentDatabase(cooked.Database, sources.Database);

        using ResourceManager manager = new ResourceManager(view);
        view.SetFallthrough(manager.ReadsAuthoredRecord);

        manager.AddFactory(new AuthoredRecordFactory());
        manager.AddFactory(new TestProductFactory());

        Assert.True(manager.ReadsAuthoredRecord(AuthoredType));
        Assert.False(manager.ReadsAuthoredRecord(SourceType)); // the default declares nothing
        Assert.False(manager.ReadsAuthoredRecord("Nothing.Reads.This"));

        // An authored record only the sources hold binds.
        Guid record = StoreAuthored(sources.Database, Guid.NewGuid(), 5);
        Proxy<AuthoredProduct> bound = manager.Bind<AuthoredProduct>(record);
        Assert.Equal(ResourceState.Ready, bound.State);
        Assert.Equal(5, bound.Get!.Value);

        // A source envelope of a type the cook builds does not: its factory expects the cooked
        // form.
        Guid source = sources.Author("steel", 2, 3);
        Proxy<TestProduct> refused = manager.Bind<TestProduct>(source);
        Assert.Equal(ResourceState.Failed, refused.State);
        Assert.Null(refused.Get);

        // Cooked, it binds from the cooked database.
        Guid cookedSource = cooked.Author("iron", 4, 4);
        Assert.Equal(16, manager.Bind<TestProduct>(cookedSource).Get!.Area);
    }

    [Fact]
    public void TheCookedRecordWinsAndTheAnswerFollowsTheFactories()
    {
        using ResourceFixture cooked =
            new ResourceFixture("scratch_layered_resource_wins_cooked");
        using ResourceFixture sources =
            new ResourceFixture("scratch_layered_resource_wins_sources");

        LayeredContentDatabase view =
            new LayeredContentDatabase(cooked.Database, sources.Database);

        using ResourceManager manager = new ResourceManager(view);
        view.SetFallthrough(manager.ReadsAuthoredRecord);

        AuthoredRecordFactory authored = new AuthoredRecordFactory();
        manager.AddFactory(authored);

        Guid id = Guid.NewGuid();
        _ = StoreAuthored(cooked.Database, id, 1);
        _ = StoreAuthored(sources.Database, id, 2);

        // The cooked database answers first.
        Assert.Equal(1, manager.Bind<AuthoredProduct>(id).Get!.Value);

        // The predicate asks the manager at each lookup: with the factory gone, nothing falls
        // through.
        Guid below = StoreAuthored(sources.Database, Guid.NewGuid(), 3);
        manager.RemoveFactory(authored);
        Assert.Null(view.GetInstance(below));

        manager.AddFactory(authored);
        Assert.NotNull(view.GetInstance(below));
        Assert.Equal(ResourceManager.ProductTypeIdOf<AuthoredProduct>(),
            manager.ProductTypeIdFor(below));
    }

    private static Guid StoreAuthored(ContentDatabase database, Guid id, int value)
    {
        Instance instance = database.RootGroup.CreateInstanceWithId(id,
            string.Create(CultureInfo.InvariantCulture, $"record{value}"), AuthoredType)!;

        AuthoredRecord record = new AuthoredRecord { Value = value };
        Assert.True(instance.WriteObject(record).IsOk);
        return instance.Id;
    }
}
