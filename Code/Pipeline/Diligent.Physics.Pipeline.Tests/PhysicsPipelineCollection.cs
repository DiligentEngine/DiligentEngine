using Xunit;

namespace Diligent.Physics.Pipeline.Tests;

/// Jolt's allocator, factory and type registry are PROCESS WIDE, and bringing them up twice is not
/// allowed, so the cases that create a world cannot overlap. The runtime module's suite carries the
/// same definition under its own name.
[CollectionDefinition("PhysicsPipeline", DisableParallelization = true)]
public sealed class PhysicsPipelineCollection;
