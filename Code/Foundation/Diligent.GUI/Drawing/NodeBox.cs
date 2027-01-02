using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Imaging;
using Diligent.VG;
using Diligent.VG.SVG;

namespace Diligent.GUI;

// NodeBox: a node's box as values, resolved to pixels: background colour and layers (gradients,
// images), a border width and colour per side, corner radii, and box shadows, and the effects
// drawn with them: a blur of the node with its subtree, a blur of what lies behind the box, and
// how the node blends into what is under it. A sheet's box properties write it and native code
// may set it directly; the node draws it through VG (analytic boxes, box shadows, gradient fills)
// and transitions interpolate its fields.
//
// The values that hold a list (BoxGradient, BoxLayer, NodeBox, PartStyle) are classes, each
// owning what it holds, with a deep Set; the pictures they name are borrowed from the resource
// provider.
//
// EVERY `delete path` WENT. The Beef built each path through a PathBuilder, took a Path from it
// and deleted it after the draw; Path is a plain class here, so the builders and paths are simply
// let go of. That is most of what changed in this file: the drawing itself is the Beef's, line for
// line, because it is all arithmetic over VG calls.
//
// FOUR VALUE ARRAYS BECAME INLINE ARRAYS, for the same reason TransformFunction's matrix did: a
// `float[4]` in a Beef struct lives IN the struct, and a C# `float[]` would put an array on the
// heap and have two copies of a BorderImage share it.

public enum BoxGradientKind : byte
{
    Linear,
    Radial,
    Conic,
}

/// Four floats in a value, for a border image's slices and widths.
[System.Runtime.CompilerServices.InlineArray(4)]
public struct SideFloats
{
    private float m_element;
}

/// A gradient layer, its stops settled to positions in the unit range.
/// How far a radial gradient reaches from its centre: the closest or farthest side or corner.
public enum BoxRadialExtent : byte
{
    FarthestCorner,
    ClosestCorner,
    FarthestSide,
    ClosestSide,
}

public partial class BoxGradient
{
    public BoxGradientKind Kind { get; set; } = BoxGradientKind.Linear;

    /// Radial: a circle, else an ellipse.
    public bool Circle { get; set; }

    /// Radial.
    public BoxRadialExtent Extent { get; set; } = BoxRadialExtent.FarthestCorner;

    /// Radial: the centre in the box.
    public LayerLength CenterX { get; set; } = new LayerLength(0.0f, 50.0f, false);

    public LayerLength CenterY { get; set; } = new LayerLength(0.0f, 50.0f, false);

    /// Linear: CSS's angle, 0 up and clockwise. Conic: its start.
    public float Angle { get; set; } = MathF.PI;

    public bool Repeating { get; set; }

    public List<GradientStop> Stops { get; } = [];

    public void Set(BoxGradient other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(other, this))
        {
            return;
        }

        Kind = other.Kind;
        Angle = other.Angle;
        Repeating = other.Repeating;
        Circle = other.Circle;
        Extent = other.Extent;
        CenterX = other.CenterX;
        CenterY = other.CenterY;
        Stops.Clear();
        Stops.AddRange(other.Stops);
    }

    /// A radial gradient's radii (x, y; equal for a circle) for a centre at `at` in a box of
    /// `size`, as CSS sizes its ending shape. A side extent reaches the closest or farthest side
    /// on each axis for an ellipse, and on either for a circle. A corner extent reaches that
    /// corner; an ellipse keeps the shape the same side extent would give it.
    public static Float2 RadialRadii(bool circle, BoxRadialExtent extent, Float2 at, Float2 size)
    {
        float nearX = MathF.Min(MathF.Abs(at.X), MathF.Abs(size.X - at.X));
        float farX = MathF.Max(MathF.Abs(at.X), MathF.Abs(size.X - at.X));
        float nearY = MathF.Min(MathF.Abs(at.Y), MathF.Abs(size.Y - at.Y));
        float farY = MathF.Max(MathF.Abs(at.Y), MathF.Abs(size.Y - at.Y));
        bool closest = (extent == BoxRadialExtent.ClosestSide)
            || (extent == BoxRadialExtent.ClosestCorner);
        float sideX = closest ? nearX : farX;
        float sideY = closest ? nearY : farY;
        if ((extent == BoxRadialExtent.ClosestSide) || (extent == BoxRadialExtent.FarthestSide))
        {
            if (circle)
            {
                float r = closest ? MathF.Min(sideX, sideY) : MathF.Max(sideX, sideY);
                return new Float2(r, r);
            }

            return new Float2(sideX, sideY);
        }

        // The corner the extent names: its offsets from the centre are the sides on each axis.
        if (circle)
        {
            float r = MathF.Sqrt((sideX * sideX) + (sideY * sideY));
            return new Float2(r, r);
        }

        if ((sideX < 1e-4f) || (sideY < 1e-4f))
        {
            return new Float2(0.0f, 0.0f);
        }

        // An ellipse of the sides' ratio through the corner: (x/rx)^2 + (y/ry)^2 = 1, rx = ry * k.
        float k = sideX / sideY;
        float radiusY = MathF.Sqrt((sideX * sideX / (k * k)) + (sideY * sideY));
        return new Float2(radiusY * k, radiusY);
    }
}

/// A layer's size or position along one axis: pixels and a percentage of a base the drawing knows,
/// or auto.
public partial struct LayerLength
{
    public LayerLength()
    {
    }

    public LayerLength(float px, float percent, bool isAuto)
    {
        Px = px;
        Percent = percent;
        Auto = isAuto;
    }

    public float Px { get; set; }

    public float Percent { get; set; }

    public bool Auto { get; set; }

    public readonly float Resolve(float basis) => Px + (Percent * basis * 0.01f);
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

    /// Width and Height; either auto takes its value from the other by the aspect.
    Lengths,
}

/// One background layer over the background colour: a gradient or an image.
public partial class BoxLayer
{
    public bool IsImage { get; set; }

    public BoxGradient Gradient { get; } = new BoxGradient();

    /// Not owned; the resource provider's.
    public ImageData? Image { get; set; }

    /// An SVG picture instead of Image: drawn as paths at the size it lands, crisp at any scale.
    /// Not owned; the resource provider's.
    public SVGDocument? Svg { get; set; }

    /// The region of Image it draws, which is a sprite of an atlas; empty means all of it.
    public Rectangle Source { get; set; }

