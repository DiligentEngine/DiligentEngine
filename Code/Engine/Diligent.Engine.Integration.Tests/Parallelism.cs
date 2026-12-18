using Xunit.Sdk;
using Xunit.v3;

// THE SUITE RUNS SERIAL, assembly wide, and Jolt is the reason: its allocator, factory and type
// registry are PROCESS WIDE, and two worlds standing up and tearing down at once free its temp
// allocator out of order, which aborts the process. MEASURED here: the four domain event cases
// pass, and adding the root motion case in a second class aborted the run with "TempAllocator:
// Freeing in the wrong order" before a single result was reported.
//
// The engine's own physics suites use a collection for this; an assembly attribute is the same
// thing for a suite this small, and it also keeps the animation cases, which stand up their own
// contexts and subsystems, from overlapping.
[assembly: Parallelization(Mode = ParallelMode.None)]
