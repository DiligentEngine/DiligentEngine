namespace Navigation;

/// A snapshot of a live agent: the debugging window into WHY it is or is not moving.
public struct NavigationAgentState
{
    public bool Valid;
    public NavAgentCrowdState State = NavAgentCrowdState.Invalid;
    public NavAgentTargetState TargetState = NavAgentTargetState.None;

    /// What the crowd currently intends, which never exceeds the agent's maximum.
    public float DesiredSpeed;

    /// The corners still ahead, which is how far along its path it is.
    public int CornerCount;

    public NavigationAgentState()
    {
    }
}
