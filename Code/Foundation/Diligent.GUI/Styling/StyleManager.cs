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