    public LayerSize Size { get; set; } = LayerSize.Fill;

    public LayerLength Width { get; set; } = new LayerLength(0.0f, 0.0f, true);

    public LayerLength Height { get; set; } = new LayerLength(0.0f, 0.0f, true);

    /// background-position: from the box's left and top, a percentage of the room left over, the
    /// box less the image, so 50% centres it and 100% puts it at the far edge.
    public LayerLength X { get; set; } = new LayerLength();

    public LayerLength Y { get; set; } = new LayerLength();

    public void Set(BoxLayer other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(other, this))
        {
            return;
        }

        IsImage = other.IsImage;
        Gradient.Set(other.Gradient);
        Image = other.Image;
        Svg = other.Svg;
        Source = other.Source;
        Size = other.Size;
        Width = other.Width;
        Height = other.Height;
        X = other.X;
        Y = other.Y;
    }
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

/// A nine-slice skin over the box (CSS's border-image): the image cut by Slice into corners, edges
/// and a middle, drawn into Width from the box's edges, in place of the border; the middle too
/// when Fill. The image is a raster or an SVG, whose pieces are drawn as paths at the size they
/// land.
public partial struct BorderImage
{
    public BorderImage()
    {
        Width[0] = -1.0f;
        Width[1] = -1.0f;
        Width[2] = -1.0f;
        Width[3] = -1.0f;
    }

    /// Not owned; the resource provider's.
    public ImageData? Image;

    /// Instead of Image; not owned.
    public SVGDocument? Svg;

    /// Its region of Image, a sprite; empty means all of it.
    public Rectangle Source { get; set; }

    /// Top, right, bottom, left, in the image's pixels, or an SVG's units.
    public SideFloats Slice;

    /// Top, right, bottom, left, in pixels; below 0 means the border's width, which is why this
    /// struct is made rather than defaulted.
    public SideFloats Width;

    public bool Fill;

    /// Top, bottom and middle across.
    public BorderImageRepeat RepeatX = BorderImageRepeat.Stretch;

    /// Left, right and middle down.
    public BorderImageRepeat RepeatY = BorderImageRepeat.Stretch;

    public readonly bool HasPicture => (Image != null) || (Svg != null);
}

/// One box shadow, in pixels.
public partial struct BoxShadow : IEquatable<BoxShadow>
{
    public BoxShadow()
    {
    }

    public Float2 Offset { get; set; }

    public float Blur { get; set; }

    public float Spread { get; set; }

    public Color ShadowColor { get; set; } = new Color(0.0f, 0.0f, 0.0f, 0.5f);

    public bool Inset { get; set; }

    public static bool operator ==(BoxShadow a, BoxShadow b) =>
        (a.Offset == b.Offset) && (a.Blur == b.Blur) && (a.Spread == b.Spread)
        && (a.ShadowColor == b.ShadowColor) && (a.Inset == b.Inset);

    public static bool operator !=(BoxShadow a, BoxShadow b) => !(a == b);

    public readonly bool Equals(BoxShadow other) => this == other;

    public override readonly bool Equals(object? obj) => (obj is BoxShadow other) && (this == other);

    public override readonly int GetHashCode() =>
        HashCode.Combine(Offset, Blur, Spread, ShadowColor, Inset);
}

public partial class NodeBox
{
    /// TextEffectsSet's bits: the text effects this node sets itself.
    public const byte TextShadowBit = 1;
    public const byte TextOutlineBit = 2;
    public const byte TextGlowBit = 4;

    /// A quarter circle's half, in radians.
    private const float Eighth = 0.78539816f;

    /// The largest side, in device pixels, a skin is baked at.
    private const float LargestBake = 2048.0f;

    public Color BackgroundColor;

    /// First on top, as CSS lists them.
    public List<BoxLayer> Layers { get; } = [];

    /// border-image: drawn in place of the border when it has an image.
    public BorderImage Skin = new BorderImage();

    /// Top, right, bottom, left; dashed and dotted, the rest solid.
    public BorderLines BorderLines;

    public BorderWidths BorderWidths;

    public BorderColors BorderColors;

    public CornerRadii Radii;

    public List<BoxShadow> Shadows { get; } = [];

    /// filter: blur(): the node and its subtree blur as one, a sigma in logical units.
    public float FilterBlur;

    /// backdrop-filter: blur(): what this canvas drew behind the box blurs.
    public float BackdropBlur;

    /// filter's colour functions, in order, as one matrix: the node and its subtree as one picture.
    public VGColorMatrix FilterColor = VGColorMatrix.Identity;

    /// filter: opacity(), a factor on the layer's opacity.
    public float FilterOpacity = 1.0f;

    /// filter: drop-shadow(), in logical units: drawn under the node's filtered picture.
    public VGDropShadow FilterShadow;

    /// mix-blend-mode: the node's composite.
    public VGBlendMode BlendMode = VGBlendMode.Normal;

    /// text-shadow, text-outline, text-glow: drawn under this node's text and its children's,
    /// inherited as CSS's text-shadow is through the VG's state; each one the node sets replaces
    /// its parent's.
    public TextEffects TextEffects;

    public byte TextEffectsSet;

    public bool IsEmpty =>
        (BackgroundColor.A <= 0.0f) && (Layers.Count == 0) && BorderWidths.IsZero
        && (Shadows.Count == 0) && (BackdropBlur <= 0.0f) && !Skin.HasPicture;

    /// Whether the node must draw through a layer of its own: a filter or a blend applies to the
    /// node and its subtree as one picture.
    public bool NeedsLayer => (FilterBlur > 0.0f) || !FilterColor.IsIdentity || (FilterOpacity < 1.0f)
        || !FilterShadow.IsNone || (BlendMode != VGBlendMode.Normal);

    /// The padding box's corners: each outer radius less its border. CSS makes an inner corner
    /// elliptical where its two borders differ; a corner is circular here, so it is cut by the
    /// wider of the two, which keeps the children inside both.
    public CornerRadii PaddingRadii => new CornerRadii(
        InnerRadius(Radii.TopLeft, BorderWidths.Top, BorderWidths.Left),
        InnerRadius(Radii.TopRight, BorderWidths.Top, BorderWidths.Right),
        InnerRadius(Radii.BottomRight, BorderWidths.Bottom, BorderWidths.Right),
        InnerRadius(Radii.BottomLeft, BorderWidths.Bottom, BorderWidths.Left));

