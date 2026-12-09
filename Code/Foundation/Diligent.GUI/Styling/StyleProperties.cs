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
    /// A width then an optional colour, a Shadows value with the width as the spread.
    TextOutline,
    /// A radius then an optional colour, a Shadows value with the radius as the blur.
    TextGlow,
    /// Kept as written (font-family, transition, animation).
    Text,
    /// A length or percentage, or auto, fit-content, min-content, max-content, none (a Keyword).
    Size,
}
