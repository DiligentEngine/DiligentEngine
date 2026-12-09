namespace Diligent.GUI;

/// One declaration of a node's inline style: markup's attributes the node does not claim, a
/// script's style. The cascade's highest origin.
public partial class InlineStyleDeclaration
{
}

/// One property a tween moves: the style pass composes it over the cascade, as CSS's animation
/// origin, from `From` (or the value underneath when it has none) toward `To`.
public partial class MotionValue
{
}

public partial class UINode
{
    /// The text properties a node carries. A class: it owns its family's name and its selection.
    public partial class TextStyle
    {
    }

    /// A reflected property a sheet set by its CSS name: the node's own value from before, the
    /// value the sheet last wrote (as text; empty when it writes none now), and whether code has
    /// since taken it.
    public partial class StyledProperty
    {
    }

    private partial class NamedPartStyle
    {
    }
}
