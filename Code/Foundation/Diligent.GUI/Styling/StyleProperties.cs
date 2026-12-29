using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Core;

namespace Diligent.GUI;

// The CSS properties the GUI knows, as one table instead of a chain of string compares: each
// property's name, how its value parses into a typed StyleValue, and the shorthands that expand
// into longhands (`border` into twelve, `border-radius` into four) so the cascade works per
// longhand, as CSS's does. A property the table does not name may still reach a widget: a
// reflected property that declares its CSS name takes it, parsed by its type, so a library's
// widget gets CSS for its own properties with no applier code.
//
// FINDSTYLEPROPERTY RETURNS A VALUE, NOT A POINTER. The Beef handed back a
// `StylePropertySpec*` into the static table so a caller could read its fields without copying;
// here it is a `StylePropertySpec?`, which copies four fields, two of them string references. The
// table is immutable, so nothing is lost but the aliasing, and the alternative would have been
// unsafe code in a path that runs once per declaration.

public enum StyleValueKind : byte
{
    /// Not parsed: an unknown property's text, or a custom property.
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

    /// transform-origin, as two lengths.
    Origin,

    /// background-image.
    Layers,

    /// filter, backdrop-filter.
    Filters,
}

/// A declaration's value once parsed. A class, not a struct: it owns its keyword and its lists,
/// the background layers among them. Set copies another one deeply.
public partial class StyleValue
{
    public StyleValueKind Kind { get; set; } = StyleValueKind.None;

    public float Number { get; set; }

    public LengthValue Length { get; set; } = new LengthValue();

    public Color ColorValue { get; set; }

    public string Keyword { get; set; } = string.Empty;

    public List<ShadowValue> Shadows { get; } = [];

    public List<TransformFunction> Transforms { get; } = [];

    public LengthValue OriginX { get; set; } = new LengthValue(50.0f, LengthUnit.Percent);

    public LengthValue OriginY { get; set; } = new LengthValue(50.0f, LengthUnit.Percent);

    public List<BackgroundLayer> Layers { get; } = [];

    public List<FilterFunction> Filters { get; } = [];

    /// Makes this a copy of `other`, its text and lists included.
    public void Set(StyleValue other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(other, this))
        {
            return;
        }

        Kind = other.Kind;
        Number = other.Number;
        Length = other.Length;
        ColorValue = other.ColorValue;
        Keyword = other.Keyword;

        Shadows.Clear();
        Shadows.AddRange(other.Shadows);
        Transforms.Clear();
        Transforms.AddRange(other.Transforms);

        OriginX = other.OriginX;
        OriginY = other.OriginY;

        // The layers are classes, so a copy of the list would share them: each is copied, as the
        // Beef did when it owned them.
        Layers.Clear();
        foreach (BackgroundLayer layer in other.Layers)
        {
            BackgroundLayer copy = new BackgroundLayer();
            copy.Set(layer);
            Layers.Add(copy);
        }

        Filters.Clear();
        Filters.AddRange(other.Filters);
    }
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

    /// A Filters value of blurs only.
    BackdropFilters,

    // A width and an optional colour, as a Shadows value with the width as the spread.
    TextOutline,

    // A radius and an optional colour, as a Shadows value with the radius as the blur.
    TextGlow,

    /// Kept as written: font-family, transition, animation.
    Text,

    /// A length or percentage, or auto, fit-content, min-content, max-content or none, which are
    /// a Keyword.
    Size,
}

/// A row of the property table. Its text is literals', never owned.
public partial struct StylePropertySpec
{
    public StylePropertySpec(string name, StyleGrammar grammar, string? initial = null,
        bool inherited = false)
    {
        Name = name;
        Grammar = grammar;
        Initial = initial;
        Inherited = inherited;
    }

    public string Name { get; }

    public StyleGrammar Grammar { get; }

    /// CSS's initial value, what `initial` sets; null means the node's own value. A property no
    /// rule sets returns to the node's own value, not to this.
    public string? Initial { get; }

    /// Inherited, as CSS's is: a node the sheet sets none for takes its parent's.
    public bool Inherited { get; }
}

/// One longhand a declaration sets.
public partial class StyleLonghand
{
    public StyleLonghand()
    {
    }

