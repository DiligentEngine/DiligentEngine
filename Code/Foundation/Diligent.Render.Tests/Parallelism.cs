using Xunit;
using Xunit.Sdk;
using Xunit.v3;

// THE ASSEMBLY IS SERIALISED, because the collection could not keep up with the suite.
//
// SharedGlobals exists for the right reason: the profiler is PROCESS WIDE, and a frame's record
// takes the LAST value set for a counter, so a renderer finishing a frame in one class while
// another has the profiler armed publishes its bytes over the counters that one is reading. Five
// classes joined it.
//
// But FIFTEEN classes in this suite construct a MeshRenderer or a RenderFrame, so ten of them
// could still be rendering beside an armed profiler. Measured rather than reasoned: with the
// classes running in parallel, FrameBytesTests
// (AFramePublishesTheBytesItWroteForTheGpuWhileTheProfilerRecords) failed about one run in six
// with "Expected: 0, Actual: -1", which is its Counter helper reporting `mesh.bones bytes`
// ABSENT rather than zero: profiler.LatestFrame had returned a frame belonging to another
// class's renderer. In isolation the same case passed five times out of five.
//
// Adding the other ten to the collection would serialise almost the whole suite anyway, and
// would be one more thing to remember the next time a class renders a frame. So the rule moves
// here, where it cannot be forgotten, as it already is in RHI.DX12.Tests and
// Render.Backend.Tests. The suite takes a couple of seconds either way.
//
// SharedGlobals is left in place: it still documents which globals are shared and why, and its
// ordering is now subsumed by this rather than contradicted.
[assembly: Parallelization(Mode = ParallelMode.None)]
