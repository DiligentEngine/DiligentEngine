using Xunit;

namespace Diligent.Render.Tests;

/// The collection every suite joins that brackets the process-wide job system
/// (GlobalJobSystem.Init and Shutdown).
///
/// xunit runs test classes in parallel, and that pool is one per process: without a shared
/// collection, one class's Shutdown would take the pool from under another class's jobs. Classes
/// in one collection run one after another, which is exactly what bracketing a global needs.
[CollectionDefinition(Name)]
public sealed class GlobalJobs
{
    public const string Name = "the global job system";
}
