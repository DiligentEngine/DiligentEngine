using Xunit;

namespace Diligent.Engine.Composition.Tests;

/// Every case here, in one collection so they do not run beside each other.
///
/// THE COMPOSITION IS STATIC: one list of domains for the process, the global serializable registry
/// behind its type registration, and the global scene and run contributions a plugin adds to. A
/// case that adds a plugin domain and counts the list cannot run beside one that counts it too.
/// The Beef's suite ran serially.
[CollectionDefinition("EngineComposition", DisableParallelization = true)]
public sealed class EngineCompositionCollection;
