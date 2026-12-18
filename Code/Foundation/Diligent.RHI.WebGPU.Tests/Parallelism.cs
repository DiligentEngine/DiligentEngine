using Xunit;
using Xunit.Sdk;
using Xunit.v3;

// SERIAL, for the whole assembly.
//
// On Linux wgpu runs over Vulkan, and devices stood up from several test classes at once
// DEADLOCK there: measured on an NVIDIA box, the suite stalled with four classes mid run and the
// host idle, every one of those four passed on its own, and the whole suite passed in 40 seconds
// with test parallelism off. On Windows wgpu sits on D3D12, where the parallel run passes. The process wide logger the SharedGlobals collection guards is covered by this too.
[assembly: Parallelization(Mode = ParallelMode.None)]
