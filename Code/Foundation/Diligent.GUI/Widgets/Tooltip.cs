using Diligent.Core;

namespace Diligent.GUI;

// Tooltip: a small text panel, which is what a node's tooltip shows by default. The dispatcher
// shows it, taking the nearest tooltip text up the parent chain from the hovered node, after a
// delay on the GUI's clock, as a hint popup placed by the pointer; any press or key hides it.
// Styled as `tooltip`.
//
// ITS OWN VALUES ARE SET INSIDE A STYLE WRITE SCOPE, which is the pattern every widget's
// constructor follows: the padding and the face it gives itself are the values a sheet RETURNS
// to, not values code pinned, so a theme can replace them and `unset` can get them back.

/// A small text panel, what a node's tooltip shows by default.
public partial class Tooltip : UIWidget
{
    private readonly Text m_text = new Text();

    private readonly Color m_bgColor = new Color(0.10f, 0.11f, 0.14f, 0.96f);

    public Tooltip()
    {
        Tag = "tooltip";

        // Never steals pointer events.
        HitTestVisible = false;

        // Its own values, which a sheet returns to.
        using (new Node.StyleWriteScope(this))
        {
            Padding = new Thickness(6.0f, 3.0f, 6.0f, 3.0f);

            // Its own face, which a sheet's, meaning a theme's, replaces.
            SetBox(NodeBox.FilledBox(m_bgColor, new NodeBox()));
        }

        m_text.SetAlignment(TextHAlign.Start, TextVAlign.Middle);
    }

    public string Text
    {
        get => m_text.GetString();
        set
        {
            m_text.SetString(value);
            Invalidate();
        }
    }

    /// Natural size for the text plus padding.
    public Float2 MeasureText()
    {
        Float2 t = m_text.Measure();
        Thickness pad = Padding;
        return new Float2(t.X + pad.TotalHorizontal, t.Y + pad.TotalVertical);
    }

    /// Its text on one line; its padding is added around it.
    public override Float2 MeasureContent(Float2 available) => m_text.Measure();

    public override void OnDraw(DrawContext ctx, Rect localBounds) =>
        m_text.Draw(ctx, ContentBounds);

    /// Its text draws in its text style.
    protected override void OnTextStyleChange()
    {
        TextStyle style = GetTextStyle();
        m_text.Font = Font;
        m_text.SetFontSelection(FontService, style.FontFamily, style.Selection);
        m_text.Direction = TextDirectionFor();
        m_text.Color = TextColor;
    }
}
