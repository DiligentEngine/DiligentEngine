using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Fonts;

namespace Diligent.GUI;

// UINode: a Node with UI chrome. It adds the text properties and the three style layers a sheet
// works through, which are the inline declarations, the animated layer a tween writes, and the
// per-part styles a pseudo-element names.
//
// EVERY NODE CARRIES THE TEXT PROPERTIES, even ones that draw no text, so they inherit down the
// tree through nodes that show nothing: a panel's colour reaches the labels inside it. A widget
// that shows text reads them when told by OnTextStyleChange.
//
// EVERY SETTER HERE COPIES, EDITS AND APPLIES rather than writing one field. That is not
// ceremony: ChangeTextStyle compares the whole style and does nothing when it matches, so setting
// a colour to what it already is costs no restyle of the subtree, and a subtree restyle is what
// changing an inherited property costs. Writing the field directly would skip that comparison.
//
// WHAT THE BEEF MADE A CLASS FOR OWNERSHIP STAYS A CLASS. InlineStyleDeclaration, MotionValue,
// TextStyle, StyledProperty and NamedPartStyle were classes because each owns text or lists and
// needed a deep Set. The deep Set earns its place here too: these are mutable and shared by
// reference, so a caller must be able to hand one over without the callee aliasing it.

/// One declaration of a node's inline style: markup's attributes the node does not claim, or a
/// style set from code. The cascade's highest origin.
public partial class InlineStyleDeclaration
{
    public string Name { get; set; } = string.Empty;

    public string Value { get; set; } = string.Empty;

    public void Set(InlineStyleDeclaration other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(other, this))
        {
            return;
        }

        Name = other.Name;
        Value = other.Value;
    }
}

/// One property a tween moves: the style pass composes it over the cascade, as CSS's animation
/// origin, from `From`, or the value underneath when it has none, toward `To`.
public partial class MotionValue
{
    public string Property { get; set; } = string.Empty;

    public StyleValue From { get; } = new StyleValue();

    public bool HasFrom { get; set; }

    public StyleValue To { get; } = new StyleValue();

    /// Eased: a curve that overshoots leaves the unit range.
    public float Progress { get; set; }

    /// What the last style pass showed.
    public StyleValue Shown { get; } = new StyleValue();

    public bool HasShown { get; set; }

    /// What it moved from there, which is From or the value underneath.
    public StyleValue Under { get; } = new StyleValue();

    public bool HasUnder { get; set; }

    /// The tween writing it.
    public ulong Owner { get; set; }

    /// Makes this a copy of `other`, its values included.
    public void Set(MotionValue other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(other, this))
        {
            return;
        }

        Property = other.Property;
        From.Set(other.From);
        HasFrom = other.HasFrom;
        To.Set(other.To);
        Progress = other.Progress;
        Shown.Set(other.Shown);
        HasShown = other.HasShown;
        Under.Set(other.Under);
        HasUnder = other.HasUnder;
        Owner = other.Owner;
    }
}

/// A Node with UI chrome: the text properties and the style layers.
[GuiReflect]
public partial class UINode : Node
{
    private readonly TextStyle m_textStyle = new TextStyle();
    private readonly TextStyle m_unstyledText = new TextStyle();
    private readonly List<InlineStyleDeclaration> m_inlineStyle = [];

    /// What tweens move, over the cascade.
    private readonly List<MotionValue> m_motion = [];

    private readonly List<StyledProperty> m_styledProperties = [];
    private readonly List<NamedPartStyle> m_partStyles = [];

    /// The direction its text was last told.
    private ParagraphDirection m_textDirection = new ParagraphDirection();

    private bool m_unstyledTextCaptured;

    public Color TextColor
    {
        get => m_textStyle.TextColor;
        set
        {
            PinStyle(StyleSlots.SlotBit(StyleSlot.SlotColor));
            TextStyle style = new TextStyle();
            style.Set(m_textStyle);
            style.TextColor = value;
            ChangeTextStyle(style);
        }
    }

