using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.VG;

namespace Diligent.GUI;

// Slider: a draggable value over a range: a RangeWidget, so min, max, step, page, exponential and
// the rest are its; horizontal or vertical (a vertical one's value grows upward). Pressing or
// dragging sets the value from the pointer, the dispatcher's capture keeping a drag that leaves
// it; a drag reports `input` as it goes and `change` on release. The arrows along it step it (and
// stay its own at its ends: holding the d-pad to reach an end must not throw focus off it), Page
// Up and Down step a page, Home and End go to the ends, and the wheel steps it while it is hovered
// or focused (unless told not to: in a scrolling list the wheel is the list's). Escape during a
// drag puts the value back as it was before it, and reports the drag cancelled. Ticks, when asked
// for, mark the track at even steps. Modeled on eepp's UISlider (role only).

[GuiReflect(true)]
public partial class Slider : RangeWidget
{
    private Orientation m_orientation = Orientation.Horizontal;
    private int m_ticks;
    private bool m_dragging;

    /// The value before the drag, what Escape puts back.
    private double m_dragStart;

    private bool m_stepsOnWheel = true;
    private System.Action? m_onCancelled;
    private Color m_trackColor = new Color(0.28f, 0.30f, 0.35f, 1.0f);
    private Color m_fillColor = new Color(0.31f, 0.63f, 0.85f, 1.0f);
    private Color m_handleColor = new Color(0.86f, 0.89f, 0.93f, 1.0f);
    private Color m_focusColor = new Color(0.31f, 0.61f, 1.0f, 1.0f);

    public Slider()
    {
        Tag = "slider";

        // What a screen reader takes it for.
        AccessRoleName = "slider";

        TabFocusable = true;
    }

    /// Whether the wheel steps it (on); off, the wheel goes on to what holds it.
    public bool StepsOnWheel
    {
        get => m_stepsOnWheel;
        set => m_stepsOnWheel = value;
    }

    public bool IsDragging => m_dragging;

    /// A page key's step (0: a tenth of the range).
    [GuiProperty("page")]
    public double Page
    {
        get => PageSize;
        set => PageSize = value;
    }

    public Orientation Orientation
    {
        get => m_orientation;
        set
        {
            if (value == m_orientation)
            {
                return;
            }

            m_orientation = value;
            RequestLayout();
            Invalidate();
        }
    }

    /// "horizontal" or "vertical" (markup's and a sheet's `orientation`).
    [GuiProperty("orientation")]
    public string OrientationName
    {
        get => (m_orientation == Orientation.Vertical) ? "vertical" : "horizontal";
        set => Orientation = string.Equals(value, "vertical", StringComparison.Ordinal)
            ? Orientation.Vertical
            : Orientation.Horizontal;
    }

    /// How many marks along the track (its ends included; 0 or 1: none).
    [GuiProperty("ticks")]
    public int Ticks
    {
        get => m_ticks;
        set
        {
            m_ticks = Diligent.Core.Math.Max(0, value);
            Invalidate();
        }
    }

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

    public Color HandleColor
    {
        get => m_handleColor;
        set
        {
            m_handleColor = value;
            Invalidate();
        }
    }

    /// The ring and halo around the thumb while it has keyboard or pad focus.
    public Color FocusColor
    {
        get => m_focusColor;
        set
        {
            m_focusColor = value;
            Invalidate();
        }
    }

    /// A horizontal slider in right to left runs from the right.
    private bool Reversed => (m_orientation == Orientation.Horizontal) && IsRightToLeft;

    /// A drag given up with Escape: the value is back as it was before it.
    public void SetOnValueCancelled(System.Action? callback) => m_onCancelled = callback;

    // Theming parts: slider::track / ::fill / ::thumb / ::focus (the thumb's ring) / ::tick.
    public override void CollectStyleParts(List<string> outParts)
    {
        ArgumentNullException.ThrowIfNull(outParts);

        outParts.Add("track");
        outParts.Add("fill");
        outParts.Add("thumb");
        outParts.Add("focus");
        outParts.Add("tick");
    }

