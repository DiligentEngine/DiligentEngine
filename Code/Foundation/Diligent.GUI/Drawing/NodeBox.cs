namespace Diligent.GUI;

public enum BoxGradientKind : byte
{
    Linear,
    Radial,
    Conic,
}

/// How an image layer is sized in its box (CSS's background-size; Fill when none is given, the
/// GUI's own default: the box filled, as before there was a background-size).
public enum LayerSize : byte
{
    Fill,
    /// Its own size.
    Auto,
    /// As small as covers the box, its aspect kept.
    Cover,
    /// As large as fits in the box, its aspect kept.
    Contain,
    /// Width and Height (either auto: from the other by the aspect).
    Lengths,
}

/// How a border side is drawn (CSS's border-style; the styles the GUI does not draw are solid).
public enum BorderLine : byte
{
    Solid,
    /// Dashes three times its width, gaps twice it.
    Dashed,
    /// Round dots as wide as it, as far apart.
    Dotted,
}

/// How a border image fills an edge (CSS's border-image-repeat).
public enum BorderImageRepeat : byte
{
    /// One piece stretched along.
    Stretch,
    /// Tiles from the middle out, cut at the ends.
    Repeat,
    /// Whole tiles, stretched to fit a whole number.
    Round,
}
