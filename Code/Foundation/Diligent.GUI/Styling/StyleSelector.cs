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

/// `:nth-child(an+b)` and its kin: the positions an+b (n = 0, 1, 2, ...), 1-based.
public partial struct NthPattern
{
}

/// `[name]`, `[name=value]` and the substring forms. A class: it owns its two strings.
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

/// One compound selector (e.g. "button#ok.primary:hover") plus the combinator that relates it
/// to the compound on its left.
public partial class StyleSelectorRule
{
}

public partial class StyleSelector
{
}

/// The names (ids, classes and tags) of the widgets above the one being styled, kept while a
/// restyle walks the tree, so a rule that needs an ancestor none of them has is turned away
/// without walking up (WebKit's SelectorFilter). A counting Bloom filter: two counters per name,
/// so it can say "maybe" wrongly but never "no" wrongly; a counter that fills stays full.
public partial class AncestorFilter
{
}

/// What StyleSelector.bf keeps out of the public surface: the specificity buckets, the
/// pseudo-class names, and the parsing and reading of a compound's parts.
internal static partial class StyleSelectorDetail
{
}
