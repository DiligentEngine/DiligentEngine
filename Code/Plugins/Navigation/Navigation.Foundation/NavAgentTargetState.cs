namespace Navigation;

/// Where an agent's move request has got to.
public enum NavAgentTargetState : byte
{
    None = 0,

    /// Queued or running. The backend has several in flight stages; they read as one here,
    /// because the difference between them is its business rather than a caller's.
    Requesting = 1,
    Valid = 2,

    /// Driven by velocity, with no corridor behind it.
    Velocity = 3,
    Failed = 4,
}
