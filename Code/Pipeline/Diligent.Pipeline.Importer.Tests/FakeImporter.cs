using System.Collections.Generic;
using Diligent.Content;
using Diligent.Core;

namespace Diligent.Pipeline.Importer.Tests;

/// An importer that claims one made up extension and refuses to run.
///
/// The routing cases measure the REGISTRY, so an importer that actually imported something would
/// only add a filesystem to the test.
public sealed class FakeImporter : IFileImporter
{
    public FakeImporter(string label) => Label = label;

    public string Label { get; }

    public bool Accepts(string extension) => extension == "fak";

    public Result<Instance> Import(string sourcePath, ImportContext context, Group group,
        ImportOptions? options, object? prepared, List<DeferredImportWrite>? deferredWrites) =>
        Result<Instance>.Fail(ErrorCode.NotSupported);
}
