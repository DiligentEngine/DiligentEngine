namespace Navigation;

/// What a live agent is doing, as OUR stable contract rather than the backend's internals,
/// so a tool may key on it.
///
/// The Beef also marked it [Scriptable]; the port has no script surface for that to reach.
public enum NavAgentCrowdState : byte
{
    Invalid = 0,
    Walking = 1,

    /// Crossing an off mesh connection, where it is not steering at all.
    OffMesh = 2,
}
