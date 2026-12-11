using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Fonts;

namespace Diligent.GUI;

// The text half of ApplyStyle.
//
// COLOUR, THE FONT, text-align, white-space, line-height, letter-spacing, font-weight, font-style
// AND overflow-wrap INHERIT; vertical-align DOES NOT. Each inheriting property falls back in the
// same order: the sheet's value, else the parent's, else the node's own.
//
// `initial` MEANS THE NODE'S OWN, AND STOPS INHERITING. That is what Initial and Inherits are for:
// a property written `initial` reads as having no sheet value AND no parent to fall back to, so it
// lands on the node's own value rather than the parent's.
//
// THE FONT IS ONLY RESOLVED WHEN THE FAMILY OR SIZE IS DECLARED. With neither, the parent's or the
// node's own font OBJECT is taken as it is, so an inherited font is shared rather than looked up
// again for every node in a tree.
//
// A FAMILY LIST RESOLVES TO THE FIRST FAMILY THE SERVICE HAS, and the rest become the fallbacks a
// missing character falls through. When the service has NONE of them the first is asked for anyway,
// because a service may resolve a family it does not list, to its own default.
//
// font-size's em AND PERCENTAGES ARE OF THE PARENT'S SIZE, not the node's own, so it resolves
// against a copy of the length context whose element font size is the parent's.
//
// line-height HAS THREE SHAPES AND THEY INHERIT DIFFERENTLY: a bare number is a multiple of each
// node's OWN font size and inherits as the number, so the same declaration gives different pixels
// at different sizes; a percentage is of the font size and inherits as the resolved pixels. The
// factor flag is what carries that difference.
//
// bolder AND lighter ARE OF THE PARENT'S WEIGHT, which is why the inherited weight is read even
// when the sheet did declare something.