    /// The cached font its text draws in; setting it takes the font's family and size.
    public CachedFont? Font
    {
        get => m_textStyle.Font;
        set
        {
            PinStyle(StyleSlots.SlotBit(StyleSlot.SlotFontFamily)
                | StyleSlots.SlotBit(StyleSlot.SlotFontSize));
            TextStyle style = new TextStyle();
            style.Set(m_textStyle);
            style.Font = value;
            style.FontFamily = (value?.Font != null) ? value.Font.FamilyName : string.Empty;
            style.Selection.FallbackFamilies = string.Empty;
            style.FontSize = (value?.Font != null) ? value.Font.PixelHeight : 0.0f;
            ChangeTextStyle(style);
        }
    }

    /// CSS's white-space, inherited: whether spaces collapse and lines wrap.
    public TextWhiteSpace WhiteSpace
    {
        get => m_textStyle.WhiteSpace;
        set
        {
            PinStyle(StyleSlots.SlotBit(StyleSlot.SlotWhiteSpace));
            TextStyle style = new TextStyle();
            style.Set(m_textStyle);
            style.WhiteSpace = value;
            ChangeTextStyle(style);
        }
    }

    public TextHAlign TextAlignH => m_textStyle.HAlign;

    public TextVAlign TextAlignV => m_textStyle.VAlign;

    public IReadOnlyList<InlineStyleDeclaration> InlineStyle => m_inlineStyle;

    /// The same, as a span, which is what the cascade and the trace take. A restyle reaches this
    /// per widget per frame, so it must not copy.
    internal ReadOnlySpan<InlineStyleDeclaration> InlineStyleSpan =>
        System.Runtime.InteropServices.CollectionsMarshal.AsSpan(m_inlineStyle);

    /// What tweens move on it, over its cascade. A change marks it for the style pass to apply
    /// again rather than to resolve anew.
    public IReadOnlyList<MotionValue> MotionValues => m_motion;

    public bool HasMotion => m_motion.Count != 0;

    /// The reflected properties a sheet set.
    public List<StyledProperty> StyledProperties => m_styledProperties;

    public void SetTextAlignment(TextHAlign horizontal, TextVAlign vertical)
    {
        PinStyle(StyleSlots.SlotBit(StyleSlot.SlotTextAlign)
            | StyleSlots.SlotBit(StyleSlot.SlotVerticalAlign));
        TextStyle style = new TextStyle();
        style.Set(m_textStyle);
        style.HAlign = horizontal;
        style.VAlign = vertical;
        ChangeTextStyle(style);
    }

    /// CSS's line-height, inherited: pixels, or with `factor` a multiple of the font size; 0 is
    /// normal.
    public void SetLineHeight(float value, bool factor = false)
    {
        PinStyle(StyleSlots.SlotBit(StyleSlot.SlotLineHeight));
        TextStyle style = new TextStyle();
        style.Set(m_textStyle);
        style.LineHeight = MathF.Max(0.0f, value);
        style.LineHeightFactor = factor;
        ChangeTextStyle(style);
    }

    /// CSS's letter-spacing, inherited, in pixels.
    public void SetLetterSpacing(float pixels)
    {
        PinStyle(StyleSlots.SlotBit(StyleSlot.SlotLetterSpacing));
        TextStyle style = new TextStyle();
        style.Set(m_textStyle);
        style.LetterSpacing = pixels;
        ChangeTextStyle(style);
    }

    /// CSS's overflow-wrap, inherited: a word wider than its line breaks inside it.
    public void SetBreakWords(bool breakWords)
    {
        PinStyle(StyleSlots.SlotBit(StyleSlot.SlotOverflowWrap));
        TextStyle style = new TextStyle();
        style.Set(m_textStyle);
        style.BreakWords = breakWords;
        ChangeTextStyle(style);
    }

