using System.Collections.Generic;
using Diligent.Content;
using Diligent.Core;
using Xunit;

namespace Diligent.Pipeline.Importer.Tests;

/// The type a file is listed by (its icon in the import window): its one asset's, unless the
/// importer names another.
public sealed class ListedTypeTests
{
    [Fact]
    public void AFileIsListedByTheOneAssetItsImporterMakes()
    {
        IFileImporter single = new SingleAssetImporter();
        Assert.Equal("Test.OneAsset", single.ListedTypeName("a.one"));
        IFileImporter none = new FakeImporter("Fake");
        Assert.Equal(string.Empty, none.ListedTypeName("a.fak"));
    }

    /// Makes one asset of a made up type, and refuses to run.
    private sealed class SingleAssetImporter : IFileImporter
    {
        public string Label => "Single";

        public bool Accepts(string extension) => extension == "one";

        public string AssetTypeName(string sourcePath) => "Test.OneAsset";

        public Result<Instance> Import(string sourcePath, ImportContext context, Group group,
            ImportOptions? options, object? prepared,
            List<DeferredImportWrite>? deferredWrites) =>
            Result<Instance>.Fail(ErrorCode.NotSupported);
    }
}
