using Xunit;

namespace Diligent.Pipeline.Importer.Tests;

/// The collection the cases that use SourcedAsset join, which must not run beside each other.
///
/// Its read counter is a STATIC, and what one case counts is what the whole process read: with
/// xunit running test classes in parallel, a case asserting "no asset was read" saw another class's
/// reads and failed. The Beef's runner took one case at a time, so the counter needed no help.
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class ImporterAssetCollection
{
    public const string Name = "the importer's shared asset type";
}