    /// CSS's font-weight, inherited, 100 to 900: the face of the nearest weight the family has.
    public void SetFontWeight(ushort weight)
    {
        PinStyle(StyleSlots.SlotBit(StyleSlot.SlotFontWeight));
        TextStyle style = new TextStyle();
        style.Set(m_textStyle);
        style.Selection.Weight = System.Math.Clamp(weight, (ushort)1, (ushort)1000);
        ChangeTextStyle(style);
    }

    /// CSS's font-style, inherited: italic takes the family's italic face, or slants.
    public void SetFontItalic(bool italic)
    {
        PinStyle(StyleSlots.SlotBit(StyleSlot.SlotFontStyle));
        TextStyle style = new TextStyle();
        style.Set(m_textStyle);
        style.Selection.Italic = italic;
        ChangeTextStyle(style);
    }

    /// The whole text style. A method, because the type is named TextStyle.
    public TextStyle GetTextStyle() => m_textStyle;

    /// Which way its text's paragraphs run: as it does, or each as it reads.
    public ParagraphDirection TextDirectionFor()
    {
        bool rightToLeft = IsRightToLeft;
        if (IsDirectionAuto)
        {
            return new ParagraphDirection(TextDirection.Auto, rightToLeft);
        }

        return new ParagraphDirection(
            rightToLeft ? TextDirection.RightToLeft : TextDirection.LeftToRight,
            false);
    }

    /// The whole text style as a sheet computed it: no pins, inside a StyleWriteScope.
    public void ApplyTextStyle(TextStyle style) => ChangeTextStyle(style);

    /// Its own text style, captured when a sheet first styles it: what no rule and no parent
    /// gives.
    public TextStyle CaptureUnstyledText()
    {
        if (!m_unstyledTextCaptured)
        {
            m_unstyledTextCaptured = true;
            m_unstyledText.Set(m_textStyle);
        }

        return m_unstyledText;
    }

    /// Gives `child` this node's font and colour as its own, with no pin: a composite widget's
    /// parts, kept in step where no sheet runs. A sheet's inheritance gives them the same.
    public void ShareTextStyle(UINode child, bool color = true)
    {
        ArgumentNullException.ThrowIfNull(child);

        using (new StyleWriteScope(child))
        {
            TextStyle style = new TextStyle();
            style.Set(child.m_textStyle);
            style.Font = m_textStyle.Font;
            style.FontFamily = m_textStyle.FontFamily;
            style.Selection.Set(m_textStyle.Selection);
            style.FontSize = m_textStyle.FontSize;
            if (color)
            {
                style.TextColor = m_textStyle.TextColor;
            }

            child.ChangeTextStyle(style);
        }
    }

    /// Sets `name: value` in this node's inline style, replacing one of that name: it wins over
    /// every sheet's normal declarations, at the next restyle.
    public void SetInlineStyle(ReadOnlySpan<char> name, ReadOnlySpan<char> value)
    {
        foreach (InlineStyleDeclaration d in m_inlineStyle)
        {
            if (name.Equals(d.Name, StringComparison.Ordinal))
            {
                if (value.Equals(d.Value, StringComparison.Ordinal))
                {
                    return;
                }

                d.Value = new string(value);
                MarkStyleDirty(false);
                return;
            }
        }

        m_inlineStyle.Add(new InlineStyleDeclaration
        {
            Name = new string(name),
            Value = new string(value),
        });
        MarkStyleDirty(false);
    }

    public void RemoveInlineStyle(ReadOnlySpan<char> name)
    {
        for (int i = 0; i < m_inlineStyle.Count; i++)
        {
            if (name.Equals(m_inlineStyle[i].Name, StringComparison.Ordinal))
            {
                m_inlineStyle.RemoveAt(i);
                MarkStyleDirty(false);
                return;
            }
        }
    }

    public MotionValue? FindMotion(ReadOnlySpan<char> property)
    {
        foreach (MotionValue m in m_motion)
        {
            if (property.Equals(m.Property, StringComparison.Ordinal))
            {
                return m;
            }
        }

        return null;
    }

