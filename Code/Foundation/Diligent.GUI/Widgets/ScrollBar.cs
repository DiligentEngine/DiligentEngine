using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.VG;

namespace Diligent.GUI;

// ScrollBar: a draggable scroll position over a range: a RangeWidget whose value is the offset and
// whose page is the visible part, so the value goes no further than the maximum less the page and
// the thumb's length is the page's share of the range. Modeled on eepp's UIScrollBar (role, not a
// line-for-line port). Horizontal or vertical. A drag of the thumb keeps its grab point under the
// pointer and reports `input` as it goes and `change` on release; a press on the track pages
// toward it.

[GuiReflect(true)]
public partial class ScrollBar : RangeWidget
{
    private const float MinThumb = 16.0f;

    private Orientation m_orientation = Orientation.Vertical;
    private bool m_dragging;
    private float m_grabOffset;
    private Color m_trackColor = new Color(0.18f, 0.19f, 0.23f, 1.0f);
    private Color m_thumbColor = new Color(0.42f, 0.45f, 0.52f, 1.0f);

    public ScrollBar()
    {
        Tag = "scrollbar";

        // What a screen reader takes it for.
        AccessRoleName = "scrollbar";

        // Its page is the visible part.
        SetPageShown(true);

        // The track is the node background so the theme's background-color styles it: its own
        // track, which a sheet's (a theme's) replaces.
        SetBox(NodeBox.FilledBox(m_trackColor, new NodeBox()));
    }

    public Orientation Orientation
    {
        get => m_orientation;
        set
        {
            m_orientation = value;
            Invalidate();
        }
    }

    /// "horizontal" or "vertical" (markup's `orientation`).
    [GuiProperty("orientation")]
    public string OrientationName
    {
        get => (m_orientation == Orientation.Vertical) ? "vertical" : "horizontal";
        set => Orientation = ParseUtil.Trim(value).SequenceEqual("vertical")
            ? Orientation.Vertical
            : Orientation.Horizontal;
    }

    /// The visible part: the thumb's share of the range, and a track press's step.
    [GuiProperty("page")]
    public double Page
    {
        get => PageSize;
        set => PageSize = value;
    }

    /// The thumb's share of the track: the page over the range.
    public float ThumbProportion
    {
        get
        {
            double span = Range.Max - Range.Min;
            return (span > 0.0) ? (float)System.Math.Min(1.0, Range.Page / span) : 1.0f;
        }
    }

    public Color TrackColor
    {
        get => m_trackColor;
        set
        {
            m_trackColor = value;
            SetBox(NodeBox.FilledBox(value, new NodeBox()));
        }
    }

    public Color ThumbColor
    {
        get => m_thumbColor;
        set
        {
            m_thumbColor = value;
            Invalidate();
        }
    }

    // Theming: track = background-color (node background); thumb = scrollbar::thumb part.
    public override void CollectStyleParts(List<string> outParts)
    {
        ArgumentNullException.ThrowIfNull(outParts);

        outParts.Add("thumb");
    }

    /// A bar's thickness and length when nothing sizes it.
    public override Float2 MeasureContent(Float2 available) =>
        (m_orientation == Orientation.Vertical)
            ? new Float2(12.0f, 120.0f)
            : new Float2(120.0f, 12.0f);

    // Its press is its own: a drag from what holds it is not offered.
    public override bool OwnsPressDrag(Float2 local) => true;

    public override void OnDraw(DrawContext ctx, Rect localBounds)
    {
        Rect b = ContentBounds;
        float track = TrackLength(b);
        float thumbLen = ThumbLength(track);
        float travel = Diligent.Core.Math.Max(0.0f, track - thumbLen);
        float pos = travel * (float)Ratio;

        // The track is painted by the node background (themable via background-color); only the
        // thumb is drawn here. Across, its start is the inline start: the right in right to left.
        Rect thumb = (m_orientation == Orientation.Vertical)
            ? new Rect(b.X, b.Y + pos, b.Width, thumbLen)
            : Rect.MirroredIn(new Rect(b.X + pos, b.Y, thumbLen, b.Height), b, IsRightToLeft);

        GetPartStyle("thumb").Draw(ctx, thumb,
            NodeBox.FilledBox(m_thumbColor, Radii(thumb), new NodeBox()));
    }

    // A press on the thumb starts a grab-drag (the thumb keeps its offset under the cursor, so it
    // does not jump); a press on the track above or below the thumb pages toward the click by one
    // visible proportion, no drag.
    protected override void OnMouseDown(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        // Only the left button drags or pages.
        if (e.Button != MouseButton.Left)
        {
            return;
        }

        e.Handled = true;
        Rect b = ContentBounds;
        float track = TrackLength(b);
        float thumbLen = ThumbLength(track);
        float travel = Diligent.Core.Math.Max(0.0f, track - thumbLen);
        float thumbStart = travel * (float)Ratio;
        float along = AlongAxis(e, b);

        if ((along >= thumbStart) && (along <= (thumbStart + thumbLen)))
        {
            m_dragging = true;

            // Keep the grab point fixed under the cursor.
            m_grabOffset = along - thumbStart;
        }
        else
        {
            double page = Range.PageStep;
            ChangeByUser(Range.Value + ((along < thumbStart) ? -page : page), true);
        }
    }

    protected override void OnMouseMove(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if (!m_dragging)
        {
            return;
        }

        Rect b = ContentBounds;
        float track = TrackLength(b);
        float thumbLen = ThumbLength(track);
        float travel = Diligent.Core.Math.Max(0.0f, track - thumbLen);
        if (travel <= 0.0f)
        {
            return;
        }

        ChangeByUser(Range.FromRatio((AlongAxis(e, b) - m_grabOffset) / travel), false);
    }

    protected override void OnMouseUp(MouseEvent e)
    {
        if (m_dragging)
        {
            Commit();
        }

        m_dragging = false;
    }

    protected override void OnPointerCancel(MouseEvent e)
    {
        if (m_dragging)
        {
            Commit();
        }

        m_dragging = false;
    }

    private static CornerRadii Radii(Rect r) =>
        new CornerRadii(Diligent.Core.Math.Min(r.Width, r.Height) * 0.5f);

    private float TrackLength(Rect b) => (m_orientation == Orientation.Vertical) ? b.Height : b.Width;

    private float ThumbLength(float track) =>
        Diligent.Core.Math.Min(track,
            Diligent.Core.Math.Max(MinThumb, track * ThumbProportion));

    // Cursor position along the bar's axis, relative to the track start (the inline start across).
    private float AlongAxis(MouseEvent e, Rect b)
    {
        Float2 local = ConvertToNodeSpace(e.Position);
        if (m_orientation == Orientation.Vertical)
        {
            return local.Y - b.Y;
        }

        return IsRightToLeft ? (b.Right - local.X) : (local.X - b.X);
    }
}
