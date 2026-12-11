using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.VG;

namespace Diligent.GUI;

// The box's pieces read from a sheet: gradients, blend modes, border images, and a background
// layer's size and position.
//
// A BORDER IMAGE'S `/` IS SPACED OUT BEFORE TOKENISING, and only at the top level, because a `/`
// inside a url() belongs to the path. That one pass is what lets the rest of the parse be a flat
// walk over space-separated tokens with a section counter, rather than a grammar.
//
// A BARE NUMBER IN A BORDER-IMAGE WIDTH MEANS A MULTIPLE OF THE BORDER'S WIDTH, and it has to be
// told apart from a length by looking at the characters: the length parser would read "6px" as 6
// and lose the unit. The multiple is smuggled through as a value at or below -2 and settled
// against the real border widths at the end, which is the Beef's trick and worth keeping, since
// the four widths are not known until the slices are.
//
// A SLICE IS A PERCENTAGE OF THE IMAGE, not of the box, and the top and bottom take its HEIGHT
// while the left and right take its width. CSS's initial slice is 100%, which is what an omitted
// slice becomes.
//
// ONE TO FOUR VALUES SPREAD AS MARGINS DO: one to all four sides, two as vertical then
// horizontal, three with the left taking the right's.
//
// background-size AND background-position EACH DEFAULT THEIR SECOND AXIS DIFFERENTLY: a size with
// one value leaves the height auto, while a position with one value centres the other axis. Both
// are CSS, and neither follows from the other.

internal static partial class StyleApplierDetail
{
    public static void ToBoxGradient(GradientValue g, BoxGradient outGradient)
    {
        ArgumentNullException.ThrowIfNull(g);
        ArgumentNullException.ThrowIfNull(outGradient);

        outGradient.Kind = (g.Kind == GradientKind.Linear)
            ? BoxGradientKind.Linear
            : ((g.Kind == GradientKind.Radial)
                ? BoxGradientKind.Radial
                : BoxGradientKind.Conic);
        outGradient.Angle = g.Angle;
        outGradient.Repeating = g.Repeating;

        List<GradientStopValue> settled = [];
        StyleValues.SettleStops(g.Stops, settled);
        foreach (GradientStopValue stop in settled)
        {
            outGradient.Stops.Add(new GradientStop(stop.Position, stop.StopColor));
        }
    }

    /// mix-blend-mode: the blends VG composites, plus-lighter being additive; another is normal.
    public static VGBlendMode BlendModeOf(ReadOnlySpan<char> keyword) => keyword switch
    {
        "multiply" => VGBlendMode.Multiply,
        "screen" => VGBlendMode.Screen,
        "plus-lighter" => VGBlendMode.Additive,
        _ => VGBlendMode.Normal,
    };

    public static bool AnyBoxProperty(ResolvedStyle style)
    {
        ArgumentNullException.ThrowIfNull(style);

        foreach (ResolvedProperty p in style.Properties)
        {
            ReadOnlySpan<char> n = p.Name;
            if (n.Equals("background-color", StringComparison.Ordinal)
                || n.Equals("background-image", StringComparison.Ordinal)
                || n.Equals("box-shadow", StringComparison.Ordinal)
                || n.Equals("filter", StringComparison.Ordinal)
                || n.Equals("backdrop-filter", StringComparison.Ordinal)
                || n.Equals("mix-blend-mode", StringComparison.Ordinal)
                || n.Equals("text-shadow", StringComparison.Ordinal)
                || n.Equals("text-outline", StringComparison.Ordinal)
                || n.Equals("text-glow", StringComparison.Ordinal)
                || n.Equals("background-size", StringComparison.Ordinal)
                || n.Equals("background-position", StringComparison.Ordinal)
                || ((n.Length > 7) && n[..7].Equals("border-", StringComparison.Ordinal)))
            {
                return true;
            }
        }

        return false;
    }

