using Xunit;

namespace Diligent.Pipeline.Cook.Tests;

/// The collection every case here joins, which must not run beside each other.
///
/// The stand in builders carry their switches as STATICS (a version to bump, a failure to arm, a
/// scan count to read), because an IAssetBuilder is registered once and a case needs to change what
/// it does. With xunit running test classes in parallel, one class arming a failure or bumping a
/// version changed what another class was measuring. The Beef's runner took one case at a time, so
/// the statics needed no help.
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class CookCollection
{
    public const string Name = "the cook's stand in builders";
}
