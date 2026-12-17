using Xunit;

namespace Diligent.Render.Tests;

/// The collection every suite joins that touches PROCESS WIDE state.
///
/// Two such: the job system (GlobalJobSystem.Init and Shutdown), whose pool is one per process,
/// and the profiler (GlobalProfiler.Init and Shutdown), whose frame record takes the LAST value
/// set for a counter. xunit runs test classes in parallel, so without a shared collection one
/// class's Shutdown would take the pool from under another class's jobs, and a renderer
/// finishing a frame in one class would publish its bytes over the counters another is reading.
/// Classes in one collection run one after another, which is exactly what bracketing a global
/// needs.
///
/// It was named for the job system alone when the mesh scene landed; the frame bytes suite is
/// what brought the profiler under the same rule.
///
/// And none of it runs beside any other class: one that waits on the pool from its own thread takes
/// this collection's jobs, and the two outside threads then share a slot's scratch.
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class SharedGlobals
{
    public const string Name = "the process wide render state";
}