    /// An image's path and, after `#xywh=`, the region of it to draw, as Media Fragments write
    /// one; with no region, all of it.
    public static ReadOnlySpan<char> ImagePath(ReadOnlySpan<char> url, out Rectangle region)
    {
        region = default;

        const string Fragment = "#xywh=";
        for (int i = 0; i + Fragment.Length <= url.Length; i++)
        {
            if (!url.Slice(i, Fragment.Length).Equals(Fragment, StringComparison.Ordinal))
            {
                continue;
            }

            ReadOnlySpan<char> rest = url[(i + Fragment.Length)..];
            Span<float> v = stackalloc float[4];
            int n = 0;
            List<Range> parts = [];
            ParseUtil.SplitTopLevel(rest, ',', parts);
            foreach (Range r in parts)
            {
                float? number = CSSValues.ParseLength(ParseUtil.Trim(rest[r]));
                if (number.HasValue && (n < 4))
                {
                    v[n++] = number.Value;
                }
            }

            if (n == 4)
            {
                region = new Rectangle(v[0], v[1], v[2], v[3]);
            }

            return url[..i];
        }

        return url;
    }

    /// border-image: a url, one to four slices, an optional fill, optional widths and outsets
    /// after slashes, and one or two repeat keywords. See the file comment.
    public static void ParseBorderImage(ReadOnlySpan<char> value, ResourceProvider? resources,
        LengthContext lengths, BorderWidths borders, ref BorderImage outImage)
    {
        // A top-level '/' parted from what touches it; one in a url() is the path's.
        System.Text.StringBuilder spacedText = new System.Text.StringBuilder();
        int depth = 0;
        foreach (char c in value)
        {
            depth += (c == '(') ? 1 : 0;
            if ((c == ')') && (depth > 0))
            {
                depth--;
            }

            if ((c == '/') && (depth == 0))
            {
                spacedText.Append(" / ");
            }
            else
            {
                spacedText.Append(c);
            }
        }

        string spaced = spacedText.ToString();
        ReadOnlySpan<char> source = default;
        Span<float> slice = stackalloc float[4];
        int slices = 0;
        Span<bool> sliceIsPercent = stackalloc bool[4];
        Span<float> width = stackalloc float[4] { -1.0f, -1.0f, -1.0f, -1.0f };
        int widths = 0;
        Span<BorderImageRepeat> repeats = stackalloc BorderImageRepeat[2]
        {
            BorderImageRepeat.Stretch, BorderImageRepeat.Stretch,
        };
        int repeatCount = 0;

        // 0 slices, 1 widths, 2 outsets.
        int section = 0;

        Span<float> borderOf = stackalloc float[4]
        {
            borders.Top, borders.Right, borders.Bottom, borders.Left,
        };

        List<Range> tokens = [];
        ParseUtil.SplitTopLevel(spaced, ' ', tokens);
        foreach (Range tr in tokens)
        {
            ReadOnlySpan<char> token = spaced.AsSpan()[tr];

            if (ParseUtil.SplitFunction(token, out Range name, out Range arguments)
                && token[name].Equals("url", StringComparison.Ordinal))
            {
                source = ParseUtil.Trim(token[arguments]);
                if ((source.Length >= 2) && ((source[0] == '"') || (source[0] == '\''))
                    && (source[^1] == source[0]))
                {
                    source = source[1..^1];
                }
            }
            else if (token.Equals("/", StringComparison.Ordinal))
            {
                section++;
            }
            else if (token.Equals("fill", StringComparison.Ordinal))
            {
                outImage.Fill = true;
            }
            else if (token.Equals("stretch", StringComparison.Ordinal)
                || token.Equals("repeat", StringComparison.Ordinal)
                || token.Equals("round", StringComparison.Ordinal)
                || token.Equals("space", StringComparison.Ordinal))
            {
                if (repeatCount < 2)
                {
                    repeats[repeatCount++] = token.Equals("stretch", StringComparison.Ordinal)
                        ? BorderImageRepeat.Stretch
                        : (token.Equals("round", StringComparison.Ordinal)
                            ? BorderImageRepeat.Round
                            : BorderImageRepeat.Repeat);
                }
            }
            else if ((section == 0) && (slices < 4))
            {
                bool percent = (token.Length > 1) && (token[^1] == '%');
                float? n = CSSValues.ParseLength(percent ? token[..^1] : token);
                if (n.HasValue)
                {
                    sliceIsPercent[slices] = percent;
                    slice[slices++] = n.Value;
                }
            }
            else if ((section == 1) && (widths < 4))
            {
                // A bare number means a multiple of the border's width. See the file comment.
                bool plain = token.Length != 0;
                foreach (char c in token)
                {
                    plain = plain && (ParseUtil.IsDigit(c) || (c == '.') || (c == '-')
                        || (c == '+'));
                }

                float? n = plain ? CSSValues.ParseLength(token) : null;
                if (n.HasValue)
                {
                    width[widths] = -2.0f - n.Value;
                }
                else
                {
                    LengthValue? l = CSSValues.ParseLengthValue(token);
                    if (l.HasValue)
                    {
                        width[widths] = CSSValues.ResolveLengthValue(l.Value, lengths, 0.0f);
                    }
                }

                widths++;
            }
        }

        if ((source.Length == 0) || (resources == null))
        {
            return;
        }

        float iw;
        float ih;
        if (ResourceProvider.IsSvgSource(source))
        {
            // By its name or written inline: sliced in its own units.
            outImage.Svg = resources.Svg(source);
            if ((outImage.Svg == null) || (outImage.Svg.Width <= 0.0f)
                || (outImage.Svg.Height <= 0.0f))
            {
                // A picture of no size has nothing to slice.
                outImage.Svg = null;
                return;
            }

            iw = outImage.Svg.Width;
            ih = outImage.Svg.Height;
        }
        else
        {
            ReadOnlySpan<char> path = ImagePath(source, out Rectangle region);
            outImage.Image = resources.LoadImage(path);
            if (outImage.Image == null)
            {
                return;
            }

            outImage.Source = region;
            iw = (region.Width > 0.0f) ? region.Width : outImage.Image.Width;
            ih = (region.Width > 0.0f) ? region.Height : outImage.Image.Height;
        }

        if (slices == 0)
        {
            // CSS's initial slice: 100%.
            slices = 1;
            slice[0] = 100.0f;
            sliceIsPercent[0] = true;
        }

        Spread(slice, slices);
        Spread(sliceIsPercent, slices);
        for (int i = 0; i < 4; i++)
        {
            outImage.Slice[i] = sliceIsPercent[i]
                ? slice[i] * (((i % 2) == 0) ? ih : iw) * 0.01f
                : slice[i];
        }

        if (widths > 0)
        {
            Spread(width, widths);
            for (int i = 0; i < 4; i++)
            {
                outImage.Width[i] = (width[i] <= -2.0f)
                    ? (-2.0f - width[i]) * borderOf[i]
                    : width[i];
            }
        }

        outImage.RepeatX = repeats[0];
        outImage.RepeatY = (repeatCount > 1) ? repeats[1] : repeats[0];
    }

