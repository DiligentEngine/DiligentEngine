using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.VG;

namespace Diligent.GUI;

// ProgressBar: a display-only fill bar over a range: a RangeWidget (min, max, step and value; no
// page), its fill the value's share of the range. An indeterminate one (work of unknown length)
// sweeps a segment along the track on the GUI's clock instead. Modeled on eepp's UIProgressBar
// (role only).

[GuiReflect(true)]
public partial class ProgressBar : RangeWidget
{
    private const float SweepSeconds = 1.4f;

    private bool m_indeterminate;
    private bool m_sweeping;
    private float m_phase;
    private Color m_trackColor = new Color(0.24f, 0.26f, 0.30f, 1.0f);
    private Color m_fillColor = new Color(0.31f, 0.63f, 0.85f, 1.0f);

    public ProgressBar()
    {
        Tag = "progressbar";

        // What a screen reader takes it for.
        AccessRoleName = "progress";
    }

    /// Work of unknown length: a segment sweeps along the track.
    [GuiProperty("indeterminate")]
    public bool Indeterminate
    {
        get => m_indeterminate;
        set
        {
            if (value == m_indeterminate)
            {
                return;
            }

            m_indeterminate = value;
            m_phase = 0.0f;
            Invalidate();
        }
    }

    /// Where the sweep is, 0 to 1 (a test reads it).
    public float SweepPhase => m_phase;

    public Color TrackColor
    {
        get => m_trackColor;
        set
        {
            m_trackColor = value;
            Invalidate();
        }
    }

    public Color FillColor
    {
        get => m_fillColor;
        set
        {
            m_fillColor = value;
            Invalidate();
        }
    }

    // Theming parts: progressbar::track / ::fill.
    public override void CollectStyleParts(List<string> outParts)
    {
        ArgumentNullException.ThrowIfNull(outParts);

        outParts.Add("track");
        outParts.Add("fill");
    }

    /// A bar's length and thickness when nothing sizes it.
    public override Float2 MeasureContent(Float2 available) => new Float2(160.0f, 10.0f);

    public override void OnDraw(DrawContext ctx, Rect localBounds)
    {
        Rect b = ContentBounds;

        // It fills from the inline start.
        bool rtl = IsRightToLeft;

        float radius = b.Height * 0.5f;
        GetPartStyle("track").Draw(ctx, b,
            NodeBox.FilledBox(m_trackColor, new CornerRadii(radius), new NodeBox()));

        if (m_indeterminate)
        {
            Sweep();

            // A third of the track, entering at the inline start and leaving at the end, clipped
            // to it.
            float segment = b.Width / 3.0f;
            float x = b.X - segment + ((b.Width + segment) * m_phase);
            float left = Diligent.Core.Math.Max(b.X, x);
            float right = Diligent.Core.Math.Min(b.X + b.Width, x + segment);
            if (right > left)
            {
                GetPartStyle("fill").Draw(ctx,
                    Rect.MirroredIn(new Rect(left, b.Y, right - left, b.Height), b, rtl),
                    NodeBox.FilledBox(m_fillColor, new CornerRadii(radius), new NodeBox()));
            }

            return;
        }

        float ratio = (float)Ratio;
        if (ratio > 0.0f)
        {
            GetPartStyle("fill").Draw(ctx,
                Rect.MirroredIn(new Rect(b.X, b.Y, b.Width * ratio, b.Height), b, rtl),
                NodeBox.FilledBox(m_fillColor, new CornerRadii(radius), new NodeBox()));
        }
    }

    // The sweep runs on the GUI's clock while it is indeterminate and shown.
    private void Sweep()
    {
        if (m_sweeping || (ActionManager == null))
        {
            return;
        }

        m_sweeping = true;
        RunAction(new TickAction(elapsed =>
        {
            if (!m_indeterminate)
            {
                m_sweeping = false;
                return false;
            }

            m_phase += (float)elapsed.TotalSeconds / SweepSeconds;
            while (m_phase >= 1.0f)
            {
                m_phase -= 1.0f;
            }

            Invalidate();
            return true;
        }));
    }
}
