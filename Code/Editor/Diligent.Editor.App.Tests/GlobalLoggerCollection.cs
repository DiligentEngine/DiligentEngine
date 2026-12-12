using Xunit;

namespace Diligent.Editor.App.Tests;

/// The suites that swap the PROCESS-WIDE logger to read what was logged (LogCapture, the MCP
/// service's bench) share this collection, so they never run at the same time.
///
/// Xunit runs a class's cases in order but its classes in parallel, and two classes that each
/// install their own global logger steal each other's lines: a case then asserts on a log it no
/// longer owns. The whole assembly need not be serialized for that, only these.
[CollectionDefinition("GlobalLogger", DisableParallelization = true)]
public sealed class GlobalLoggerCollection
{
}