    /// One axis of a layer's size or position: a length, a percentage, or, where `allowAuto`,
    /// auto.
    public static LayerLength? ParseLayerLength(ReadOnlySpan<char> t, LengthContext lengths,
        bool allowAuto)
    {
        if (t.Equals("auto", StringComparison.Ordinal))
        {
            return allowAuto ? new LayerLength(0.0f, 0.0f, true) : null;
        }

        LengthValue? l = CSSValues.ParseLengthValue(t);
        if (!l.HasValue)
        {
            return null;
        }

        return new LayerLength(CSSValues.ResolveLengthValue(l.Value, lengths, 0.0f),
            l.Value.PercentPart, false);
    }

    /// background-size for one layer: cover, contain, or one or two of a length, a percentage of
    /// the box, and auto. With one given the height is auto. See the file comment.
    public static void ParseLayerSize(ReadOnlySpan<char> t, LengthContext lengths,
        BoxLayer outLayer)
    {
        ArgumentNullException.ThrowIfNull(outLayer);

        if (t.Equals("cover", StringComparison.Ordinal)
            || t.Equals("contain", StringComparison.Ordinal))
        {
            outLayer.Size = t.Equals("cover", StringComparison.Ordinal)
                ? LayerSize.Cover
                : LayerSize.Contain;
            return;
        }

        List<Range> parts = [];
        ParseUtil.SplitTopLevel(t, ' ', parts);
        if ((parts.Count == 0) || (parts.Count > 2))
        {
            return;
        }

        LayerLength? w = ParseLayerLength(t[parts[0]], lengths, true);
        LayerLength? h = (parts.Count > 1)
            ? ParseLayerLength(t[parts[1]], lengths, true)
            : new LayerLength(0.0f, 0.0f, true);
        if (!w.HasValue || !h.HasValue)
        {
            return;
        }

        outLayer.Size = (w.Value.Auto && h.Value.Auto)
            ? LayerSize.Auto
            : LayerSize.Lengths;
        outLayer.Width = w.Value;
        outLayer.Height = h.Value;
    }

