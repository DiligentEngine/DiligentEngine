using Xunit;

namespace Diligent.Physics.Resource.Tests;

/// One case here builds a body in a live PhysicsWorld, and Jolt's allocator, factory and type
/// registry are PROCESS WIDE. The Physics suite serializes its own assembly for that reason, and
/// this one does the same.
[CollectionDefinition("PhysicsResource", DisableParallelization = true)]
public sealed class PhysicsResourceCollection;
