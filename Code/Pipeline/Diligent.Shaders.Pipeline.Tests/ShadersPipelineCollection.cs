using Xunit;

namespace Diligent.Shaders.Pipeline.Tests;

/// The cook cases install a logger to read what the cook reported, and the global logger is PROCESS
/// WIDE: two classes installing one at once would read each other's lines. The Beef's runner took
/// one case at a time.
[CollectionDefinition("ShadersPipeline", DisableParallelization = true)]
public sealed class ShadersPipelineCollection;