    /// Sets the layer's value for its property, replacing the one there: a copy of `value`, which
    /// the caller keeps. The one stored comes back.
    public MotionValue SetMotion(MotionValue value)
    {
        ArgumentNullException.ThrowIfNull(value);

        MarkStyleMotionDirty();
        MotionValue? m = FindMotion(value.Property);
        if (m != null)
        {
            m.Set(value);
            return m;
        }

        MotionValue stored = new MotionValue();
        stored.Set(value);
        m_motion.Add(stored);
        return stored;
    }

    /// Gives `property` back to the cascade; false when nothing moved it.
    public bool RemoveMotion(ReadOnlySpan<char> property)
    {
        for (int i = 0; i < m_motion.Count; i++)
        {
            if (property.Equals(m_motion[i].Property, StringComparison.Ordinal))
            {
                m_motion.RemoveAt(i);
                MarkStyleMotionDirty();
                return true;
            }
        }

        return false;
    }

    /// Markup hook: a widget consumes its own structural attributes, such as a number field's
    /// prefix and suffix or a table item's cells, returning true when it handled `name`.
    /// Attributes it does not claim are applied as CSS properties by the markup loader.
    public virtual bool SetMarkupAttribute(ReadOnlySpan<char> name, ReadOnlySpan<char> value) =>
        false;

    /// Markup hook: a template child's markup, as text, which a widget that makes nodes from it,
    /// such as an item view's rows, keeps. False when it takes none, and the loader drops it.
    public virtual bool SetMarkupTemplate(ReadOnlySpan<char> type, ReadOnlySpan<char> markup) =>
        false;

    /// A widget names the parts it paints, such as a slider's track, fill and thumb, so a sheet's
    /// `tag::part` can style them.
    public virtual void CollectStyleParts(List<string> outParts)
    {
    }

    /// A part's style as the sheet set it, or an empty one when the sheet styles it not.
    public PartStyle GetPartStyle(ReadOnlySpan<char> part)
    {
        foreach (NamedPartStyle p in m_partStyles)
        {
            if (part.Equals(p.Name, StringComparison.Ordinal))
            {
                return p.Style;
            }
        }

        return UINodeDetail.NoPartStyle;
    }

    /// Sets `part`'s style to a copy of `style`, which the caller keeps.
    public void SetPartStyle(ReadOnlySpan<char> part, PartStyle style)
    {
        foreach (NamedPartStyle p in m_partStyles)
        {
            if (part.Equals(p.Name, StringComparison.Ordinal))
            {
                p.Style.Set(style);
                OnPartStyleChange(part);
                Invalidate();
                return;
            }
        }

        NamedPartStyle named = new NamedPartStyle { Name = new string(part) };
        named.Style.Set(style);
        m_partStyles.Add(named);
        OnPartStyleChange(part);
        Invalidate();
    }

    public override PartStyle? FindPartStyle(ReadOnlySpan<char> part) => GetPartStyle(part);

    /// A modal popup's dim: its `::backdrop` part over the default one.
    public override void DrawBackdrop(DrawContext ctx, Rect bounds) =>
        GetPartStyle("backdrop").Draw(ctx, bounds,
            NodeBox.FilledBox(new Color(0.0f, 0.0f, 0.0f, 0.45f), new NodeBox()));

    /// The way it runs may have changed: what shows text takes it in OnTextStyleChange.
    public override void OnDirectionChange()
    {
        ParagraphDirection direction = TextDirectionFor();
        if (direction == m_textDirection)
        {
            // It runs as it did: joining a tree that runs the same way costs nothing.
            return;
        }

        m_textDirection = direction;
        OnTextStyleChange();
        RequestLayout();
        Invalidate();
    }

    /// The text style changed: a widget showing text refreshes what it draws with.
    protected virtual void OnTextStyleChange()
    {
    }

    /// A part's style changed: a widget whose part is a node of its own passes it on.
    protected virtual void OnPartStyleChange(ReadOnlySpan<char> part)
    {
    }

