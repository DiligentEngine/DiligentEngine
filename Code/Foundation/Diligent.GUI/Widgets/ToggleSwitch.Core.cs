using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.VG;

namespace Diligent.GUI;

// A button core with a track and a knob.
//
// THE KNOB SITS AT THE INLINE END WHEN ON, NOT THE RIGHT, so a right-to-left GUI moves it the
// other way. That is what the mirrored centre is for; placing it at the right edge outright would
// have the switch read backwards in Arabic or Hebrew.

public partial class ToggleSwitch : ButtonBase
{
    private Color m_trackOff = new Color(0.32f, 0.35f, 0.40f, 1.0f);
    private Color m_trackOn = new Color(0.31f, 0.63f, 0.85f, 1.0f);
    private Color m_knobColor = new Color(0.94f, 0.96f, 0.98f, 1.0f);

    public ToggleSwitch()
    {
        Tag = "switch";

        // What a screen reader takes it for.
        AccessRoleName = "switch";

        using (new Node.StyleWriteScope(this))
        {
            // Its text beside its indicator.
            SetTextAlignment(TextHAlign.Start, TextVAlign.Middle);
        }

        IsToggle = true;
        MakeIndicator();
    }

    protected override Float2 IndicatorSize => new Float2(36.0f, 20.0f);

    public void SetTrackColor(Color off, Color on)
    {
        m_trackOff = off;
        m_trackOn = on;
        Invalidate();
    }

    public void SetKnobColor(Color color)
    {
        m_knobColor = color;
        Invalidate();
    }

    /// Theming parts: the track and the knob.
    public override void CollectStyleParts(List<string> outParts)
    {
        ArgumentNullException.ThrowIfNull(outParts);

        outParts.Add("track");
        outParts.Add("knob");
    }

    protected override void DrawIndicator(DrawContext ctx, Rect area)
    {
        bool on = Checked;
        float r = area.Height * 0.5f;

        GetPartStyle("track").Draw(ctx, area,
            NodeBox.FilledBox(on ? m_trackOn : m_trackOff, new CornerRadii(r), new NodeBox()));

        float knobR = Diligent.Core.Math.Max(0.0f, r - 3.0f);

        // On at the inline end. See the file comment.
        float cx = Rect.MirroredX(on ? area.X + area.Width - r : area.X + r, area, IsRightToLeft);
        float cy = area.Y + r;

        GetPartStyle("knob").Draw(ctx,
            new Rect(cx - knobR, cy - knobR, knobR * 2.0f, knobR * 2.0f),
            NodeBox.FilledBox(m_knobColor, new CornerRadii(knobR), new NodeBox()));
    }
}