    /// Where an image of `iw` by `ih` pixels lands for `layer` in `area`: its size by the layer's
    /// background-size, placed by its background-position. It may reach past the box, and drawing
    /// cuts it there. Empty for an image or a box of no size.
    public static Rectangle PlaceImageLayer(BoxLayer layer, Rectangle area, float iw, float ih)
    {
        ArgumentNullException.ThrowIfNull(layer);

        if ((iw <= 0.0f) || (ih <= 0.0f) || (area.Width <= 0.0f) || (area.Height <= 0.0f))
        {
            return default;
        }

        float w = area.Width;
        float h = area.Height;
        switch (layer.Size)
        {
            case LayerSize.Fill:
                return area;

            case LayerSize.Auto:
                w = iw;
                h = ih;
                break;

            case LayerSize.Cover:
            case LayerSize.Contain:
            {
                float sx = area.Width / iw;
                float sy = area.Height / ih;
                float scale = (layer.Size == LayerSize.Cover)
                    ? MathF.Max(sx, sy)
                    : MathF.Min(sx, sy);
                w = iw * scale;
                h = ih * scale;
                break;
            }

            case LayerSize.Lengths:
                w = layer.Width.Auto ? -1.0f : layer.Width.Resolve(area.Width);
                h = layer.Height.Auto ? -1.0f : layer.Height.Resolve(area.Height);
                if ((w < 0.0f) && (h < 0.0f))
                {
                    w = iw;
                    h = ih;
                }
                else if (w < 0.0f)
                {
                    w = h * iw / ih;
                }
                else if (h < 0.0f)
                {
                    h = w * ih / iw;
                }

                break;

            default:
                break;
        }

        if ((w <= 0.0f) || (h <= 0.0f))
        {
            return default;
        }

        return new Rectangle(area.X + layer.X.Resolve(area.Width - w),
            area.Y + layer.Y.Resolve(area.Height - h), w, h);
    }

    /// A part's own look: a fill, with radii, written into `outBox`, which is reset first and
    /// comes back for drawing at once.
    public static NodeBox FilledBox(Color color, CornerRadii radii, NodeBox outBox)
    {
        ArgumentNullException.ThrowIfNull(outBox);

        outBox.Reset();
        outBox.BackgroundColor = color;
        outBox.Radii = radii;
        return outBox;
    }

    /// A part's own look: a fill, square.
    public static NodeBox FilledBox(Color color, NodeBox outBox) =>
        FilledBox(color, new CornerRadii(), outBox);

    /// A part's own look: an outline of `width`, with radii, written into `outBox`, which is reset
    /// first and comes back.
    public static NodeBox OutlinedBox(Color color, float width, CornerRadii radii, NodeBox outBox)
    {
        ArgumentNullException.ThrowIfNull(outBox);

        outBox.Reset();
        outBox.BorderWidths = new BorderWidths(width);
        outBox.BorderColors = new BorderColors(color);
        outBox.Radii = radii;
        return outBox;
    }

    /// A part's own look: an outline of `width`, square.
    public static NodeBox OutlinedBox(Color color, float width, NodeBox outBox) =>
        OutlinedBox(color, width, new CornerRadii(), outBox);

    /// Copies `other` deeply: its layers copied, the pictures they name still borrowed.
    public void Set(NodeBox other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(other, this))
        {
            return;
        }

