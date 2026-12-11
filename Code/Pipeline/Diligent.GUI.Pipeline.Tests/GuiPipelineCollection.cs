using Xunit;

namespace Diligent.GUI.Pipeline.Tests;

/// The element types register ONCE per process, and the concurrent case measures that first
/// registration: a class validating beside it would have registered them already. The Beef ordered
/// its classes by name for the same reason.
[CollectionDefinition("GuiPipeline", DisableParallelization = true)]
public sealed class GuiPipelineCollection;