public static partial class StyleApplier
{
    private static void ApplyText(UINode node, ResolvedStyle style, LengthContext lengths,
        IFontService? fontService)
    {
        UINode.TextStyle ownText = node.CaptureUnstyledText();
        UINode? parent = node.Parent as UINode;

        UINode.TextStyle text = new UINode.TextStyle();
        text.Set(node.GetTextStyle());

        if (Free(StyleSlot.SlotColor))
        {
            StyleValue? c = style.Value("color");
            text.TextColor = (c != null)
                ? c.ColorValue
                : (Inherits("color") ? parent!.TextColor : ownText.TextColor);
        }

        if (Free(StyleSlot.SlotTextAlign))
        {
            // start and end are the line's: its paragraph's direction places them.
            ReadOnlySpan<char> v = KeywordOf("text-align");
            if (v.Equals("left", StringComparison.Ordinal)
                || v.Equals("justify", StringComparison.Ordinal))
            {
                text.HAlign = TextHAlign.Left;
            }
            else if (v.Equals("center", StringComparison.Ordinal)
                || v.Equals("centre", StringComparison.Ordinal))
            {
                text.HAlign = TextHAlign.Center;
            }
            else if (v.Equals("right", StringComparison.Ordinal))
            {
                text.HAlign = TextHAlign.Right;
            }
            else if (v.Equals("start", StringComparison.Ordinal))
            {
                text.HAlign = TextHAlign.Start;
            }
            else if (v.Equals("end", StringComparison.Ordinal))
            {
                text.HAlign = TextHAlign.End;
            }
            else
            {
                text.HAlign = Inherits("text-align") ? parent!.TextAlignH : ownText.HAlign;
            }
        }

        if (Free(StyleSlot.SlotVerticalAlign))
        {
            // Does not inherit. See the file comment.
            ReadOnlySpan<char> v = KeywordOf("vertical-align");
            if (v.Equals("top", StringComparison.Ordinal))
            {
                text.VAlign = TextVAlign.Top;
            }
            else if (v.Equals("middle", StringComparison.Ordinal)
                || v.Equals("center", StringComparison.Ordinal))
            {
                text.VAlign = TextVAlign.Middle;
            }
            else if (v.Equals("bottom", StringComparison.Ordinal))
            {
                text.VAlign = TextVAlign.Bottom;
            }
            else
            {
                text.VAlign = ownText.VAlign;
            }
        }

        if (Free(StyleSlot.SlotFontFamily) || Free(StyleSlot.SlotFontSize))
        {
            ApplyFont(node, style, lengths, fontService, ownText, parent, text);
        }

        if (Free(StyleSlot.SlotWhiteSpace))
        {
            ReadOnlySpan<char> v = KeywordOf("white-space");
            if (v.Equals("normal", StringComparison.Ordinal))
            {
                text.WhiteSpace = TextWhiteSpace.Normal;
            }
            else if (v.Equals("nowrap", StringComparison.Ordinal))
            {
                text.WhiteSpace = TextWhiteSpace.NoWrap;
            }
            else if (v.Equals("pre", StringComparison.Ordinal))
            {
                text.WhiteSpace = TextWhiteSpace.Pre;
            }
            else if (v.Equals("pre-wrap", StringComparison.Ordinal)
                || v.Equals("pre-line", StringComparison.Ordinal)
                || v.Equals("break-spaces", StringComparison.Ordinal))
            {
                text.WhiteSpace = TextWhiteSpace.PreWrap;
            }
            else
            {
                text.WhiteSpace = Inherits("white-space")
                    ? parent!.GetTextStyle().WhiteSpace
                    : ownText.WhiteSpace;
            }
        }

        if (Free(StyleSlot.SlotLineHeight))
        {
            // See the file comment on the three shapes.
            ReadOnlySpan<char> v = ParseUtil.Trim(KeywordOf("line-height"));
            double? number = (v.Length != 0) ? TextRunsDetail.ParseFloat(v) : null;
            UINode.TextStyle from = Inherits("line-height") ? parent!.GetTextStyle() : ownText;
            double? percent = ((v.Length > 1) && (v[^1] == '%'))
                ? TextRunsDetail.ParseFloat(v[..^1])
                : null;
            float? px = (v.Length != 0) ? CSSValues.ResolveLength(v, lengths) : null;

            if (v.Equals("normal", StringComparison.Ordinal))
            {
                text.LineHeight = 0.0f;
                text.LineHeightFactor = false;
            }
            else if (number.HasValue)
            {
                text.LineHeight = Diligent.Core.Math.Max(0.0f, (float)number.Value);
                text.LineHeightFactor = true;
            }
            else if (percent.HasValue)
            {
                text.LineHeight =
                    Diligent.Core.Math.Max(0.0f, (float)percent.Value * 0.01f * text.FontSize);
                text.LineHeightFactor = false;
            }
            else if (px.HasValue)
            {
                text.LineHeight = Diligent.Core.Math.Max(0.0f, px.Value);
                text.LineHeightFactor = false;
            }
            else
            {
                text.LineHeight = from.LineHeight;
                text.LineHeightFactor = from.LineHeightFactor;
            }
        }

        if (Free(StyleSlot.SlotFontWeight))
        {
            ReadOnlySpan<char> v = ParseUtil.Trim(KeywordOf("font-weight"));

            // Read even where the sheet declared one: bolder and lighter are of it.
            ushort inherited = (parent != null)
                ? parent.GetTextStyle().Selection.Weight
                : (ushort)400;
            double? number = (v.Length != 0) ? TextRunsDetail.ParseFloat(v) : null;

            if (v.Equals("normal", StringComparison.Ordinal))
            {
                text.Selection.Weight = 400;
            }
            else if (v.Equals("bold", StringComparison.Ordinal))
            {
                text.Selection.Weight = 700;
            }
            else if (v.Equals("bolder", StringComparison.Ordinal))
            {
                text.Selection.Weight = TextLayoutDetail.Bolder(inherited);
            }
            else if (v.Equals("lighter", StringComparison.Ordinal))
            {
                text.Selection.Weight = TextLayoutDetail.Lighter(inherited);
            }
            else if (number.HasValue && (number.Value >= 1.0) && (number.Value <= 1000.0))
            {
                text.Selection.Weight = (ushort)number.Value;
            }
            else
            {
                text.Selection.Weight = Inherits("font-weight")
                    ? inherited
                    : ownText.Selection.Weight;
            }
        }

        if (Free(StyleSlot.SlotFontStyle))
        {
            ReadOnlySpan<char> v = ParseUtil.Trim(KeywordOf("font-style"));
            if (v.Equals("normal", StringComparison.Ordinal))
            {
                text.Selection.Italic = false;
            }
            else if (v.Equals("italic", StringComparison.Ordinal)
                || v.StartsWith("oblique", StringComparison.Ordinal))
            {
                text.Selection.Italic = true;
            }
            else
            {
                text.Selection.Italic = Inherits("font-style")
                    ? parent!.GetTextStyle().Selection.Italic
                    : ownText.Selection.Italic;
            }
        }

        if (Free(StyleSlot.SlotOverflowWrap))
        {
            ReadOnlySpan<char> v = KeywordOf("overflow-wrap");
            if (v.Equals("normal", StringComparison.Ordinal))
            {
                text.BreakWords = false;
            }
            else if (v.Equals("break-word", StringComparison.Ordinal)
                || v.Equals("anywhere", StringComparison.Ordinal))
            {
                text.BreakWords = true;
            }
            else
            {
                text.BreakWords = Inherits("overflow-wrap")
                    ? parent!.GetTextStyle().BreakWords
                    : ownText.BreakWords;
            }
        }

        if (Free(StyleSlot.SlotLetterSpacing))
        {
            ReadOnlySpan<char> v = ParseUtil.Trim(KeywordOf("letter-spacing"));
            float? px = (v.Length != 0) ? CSSValues.ResolveLength(v, lengths) : null;
            if (v.Equals("normal", StringComparison.Ordinal))
            {
                text.LetterSpacing = 0.0f;
            }
            else if (px.HasValue)
            {
                text.LetterSpacing = px.Value;
            }
            else
            {
                text.LetterSpacing = Inherits("letter-spacing")
                    ? parent!.GetTextStyle().LetterSpacing
                    : ownText.LetterSpacing;
            }
        }

        node.ApplyTextStyle(text);

        bool Free(StyleSlot slot) => !node.IsStylePinned(slot);

        bool Initial(ReadOnlySpan<char> name) =>
            string.Equals(style.Get(name), "initial", StringComparison.Ordinal);

        bool Inherits(ReadOnlySpan<char> name) => (parent != null) && !Initial(name);

        ReadOnlySpan<char> KeywordOf(ReadOnlySpan<char> name)
        {
            StyleValue? v = style.Value(name);
            return (v != null) ? v.Keyword : default;
        }
    }

