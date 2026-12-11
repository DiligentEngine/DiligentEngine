using System.Collections.Generic;
using Xunit;

namespace Diligent.Pipeline.Importer.Tests;

/// Extension routing: which importer answers, and what a chooser is offered when more than one
/// does.
public sealed class ImporterRegistryTests
{
    [Fact]
    public void TheFirstMatchWins()
    {
        ImporterRegistry registry = new ImporterRegistry();
        Assert.Null(registry.FindFor("fak"));

        _ = registry.Register(new FakeImporter("Fake"));
        Assert.Equal(1, registry.Count);

        IFileImporter? importer = registry.FindFor("fak");
        Assert.NotNull(importer);
        Assert.Equal("Fake", importer.Label);
        Assert.Null(registry.FindFor("png"));
    }

    [Fact]
    public void EveryMatchComesBackInRegistrationOrder()
    {
        ImporterRegistry registry = new ImporterRegistry();
        List<IFileImporter> matches = [];
        registry.FindAllFor("fak", matches);
        Assert.Empty(matches);

        _ = registry.Register(new FakeImporter("Fake"));
        _ = registry.Register(new FakeImporter("Fake2"));

        registry.FindAllFor("fak", matches);
        Assert.Equal(2, matches.Count);
        Assert.Equal("Fake", matches[0].Label);
        Assert.Equal("Fake2", matches[1].Label);

        matches.Clear();
        registry.FindAllFor("png", matches);
        Assert.Empty(matches);
    }
}
