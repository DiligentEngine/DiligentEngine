using Xunit;

namespace Diligent.Engine.GUI.Tests;

/// The cases that stand up a whole engine context, in one collection so they do not run beside
/// each other.
///
/// The GUI installs PROCESS WIDE state as it starts: the element registries by tag, the HarfBuzz
/// shaper and the bidi algorithm. The Beef's suite ran serially, and two contexts starting at once
/// race over that state.
[CollectionDefinition("EngineGui", DisableParallelization = true)]
public sealed class EngineGuiCollection;