    /// A track's length and a thumb's size when nothing sizes it.
    public override Float2 MeasureContent(Float2 available) =>
        (m_orientation == Orientation.Vertical)
            ? new Float2(24.0f, 160.0f)
            : new Float2(160.0f, 24.0f);

    // Its press is its own: a drag from what holds it is not offered.
    public override bool OwnsPressDrag(Float2 local) => true;

    public override void OnDraw(DrawContext ctx, Rect localBounds)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        Rect b = ContentBounds;
        bool vertical = m_orientation == Orientation.Vertical;
        float handleR = HandleRadius(b);

        // The track's thickness: the sheet's (slider::track { height }, a vertical one's width) or
        // 4.
        PartStyle trackStyle = GetPartStyle("track");
        bool sized = vertical ? trackStyle.HasWidth : trackStyle.HasHeight;
        float trackW = sized ? (vertical ? trackStyle.Width : trackStyle.Height) : 4.0f;
        float ratio = (float)Ratio;
        float lo = (vertical ? b.Y : b.X) + handleR;
        float hi = (vertical ? (b.Y + b.Height) : (b.X + b.Width)) - handleR;

        // Along the track: from its start (left, or right in right to left), or bottom to top.
        bool reversed = Reversed;
        float along = (vertical || reversed)
            ? (hi - ((hi - lo) * ratio))
            : (lo + ((hi - lo) * ratio));

        float mid = vertical ? (b.X + (b.Width * 0.5f)) : (b.Y + (b.Height * 0.5f));
        Float2 handle = vertical ? new Float2(mid, along) : new Float2(along, mid);
        CornerRadii round = new CornerRadii(trackW * 0.5f);

        // Each part its own look with the sheet's over it (slider::track, ::fill, ::tick, ::thumb,
        // ::focus).
        Rect track = vertical
            ? new Rect(mid - (trackW * 0.5f), b.Y, trackW, b.Height)
            : new Rect(b.X, mid - (trackW * 0.5f), b.Width, trackW);

        trackStyle.Draw(ctx, track, NodeBox.FilledBox(m_trackColor, round, new NodeBox()));

        Rect fill = vertical
            ? new Rect(track.X, along, trackW, (b.Y + b.Height) - along)
            : (reversed
                ? new Rect(along, track.Y, (b.X + b.Width) - along, trackW)
                : new Rect(b.X, track.Y, along - b.X, trackW));

        GetPartStyle("fill").Draw(ctx, fill, NodeBox.FilledBox(m_fillColor, round, new NodeBox()));

        if (m_ticks >= 2)
        {
            PartStyle tick = GetPartStyle("tick");
            NodeBox own = NodeBox.FilledBox(m_trackColor, new NodeBox());
            for (int i = 0; i < m_ticks; i++)
            {
                float t = (float)i / (float)(m_ticks - 1);
                float at = vertical ? (hi - ((hi - lo) * t)) : (lo + ((hi - lo) * t));
                Rect mark = vertical
                    ? new Rect(mid + trackW, at - 0.5f, 4.0f, 1.0f)
                    : new Rect(at - 0.5f, mid + trackW, 1.0f, 4.0f);

                tick.Draw(ctx, mark, own);
            }
        }

        // Focused by the keyboard or a pad, the thumb (the part that moves) is marked: a ring round
        // it with a glow, not a ring around the whole track.
        if (FocusVisible)
        {
            // Its glow takes the ring's colour, the sheet's (slider::focus { border-color }) or its
            // own.
            PartStyle focus = GetPartStyle("focus");
            Color ringColor = (focus.HasBorderColor || focus.HasBorderWidth)
                ? focus.Box.BorderColors.Top
                : m_focusColor;

            float ringR = handleR + 3.0f;
            NodeBox ring = NodeBox.OutlinedBox(ringColor, 2.0f, new CornerRadii(ringR),
                new NodeBox());

            BoxShadow glow = new BoxShadow
            {
                Offset = new Float2(0.0f, 0.0f),
                Blur = 6.0f,
                Spread = 1.0f,
                ShadowColor = new Color(ringColor.R, ringColor.G, ringColor.B,
                    ringColor.A * 0.45f),
                Inset = false,
            };

            ring.Shadows.Add(glow);
            focus.Draw(ctx,
                new Rect(handle.X - ringR, handle.Y - ringR, ringR * 2.0f, ringR * 2.0f), ring);
        }

