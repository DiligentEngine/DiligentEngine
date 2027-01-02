using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.VG;

namespace Diligent.GUI;

// The node's box built from a sheet's box properties, in pixels.
//
// background-size AND background-position ARE COMMA LISTS, one per layer, and the LAST is repeated
// for every layer past it. That is CSS's rule, and it is why both are indexed with a clamp rather
// than matched one to one against the layers.
//
// A LAYER THAT DID NOT LOAD IS DROPPED, not kept empty. With no resource provider, or no such
// image, there is nothing to draw and an empty layer would cost a draw call for nothing.
//
// A COLOUR LAYER ABOVE THE BOTTOM IS SKIPPED, because CSS has no such thing: `background-color` is
// one colour under every layer, so a colour appearing as a second layer is a sheet error rather
// than something to honour.
//
// A BORDER WHOSE STYLE IS none OR hidden DRAWS NOTHING WHATEVER ITS WIDTH, which is why the width
// is read only once the style says it is drawn. double, groove, ridge, inset and outset all fall
// back to solid: the engine draws three line kinds.
//
// RADII TAKE A PERCENTAGE OF THE BOX'S SMALLER SIDE, so a percentage radius on a long thin box
// does not run past its short side.
//
// BLURS IN SEQUENCE ADD AS VARIANCES, not as radii. A blur of a blur is a blur of the root of the
// squares' sum, so the filters are summed squared and rooted once at the end; adding the sigmas
// would over-blur badly.
//
// EACH TEXT EFFECT RECORDS THAT IT WAS SET, EVEN WHEN EMPTY. The set flags are what let a sheet
// turn an inherited effect OFF: `text-shadow: none` has no shadows to copy, but saying the
// property was set is what replaces the inherited one with nothing.

internal static partial class StyleApplierDetail
{
    /// The node's box from the sheet's box properties, in pixels, into `nodeBox`.
    public static void BuildBox(UINode node, ResolvedStyle style, ResourceProvider? resources,
        LengthContext lengths, NodeBox nodeBox)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(style);
        ArgumentNullException.ThrowIfNull(nodeBox);

        StyleValue? background = style.Value("background-color");
        if (background != null)
        {
            nodeBox.BackgroundColor = background.ColorValue;
        }

        BuildLayers(style, resources, lengths, nodeBox);
        BuildBorders(style, lengths, nodeBox);

        // A border image over the border's widths.
        string skin = style.Get("border-image");
        if ((skin.Length != 0) && !string.Equals(skin, "none", StringComparison.Ordinal))
        {
            BorderImage image = nodeBox.Skin;
            ParseBorderImage(skin, resources, lengths, nodeBox.BorderWidths, ref image);
            nodeBox.Skin = image;
        }

        // Radii: a percentage of the box's smaller side. See the file comment.
        Float2 size = node.Size;
        float percentBase = Diligent.Core.Math.Min(size.X, size.Y);
        nodeBox.Radii = new CornerRadii(
            PixelsOf(style.Value("border-top-left-radius"), lengths, percentBase, 0.0f),
            PixelsOf(style.Value("border-top-right-radius"), lengths, percentBase, 0.0f),
            PixelsOf(style.Value("border-bottom-right-radius"), lengths, percentBase, 0.0f),
            PixelsOf(style.Value("border-bottom-left-radius"), lengths, percentBase, 0.0f));

        StyleValue? shadows = style.Value("box-shadow");
        if (shadows != null)
        {
            foreach (ShadowValue s in shadows.Shadows)
            {
                nodeBox.Shadows.Add(new BoxShadow
                {
                    Offset = new Float2(CSSValues.ResolveLengthValue(s.OffsetX, lengths),
                        CSSValues.ResolveLengthValue(s.OffsetY, lengths)),
                    Blur = CSSValues.ResolveLengthValue(s.Blur, lengths),
                    Spread = CSSValues.ResolveLengthValue(s.Spread, lengths),
                    ShadowColor = s.ShadowColor,
                    Inset = s.Inset,
                });
            }
        }

        nodeBox.FilterBlur = BlurOf(style, lengths, "filter");
        nodeBox.BackdropBlur = BlurOf(style, lengths, "backdrop-filter");
        BuildFilterColor(style, lengths, nodeBox);

        StyleValue? blend = style.Value("mix-blend-mode");
        if (blend != null)
        {
            nodeBox.BlendMode = BlendModeOf(blend.Keyword);
        }

