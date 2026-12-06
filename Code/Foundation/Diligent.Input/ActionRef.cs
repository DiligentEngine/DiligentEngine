namespace Diligent.Input;

/// A resolved action name.
///
/// The lookup happens once, at Resolve; a query is then an array index. A game asks about the same
/// handful of actions every frame, and doing string compares across every set for each of them is
/// work with nothing to show for it.
public struct ActionRef
{
    public const uint InvalidIndex = 0xFFFFFFFF;

    /// Into the runtime's candidate table.
    public uint Index = InvalidIndex;

    public ActionRef()
    {
    }

    public ActionRef(uint index)
    {
        Index = index;
    }

    /// NEW rather than `default`: Index carries an initialiser, and C# runs those only for `new`,
    /// so a `default` ActionRef would name candidate 0 instead of nothing.
    public static ActionRef Invalid => new ActionRef();

    public bool IsValid => Index != InvalidIndex;
}
