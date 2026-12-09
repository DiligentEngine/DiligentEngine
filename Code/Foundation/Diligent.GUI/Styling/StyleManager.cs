namespace Diligent.GUI;

/// Where a node's value of a property came from (for the inspector).
public enum StyleOrigin : byte
{
    /// A rule of a sheet.
    Sheet,
    /// The node's inline style (markup's attributes, a script's style).
    Inline,
    /// An ancestor's (an inherited property no rule here set).
    Inherited,
    /// A setter called from code: the sheet leaves it be.
    Code,
    /// Nothing set it: the node's own value.
    Own,
}

/// One declaration of a property: where it was written and what it said. A class: it owns its
/// text.
public partial class StyleDeclarationSource
{
}

/// A property of a node, its value and where the value came from. A class: it owns its text and
/// its declarations.
public partial class StyleExplanation
{
}

public partial class StyleManager
{
    /// A sheet for a subtree: its root, held weakly through its GUI's element table (the table
    /// held, so a closed GUI's root reads as gone), and the sheet.
    private partial class SubtreeSheet
    {
    }

    // Whose entries an address's are: the widget's serial, and its place in its GUI's element table
    // when they were made. The serial tells a later widget at the same address apart; the place
    // lets a sweep find widgets that are gone (the table held, so a closed GUI's reads as gone, not
    // freed).
    private partial class Owner
    {
    }

    /// A compound whose states a rule reads through a descendant or child step, and which.
    private partial class AncestorStateRead
    {
    }
}
