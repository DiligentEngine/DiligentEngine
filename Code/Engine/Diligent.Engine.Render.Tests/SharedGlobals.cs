using Xunit;

namespace Diligent.Engine.Render.Tests;

/// The collection every suite joins that touches PROCESS WIDE state, which here is the job
/// system (GlobalJobSystem.Init and Shutdown): its pool is one per process, and xunit runs test
/// classes in parallel, so without a shared collection one class's Shutdown would take the pool
/// from under another class's jobs, and a class asserting there is none would see another's.
///
/// The renderer's own suite has one of these for the same reason.
///
/// And none of it runs beside any other class: one that waits on the pool from its own thread takes
/// this collection's jobs, and the two outside threads then share a slot's scratch.
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class SharedGlobals
{
    public const string Name = "the process wide render state";
}