        BackgroundColor = other.BackgroundColor;
        SetLayers(other.Layers);
        Skin = other.Skin;
        BorderLines = other.BorderLines;
        BorderWidths = other.BorderWidths;
        BorderColors = other.BorderColors;
        Radii = other.Radii;
        Shadows.Clear();
        Shadows.AddRange(other.Shadows);
        FilterBlur = other.FilterBlur;
        BackdropBlur = other.BackdropBlur;
        FilterColor = other.FilterColor;
        FilterOpacity = other.FilterOpacity;
        FilterShadow = other.FilterShadow;
        BlendMode = other.BlendMode;
        TextEffects = other.TextEffects;
        TextEffectsSet = other.TextEffectsSet;
    }

    /// Back to a box with nothing in it, as a new one is.
    public void Reset()
    {
        BackgroundColor = new Color(0.0f, 0.0f, 0.0f, 0.0f);
        Layers.Clear();
        Skin = new BorderImage();
        BorderLines = default;
        BorderWidths = default;
        BorderColors = default;
        Radii = default;
        Shadows.Clear();
        FilterBlur = 0.0f;
        BackdropBlur = 0.0f;
        FilterColor = VGColorMatrix.Identity;
        FilterOpacity = 1.0f;
        FilterShadow = default;
        BlendMode = VGBlendMode.Normal;
        TextEffects = default;
        TextEffectsSet = 0;
    }

    /// The layers replaced by copies of `layers`.
    public void SetLayers(List<BoxLayer> layers)
    {
        ArgumentNullException.ThrowIfNull(layers);

        if (ReferenceEquals(layers, Layers))
        {
            return;
        }

        Layers.Clear();
        foreach (BoxLayer layer in layers)
        {
            BoxLayer copy = new BoxLayer();
            copy.Set(layer);
            Layers.Add(copy);
        }
    }

    /// The text effects this node draws under: `inherited` with what it sets replaced.
    public TextEffects MergeTextEffects(TextEffects inherited)
    {
        TextEffects merged = inherited;
        if ((TextEffectsSet & TextShadowBit) != 0)
        {
            merged.ShadowOffset = TextEffects.ShadowOffset;
            merged.ShadowBlur = TextEffects.ShadowBlur;
            merged.ShadowColor = TextEffects.ShadowColor;
        }

        if ((TextEffectsSet & TextOutlineBit) != 0)
        {
            merged.OutlineWidth = TextEffects.OutlineWidth;
            merged.OutlineColor = TextEffects.OutlineColor;
        }

        if ((TextEffectsSet & TextGlowBit) != 0)
        {
            merged.GlowRadius = TextEffects.GlowRadius;
            merged.GlowColor = TextEffects.GlowColor;
        }

        return merged;
    }

    /// What goes under the content: outer shadows, the backdrop blur, the background colour, the
    /// layers (the last first), inset shadows, then the border.
    public void DrawUnder(DrawContext ctx, Rect area, bool withBackdrop = true)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        if (IsEmpty || (area.Width <= 0.0f) || (area.Height <= 0.0f))
        {
            return;
        }

        VGContext canvas = ctx.VG;
        Rectangle rect = new Rectangle(area.X, area.Y, area.Width, area.Height);

        foreach (BoxShadow shadow in Shadows)
        {
            if (shadow.Inset)
            {
                continue;
            }

            // A sharp ring round the box (a focus ring: spread, no blur, no offset) is only the
            // band outside the box, as CSS clips an outer shadow to it: a box with no background,
            // a field inside a frame, shows what is behind it and not the ring's colour. Stroked
            // along the band's middle, so nothing is painted inside.
            if ((shadow.Blur <= 0.0f) && (shadow.Offset.X == 0.0f) && (shadow.Offset.Y == 0.0f)
                && (shadow.Spread > 0.0f))
            {
                float half = shadow.Spread * 0.5f;
                Rectangle middle = new Rectangle(rect.X - half, rect.Y - half,
                    rect.Width + shadow.Spread, rect.Height + shadow.Spread);
                PathBuilder band = new PathBuilder();
                ShapeBuilder.BuildRoundedRect(middle, Grown(Radii, half), band);
                canvas.StrokePath(band.ToPath(), shadow.ShadowColor,
                    new StrokeStyle(shadow.Spread, VGLineCap.Butt, VGLineJoin.Round));
                continue;
            }

            Rectangle grown = new Rectangle(rect.X + shadow.Offset.X - shadow.Spread,
                rect.Y + shadow.Offset.Y - shadow.Spread,
                rect.Width + (2.0f * shadow.Spread), rect.Height + (2.0f * shadow.Spread));
            canvas.FillBoxShadow(grown, Grown(Radii, shadow.Spread), shadow.Blur,
                shadow.ShadowColor, false);
        }

        // The backdrop blurs inside the box's shape, under its translucent background.
        if (withBackdrop)
        {
            DrawBackdrop(ctx, area);
        }

        // A background straight under a solid border is one box with it: drawn apart, both are
        // smoothed along the same outer curve, and the background shows outside the border at a
        // rounded corner. One box takes fill and border from one edge.
        bool bordered = !Skin.HasPicture && !BorderWidths.IsZero && !BorderColors.IsTransparent;
        bool solid = (BorderLines[0] == BorderLine.Solid) && (BorderLines[1] == BorderLine.Solid)
            && (BorderLines[2] == BorderLine.Solid) && (BorderLines[3] == BorderLine.Solid);

        bool insetShadows = false;
        foreach (BoxShadow shadow in Shadows)
        {
            insetShadows = insetShadows || shadow.Inset;
        }

        if (bordered && solid && (BackgroundColor.A > 0.0f) && (Layers.Count == 0)
            && !insetShadows)
        {
            canvas.DrawBox(rect, Radii, BackgroundColor, BorderWidths, BorderColors);
            return;
        }

        if (BackgroundColor.A > 0.0f)
        {
            canvas.DrawBox(rect, Radii, BackgroundColor);
        }

        for (int i = Layers.Count - 1; i >= 0; i--)
        {
            DrawLayer(canvas, Layers[i], rect);
        }

        foreach (BoxShadow shadow in Shadows)
        {
            if (!shadow.Inset)
            {
                continue;
            }

            Rectangle shrunk = new Rectangle(rect.X + shadow.Offset.X + shadow.Spread,
                rect.Y + shadow.Offset.Y + shadow.Spread,
                rect.Width - (2.0f * shadow.Spread), rect.Height - (2.0f * shadow.Spread));
            canvas.FillBoxShadow(shrunk, Grown(Radii, -shadow.Spread), shadow.Blur,
                shadow.ShadowColor, true);
        }

        if (Skin.HasPicture)
        {
            // A border image stands in for the border, as CSS has it.
            DrawSkin(ctx, rect);
        }
        else if (bordered)
        {
            if (solid)
            {
                canvas.DrawBox(rect, Radii, new Color(0.0f, 0.0f, 0.0f, 0.0f), BorderWidths,
                    BorderColors);
            }
            else
            {
                DrawLinedBorder(canvas, rect);
            }
        }
    }

    /// The backdrop blur alone; a node drawing through a layer draws it first, behind the layer.
    public void DrawBackdrop(DrawContext ctx, Rect area)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        if ((BackdropBlur > 0.0f) && (area.Width > 0.0f) && (area.Height > 0.0f))
        {
            ctx.VG.DrawBackdropBlur(new Rectangle(area.X, area.Y, area.Width, area.Height), Radii,
                BackdropBlur * ctx.DeviceScale);
        }
    }

    /// The padding box of `bounds`, inside its border: where CSS clips the children of a box whose
    /// overflow is not visible, so they never paint over its border.
    public Rect PaddingRect(Rect bounds) => new Rect(
        bounds.X + BorderWidths.Left, bounds.Y + BorderWidths.Top,
        MathF.Max(0.0f, bounds.Width - BorderWidths.Left - BorderWidths.Right),
        MathF.Max(0.0f, bounds.Height - BorderWidths.Top - BorderWidths.Bottom));

    private static float InnerRadius(float radius, float a, float b) =>
        MathF.Max(0.0f, radius - MathF.Max(a, b));

    private static CornerRadii Grown(CornerRadii r, float by) => new CornerRadii(
        GrowRadius(r.TopLeft, by), GrowRadius(r.TopRight, by), GrowRadius(r.BottomRight, by),
        GrowRadius(r.BottomLeft, by));

    private static float GrowRadius(float radius, float by) =>
        (radius > 0.0f) ? MathF.Max(0.0f, radius + by) : 0.0f;

    /// Where the middle of a side's band meets a corner's straight run; a square corner is the
    /// corner itself.
    private static Float2 RunEnd(Float2 c, Float2 inward, float radius, float w, bool horizontal)
    {
        float off = w * 0.5f;
        float run = (radius > off) ? radius : 0.0f;
        return horizontal
            ? new Float2(c.X + (inward.X * run), c.Y + (inward.Y * off))
            : new Float2(c.X + (inward.X * off), c.Y + (inward.Y * run));
    }

    /// The half-way point of a corner's arc down the middle of a band `w` wide.
    private static Float2 ArcHalfway(Float2 c, Float2 inward, float radius, float w)
    {
        float rc = radius - (w * 0.5f);
        Float2 centre = new Float2(c.X + (inward.X * radius), c.Y + (inward.Y * radius));
        return new Float2(centre.X - (inward.X * rc * 0.70710678f),
            centre.Y - (inward.Y * rc * 0.70710678f));
    }

    /// How a run of `length` lays out tiles `tile` long: stretched (one, the whole run), rounded
    /// (a whole number, stretched to fit) or repeated (centred, with a part tile at each end).
    private static void TileLayout(BorderImageRepeat mode, float length, float tile,
        out float size, out float start, out int count)
    {
        if ((mode == BorderImageRepeat.Stretch) || (tile <= 0.5f))
        {
            size = length;
            start = 0.0f;
            count = 1;
            return;
        }

        if (mode == BorderImageRepeat.Round)
        {
            count = (int)MathF.Max(1.0f, (int)((length / tile) + 0.5f));
            size = length / count;
            start = 0.0f;
            return;
        }

        size = tile;

        // Centred: a part tile at each end.
        count = (int)(length / tile) + 2;
        start = (length - (tile * count)) * 0.5f;
    }

    /// An SVG layer: sized and placed as an image of its own size is, drawn as paths, the part
    /// past the box clipped off.
    private static void DrawSvgLayer(VGContext canvas, BoxLayer layer, Rectangle rect)
    {
        float w = (layer.Svg!.Width > 0.0f) ? layer.Svg.Width : rect.Width;
        float h = (layer.Svg.Height > 0.0f) ? layer.Svg.Height : rect.Height;
        Rectangle placed = PlaceImageLayer(layer, rect, w, h);
        if ((placed.Width <= 0.0f) || (placed.Height <= 0.0f))
        {
            return;
        }

        bool spills = (placed.X < rect.X) || (placed.Y < rect.Y)
            || ((placed.X + placed.Width) > (rect.X + rect.Width))
            || ((placed.Y + placed.Height) > (rect.Y + rect.Height));
        if (spills)
        {
            canvas.PushClipRect(rect);
        }

        SVGRenderer.Render(canvas, layer.Svg, placed);
        if (spills)
        {
            canvas.PopClip();
        }
    }

    /// A gradient's stops onto a VG fill's: spread over the span when it repeats.
    private static void AddStops(BoxGradient g, bool repeating, float from, float to,
        List<GradientStop> outStops)
    {
        foreach (GradientStop stop in g.Stops)
        {
            outStops.Add(new GradientStop(
                repeating ? ((stop.Offset - from) / (to - from)) : stop.Offset, stop.Color));
        }
    }

    /// An image layer sized and placed in the box, the part outside it cut off, its source
    /// cropped to match, so nothing spills past the box or its corners.
    private void DrawImageLayer(VGContext canvas, BoxLayer layer, Rectangle rect)
    {
        // A sprite.
        bool region = (layer.Source.Width > 0.0f) && (layer.Source.Height > 0.0f);
        float iw = region ? layer.Source.Width : layer.Image!.Width;
        float ih = region ? layer.Source.Height : layer.Image!.Height;
        float ix = region ? layer.Source.X : 0.0f;
        float iy = region ? layer.Source.Y : 0.0f;

        Rectangle placed = PlaceImageLayer(layer, rect, iw, ih);
        if ((placed.Width <= 0.0f) || (placed.Height <= 0.0f))
        {
            return;
        }

        Rectangle shown = Rectangle.Intersect(placed, rect);
        if ((shown.Width <= 0.0f) || (shown.Height <= 0.0f))
        {
            return;
        }

        Rectangle source = new Rectangle(
            ix + ((shown.X - placed.X) / placed.Width * iw),
            iy + ((shown.Y - placed.Y) / placed.Height * ih),
            shown.Width / placed.Width * iw,
            shown.Height / placed.Height * ih);

        if ((Radii.TopLeft > 0.0f) || (Radii.TopRight > 0.0f) || (Radii.BottomRight > 0.0f)
            || (Radii.BottomLeft > 0.0f))
        {
            canvas.DrawImageRounded(layer.Image, shown, source, Radii);
        }
        else
        {
            canvas.DrawImage(layer.Image, shown, source, Color.White);
        }
    }

    /// A border with dashed or dotted sides, drawn as browsers draw one. Each side is a path down
    /// the middle of its band: from the half-way point of its first corner's arc, along its edge,
    /// to the half-way point of the next; a square corner is the corner itself. Its dashes or dots
    /// are fitted to that length, so it starts and ends on one; dots are as long as the border is
    /// wide with gaps as long, round from 3 wide. Each side is kept to its trapezoid, so sides of
    /// different styles or colours meet on the corner's diagonal.
    private void DrawLinedBorder(VGContext canvas, Rectangle rect)
    {
        float[] widths = [BorderWidths.Top, BorderWidths.Right, BorderWidths.Bottom,
            BorderWidths.Left];
        Color[] colors = [BorderColors.Top, BorderColors.Right, BorderColors.Bottom,
            BorderColors.Left];
        BorderLine[] lines = [BorderLines[0], BorderLines[1], BorderLines[2], BorderLines[3]];

        float l = rect.X;
        float t = rect.Y;
        float r = rect.X + rect.Width;
        float b = rect.Y + rect.Height;

        // The corners clockwise from the top left, and each side between corners i and i + 1.
        float[] radii = [Radii.TopLeft, Radii.TopRight, Radii.BottomRight, Radii.BottomLeft];

        // Each side's own region: its outer edge, and the corners' diagonals, outer corner through
        // inner corner, carried far enough in to hold the corner arcs' halves.
        float deepest = 0.0f;
        float thinnest = 1.0e9f;
        for (int k = 0; k < 4; k++)
        {
            deepest = MathF.Max(deepest, radii[k] + widths[k]);
            if (widths[k] > 0.0f)
            {
                thinnest = MathF.Min(thinnest, widths[k]);
            }
        }

        float reach = MathF.Min(
            MathF.Max(1.0f, deepest / MathF.Max(thinnest, 0.5f)),
            0.5f * MathF.Min(rect.Width, rect.Height) / MathF.Max(thinnest, 0.5f));
        float il = l + (widths[3] * reach);
        float it = t + (widths[0] * reach);
        float ir = r - (widths[1] * reach);
        float ib = b - (widths[2] * reach);

        // Side i's trapezoid is shapes[i * 4] to shapes[i * 4 + 3].
        Float2[] shapes =
        [
            new Float2(l, t), new Float2(r, t), new Float2(ir, it), new Float2(il, it),
            new Float2(r, t), new Float2(r, b), new Float2(ir, ib), new Float2(ir, it),
            new Float2(r, b), new Float2(l, b), new Float2(il, ib), new Float2(ir, ib),
            new Float2(l, b), new Float2(l, t), new Float2(il, it), new Float2(il, ib),
        ];

        Float2[] corners =
            [new Float2(l, t), new Float2(r, t), new Float2(r, b), new Float2(l, b)];

        // A corner's centre is inside it.
        Float2[] inward =
        [
            new Float2(1.0f, 1.0f), new Float2(-1.0f, 1.0f), new Float2(-1.0f, -1.0f),
            new Float2(1.0f, -1.0f),
        ];

        for (int i = 0; i < 4; i++)
        {
            if ((widths[i] <= 0.0f) || (colors[i].A <= 0.0f))
            {
                continue;
            }

            float w = widths[i];
            int c0 = i;
            int c1 = (i + 1) % 4;
            bool horizontal = (i % 2) == 0;

            // The side's path, with its length.
            PathBuilder path = new PathBuilder();
            float length = 0.0f;
            float rc0 = radii[c0] - (w * 0.5f);
            float rc1 = radii[c1] - (w * 0.5f);
            Float2 runStart = RunEnd(corners[c0], inward[c0], radii[c0], w, horizontal);
            Float2 runEnd = RunEnd(corners[c1], inward[c1], radii[c1], w, horizontal);

            if (rc0 > 0.0f)
            {
                path.MoveTo(ArcHalfway(corners[c0], inward[c0], radii[c0], w));
                path.ArcTo(rc0, rc0, 0.0f, false, true, runStart);
                length += rc0 * Eighth;
            }
            else
            {
                path.MoveTo(runStart);
            }

            path.LineTo(runEnd);
            length += MathF.Max(MathF.Abs(runEnd.X - runStart.X),
                MathF.Abs(runEnd.Y - runStart.Y));

            if (rc1 > 0.0f)
            {
                path.ArcTo(rc1, rc1, 0.0f, false, true,
                    ArcHalfway(corners[c1], inward[c1], radii[c1], w));
                length += rc1 * Eighth;
            }

            // Its pattern, fitted.
            StrokeStyle style = new StrokeStyle(w);
            float[] dash = [0.0f, 0.0f];
            int dashes = 0;
            if ((lines[i] != BorderLine.Solid) && (length > 0.0f))
            {
                bool round = (lines[i] == BorderLine.Dotted) && (w >= 3.0f);
                float piece = (lines[i] == BorderLine.Dashed) ? (3.0f * w) : (round ? 0.0f : w);
                float gap = (lines[i] == BorderLine.Dashed)
                    ? (2.0f * w)
                    : (round ? (2.0f * w) : w);
                float n = MathF.Max(1.0f, (int)(((length + gap) / (piece + gap)) + 0.5f));
                if ((n > 1.0f) && (length > piece))
                {
                    dash[0] = MathF.Max(piece, 0.001f);
                    dash[1] = MathF.Max((length - (piece * n)) / (n - 1.0f), 0.001f);
                    dashes = 2;
                }

                if (round)
                {
                    style.Cap = VGLineCap.Round;
                }
            }

            PathBuilder trapezoid = new PathBuilder();
            trapezoid.MoveTo(shapes[i * 4]);
            for (int k = 1; k < 4; k++)
            {
                trapezoid.LineTo(shapes[(i * 4) + k]);
            }

            trapezoid.Close();

            canvas.PushClipPath(trapezoid.ToPath());
            canvas.StrokePath(path.ToPath(), colors[i], style, dash.AsSpan(0, dashes));
            canvas.PopClipPath();
        }
    }

    /// The border image: nine pieces of the image, or its region, into the box, corners as they
    /// are cut, edges and the middle stretched, repeated or rounded along. An SVG's pieces come
    /// from the picture baked at the size its corners land, when the host bakes, a textured quad
    /// each; until then, and without a baker, each is the document drawn as paths.
    private void DrawSkin(DrawContext ctx, Rectangle rect)
    {
        VGContext canvas = ctx.VG;
        Rectangle src;
        if ((Skin.Source.Width > 0.0f) && (Skin.Source.Height > 0.0f))
        {
            src = Skin.Source;
        }
        else if (Skin.Image != null)
        {
            src = new Rectangle(0.0f, 0.0f, Skin.Image.Width, Skin.Image.Height);
        }
        else
        {
            src = new Rectangle(0.0f, 0.0f, Skin.Svg!.Width, Skin.Svg.Height);
        }

        float[] borders = [BorderWidths.Top, BorderWidths.Right, BorderWidths.Bottom,
            BorderWidths.Left];
        float[] w = new float[4];
        for (int i = 0; i < 4; i++)
        {
            w[i] = (Skin.Width[i] >= 0.0f) ? Skin.Width[i] : borders[i];
        }

        // Widths too big for the box shrink together, which is CSS's rule.
        float fitX = (((w[1] + w[3]) > rect.Width) && ((w[1] + w[3]) > 0.0f))
            ? (rect.Width / (w[1] + w[3]))
            : 1.0f;
        float fitY = (((w[0] + w[2]) > rect.Height) && ((w[0] + w[2]) > 0.0f))
            ? (rect.Height / (w[0] + w[2]))
            : 1.0f;
        float fit = MathF.Min(fitX, fitY);
        for (int i = 0; i < 4; i++)
        {
            w[i] *= fit;
        }

        float[] s =
        [
            MathF.Min(Skin.Slice[0], src.Height), MathF.Min(Skin.Slice[1], src.Width),
            MathF.Min(Skin.Slice[2], src.Height), MathF.Min(Skin.Slice[3], src.Width),
        ];

        ImageData? baked = (Skin.Svg != null) ? BakedSkin(ctx, w, s) : null;
        if (baked != null)
        {
            // The baked picture's pixels stand in for the document's units.
            float px = baked.Width / Skin.Svg!.Width;
            float py = baked.Height / Skin.Svg.Height;
            src = new Rectangle(0.0f, 0.0f, baked.Width, baked.Height);
            s[0] *= py;
            s[2] *= py;
            s[1] *= px;
            s[3] *= px;
        }

        // Columns and rows, of the box and of the image.
        float[] dx = [rect.X, rect.X + w[3], rect.X + rect.Width - w[1], rect.X + rect.Width];
        float[] dy = [rect.Y, rect.Y + w[0], rect.Y + rect.Height - w[2], rect.Y + rect.Height];
        float[] sx = [src.X, src.X + s[3], src.X + src.Width - s[1], src.X + src.Width];
        float[] sy = [src.Y, src.Y + s[0], src.Y + src.Height - s[2], src.Y + src.Height];

        for (int row = 0; row < 3; row++)
        {
            for (int col = 0; col < 3; col++)
            {
                if ((row == 1) && (col == 1) && !Skin.Fill)
                {
                    continue;
                }

                Rectangle d = new Rectangle(dx[col], dy[row], dx[col + 1] - dx[col],
                    dy[row + 1] - dy[row]);
                Rectangle piece = new Rectangle(sx[col], sy[row], sx[col + 1] - sx[col],
                    sy[row + 1] - sy[row]);
                if ((d.Width <= 0.0f) || (d.Height <= 0.0f) || (piece.Width <= 0.0f)
                    || (piece.Height <= 0.0f))
                {
                    continue;
                }

                // An edge's tile is as tall, or as wide, as the edge, its length scaled alike.
                BorderImageRepeat along = (col == 1) ? Skin.RepeatX : BorderImageRepeat.Stretch;
                BorderImageRepeat down = (row == 1) ? Skin.RepeatY : BorderImageRepeat.Stretch;
                float tileW = (col == 1)
                    ? (piece.Width * ((row == 1)
                        ? ((w[0] > 0.0f) ? (w[0] / MathF.Max(s[0], 1.0f)) : 1.0f)
                        : (d.Height / piece.Height)))
                    : d.Width;
                float tileH = (row == 1)
                    ? (piece.Height * ((col == 1)
                        ? ((w[3] > 0.0f) ? (w[3] / MathF.Max(s[3], 1.0f)) : 1.0f)
                        : (d.Width / piece.Width)))
                    : d.Height;

                DrawTiled(canvas, d, piece, along, down, tileW, tileH, baked);
            }
        }
    }

    /// The SVG skin baked at its corners' scale, each border width over its slice, the largest so
    /// no corner is magnified, in device pixels; null when there is no baker, it is not baked yet,
    /// asking having queued it, or it would be larger than a bake is allowed.
    private ImageData? BakedSkin(DrawContext ctx, float[] w, float[] s)
    {
        IPictureBaker? baker = ctx.PictureBaker;
        if ((baker == null) || (Skin.Svg!.Width <= 0.0f) || (Skin.Svg.Height <= 0.0f))
        {
            return null;
        }

        float scale = 0.0f;
        for (int i = 0; i < 4; i++)
        {
            if (s[i] > 0.0f)
            {
                scale = MathF.Max(scale, w[i] / s[i]);
            }
        }

        scale = ((scale > 0.0f) ? scale : 1.0f) * ctx.DeviceScale;
        float width = MathF.Ceiling(Skin.Svg.Width * scale);
        float height = MathF.Ceiling(Skin.Svg.Height * scale);
        if ((width < 1.0f) || (height < 1.0f) || (width > LargestBake) || (height > LargestBake))
        {
            return null;
        }

        return baker.Baked(Skin.Svg, (uint)width, (uint)height);
    }

    /// `piece` of the skin's image over `d`: stretched, or tiled at `tileW` by `tileH`, repeat
    /// being centred and cut at the ends, round a whole number stretched to fit.
    private void DrawTiled(VGContext canvas, Rectangle d, Rectangle piece,
        BorderImageRepeat along, BorderImageRepeat down, float tileW, float tileH,
        ImageData? baked)
    {
        TileLayout(along, d.Width, tileW, out float tw, out float x0, out int nx);
        TileLayout(down, d.Height, tileH, out float th, out float y0, out int ny);

        for (int j = 0; j < ny; j++)
        {
            for (int i = 0; i < nx; i++)
            {
                Rectangle tile = new Rectangle(d.X + x0 + (tw * i), d.Y + y0 + (th * j), tw, th);
                Rectangle shown = Rectangle.Intersect(tile, d);
                if ((shown.Width <= 0.0f) || (shown.Height <= 0.0f))
                {
                    continue;
                }

                Rectangle part = new Rectangle(
                    piece.X + ((shown.X - tile.X) / tw * piece.Width),
                    piece.Y + ((shown.Y - tile.Y) / th * piece.Height),
                    shown.Width / tw * piece.Width,
                    shown.Height / th * piece.Height);

                if (Skin.Image != null)
                {
                    canvas.DrawImage(Skin.Image, shown, part, Color.White);
                }
                else if (baked != null)
                {
                    canvas.DrawImagePremultiplied(baked, shown, part);
                }
                else
                {
                    DrawSvgPart(canvas, shown, part);
                }
            }
        }
    }

    /// `part` of the skin's SVG, in its units, into `shown`: the whole document scaled and placed
    /// so that part lands there, clipped to it.
    private void DrawSvgPart(VGContext canvas, Rectangle shown, Rectangle part)
    {
        SVGDocument? svg = Skin.Svg;
        if (svg == null)
        {
            return;
        }

        float sx = shown.Width / part.Width;
        float sy = shown.Height / part.Height;
        canvas.PushClipRect(shown);
        SVGRenderer.Render(canvas, svg, new Rectangle(
            shown.X - (part.X * sx), shown.Y - (part.Y * sy),
            svg.Width * sx, svg.Height * sy));
        canvas.PopClip();
    }

    private void DrawLayer(VGContext canvas, BoxLayer layer, Rectangle rect)
    {
        if (layer.IsImage)
        {
            if (layer.Image != null)
            {
                DrawImageLayer(canvas, layer, rect);
            }
            else if (layer.Svg != null)
            {
                DrawSvgLayer(canvas, layer, rect);
            }

            return;
        }

        BoxGradient g = layer.Gradient;
        if (g.Stops.Count < 2)
        {
            return;
        }

        PathBuilder shape = new PathBuilder();
        ShapeBuilder.BuildRoundedRect(rect, Radii, shape);
        Path path = shape.ToPath();

        Float2 center = new Float2(rect.X + (rect.Width * 0.5f), rect.Y + (rect.Height * 0.5f));

        // A repeating gradient repeats the span of its stops, as CSS has it, and VG repeats its
        // whole line: the line is cut to the stops' span (linear: its ends; radial: its radius,
        // from the centre) and the stops spread over it.
        float first = g.Repeating ? g.Stops[0].Offset : 0.0f;
        float last = g.Repeating ? g.Stops[^1].Offset : 1.0f;
        bool repeating = g.Repeating && ((last - first) > 1.0e-4f);

        switch (g.Kind)
        {
            case BoxGradientKind.Linear:
            {
                // CSS's gradient line: through the centre at the angle, 0 up and clockwise, as
                // long as the box's extent along it, so the corners take the end colours.
                Float2 dir = new Float2(MathF.Sin(g.Angle), -MathF.Cos(g.Angle));
                float half = (MathF.Abs(rect.Width * dir.X) + MathF.Abs(rect.Height * dir.Y))
                    * 0.5f;
                Float2 start = center - (dir * half);
                Float2 line = dir * (2.0f * half);

                VGLinearGradientFill linearFill = new VGLinearGradientFill(
                    start + (line * first), start + (line * last));
                AddStops(g, repeating, first, last, linearFill.Stops);
                linearFill.Spread = repeating ? VGGradientSpread.Repeat : VGGradientSpread.Pad;
                canvas.FillPath(path, linearFill);
                break;
            }

            case BoxGradientKind.Radial:
            {
                // Its ending shape at its centre, sized by its extent as CSS sizes it.
                Float2 at = new Float2(g.CenterX.Resolve(rect.Width), g.CenterY.Resolve(rect.Height));
                Float2 radii = BoxGradient.RadialRadii(g.Circle, g.Extent, at,
                    new Float2(rect.Width, rect.Height));
                if ((radii.X < 1e-4f) || (radii.Y < 1e-4f))
                {
                    break; // a shape of no size: CSS draws the last stop's colour; nothing here
                }

                // The radius ends at the last stop; the stops keep their distance from the centre.
                VGRadialGradientFill radialFill = new VGRadialGradientFill(
                    new Float2(rect.X + at.X, rect.Y + at.Y), radii.X * last);
                radialFill.RadiusY = radii.Y * last;
                AddStops(g, repeating, 0.0f, last, radialFill.Stops);
                radialFill.Spread = repeating ? VGGradientSpread.Repeat : VGGradientSpread.Pad;
                canvas.FillPath(path, radialFill);
                break;
            }

            case BoxGradientKind.Conic:
            {
                // CSS's conic 0 points up; VG's measures from the x axis, both clockwise on
                // screen.
                VGConicGradientFill conicFill = new VGConicGradientFill(center,
                    g.Angle - 1.57079632679f);
                foreach (GradientStop stop in g.Stops)
                {
                    conicFill.AddStop(stop.Offset, stop.Color);
                }

                canvas.FillPath(path, conicFill);
                break;
            }

            default:
                break;
        }
    }
}

