using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.VG;

namespace Diligent.GUI;

// A button core with a ring indicator that KEEPS its check: a click on the checked one leaves it
// checked, grouped or not, which is what makes it a radio rather than a round check box.

public partial class RadioButton : ButtonBase
{
    private Color m_ringColor = new Color(0.60f, 0.65f, 0.72f, 1.0f);
    private Color m_dotColor = new Color(0.31f, 0.63f, 0.85f, 1.0f);

    public RadioButton()
    {
        Tag = "radio";

        // What a screen reader takes it for.
        AccessRoleName = "radio";

        using (new Node.StyleWriteScope(this))
        {
            // Its text beside its indicator.
            SetTextAlignment(TextHAlign.Start, TextVAlign.Middle);
        }

        IsToggle = true;

        // See the file comment: a click on it checked leaves it checked.
        SetKeepsChecked(true);

        MakeIndicator();
    }

    public void SetRingColor(Color color)
    {
        m_ringColor = color;
        Invalidate();
    }

    public void SetDotColor(Color color)
    {
        m_dotColor = color;
        Invalidate();
    }

    /// Theming parts: the outline and the inner dot.
    public override void CollectStyleParts(List<string> outParts)
    {
        ArgumentNullException.ThrowIfNull(outParts);

        outParts.Add("ring");
        outParts.Add("dot");
    }

    protected override void DrawIndicator(DrawContext ctx, Rect area)
    {
        float r = Diligent.Core.Math.Min(area.Width, area.Height) * 0.5f;
        Float2 c = new Float2(area.X + (area.Width * 0.5f), area.Y + (area.Height * 0.5f));

        GetPartStyle("ring").Draw(ctx,
            new Rect(c.X - r, c.Y - r, r * 2.0f, r * 2.0f),
            NodeBox.OutlinedBox(m_ringColor, 2.0f, new CornerRadii(r), new NodeBox()));

        if (!Checked)
        {
            return;
        }

        float d = r * 0.5f;
        GetPartStyle("dot").Draw(ctx,
            new Rect(c.X - d, c.Y - d, d * 2.0f, d * 2.0f),
            NodeBox.FilledBox(m_dotColor, new CornerRadii(d), new NodeBox()));
    }
}
