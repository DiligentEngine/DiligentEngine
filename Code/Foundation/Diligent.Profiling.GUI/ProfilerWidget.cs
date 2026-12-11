using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.GUI;

namespace Diligent.Profiling.GUI;

/// What every profiler view shares: the focus it reads (joined while set), its colours from the
/// sheet's parts (each view's tag, this module's sheet giving them through the theme's tokens), a
/// name's colour (one of eight hues picked by the name, so a scope keeps its colour across frames
/// and lanes) and one text drawn in turn for its labels.
///
/// WHERE THE BEEF COUNTED REFERENCES: a view took a reference of its own on the focus and released
/// it in its destructor. Here it joins the focus while it holds it and leaves when it is replaced;
/// whoever made the focus keeps it alive.
[GuiReflect]
public abstract partial class ProfilerWidget : UIWidget, IProfileFocusClient
{
    /// A name's colours: this many hues, the sheet's `hue-0` to `hue-7` parts.
    public const uint HueCount = 8;

    private static readonly string[] HueParts =
        ["hue-0", "hue-1", "hue-2", "hue-3", "hue-4", "hue-5", "hue-6", "hue-7"];

    private ProfileFocus? m_focus;

    /// Each label in turn, as the Beef's protected mText was: the views measure and place with it
    /// beyond what DrawLabel does.
    protected readonly Text m_text = new Text();

    /// What it shows (shared: every view on one page holds the same focus).
    public ProfileFocus? Focus
    {
        get => m_focus;
        set
        {
            m_focus?.Leave(this);
            m_focus = value;
            m_focus?.Join(this);
            OnProfileSourceChanged();
            Invalidate();
        }
    }

    public IProfileSource? Source => m_focus?.Source;

    /// The hue a name is drawn in (0 to HueCount - 1): the same for its every scope.
    public static uint HueOf(ReadOnlySpan<char> name)
    {
        uint hash = 0;
        foreach (char c in name)
        {
            hash = (hash * 31) + (byte)c;
        }

        return hash % HueCount;
    }

    /// The parts every view draws: a name's hues. Each view adds its own; a part the sheet is to
    /// style must be named here, or the sheet never reaches it.
    public override void CollectStyleParts(List<string> outParts)
    {
        ArgumentNullException.ThrowIfNull(outParts);

        foreach (string hue in HueParts)
        {
            outParts.Add(hue);
        }
    }

    public virtual void OnProfileSourceChanged() => Invalidate();

    public virtual void OnProfileFramesChanged() => Invalidate();

    public virtual void OnProfileChoiceChanged() => Invalidate();

    /// A part's background colour (times its opacity), or `fallback` where the sheet gives none.
    protected Color PartColor(string part, Color fallback)
    {
        PartStyle style = GetPartStyle(part);
        Color color = style.HasBackground ? style.Box.BackgroundColor : fallback;
        color.A *= style.Opacity;
        return color;
    }

    /// A part's text colour, or the view's own.
    protected Color PartTextColor(string part)
    {
        PartStyle style = GetPartStyle(part);
        return style.HasColor ? style.TextColor : TextColor;
    }

    /// A name's colour: its hue's part.
    protected Color NameColor(ReadOnlySpan<char> name) =>
        PartColor(HueParts[HueOf(name)], new Color(0.55f, 0.65f, 0.80f, 1.0f));

    protected override void OnTextStyleChange()
    {
        m_text.Font = Font;
        m_text.SetFontSelection(
            FontService, GetTextStyle().FontFamily, GetTextStyle().Selection);
        m_text.WhiteSpace = TextWhiteSpace.NoWrap;
        m_text.Overflow = TextOverflow.Ellipsis;
    }

    /// `text` in `bounds` (one line, cut with an ellipsis), placed by `align`, in `color`.
    protected void DrawLabel(DrawContext ctx, ReadOnlySpan<char> text, Rect bounds, Color color,
        TextHAlign align = TextHAlign.Start)
    {
        if (!m_text.HasFont || (bounds.Width < 4.0f) || text.IsEmpty)
        {
            return;
        }

        m_text.SetString(text);
        m_text.Color = color;
        m_text.SetAlignment(align, TextVAlign.Middle);
        m_text.Draw(ctx, bounds);
    }

    /// How wide `text` is, in the view's font.
    protected float LabelWidth(ReadOnlySpan<char> text)
    {
        if (!m_text.HasFont)
        {
            return 0.0f;
        }

        m_text.SetString(text);
        return m_text.Width;
    }

    /// A point of an event (screen space) in its own space.
    protected Float2 Local(Float2 screen) => ConvertToNodeSpace(screen);
}
