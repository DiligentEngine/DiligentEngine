using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.VG;

namespace Diligent.GUI;

// A button core with a box indicator, holding a checked state and a mixed one.
//
// CHECKED DRAWS A TICK, NOT A FILLED SQUARE, so checked never reads as the mixed state's bar. The
// two have to be told apart at a glance, and a filled box beside a barred box is not enough
// difference.
//
// THE TICK'S COLOUR COMES FROM THE PART'S BACKGROUND WHERE A SHEET SETS ONE, and from its own
// field otherwise, with the part's opacity applied either way. That is what lets a theme recolour
// the mark through `checkbox::mark` with no change here.

public partial class CheckBox : ButtonBase
{
    private Color m_boxColor = new Color(0.60f, 0.65f, 0.72f, 1.0f);
    private Color m_checkColor = new Color(0.31f, 0.63f, 0.85f, 1.0f);

    public CheckBox()
    {
        Tag = "checkbox";

        // What a screen reader takes it for.
        AccessRoleName = "checkbox";

        using (new Node.StyleWriteScope(this))
        {
            // Its text beside its indicator.
            SetTextAlignment(TextHAlign.Start, TextVAlign.Middle);
        }

        IsToggle = true;
        MakeIndicator();
    }

    /// Neither checked nor unchecked, until it is set or clicked.
    [GuiProperty("indeterminate")]
    public bool Indeterminate
    {
        get => IndeterminateState;
        set => IndeterminateState = value;
    }

    public void Toggle() => Checked = !Checked;

    public void SetBoxColor(Color color)
    {
        m_boxColor = color;
        Invalidate();
    }

    public void SetCheckColor(Color color)
    {
        m_checkColor = color;
        Invalidate();
    }

    /// Theming parts: the outline and the inner mark.
    public override void CollectStyleParts(List<string> outParts)
    {
        ArgumentNullException.ThrowIfNull(outParts);

        outParts.Add("box");
        outParts.Add("mark");
    }

    protected override void DrawIndicator(DrawContext ctx, Rect area)
    {
        GetPartStyle("box").Draw(ctx, area,
            NodeBox.OutlinedBox(m_boxColor, 2.0f, new CornerRadii(3.0f), new NodeBox()));

        if (IndeterminateState)
        {
            float h = Diligent.Core.Math.Max(2.0f, area.Height * 0.18f);
            Rect dash = new Rect(
                area.X + 4.0f,
                area.Y + ((area.Height - h) * 0.5f),
                Diligent.Core.Math.Max(0.0f, area.Width - 8.0f),
                h);

            GetPartStyle("mark").Draw(ctx, dash,
                NodeBox.FilledBox(m_checkColor, new CornerRadii(1.0f), new NodeBox()));
            return;
        }

        if (!Checked)
        {
            return;
        }

        // A tick. See the file comment.
        PartStyle mark = GetPartStyle("mark");
        Color color = mark.HasBackground ? mark.Box.BackgroundColor : m_checkColor;
        color.A *= mark.Opacity;

        float side = Diligent.Core.Math.Min(area.Width, area.Height);
        float x = area.X + ((area.Width - side) * 0.5f);
        float y = area.Y + ((area.Height - side) * 0.5f);

        PathBuilder tick = new PathBuilder();
        tick.MoveTo(x + (side * 0.24f), y + (side * 0.52f));
        tick.LineTo(x + (side * 0.43f), y + (side * 0.70f));
        tick.LineTo(x + (side * 0.77f), y + (side * 0.31f));

        ctx.VG.StrokePath(tick.ToPath(), color,
            new StrokeStyle(Diligent.Core.Math.Max(2.0f, side * 0.12f), VGLineCap.Round,
                VGLineJoin.Round));
    }
}
