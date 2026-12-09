namespace Diligent.GUI;

public enum StyleValueKind : byte
{
    /// Not parsed (an unknown property's text, a custom property).
    None,
    /// opacity.
    Number,
    /// width, border-top-width, font-size, a corner radius.
    Length,
    /// color, background-color, border-top-color.
    ColorValue,
    /// text-align, visibility, border-top-style, enabled.
    Keyword,
    /// box-shadow.
    Shadows,
    /// transform.
    Transforms,
    /// transform-origin (two lengths).
    Origin,
    /// background-image.
    Layers,
    /// filter, backdrop-filter.
    Filters,
}

/// A declaration's value once parsed. A class, not a struct: it owns its keyword and its lists
/// (the background layers among them). Set copies another one deeply.
public partial class StyleValue
{
}

/// How a property's value parses.
public enum StyleGrammar : byte
{
    Number,
    Length,
    Color,
    Keyword,
    Shadows,
    Transforms,
    Origin,
    Layers,
    Filters,
    // `<width> [color]`, a Shadows value (the width as the spread).
    TextOutline,
    // `<radius> [color]`, a Shadows value (the radius as the blur).
    TextGlow,
    /// Kept as written (font-family, transition, animation).
    Text,
    /// A length or percentage, or auto, fit-content, min-content, max-content, none (a Keyword).
    Size,
}

/// A row of the property table. Its text is literals', never owned.
public partial struct StylePropertySpec
{
}

/// One longhand a declaration sets. A class: it owns its two strings.
public partial class StyleLonghand
{
}

/// What StyleProperties.bf keeps out of the public surface: the table and the shorthands' pieces.
internal static partial class StylePropertiesDetail
{
}