    public StyleLonghand(ReadOnlySpan<char> name, ReadOnlySpan<char> text)
    {
        Name = new string(name);
        Text = new string(text);
    }

    public string Name { get; set; } = string.Empty;

    public string Text { get; set; } = string.Empty;
}

/// The property table, the value parser and the shorthand expander. The Beef's static block.
public static class StyleProperties
{
    /// The shorthands ExpandStyleShorthand expands, by name, the four border sides spelled out. A
    /// value holding var() is expanded only after the cascade substitutes it, so a check made
    /// before then (a sheet's names, a markup attribute) knows a shorthand by its name alone.
    public static readonly string[] StyleShorthands =
    [
        "border", "border-top", "border-right", "border-bottom", "border-left", "border-width",
        "border-color", "border-style", "border-radius", "padding", "padding-inline", "margin",
        "margin-inline", "inset", "inset-inline", "overflow", "gap", "flex", "flex-flow",
        "transition", "animation", "background",
    ];

    /// A longhand that changes only how a node is painted where it already is: never its place,
    /// its size or how far its drawing reaches, so animating one out of view asks for no frames.
    public static bool IsPaintOnlyStyleProperty(ReadOnlySpan<char> name)
    {
        foreach (string p in StylePropertiesDetail.PaintOnly)
        {
            if (name.Equals(p, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// The longhands the GUI knows.
    public static ReadOnlySpan<StylePropertySpec> AllStyleProperties() =>
        StylePropertiesDetail.Properties;

    /// A longhand the GUI knows, by name; null for one it does not.
    public static StylePropertySpec? FindStyleProperty(ReadOnlySpan<char> name)
    {
        foreach (StylePropertySpec spec in StylePropertiesDetail.Properties)
        {
            if (name.Equals(spec.Name, StringComparison.Ordinal))
            {
                return spec;
            }
        }

        return null;
    }

    /// Whether `name` is a shorthand ExpandStyleShorthand expands, whatever its value.
    public static bool IsStyleShorthand(ReadOnlySpan<char> name)
    {
        foreach (string shorthand in StyleShorthands)
        {
            if (name.Equals(shorthand, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// `text` as a value of `grammar`, into `outValue`; false when it does not parse.
    public static bool ParseStyleValue(StyleGrammar grammar, ReadOnlySpan<char> text,
        StyleValue outValue)
    {
        ArgumentNullException.ThrowIfNull(outValue);

        ReadOnlySpan<char> v = ParseUtil.Trim(text);
        switch (grammar)
        {
            case StyleGrammar.Number:
            {
                // A plain number, or a percentage of one, so `opacity: 50%` is 0.5; a unit is no
                // number.
                bool percent = (v.Length > 1) && (v[^1] == '%');
                ReadOnlySpan<char> digits = percent ? v[..^1] : v;
                for (int i = 0; i < digits.Length; i++)
                {
                    char ch = digits[i];
                    if (((ch >= 'a') && (ch <= 'z')) || ((ch >= 'A') && (ch <= 'Z'))
                        || (ch == '%'))
                    {
                        return false;
                    }
                }

                float? n = CSSValues.ParseLength(digits);
                if (n.HasValue)
                {
                    outValue.Kind = StyleValueKind.Number;
                    outValue.Number = percent ? (n.Value * 0.01f) : n.Value;
                    return true;
                }

                return false;
            }

            case StyleGrammar.Length:
            {
                LengthValue? l = CSSValues.ParseLengthValue(v);
                if (l.HasValue)
                {
                    outValue.Kind = StyleValueKind.Length;
                    outValue.Length = l.Value;
                    return true;
                }

                return false;
            }

            case StyleGrammar.Color:
            {
                Color? c = CSSValues.ParseColor(v);
                if (c.HasValue)
                {
                    outValue.Kind = StyleValueKind.ColorValue;
                    outValue.ColorValue = c.Value;
                    return true;
                }

                return false;
            }

            case StyleGrammar.Size:
            {
                LengthValue? size = CSSValues.ParseLengthValue(v);
                if (size.HasValue)
                {
                    outValue.Kind = StyleValueKind.Length;
                    outValue.Length = size.Value;
                    return true;
                }

                if (v.Equals("auto", StringComparison.Ordinal)
                    || v.Equals("fit-content", StringComparison.Ordinal)
                    || v.Equals("min-content", StringComparison.Ordinal)
                    || v.Equals("max-content", StringComparison.Ordinal)
                    || v.Equals("none", StringComparison.Ordinal))
                {
                    outValue.Kind = StyleValueKind.Keyword;
                    outValue.Keyword = new string(v);
                    return true;
                }

                return false;
            }

            case StyleGrammar.Keyword:
            case StyleGrammar.Text:
                if (v.Length == 0)
                {
                    return false;
                }

                outValue.Kind = StyleValueKind.Keyword;
                outValue.Keyword = new string(v);
                return true;

            case StyleGrammar.Shadows:
            {
                List<ShadowValue> shadows = [];
                if (StyleValues.ParseShadows(v, shadows))
                {
                    outValue.Kind = StyleValueKind.Shadows;
                    outValue.Shadows.Clear();
                    outValue.Shadows.AddRange(shadows);
                    return true;
                }

                return false;
            }

            case StyleGrammar.Transforms:
            {
                List<TransformFunction> transforms = [];
                if (StyleValues.ParseTransforms(v, transforms))
                {
                    outValue.Kind = StyleValueKind.Transforms;
                    outValue.Transforms.Clear();
                    outValue.Transforms.AddRange(transforms);
                    return true;
                }

                return false;
            }

            case StyleGrammar.Origin:
            {
                TransformOriginValue? o = StyleValues.ParseTransformOrigin(v);
                if (o.HasValue)
                {
                    outValue.Kind = StyleValueKind.Origin;
                    outValue.OriginX = o.Value.X;
                    outValue.OriginY = o.Value.Y;
                    return true;
                }

                return false;
            }

            case StyleGrammar.Layers:
            {
                List<BackgroundLayer> layers = [];
                if (StyleValues.ParseBackgroundLayers(v, layers))
                {
                    outValue.Kind = StyleValueKind.Layers;
                    outValue.Layers.Clear();
                    outValue.Layers.AddRange(layers);
                    return true;
                }

                return false;
            }

            case StyleGrammar.TextOutline:
            case StyleGrammar.TextGlow:
            {
                List<ShadowValue> effects = [];
                if (StyleValues.ParseTextEffectShadow(v, grammar == StyleGrammar.TextOutline,
                    effects))
                {
                    outValue.Kind = StyleValueKind.Shadows;
                    outValue.Shadows.Clear();
                    outValue.Shadows.AddRange(effects);
                    return true;
                }

                return false;
            }

            case StyleGrammar.Filters:
            case StyleGrammar.BackdropFilters:
            {
                List<FilterFunction> filters = [];
                if (StyleValues.ParseFilters(v, filters, grammar == StyleGrammar.Filters))
                {
                    outValue.Kind = StyleValueKind.Filters;
                    outValue.Filters.Clear();
                    outValue.Filters.AddRange(filters);
                    return true;
                }

                return false;
            }

            default:
                return false;
        }
    }

    /// The longhands `name: text` sets, added to `outLonghands`: itself when it is one, its
    /// longhands when it is a shorthand (border, border by side, border-width, border-color,
    /// border-style, border-radius, padding, margin, margin-inline, padding-inline, inset-inline,
    /// inset, overflow, gap, flex, flex-flow, background, transition, animation). False when a
    /// shorthand's value does not parse.
    public static bool ExpandStyleShorthand(ReadOnlySpan<char> name, ReadOnlySpan<char> text,
        List<StyleLonghand> outLonghands)
    {
        ArgumentNullException.ThrowIfNull(outLonghands);

        ReadOnlySpan<char> value = ParseUtil.Trim(text);

        if (name.Equals("border", StringComparison.Ordinal))
        {
            if (!StylePropertiesDetail.SplitBorder(value, out string w, out string s,
                out string c))
            {
                return false;
            }

            foreach (string side in StylePropertiesDetail.Sides)
            {
                StylePropertiesDetail.Push(outLonghands, $"border-{side}-width", w);
                StylePropertiesDetail.Push(outLonghands, $"border-{side}-style", s);
                StylePropertiesDetail.Push(outLonghands, $"border-{side}-color", c);
            }

            return true;
        }

        foreach (string side in StylePropertiesDetail.Sides)
        {
            if (name.Equals($"border-{side}", StringComparison.Ordinal))
            {
                if (!StylePropertiesDetail.SplitBorder(value, out string w, out string s,
                    out string c))
                {
                    return false;
                }

                StylePropertiesDetail.Push(outLonghands, $"border-{side}-width", w);
                StylePropertiesDetail.Push(outLonghands, $"border-{side}-style", s);
                StylePropertiesDetail.Push(outLonghands, $"border-{side}-color", c);
                return true;
            }
        }

        if (name.Equals("border-width", StringComparison.Ordinal))
        {
            return StylePropertiesDetail.SidesOf(value, "border-", "-width", outLonghands);
        }

        if (name.Equals("border-color", StringComparison.Ordinal))
        {
            return StylePropertiesDetail.SidesOf(value, "border-", "-color", outLonghands);
        }

        if (name.Equals("border-style", StringComparison.Ordinal))
        {
            return StylePropertiesDetail.SidesOf(value, "border-", "-style", outLonghands);
        }

        if (name.Equals("padding", StringComparison.Ordinal))
        {
            return StylePropertiesDetail.SidesOf(value, "padding-", string.Empty, outLonghands);
        }

        if (name.Equals("inset", StringComparison.Ordinal))
        {
            return StylePropertiesDetail.SidesOf(value, string.Empty, string.Empty, outLonghands);
        }

        if (name.Equals("margin", StringComparison.Ordinal))
        {
            return StylePropertiesDetail.SidesOf(value, "margin-", string.Empty, outLonghands);
        }

        if (name.Equals("overflow", StringComparison.Ordinal)
            || name.Equals("gap", StringComparison.Ordinal))
        {
            // One value for both axes, or two: overflow's x then y, gap's row then column.
            List<Range> parts = [];
            ParseUtil.SplitTopLevel(value, ' ', parts);
            if ((parts.Count == 0) || (parts.Count > 2))
            {
                return false;
            }

            bool overflow = name.Equals("overflow", StringComparison.Ordinal);
            StylePropertiesDetail.Push(outLonghands, overflow ? "overflow-x" : "row-gap",
                value[parts[0]]);
            StylePropertiesDetail.Push(outLonghands, overflow ? "overflow-y" : "column-gap",
                value[parts[^1]]);
            return true;
        }

        if (name.Equals("flex", StringComparison.Ordinal))
        {
            // none, auto, grow, grow and shrink, grow shrink and basis, grow and basis, or basis.
            List<Range> parts = [];
            ParseUtil.SplitTopLevel(value, ' ', parts);

            string grow = "0";
            string shrink = "1";
            string basis = "auto";

            if ((parts.Count == 1)
                && value[parts[0]].Equals("none", StringComparison.Ordinal))
            {
                shrink = "0";
            }
            else if ((parts.Count == 1)
                && value[parts[0]].Equals("auto", StringComparison.Ordinal))
            {
                grow = "1";
            }
            else
            {
                // A unitless number is grow, then shrink; anything else is the basis.
                int numbers = 0;
                foreach (Range at in parts)
                {
                    ReadOnlySpan<char> part = value[at];
                    if (StylePropertiesDetail.PlainNumber(part) && (numbers == 0))
                    {
                        grow = new string(part);

                        // `flex: 1` grows from nothing.
                        basis = "0px";
                        numbers++;
                    }
                    else if (StylePropertiesDetail.PlainNumber(part) && (numbers == 1))
                    {
                        shrink = new string(part);
                        numbers++;
                    }
                    else
                    {
                        basis = new string(part);
                    }
                }
            }

            StylePropertiesDetail.Push(outLonghands, "flex-grow", grow);
            StylePropertiesDetail.Push(outLonghands, "flex-shrink", shrink);
            StylePropertiesDetail.Push(outLonghands, "flex-basis", basis);
            return true;
        }

        if (name.Equals("flex-flow", StringComparison.Ordinal))
        {
            List<Range> parts = [];
            ParseUtil.SplitTopLevel(value, ' ', parts);
            foreach (Range at in parts)
            {
                ReadOnlySpan<char> part = value[at];
                bool wrap = part.Equals("wrap", StringComparison.Ordinal)
                    || part.Equals("nowrap", StringComparison.Ordinal)
                    || part.Equals("wrap-reverse", StringComparison.Ordinal);
                StylePropertiesDetail.Push(outLonghands,
                    wrap ? "flex-wrap" : "flex-direction", part);
            }

            return true;
        }

        if (name.Equals("margin-inline", StringComparison.Ordinal)
            || name.Equals("padding-inline", StringComparison.Ordinal)
            || name.Equals("inset-inline", StringComparison.Ordinal))
        {
            // The inline start, then the end, one value serving for both.
            List<Range> parts = [];
            ParseUtil.SplitTopLevel(value, ' ', parts);
            if ((parts.Count == 0) || (parts.Count > 2))
            {
                return false;
            }

            string stem = new string(name);
            StylePropertiesDetail.Push(outLonghands, stem + "-start", value[parts[0]]);
            StylePropertiesDetail.Push(outLonghands, stem + "-end", value[parts[^1]]);
            return true;
        }

        if (name.Equals("border-radius", StringComparison.Ordinal))
        {
            List<string> parts = [];
            if (!StylePropertiesDetail.SideTexts(value, parts))
            {
                return false;
            }

            for (int k = 0; k < 4; k++)
            {
                StylePropertiesDetail.Push(outLonghands,
                    $"border-{StylePropertiesDetail.Corners[k]}-radius", parts[k]);
            }

            return true;
        }

        if (name.Equals("transition", StringComparison.Ordinal)
            || name.Equals("animation", StringComparison.Ordinal))
        {
            List<string> names = [];
            List<string> values = [];
            if (name.Equals("transition", StringComparison.Ordinal))
            {
                Motion.ExpandTransition(value, names, values);
            }
            else
            {
                Motion.ExpandAnimation(value, names, values);
            }

            for (int i = 0; i < names.Count; i++)
            {
                StylePropertiesDetail.Push(outLonghands, names[i], values[i]);
            }

            return true;
        }

        if (name.Equals("background", StringComparison.Ordinal))
        {
            // Layers, the bottom one possibly a colour: the colour to background-color, the rest,
            // or none, to background-image.
            List<Range> layers = [];
            ParseUtil.SplitTopLevel(value, ',', layers);
            if (layers.Count == 0)
            {
                return false;
            }

            string color = "transparent";
            int imageCount = layers.Count;
            if (CSSValues.ParseColor(value[layers[^1]]).HasValue)
            {
                color = new string(value[layers[^1]]);
                imageCount--;
            }

            StringBuilder images = new StringBuilder();
            for (int k = 0; k < imageCount; k++)
            {
                if (k > 0)
                {
                    images.Append(", ");
                }

                images.Append(value[layers[k]]);
            }

            StylePropertiesDetail.Push(outLonghands, "background-color", color);
            StylePropertiesDetail.Push(outLonghands, "background-image",
                (imageCount == 0) ? "none" : images.ToString());
            return true;
        }

        StylePropertiesDetail.Push(outLonghands, name, value);
        return true;
    }
}

/// What StyleProperties keeps out of the public surface: the table and the shorthands' pieces.
internal static partial class StylePropertiesDetail
{
    public static readonly string[] PaintOnly =
    [
        "opacity", "color", "background-color", "background-image", "border-top-color",
        "border-right-color", "border-bottom-color", "border-left-color", "caret-color",
        "accent-color",
    ];

    public static readonly string[] Sides = ["top", "right", "bottom", "left"];

    public static readonly string[] Corners =
        ["top-left", "top-right", "bottom-right", "bottom-left"];

    /// The longhands, 114 of them. The Beef sized this array by hand and so would not have caught
    /// a row added without one; what the suite asks of it is that every name is unique and that
    /// every shorthand's expansion names rows that are in here.
    public static readonly StylePropertySpec[] Properties =
    [
        new StylePropertySpec("opacity", StyleGrammar.Number, "1"),
        new StylePropertySpec("width", StyleGrammar.Size, "auto"),
        new StylePropertySpec("height", StyleGrammar.Size, "auto"),
        new StylePropertySpec("min-width", StyleGrammar.Size, "auto"),
        new StylePropertySpec("min-height", StyleGrammar.Size, "auto"),
        new StylePropertySpec("max-width", StyleGrammar.Size, "none"),
        new StylePropertySpec("max-height", StyleGrammar.Size, "none"),
        new StylePropertySpec("padding-top", StyleGrammar.Length, "0"),
        new StylePropertySpec("padding-right", StyleGrammar.Length, "0"),
        new StylePropertySpec("padding-bottom", StyleGrammar.Length, "0"),
        new StylePropertySpec("padding-left", StyleGrammar.Length, "0"),
        new StylePropertySpec("margin-top", StyleGrammar.Length, "0"),
        new StylePropertySpec("margin-right", StyleGrammar.Length, "0"),
        new StylePropertySpec("margin-bottom", StyleGrammar.Length, "0"),
        new StylePropertySpec("margin-left", StyleGrammar.Length, "0"),
        new StylePropertySpec("margin-inline-start", StyleGrammar.Length),
        new StylePropertySpec("margin-inline-end", StyleGrammar.Length),
        new StylePropertySpec("padding-inline-start", StyleGrammar.Length),
        new StylePropertySpec("padding-inline-end", StyleGrammar.Length),
        new StylePropertySpec("inset-inline-start", StyleGrammar.Size),
        new StylePropertySpec("inset-inline-end", StyleGrammar.Size),
        new StylePropertySpec("enabled", StyleGrammar.Keyword),
        new StylePropertySpec("visibility", StyleGrammar.Keyword, "visible", true),
        new StylePropertySpec("color", StyleGrammar.Color, null, true),
        new StylePropertySpec("text-align", StyleGrammar.Keyword, null, true),
        new StylePropertySpec("vertical-align", StyleGrammar.Keyword),
        new StylePropertySpec("font-family", StyleGrammar.Text, null, true),
        new StylePropertySpec("font-size", StyleGrammar.Length, null, true),
        new StylePropertySpec("font-weight", StyleGrammar.Text, "normal", true),
        new StylePropertySpec("font-style", StyleGrammar.Keyword, "normal", true),
        new StylePropertySpec("overflow-wrap", StyleGrammar.Keyword, "normal", true),
        new StylePropertySpec("white-space", StyleGrammar.Keyword, null, true),
        new StylePropertySpec("line-height", StyleGrammar.Text, "normal", true),
        new StylePropertySpec("letter-spacing", StyleGrammar.Text, "normal", true),
        new StylePropertySpec("direction", StyleGrammar.Keyword),
        new StylePropertySpec("background-color", StyleGrammar.Color, "transparent"),
        new StylePropertySpec("background-image", StyleGrammar.Layers),
        new StylePropertySpec("background-size", StyleGrammar.Text),
        new StylePropertySpec("background-position", StyleGrammar.Text),
        new StylePropertySpec("border-image", StyleGrammar.Text),
        new StylePropertySpec("border-top-width", StyleGrammar.Length),
        new StylePropertySpec("border-right-width", StyleGrammar.Length),
        new StylePropertySpec("border-bottom-width", StyleGrammar.Length),
        new StylePropertySpec("border-left-width", StyleGrammar.Length),
        new StylePropertySpec("border-top-color", StyleGrammar.Color),
        new StylePropertySpec("border-right-color", StyleGrammar.Color),
        new StylePropertySpec("border-bottom-color", StyleGrammar.Color),
        new StylePropertySpec("border-left-color", StyleGrammar.Color),
        new StylePropertySpec("border-top-style", StyleGrammar.Keyword),
        new StylePropertySpec("border-right-style", StyleGrammar.Keyword),
        new StylePropertySpec("border-bottom-style", StyleGrammar.Keyword),
        new StylePropertySpec("border-left-style", StyleGrammar.Keyword),
        new StylePropertySpec("border-top-left-radius", StyleGrammar.Length),
        new StylePropertySpec("border-top-right-radius", StyleGrammar.Length),
        new StylePropertySpec("border-bottom-right-radius", StyleGrammar.Length),
        new StylePropertySpec("border-bottom-left-radius", StyleGrammar.Length),
        new StylePropertySpec("box-shadow", StyleGrammar.Shadows, "none"),
        new StylePropertySpec("transform", StyleGrammar.Transforms),
        new StylePropertySpec("transform-origin", StyleGrammar.Origin),
        new StylePropertySpec("filter", StyleGrammar.Filters, "none"),
        new StylePropertySpec("text-shadow", StyleGrammar.Shadows),
        new StylePropertySpec("text-outline", StyleGrammar.TextOutline),
        new StylePropertySpec("text-glow", StyleGrammar.TextGlow),
        new StylePropertySpec("backdrop-filter", StyleGrammar.BackdropFilters, "none"),
        new StylePropertySpec("mix-blend-mode", StyleGrammar.Keyword, "normal"),

        // Layout: the node's box, out of flow, how it lays out its children, and how its
        // container places it.
        new StylePropertySpec("overflow-x", StyleGrammar.Keyword, "visible"),
        new StylePropertySpec("overflow-y", StyleGrammar.Keyword, "visible"),
        new StylePropertySpec("scroll-behavior", StyleGrammar.Keyword, "auto"),
        new StylePropertySpec("overscroll-behavior", StyleGrammar.Keyword, "auto"),
        new StylePropertySpec("scrollbar-width", StyleGrammar.Keyword, "auto"),
        new StylePropertySpec("scrollbar-visibility", StyleGrammar.Keyword, "auto"),
        new StylePropertySpec("box-sizing", StyleGrammar.Keyword),
        new StylePropertySpec("display", StyleGrammar.Keyword),
        new StylePropertySpec("position", StyleGrammar.Keyword),
        new StylePropertySpec("top", StyleGrammar.Size),
        new StylePropertySpec("right", StyleGrammar.Size),
        new StylePropertySpec("bottom", StyleGrammar.Size),
        new StylePropertySpec("left", StyleGrammar.Size),
        new StylePropertySpec("z-index", StyleGrammar.Number),
        new StylePropertySpec("flex-direction", StyleGrammar.Keyword),
        new StylePropertySpec("flex-wrap", StyleGrammar.Keyword),
        new StylePropertySpec("justify-content", StyleGrammar.Keyword),
        new StylePropertySpec("align-items", StyleGrammar.Keyword),
        new StylePropertySpec("align-content", StyleGrammar.Keyword),
        new StylePropertySpec("justify-items", StyleGrammar.Keyword),
        new StylePropertySpec("row-gap", StyleGrammar.Length),
        new StylePropertySpec("column-gap", StyleGrammar.Length),
        new StylePropertySpec("flex-grow", StyleGrammar.Number),
        new StylePropertySpec("flex-shrink", StyleGrammar.Number),
        new StylePropertySpec("flex-basis", StyleGrammar.Size),
        new StylePropertySpec("aspect-ratio", StyleGrammar.Text),
        new StylePropertySpec("align-self", StyleGrammar.Keyword),
        new StylePropertySpec("justify-self", StyleGrammar.Keyword),
        new StylePropertySpec("order", StyleGrammar.Number),
        new StylePropertySpec("grid-template-columns", StyleGrammar.Text),
        new StylePropertySpec("grid-template-rows", StyleGrammar.Text),
        new StylePropertySpec("grid-auto-columns", StyleGrammar.Text),
        new StylePropertySpec("grid-auto-rows", StyleGrammar.Text),
        new StylePropertySpec("grid-auto-flow", StyleGrammar.Keyword),
        new StylePropertySpec("grid-column", StyleGrammar.Text),
        new StylePropertySpec("grid-row", StyleGrammar.Text),
        new StylePropertySpec("dock", StyleGrammar.Keyword),
        new StylePropertySpec("transition-property", StyleGrammar.Text),
        new StylePropertySpec("transition-duration", StyleGrammar.Text),
        new StylePropertySpec("transition-timing-function", StyleGrammar.Text),
        new StylePropertySpec("transition-delay", StyleGrammar.Text),
        new StylePropertySpec("animation-name", StyleGrammar.Text),
        new StylePropertySpec("animation-duration", StyleGrammar.Text),
        new StylePropertySpec("animation-timing-function", StyleGrammar.Text),
        new StylePropertySpec("animation-delay", StyleGrammar.Text),
        new StylePropertySpec("animation-iteration-count", StyleGrammar.Text),
        new StylePropertySpec("animation-direction", StyleGrammar.Text),
        new StylePropertySpec("animation-fill-mode", StyleGrammar.Text),
        new StylePropertySpec("animation-play-state", StyleGrammar.Text),
    ];

    public static void Push(List<StyleLonghand> outLonghands, ReadOnlySpan<char> name,
        ReadOnlySpan<char> text) => outLonghands.Add(new StyleLonghand(name, text));

    public static bool IsBorderStyle(ReadOnlySpan<char> t) =>
        t.Equals("solid", StringComparison.Ordinal) || t.Equals("none", StringComparison.Ordinal)
        || t.Equals("hidden", StringComparison.Ordinal)
        || t.Equals("dashed", StringComparison.Ordinal)
        || t.Equals("dotted", StringComparison.Ordinal)
        || t.Equals("double", StringComparison.Ordinal);

    /// A width, a style and a colour in any order: the three parts, CSS's initial values where
    /// unsaid, medium being 3px and the colour black here.
    public static bool SplitBorder(ReadOnlySpan<char> value, out string width, out string style,
        out string color)
    {
        width = "3px";
        style = "none";
        color = "#000000";

        bool w = false;
        bool s = false;
        bool c = false;

        List<Range> tokens = [];
        ParseUtil.SplitTopLevel(value, ' ', tokens);
        foreach (Range at in tokens)
        {
            ReadOnlySpan<char> token = value[at];
            if (!s && IsBorderStyle(token))
            {
                style = new string(token);
                s = true;
            }
            else if (!w && CSSValues.ParseLengthValue(token).HasValue)
            {
                width = new string(token);
                w = true;
            }
            else if (!c && CSSValues.ParseColor(token).HasValue)
            {
                color = new string(token);
                c = true;
            }
            else
            {
                return false;
            }
        }

        // No style means none, so nothing draws, which is CSS's answer.
        return w || s || c;
    }

    /// A value's one to four sides as text, filled in the CSS way: top, right, bottom, left.
    ///
    /// The Beef wrote this as `ParseSides&lt;StringView&gt;` with an identity parser, which C# cannot
    /// express: a ref struct is no valid generic argument, and nor is a nullable one. So the text
    /// case has its own function, and StyleValues.ParseSides stays for the typed ones.
    public static bool SideTexts(ReadOnlySpan<char> value, List<string> outSides)
    {
        List<Range> tokens = [];
        ParseUtil.SplitTopLevel(value, ' ', tokens);
        if ((tokens.Count == 0) || (tokens.Count > 4))
        {
            return false;
        }

        int n = tokens.Count;
        outSides.Add(new string(value[tokens[0]]));
        outSides.Add(new string(value[tokens[(n > 1) ? 1 : 0]]));
        outSides.Add(new string(value[tokens[(n > 2) ? 2 : 0]]));
        outSides.Add(new string(value[tokens[(n > 3) ? 3 : ((n > 1) ? 1 : 0)]]));
        return true;
    }

    /// The value's one to four sides as `prefix side suffix` longhands.
    public static bool SidesOf(ReadOnlySpan<char> value, string prefix, string suffix,
        List<StyleLonghand> outLonghands)
    {
        List<string> parts = [];
        if (!SideTexts(value, parts))
        {
            return false;
        }

        for (int k = 0; k < 4; k++)
        {
            Push(outLonghands, $"{prefix}{Sides[k]}{suffix}", parts[k]);
        }

        return true;
    }

    /// A plain number's characters only: digits, a dot, a minus and a plus.
    public static bool PlainNumber(ReadOnlySpan<char> t)
    {
        if (t.Length == 0)
        {
            return false;
        }

        for (int i = 0; i < t.Length; i++)
        {
            if (!(((t[i] >= '0') && (t[i] <= '9')) || (t[i] == '.') || (t[i] == '-')
                || (t[i] == '+')))
            {
                return false;
            }
        }

        return true;
    }
}
