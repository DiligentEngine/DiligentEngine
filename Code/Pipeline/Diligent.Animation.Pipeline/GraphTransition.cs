using System.Collections.Generic;

namespace Diligent.Animation.Pipeline;

/// One transition in the edit model; a source of -1 is Any State.
public sealed class GraphTransition
{
    public int Src = -1;

    public int Dst;

    public float Duration = 0.25f;

    public bool HasExitTime;

    public float ExitTime = 1.0f;

    public int Priority;

    /// Its fade may be cut short by its destination's transitions.
    public bool Interruptible;

    public List<GraphCondition> Conditions = [];
}
