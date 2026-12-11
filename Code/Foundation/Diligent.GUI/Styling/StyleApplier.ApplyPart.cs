using System;

namespace Diligent.GUI;

// A pseudo-element style applied to a widget part, such as slider::thumb, checkbox::box or
// window::title.
//
// EVERY ASPECT IS MARKED WHERE THE SHEET GIVES IT, and that is the whole difference from
// ApplyStyle. A part has no unstyled values to fall back to and no slots to pin, because it is not
// a node: it is a piece of a widget's own drawing. So the part style carries a flag per aspect, and
// the widget draws its own look wherever the flag is clear. Without the flags a sheet that set only
// a thumb's colour would blank its border, its radii and its shadows.
//
// A BORDER'S WIDTH IS MARKED BY ITS WIDTH *OR* ITS STYLE, since `border-style: none` changes the
// drawn width to nothing without naming a width at all.
//
// width AND height ARE TAKEN ONLY AS LENGTHS, never as auto or a keyword: a part is drawn at a size
// the widget decides unless the sheet gives a definite one, and `auto` means exactly "the widget
// decides".

public static partial class StyleApplier
{
    /// Applies a resolved pseudo-element style to a widget part: its box properties, opacity and
    /// colour. See the file comment on the marking.
    public static void ApplyPartStyle(UINode node, ReadOnlySpan<char> part, ResolvedStyle input) =>
        ApplyPartStyle(node, part, input, null, new LengthContext());

    public static void ApplyPartStyle(UINode node, ReadOnlySpan<char> part, ResolvedStyle input,
        ResourceProvider? resources) =>
        ApplyPartStyle(node, part, input, resources, new LengthContext());

    public static void ApplyPartStyle(UINode node, ReadOnlySpan<char> part, ResolvedStyle input,
        ResourceProvider? resources, LengthContext lengths)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(input);

        ResolvedStyle style = input;
        if (!input.IsFinalized)
        {
            ResolvedStyle settledCopy = new ResolvedStyle();
            settledCopy.Set(input);
            settledCopy.Finalize();
            style = settledCopy;
        }

        PartStyle partStyle = new PartStyle();
        StyleApplierDetail.BuildBox(node, style, resources, lengths, partStyle.Box);

        partStyle.HasBackground = style.Has("background-color")
            || style.Has("background-image");

        // A width or a style: see the file comment.
        partStyle.HasBorderWidth = Any(StyleApplierDetail.BorderWidths)
            || Any(StyleApplierDetail.BorderStyles);
        partStyle.HasBorderColor = Any(StyleApplierDetail.BorderColors);
        partStyle.HasRadii = Any(StyleApplierDetail.BorderRadii);
        partStyle.HasShadows = style.Has("box-shadow");

        StyleValue? o = style.Value("opacity");
        if (o != null)
        {
            partStyle.Opacity = o.Number;
        }

        StyleValue? c = style.Value("color");
        if ((c != null) && (c.Kind == StyleValueKind.ColorValue))
        {
            partStyle.TextColor = c.ColorValue;
            partStyle.HasColor = true;
        }

        // Lengths only, never auto. See the file comment.
        StyleValue? w = style.Value("width");
        if ((w != null) && (w.Kind == StyleValueKind.Length))
        {
            partStyle.Width = Diligent.Core.Math.Max(0.0f,
                StyleApplierDetail.PixelsOf(w, lengths, 0.0f, 0.0f));
            partStyle.HasWidth = true;
        }

        StyleValue? h = style.Value("height");
        if ((h != null) && (h.Kind == StyleValueKind.Length))
        {
            partStyle.Height = Diligent.Core.Math.Max(0.0f,
                StyleApplierDetail.PixelsOf(h, lengths, 0.0f, 0.0f));
            partStyle.HasHeight = true;
        }

        node.SetPartStyle(part, partStyle);

        bool Any(string[] names)
        {
            foreach (string n in names)
            {
                if (style.Has(n))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