/// A border line per side: top, right, bottom, left, as the Beef's `BorderLine[4]` was. An inline
/// array rather than four named members, because callers index it (`box.BorderLines[0] = Dashed`)
/// and because it has to stay a value inside the box.
[System.Runtime.CompilerServices.InlineArray(4)]
public struct BorderLines
{
    private BorderLine m_element;
}

/// How a sheet styles one of a widget's parts (`slider::thumb`, `checkbox::box`): a box and an
/// opacity, each aspect only where the sheet gives it. A widget draws a part from its own look, a
/// NodeBox with its colour, radii, outline and glow, with the sheet's aspects over it.
public partial class PartStyle
{
    public NodeBox Box { get; } = new NodeBox();

    public float Opacity { get; set; } = 1.0f;

    /// background-color or background-image.
    public bool HasBackground { get; set; }

    /// A border's width or style.
    public bool HasBorderWidth { get; set; }

    public bool HasBorderColor { get; set; }

    public bool HasRadii { get; set; }

    public bool HasShadows { get; set; }

    /// Its `color`: what a part that is text draws in, such as a code editor's keyword.
    public Color TextColor { get; set; }

    public bool HasColor { get; set; }

    /// Its `width` and `height` in pixels, where the sheet gives them: a part the widget sizes
    /// itself, a slider's track thickness or its thumb, takes them over its own.
    public float Width { get; set; }

