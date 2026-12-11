using Xunit;

namespace Diligent.Pipeline.Registration.Tests;

/// Every case here registers into the PROCESS WIDE serializable registry and creates assets in a
/// scratch database, so they do not overlap.
[CollectionDefinition("PipelineRegistration", DisableParallelization = true)]
public sealed class PipelineRegistrationCollection;