    /// background-position for one layer: one or two of left, center, right, top, bottom, a
    /// length and a percentage of the room left over. With one given the other is centred.
    public static void ParseLayerPosition(ReadOnlySpan<char> t, LengthContext lengths,
        BoxLayer outLayer)
    {
        ArgumentNullException.ThrowIfNull(outLayer);

        List<Range> parts = [];
        ParseUtil.SplitTopLevel(t, ' ', parts);
        if ((parts.Count == 0) || (parts.Count > 2))
        {
            return;
        }

        LayerLength x = new LayerLength(0.0f, 50.0f, false);
        LayerLength y = new LayerLength(0.0f, 50.0f, false);
        bool xSet = false;

        for (int i = 0; i < parts.Count; i++)
        {
            ReadOnlySpan<char> p = t[parts[i]];
            if (p.Equals("left", StringComparison.Ordinal)
                || p.Equals("right", StringComparison.Ordinal))
            {
                x = new LayerLength(0.0f,
                    p.Equals("left", StringComparison.Ordinal) ? 0.0f : 100.0f, false);
                xSet = true;
            }
            else if (p.Equals("top", StringComparison.Ordinal)
                || p.Equals("bottom", StringComparison.Ordinal))
            {
                y = new LayerLength(0.0f,
                    p.Equals("top", StringComparison.Ordinal) ? 0.0f : 100.0f, false);
            }
            else if (p.Equals("center", StringComparison.Ordinal))
            {
                continue;
            }
            else
            {
                LayerLength? l = ParseLayerLength(p, lengths, false);
                if (!l.HasValue)
                {
                    return;
                }

                if ((i == 0) && !xSet)
                {
                    x = l.Value;
                    xSet = true;
                }
                else
                {
                    y = l.Value;
                }
            }
        }

        outLayer.X = x;
        outLayer.Y = y;
    }

    /// One to four values, as margins take them: top, right, bottom, left.
    private static void Spread(Span<float> v, int count)
    {
        if (count == 1)
        {
            v[1] = v[0];
            v[2] = v[0];
            v[3] = v[0];
        }
        else if (count == 2)
        {
            v[2] = v[0];
            v[3] = v[1];
        }
        else if (count == 3)
        {
            v[3] = v[1];
        }
    }

    private static void Spread(Span<bool> v, int count)
    {
        if (count == 1)
        {
            v[1] = v[0];
            v[2] = v[0];
            v[3] = v[0];
        }
        else if (count == 2)
        {
            v[2] = v[0];
            v[3] = v[1];
        }
        else if (count == 3)
        {
            v[3] = v[1];
        }
    }
}