    private void ChangeTextStyle(TextStyle style)
    {
        ArgumentNullException.ThrowIfNull(style);

        if (style.Equals(m_textStyle))
        {
            return;
        }

        m_textStyle.Set(style);
        if (!IsStyleWriting)
        {
            // What the subtree inherits changed.
            MarkStyleDirty(true);
        }

        OnTextStyleChange();
        RequestLayout();
        Invalidate();
    }

    /// The text properties a node carries. A class: it owns its family's name and its selection.
    public partial class TextStyle
    {
        public Color TextColor { get; set; } = Color.White;

        /// Borrowed.
        public CachedFont? Font { get; set; }

        /// The font's family as CSS names it; empty means unknown.
        public string FontFamily { get; set; } = string.Empty;

        /// Its font-family list's rest, its font-weight and its font-style.
        public FontSelection Selection { get; } = new FontSelection();

        /// In pixels; 0 means unknown.
        public float FontSize { get; set; }

        public TextHAlign HAlign { get; set; } = TextHAlign.Start;

        public TextVAlign VAlign { get; set; } = TextVAlign.Top;

        /// A node's own: one line. CSS's initial is normal.
        public TextWhiteSpace WhiteSpace { get; set; } = TextWhiteSpace.NoWrap;

        /// Pixels, or a multiple of the font size when LineHeightFactor; 0 means normal.
        public float LineHeight { get; set; }

        /// A unitless line-height, which each node applies to its own font size.
        public bool LineHeightFactor { get; set; }

        /// Pixels.
        public float LetterSpacing { get; set; }

        /// overflow-wrap: break-word or anywhere.
        public bool BreakWords { get; set; }

        /// The line height in pixels; 0 means the font's own.
        public float LineHeightPixels => LineHeightFactor ? LineHeight * FontSize : LineHeight;

        /// Makes this a copy of `other`.
        public void Set(TextStyle other)
        {
            ArgumentNullException.ThrowIfNull(other);

            if (ReferenceEquals(other, this))
            {
                return;
            }

            TextColor = other.TextColor;
            Font = other.Font;
            FontFamily = other.FontFamily;
            Selection.Set(other.Selection);
            FontSize = other.FontSize;
            HAlign = other.HAlign;
            VAlign = other.VAlign;
            WhiteSpace = other.WhiteSpace;
            LineHeight = other.LineHeight;
            LineHeightFactor = other.LineHeightFactor;
            LetterSpacing = other.LetterSpacing;
            BreakWords = other.BreakWords;
        }

        public bool Equals(TextStyle o)
        {
            ArgumentNullException.ThrowIfNull(o);

            return (TextColor == o.TextColor) && (Font == o.Font) && (FontFamily == o.FontFamily)
                && Selection.Equals(o.Selection) && (FontSize == o.FontSize)
                && (HAlign == o.HAlign) && (VAlign == o.VAlign) && (WhiteSpace == o.WhiteSpace)
                && (LineHeight == o.LineHeight) && (LineHeightFactor == o.LineHeightFactor)
                && (LetterSpacing == o.LetterSpacing) && (BreakWords == o.BreakWords);
        }
    }

    /// A reflected property a sheet set by its CSS name: the node's own value from before, the
    /// value the sheet last wrote, as text and empty when it writes none now, and whether code
    /// has since taken it.
    public partial class StyledProperty
    {
        public string Name { get; set; } = string.Empty;

        public object? Own { get; set; }

        public string Written { get; set; } = string.Empty;

        public bool Code { get; set; }
    }

    private partial class NamedPartStyle
    {
        public string Name { get; set; } = string.Empty;

        public PartStyle Style { get; } = new PartStyle();
    }
}

/// What UINode keeps out of its public surface.
internal static class UINodeDetail
{
    /// The style of a part no sheet styles: one for the process.
    ///
    /// SHARED AND NEVER WRITTEN, which the Beef relied on too. A caller that mutated what
    /// GetPartStyle returned for an unstyled part would change every unstyled part in the
    /// process; nothing does, and the drawing path only reads it.
    public static readonly PartStyle NoPartStyle = new PartStyle();
}
