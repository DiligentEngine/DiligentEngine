using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.VG;

namespace Diligent.GUI;

// DragPreview: what follows the pointer while something is dragged and its source gave no preview
// of its own. It shows the payload's label with a badge saying what a drop would do now: a plus
// for a copy, an arrow for a link, a barred circle where nothing takes it, and nothing at all for
// a move.
//
// A MOVE DRAWS NO BADGE, which is why the early return is not an oversight: move is the ordinary
// outcome, so marking it would put a symbol beside the pointer through every drag.
//
// ITS PADDING LEAVES ROOM AT THE RIGHT for the badge, which is drawn by hand rather than laid out,
// since it is a glyph of the preview's own rather than a child node.

/// What follows the pointer while something is dragged.
[GuiReflect]
public partial class DragPreview : Label
{
    private DropEffect m_effect = DropEffect.Move;

    public DragPreview()
    {
        Tag = "dragpreview";
        using (new Node.StyleWriteScope(this))
        {
            SetTextAlignment(TextHAlign.Start, TextVAlign.Middle);

            // Room for the badge at its right.
            Padding = new Thickness(8.0f, 4.0f, 24.0f, 4.0f);
        }
    }

    public DropEffect Effect => m_effect;

    public override void OnDragPreviewEffect(DropEffect effect)
    {
        if (effect == m_effect)
        {
            return;
        }

        m_effect = effect;
        Invalidate();
    }

    public override void CollectStyleParts(List<string> outParts)
    {
        ArgumentNullException.ThrowIfNull(outParts);

        outParts.Add("effect");
    }

    public override void OnDraw(DrawContext ctx, Rect localBounds)
    {
        base.OnDraw(ctx, localBounds);
        if (m_effect == DropEffect.Move)
        {
            return;
        }

        PartStyle part = GetPartStyle("effect");
        Color color = part.HasBackground ? part.Box.BackgroundColor : TextColor;
        color.A *= part.Opacity;

        Rect b = LocalBounds;
        const float r = 6.0f;
        float cx = b.X + b.Width - 8.0f - r;
        float cy = b.Y + (b.Height * 0.5f);

        PathBuilder pb = new PathBuilder();
        if (m_effect == DropEffect.Copy)
        {
            pb.MoveTo(cx - r, cy);
            pb.LineTo(cx + r, cy);
            pb.MoveTo(cx, cy - r);
            pb.LineTo(cx, cy + r);
        }
        else if (m_effect == DropEffect.Link)
        {
            pb.MoveTo(cx - r, cy + r);
            pb.LineTo(cx + r, cy - r);
            pb.MoveTo(cx + r - 5.0f, cy - r);
            pb.LineTo(cx + r, cy - r);
            pb.LineTo(cx + r, cy - r + 5.0f);
        }
        else
        {
            // Nothing takes it: a stroke through a circle.
            pb.MoveTo(cx - (r * 0.7f), cy - (r * 0.7f));
            pb.LineTo(cx + (r * 0.7f), cy + (r * 0.7f));
            for (int i = 0; i <= 24; i++)
            {
                float a = i / 24.0f * 6.2831853f;
                Float2 p = new Float2(cx + (r * MathF.Cos(a)), cy + (r * MathF.Sin(a)));
                if (i == 0)
                {
                    pb.MoveTo(p.X, p.Y);
                }
                else
                {
                    pb.LineTo(p.X, p.Y);
                }
            }
        }

        ctx.VG.StrokePath(pb.ToPath(), color,
            new StrokeStyle(1.8f, VGLineCap.Round, VGLineJoin.Round));
    }
}
