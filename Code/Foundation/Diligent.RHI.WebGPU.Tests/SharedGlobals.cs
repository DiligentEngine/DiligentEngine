using Xunit;

namespace Diligent.RHI.WebGPU.Tests;

/// The collection for suites that touch PROCESS WIDE state.
///
/// xunit runs test classes in parallel. Swapping the global logger is not a per class thing:
/// another suite's records would land in the ring under test, and its own log line would go to
/// a logger the test then detaches. Beef's runner was single threaded and needed none of this.
[CollectionDefinition(Name)]
public sealed class SharedGlobals
{
    public const string Name = "the process wide WebGPU state";
}