        BuildTextEffects(style, lengths, nodeBox);
    }

    private static void BuildLayers(ResolvedStyle style, ResourceProvider? resources,
        LengthContext lengths, NodeBox nodeBox)
    {
        StyleValue? layers = style.Value("background-image");
        if (layers == null)
        {
            return;
        }

        // See the file comment on the comma lists.
        string sizeText = style.Get("background-size");
        List<Range> sizes = [];
        ParseUtil.SplitTopLevel(sizeText, ',', sizes);

        string positionText = style.Get("background-position");
        List<Range> positions = [];
        ParseUtil.SplitTopLevel(positionText, ',', positions);

        int index = 0;
        foreach (BackgroundLayer layer in layers.Layers)
        {
            int at = index++;
            if (layer.Kind == BackgroundKind.Image)
            {
                BoxLayer outLayer = new BoxLayer { IsImage = true };

                // An SVG by its name or written inline: paths, drawn at the size it fills.
                ReadOnlySpan<char> path = layer.Image;
                bool svg = ResourceProvider.IsSvgSource(path);
                if ((resources != null) && svg)
                {
                    outLayer.Svg = resources.Svg(path);
                }
                else if (resources != null)
                {
                    // Also a region or a sprite atlas's frame, drawn as cut, untrimmed.
                    if (resources.Raster(path, out SpriteImage picture))
                    {
                        outLayer.Image = picture.Sheet;
                        outLayer.Source = picture.Region;
                    }
                }

                if ((outLayer.Image == null) && (outLayer.Svg == null))
                {
                    // Not loaded: no provider, or no such image. See the file comment.
                    continue;
                }

                if (sizes.Count != 0)
                {
                    ParseLayerSize(
                        ParseUtil.Trim(sizeText.AsSpan()[sizes[Diligent.Core.Math.Min(at, sizes.Count - 1)]]),
                        lengths, outLayer);
                }

                if (positions.Count != 0)
                {
                    ParseLayerPosition(
                        ParseUtil.Trim(
                            positionText.AsSpan()[positions[Diligent.Core.Math.Min(at, positions.Count - 1)]]),
                        lengths, outLayer);
                }

                nodeBox.Layers.Add(outLayer);
            }
            else if (layer.Kind == BackgroundKind.Gradient)
            {
                BoxLayer outLayer = new BoxLayer();
                ToBoxGradient(layer.Gradient, lengths, outLayer.Gradient);
                nodeBox.Layers.Add(outLayer);
            }

            // A colour layer above the bottom is not CSS: skipped. See the file comment.
        }
    }

    private static void BuildBorders(ResolvedStyle style, LengthContext lengths, NodeBox nodeBox)
    {
        BorderWidths widths = nodeBox.BorderWidths;
        BorderColors colors = nodeBox.BorderColors;

        Side(style, lengths, "top", out float w, out Color c, out BorderLine line);
        widths.Top = w;
        colors.Top = c;
        nodeBox.BorderLines[0] = line;

        Side(style, lengths, "right", out w, out c, out line);
        widths.Right = w;
        colors.Right = c;
        nodeBox.BorderLines[1] = line;

        Side(style, lengths, "bottom", out w, out c, out line);
        widths.Bottom = w;
        colors.Bottom = c;
        nodeBox.BorderLines[2] = line;

        Side(style, lengths, "left", out w, out c, out line);
        widths.Left = w;
        colors.Left = c;
        nodeBox.BorderLines[3] = line;

        nodeBox.BorderWidths = widths;
        nodeBox.BorderColors = colors;
    }

    /// One side's border. See the file comment on none and hidden.
    private static void Side(ResolvedStyle style, LengthContext lengths,
        ReadOnlySpan<char> sideName, out float width, out Color color, out BorderLine line)
    {
        string side = sideName.ToString();
        StyleValue? styleValue = style.Value($"border-{side}-style");
        ReadOnlySpan<char> lineStyle = (styleValue != null) ? styleValue.Keyword : "none";
        bool drawn = !lineStyle.Equals("none", StringComparison.Ordinal)
            && !lineStyle.Equals("hidden", StringComparison.Ordinal);

        width = drawn
            ? Diligent.Core.Math.Max(0.0f,
                PixelsOf(style.Value($"border-{side}-width"), lengths, 0.0f, 3.0f))
            : 0.0f;

        // double, groove and the rest fall back to solid.
        line = lineStyle.Equals("dashed", StringComparison.Ordinal)
            ? BorderLine.Dashed
            : (lineStyle.Equals("dotted", StringComparison.Ordinal)
                ? BorderLine.Dotted
                : BorderLine.Solid);

        StyleValue? c = style.Value($"border-{side}-color");
        color = (c != null) ? c.ColorValue : new Color(0.0f, 0.0f, 0.0f, 1.0f);
    }

    /// Blurs in sequence add as variances. See the file comment.
    private static float BlurOf(ResolvedStyle style, LengthContext lengths,
        ReadOnlySpan<char> name)
    {
        float variance = 0.0f;
        StyleValue? filters = style.Value(name);
        if (filters != null)
        {
            foreach (FilterFunction f in filters.Filters)
            {
                if (f.Kind == FilterKind.Blur)
                {
                    float sigma = CSSValues.ResolveLengthValue(f.Amount, lengths);
                    variance += sigma * sigma;
                }
            }
        }

        return MathF.Sqrt(variance);
    }

    /// The colour functions, in their order, as one matrix: a blur commutes with them, so where it
    /// stands in the list does not matter. opacity() is the layer's opacity. The first
    /// drop-shadow() is drawn under the filtered picture; the colour functions after it filter its
    /// colour too, as they filter the shadow in CSS (later drop shadows are not drawn).
    private static void BuildFilterColor(ResolvedStyle style, LengthContext lengths,
        NodeBox nodeBox)
    {
        nodeBox.FilterColor = VGColorMatrix.Identity;
        nodeBox.FilterOpacity = 1.0f;
        nodeBox.FilterShadow = default;
        StyleValue? filters = style.Value("filter");
        if (filters == null)
        {
            return;
        }

        bool shadowed = false;
        VGColorMatrix afterShadow = VGColorMatrix.Identity;
        foreach (FilterFunction f in filters.Filters)
        {
            if (f.Kind == FilterKind.Opacity)
            {
                nodeBox.FilterOpacity *= f.Number;
            }
            else if ((f.Kind == FilterKind.DropShadow) && !shadowed)
            {
                shadowed = true;
                nodeBox.FilterShadow = new VGDropShadow
                {
                    Offset = new Float2(CSSValues.ResolveLengthValue(f.Shadow.OffsetX, lengths),
                        CSSValues.ResolveLengthValue(f.Shadow.OffsetY, lengths)),
                    Blur = CSSValues.ResolveLengthValue(f.Shadow.Blur, lengths),
                    Color = f.Shadow.ShadowColor,
                };
            }

            VGColorMatrix step = ColorMatrixOf(f);
            nodeBox.FilterColor = nodeBox.FilterColor.Then(step);
            if (shadowed)
            {
                afterShadow = afterShadow.Then(step);
            }
        }

        if (shadowed)
        {
            nodeBox.FilterShadow.Color = afterShadow.Apply(nodeBox.FilterShadow.Color);
        }
    }

    /// A filter function's colour matrix: the identity for those that are not one.
    private static VGColorMatrix ColorMatrixOf(FilterFunction f) => f.Kind switch
    {
        FilterKind.Brightness => VGColorMatrix.Brightness(f.Number),
        FilterKind.Contrast => VGColorMatrix.Contrast(f.Number),
        FilterKind.Grayscale => VGColorMatrix.Grayscale(f.Number),
        FilterKind.HueRotate => VGColorMatrix.HueRotate(f.Number),
        FilterKind.Invert => VGColorMatrix.Invert(f.Number),
        FilterKind.Saturate => VGColorMatrix.Saturate(f.Number),
        FilterKind.Sepia => VGColorMatrix.Sepia(f.Number),
        _ => VGColorMatrix.Identity,
    };

    /// Each text effect set, none included, replaces the inherited one. See the file comment.
    private static void BuildTextEffects(ResolvedStyle style, LengthContext lengths,
        NodeBox nodeBox)
    {
        StyleValue? textShadow = style.Value("text-shadow");
        if (textShadow != null)
        {
            nodeBox.TextEffectsSet |= NodeBox.TextShadowBit;
            if (textShadow.Shadows.Count != 0)
            {
                ShadowValue s = textShadow.Shadows[0];
                TextEffects effects = nodeBox.TextEffects;
                effects.ShadowOffset = new Float2(
                    CSSValues.ResolveLengthValue(s.OffsetX, lengths),
                    CSSValues.ResolveLengthValue(s.OffsetY, lengths));
                effects.ShadowBlur = CSSValues.ResolveLengthValue(s.Blur, lengths);
                effects.ShadowColor = s.ShadowColor;
                nodeBox.TextEffects = effects;
            }
        }

        StyleValue? textOutline = style.Value("text-outline");
        if (textOutline != null)
        {
            nodeBox.TextEffectsSet |= NodeBox.TextOutlineBit;
            if (textOutline.Shadows.Count != 0)
            {
                TextEffects effects = nodeBox.TextEffects;
                effects.OutlineWidth =
                    CSSValues.ResolveLengthValue(textOutline.Shadows[0].Spread, lengths);
                effects.OutlineColor = textOutline.Shadows[0].ShadowColor;
                nodeBox.TextEffects = effects;
            }
        }

        StyleValue? textGlow = style.Value("text-glow");
        if (textGlow != null)
        {
            nodeBox.TextEffectsSet |= NodeBox.TextGlowBit;
            if (textGlow.Shadows.Count != 0)
            {
                TextEffects effects = nodeBox.TextEffects;
                effects.GlowRadius =
                    CSSValues.ResolveLengthValue(textGlow.Shadows[0].Blur, lengths);
                effects.GlowColor = textGlow.Shadows[0].ShadowColor;
                nodeBox.TextEffects = effects;
            }
        }
    }
}
