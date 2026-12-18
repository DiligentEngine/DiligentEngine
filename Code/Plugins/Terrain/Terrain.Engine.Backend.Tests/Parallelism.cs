using Xunit;
using Xunit.Sdk;
using Xunit.v3;

// SERIAL, for the whole assembly, for the reason RHI.WebGPU.Tests gives: on Linux, devices stood
// up from several test classes at once can deadlock. Measured on an NVIDIA box: with its three
// probe classes in parallel the suite hung in one run of two (and stalled the whole solution's
// run until the hang timeout ended it), and serial it passed three runs of three, in about two
// minutes each.
[assembly: Parallelization(Mode = ParallelMode.None)]
