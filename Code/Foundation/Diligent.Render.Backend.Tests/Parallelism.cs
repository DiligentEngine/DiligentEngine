using Xunit;
using Xunit.Sdk;
using Xunit.v3;

// These suites each stand up REAL devices, and one of them arms the PROCESS WIDE profiler:
// GpuProfileProbeTests installs a global profiler and then asserts that every GPU pass of frame
// k lies inside frame k's own CPU span. Any other suite rendering beside it records its passes
// into that same lane, where they belong to no frame of the probe's own and read as passes
// outside their frame. The Beef suite ran its cases one after another, so the question never
// arose.
//
// Serialising the assembly also keeps three backends' devices from being created at once, which
// is what the DX12 suites needed for the debug layer.
[assembly: Parallelization(Mode = ParallelMode.None)]
