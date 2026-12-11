using Xunit;

namespace Diligent.Engine.Run.Tests;

/// The cases that open REAL SOCKETS and wait for a handshake, in one collection so they do not run
/// beside each other.
///
/// The Beef's suite ran serially, and these are the cases that depend on it: each loops for a
/// bounded number of millisecond steps waiting for a peer, and three of them racing on one machine
/// starve each other's loops rather than failing for any reason of their own. Measured: every one
/// passes alone in under a second and three of them failed together.
[CollectionDefinition("RunNetworking", DisableParallelization = true)]
public sealed class RunNetworkingCollection;