    /// The family and the size, each from the sheet, the parent or the node itself. See the file
    /// comment.
    private static void ApplyFont(UINode node, ResolvedStyle style, LengthContext lengths,
        IFontService? fontService, UINode.TextStyle ownText, UINode? parent,
        UINode.TextStyle text)
    {
        List<string> families = [];
        if (!Initial("font-family"))
        {
            TextLayout.EachFamily(KeywordOf("font-family"), families);
        }

        string declaredFamily = string.Empty;
        string firstFamily = string.Empty;
        StringBuilder declaredFallbacks = new StringBuilder();
        foreach (string listed in families)
        {
            if (firstFamily.Length == 0)
            {
                firstFamily = listed;
            }

            if (declaredFamily.Length == 0)
            {
                if ((fontService == null) || fontService.HasFamily(listed))
                {
                    declaredFamily = listed;
                }

                continue;
            }

            if (declaredFallbacks.Length != 0)
            {
                declaredFallbacks.Append(", ");
            }

            declaredFallbacks.Append(listed);
        }

        if (declaredFamily.Length == 0)
        {
            // A service may resolve a family it does not list. See the file comment.
            declaredFamily = firstFamily;
        }

        // font-size's em and percentages are of the parent's size, not its own.
        LengthContext parentLengths = lengths;
        parentLengths.ElementFontSize =
            ((parent != null) && (parent.GetTextStyle().FontSize > 0.0f))
                ? parent.GetTextStyle().FontSize
                : lengths.RootFontSize;

        StyleValue? sizeValue = style.Value("font-size");
        float? declaredSize = ((sizeValue != null) && (sizeValue.Kind == StyleValueKind.Length))
            ? CSSValues.ResolveLengthValue(sizeValue.Length, parentLengths,
                parentLengths.ElementFontSize)
            : null;

        UINode.TextStyle from = (Inherits("font-family") || Inherits("font-size"))
            ? parent!.GetTextStyle()
            : ownText;

        bool familyDeclared = !node.IsStylePinned(StyleSlot.SlotFontFamily)
            && (declaredFamily.Length != 0);
        bool sizeDeclared = !node.IsStylePinned(StyleSlot.SlotFontSize)
            && declaredSize.HasValue && (declaredSize.Value > 0.0f);

        if (!familyDeclared && !sizeDeclared)
        {
            // The font object as it is: an inherited font is shared. See the file comment.
            text.Font = from.Font;
            text.FontFamily = from.FontFamily;
            text.Selection.FallbackFamilies = from.Selection.FallbackFamilies;
            text.FontSize = from.FontSize;
            return;
        }

        string family = familyDeclared ? declaredFamily : from.FontFamily;
        string fallbacks = familyDeclared
            ? declaredFallbacks.ToString()
            : from.Selection.FallbackFamilies;
        float size = sizeDeclared
            ? declaredSize!.Value
            : ((from.FontSize > 0.0f) ? from.FontSize : 16.0f);

        if ((fontService != null) && (family.Length != 0))
        {
            CachedFont? font = fontService.GetFont(family, size);
            if (font != null)
            {
                text.Font = font;
                text.FontFamily = family;
                text.Selection.FallbackFamilies = fallbacks;
                text.FontSize = size;
            }
        }

        bool Initial(ReadOnlySpan<char> name) =>
            string.Equals(style.Get(name), "initial", StringComparison.Ordinal);

        bool Inherits(ReadOnlySpan<char> name) => (parent != null) && !Initial(name);

        ReadOnlySpan<char> KeywordOf(ReadOnlySpan<char> name)
        {
            StyleValue? v = style.Value(name);
            return (v != null) ? v.Keyword : default;
        }
    }
}
