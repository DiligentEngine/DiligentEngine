namespace Diligent.GUI;

/// How a compound relates to the one on its left.
public enum Combinator : byte
{
    /// `a b`
    Descendant,
    /// `a > b`
    Child,
    /// `a + b`: b right after a
    Adjacent,
    /// `a ~ b`: b after a, among the same parent's children
    Sibling,
}

public partial class AttributeTest
{
    public enum Op : byte
    {
        Exists,
        /// =
        Equals,
        /// ^=
        Prefix,
        /// $=
        Suffix,
        /// *=
        Contains,
        /// ~= (one of its space-separated words)
        Word,
        /// |= (equal, or followed by a dash)
        Dash,
    }
}

/// What StyleSelector.bf keeps out of the public surface: the specificity buckets, the
/// pseudo-class names, and the parsing and reading of a compound's parts.
internal static partial class StyleSelectorDetail
{
}
