using Xunit;

namespace Diligent.ModelImporter.Tests;

/// The serializable registries an import fans out through are PROCESS WIDE, and every fixture here
/// registers into them while another case may be writing an envelope, so these cases do not overlap.
[CollectionDefinition("ModelImporter", DisableParallelization = true)]
public sealed class ModelImporterCollection;
