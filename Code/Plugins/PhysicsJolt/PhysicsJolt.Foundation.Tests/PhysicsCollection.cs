using Xunit;

namespace Diligent.Physics.Tests;

/// Jolt's allocator, factory and type registry are PROCESS WIDE, and bringing them up twice is
/// not allowed. The Beef's runner took one case at a time, so its cases could each bracket their
/// own; xunit runs classes in parallel, and this collection is what keeps them from overlapping.
[CollectionDefinition("Physics", DisableParallelization = true)]
public sealed class PhysicsCollection;
