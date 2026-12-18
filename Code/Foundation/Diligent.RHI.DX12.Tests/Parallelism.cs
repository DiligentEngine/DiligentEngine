using Xunit;
using Xunit.Sdk;
using Xunit.v3;

// SERIAL, for the whole assembly, which is not a convenience.
//
// D3D12's debug layer is enabled for the PROCESS and, by contract, only before any device is
// made: ID3D12Debug.EnableDebugLayer after a device exists leaves that device in an undefined
// state, and it showed as an unrelated suite's readback buffer failing to create. BarrierTests
// needs the layer to be evidence rather than a crash test, so nothing else may hold a device
// while it starts one.
//
// The global logger the layer drains into is process wide for the same reason, so this settles
// both. The WebGPU suites could get away with a collection per hazard; this one cannot.
[assembly: Parallelization(Mode = ParallelMode.None)]
