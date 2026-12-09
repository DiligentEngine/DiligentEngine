namespace Diligent.GUI;

public enum BoxGradientKind : byte
{
    Linear,
    Radial,
    Conic,
}

/// A gradient layer, its stops settled to positions in [0, 1].
public partial class BoxGradient
{
}

/// A layer's size or position along one axis: pixels and a percentage of a base the drawing
/// knows, or auto.
public partial struct LayerLength
{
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

/// One background layer over the background colour: a gradient or an image.
public partial class BoxLayer
{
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

/// A nine-slice skin over the box (CSS's border-image): the image cut by Slice into corners,
/// edges and a middle, drawn into Width from the box's edges, in place of the border; the middle
/// too when Fill. The image is a raster or an SVG, whose pieces are drawn as paths at the size
/// they land.
public partial struct BorderImage
{
}

/// One box shadow, in pixels.
public partial struct BoxShadow
{
}

public partial class NodeBox
{
}

/// How a sheet styles one of a widget's parts (`slider::thumb`, `checkbox::box`): a box and an
/// opacity, each aspect only where the sheet gives it. A widget draws a part from its own look (a
/// NodeBox: its colour, radii, outline, glow) with the sheet's aspects over it.
public partial class PartStyle
{
}