    public float Height { get; set; }

    public bool HasWidth { get; set; }

    public bool HasHeight { get; set; }

    /// Copies `other` deeply.
    public void Set(PartStyle other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(other, this))
        {
            return;
        }

        Box.Set(other.Box);
        Opacity = other.Opacity;
        HasBackground = other.HasBackground;
        HasBorderWidth = other.HasBorderWidth;
        HasBorderColor = other.HasBorderColor;
        HasRadii = other.HasRadii;
        HasShadows = other.HasShadows;
        TextColor = other.TextColor;
        HasColor = other.HasColor;
        Width = other.Width;
        Height = other.Height;
        HasWidth = other.HasWidth;
        HasHeight = other.HasHeight;
    }

    /// The sheet's aspects written over `own`, a part's own look, changed in place.
    public void Over(NodeBox own)
    {
        ArgumentNullException.ThrowIfNull(own);

        if (HasBackground)
        {
            own.BackgroundColor = Box.BackgroundColor;
            own.SetLayers(Box.Layers);
        }

        if (HasBorderWidth)
        {
            own.BorderWidths = Box.BorderWidths;
            own.BorderColors = Box.BorderColors;
        }
        else if (HasBorderColor)
        {
            own.BorderColors = Box.BorderColors;
        }

        if (HasRadii)
        {
            own.Radii = Box.Radii;
        }

        if (HasShadows)
        {
            own.Shadows.Clear();
            own.Shadows.AddRange(Box.Shadows);
        }
    }

    /// Draws the part over `rect`: its own look with the sheet's over it, at the sheet's opacity.
    /// `own` is left as it is.
    public void Draw(DrawContext ctx, Rect rect, NodeBox own)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        if (Opacity <= 0.0f)
        {
            return;
        }

        NodeBox area = new NodeBox();
        area.Set(own);
        Over(area);

        if (Opacity < 1.0f)
        {
            ctx.PushOpacity(Opacity);
        }

        area.DrawUnder(ctx, rect, false);

        if (Opacity < 1.0f)
        {
            ctx.PopOpacity();
        }
    }
}
