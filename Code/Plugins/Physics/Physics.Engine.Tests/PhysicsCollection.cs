using Xunit;

namespace Diligent.Engine.Physics.Tests;

/// Jolt's allocator, factory and type registry are PROCESS WIDE, and two worlds standing up and
/// tearing down at once free its temp allocator out of order, which aborts the process. The Beef's
/// runner took one case at a time; xunit runs classes in parallel, and this collection is what
/// keeps them from overlapping.
///
/// The foundation's own physics suite has one of these, for the same reason.
[CollectionDefinition("EnginePhysics", DisableParallelization = true)]
public sealed class PhysicsCollection;