        GetPartStyle("thumb").Draw(ctx,
            new Rect(handle.X - handleR, handle.Y - handleR, handleR * 2.0f, handleR * 2.0f),
            NodeBox.FilledBox(m_handleColor, new CornerRadii(handleR), new NodeBox()));
    }

    protected override void OnKeyDown(KeyEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if (e.Modifiers != 0)
        {
            return;
        }

        KeyCode key = (KeyCode)e.KeyCode;
        if (m_dragging)
        {
            if (key == KeyCode.Escape)
            {
                m_dragging = false;

                // Back, and nothing to commit.
                Value = m_dragStart;
                m_onCancelled?.Invoke();
                e.Handled = true;
            }

            // A drag's keys are its own.
            return;
        }

        bool vertical = m_orientation == Orientation.Vertical;
        double step = Range.KeyStep;
        double v = Range.Value;

        // A horizontal one runs from its start: Left raises it in right to left.
        KeyCode lower = Reversed ? KeyCode.Right : KeyCode.Left;
        KeyCode raise = Reversed ? KeyCode.Left : KeyCode.Right;

        if ((!vertical && (key == lower)) || (vertical && (key == KeyCode.Down)))
        {
            ChangeByUser(v - step, true);
        }
        else if ((!vertical && (key == raise)) || (vertical && (key == KeyCode.Up)))
        {
            ChangeByUser(v + step, true);
        }
        else if (key == KeyCode.PageDown)
        {
            ChangeByUser(v - Range.PageStep, true);
        }
        else if (key == KeyCode.PageUp)
        {
            ChangeByUser(v + Range.PageStep, true);
        }
        else if (key == KeyCode.Home)
        {
            ChangeByUser(Range.Min, true);
        }
        else if (key == KeyCode.End)
        {
            ChangeByUser(Range.Upper, true);
        }
        else
        {
            return;
        }

        e.Handled = true;
    }

    // The wheel steps it while it is hovered or focused; at an end, or told not to step, it goes on
    // to what holds it.
    protected override void OnMouseWheel(WheelEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        float notches = (e.Delta.Y != 0.0f) ? e.Delta.Y : e.Delta.X;
        if ((notches == 0.0f) || !m_stepsOnWheel)
        {
            return;
        }

        double before = Range.Value;
        ChangeByUser(before + (Range.KeyStep * notches), true);
        e.Handled = Range.Value != before;
    }

    protected override void OnMouseDown(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if (e.Button != MouseButton.Left)
        {
            return;
        }

        m_dragging = true;
        m_dragStart = Range.Value;
        UpdateFromEvent(e);
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEvent e)
    {
        if (m_dragging)
        {
            UpdateFromEvent(e);
        }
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

    /// The thumb's radius: the sheet's size (slider::thumb { width }) across the slider, or as wide
    /// as the slider is across; never past it.
    private float HandleRadius(Rect b)
    {
        bool vertical = m_orientation == Orientation.Vertical;
        float across = vertical ? b.Width : b.Height;
        PartStyle thumb = GetPartStyle("thumb");
        float sized = thumb.HasWidth
            ? thumb.Width
            : (thumb.HasHeight ? thumb.Height : across);

        return Diligent.Core.Math.Min(sized, across) * 0.5f;
    }

    private void UpdateFromEvent(MouseEvent e)
    {
        Rect b = ContentBounds;
        bool vertical = m_orientation == Orientation.Vertical;
        float handleR = HandleRadius(b);
        Float2 local = ConvertToNodeSpace(e.Position);
        float lo = (vertical ? b.Y : b.X) + handleR;
        float hi = (vertical ? (b.Y + b.Height) : (b.X + b.Width)) - handleR;
        float at = vertical ? local.Y : local.X;
        float ratio = (hi > lo) ? ((at - lo) / (hi - lo)) : 0.0f;
        if (vertical || Reversed)
        {
            ratio = 1.0f - ratio;
        }

        ChangeByUser(Range.FromRatio(ratio), false);
    }
}
