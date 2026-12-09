namespace Diligent.GUI;

public enum ActionType
{
    OnStart,
    OnStop,
    OnUpdate,
    OnDone,
}

public abstract partial class Action
{
    /// A weak hold on the target, resolved through its GUI's element table (Node.RunAction sets
    /// it): an action whose target is gone is dropped rather than run on freed memory.
    public partial struct WeakTarget
    {
    }
}
