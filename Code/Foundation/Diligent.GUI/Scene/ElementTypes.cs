namespace Diligent.GUI;

public static partial class ElementTypes
{
}

/// What one GUI may create: every registered element type, or only the tags it allows, under
/// aliases of its own. A class: it owns its lists; Set copies another deeply.
public partial class ElementSet
{
    private partial class AliasEntry
    {
    }
}

/// A native weak reference to an element of type T: resolves to the element while it lives in its
/// GUI, and to null once it is destroyed (or its GUI is), through the element table the script
/// handles use too. For callbacks, tools and bindings that must not keep a widget alive nor outlive
/// it. Empty for an element in no GUI. It holds a reference to the table (not to the element).
public partial class Element<T> where T : Node
{
}
