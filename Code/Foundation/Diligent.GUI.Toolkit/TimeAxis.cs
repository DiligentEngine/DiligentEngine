using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.Core;
using Diligent.VG;
using CoreMath = Diligent.Core.Math;

namespace Diligent.GUI;

// One time axis: the scale (pixels per second), the scroll (the time at a view's start), a frame
// rate (labels and snapping in frames) and the playhead, held once and read by every view on it
// (the ruler, a curve view, a dopesheet), none keeping a copy, so views stacked on one axis stay in
// step. The views hold the axis, so it outlives them, and each leaves it as it goes.
//
// TimeRuler draws the axis: ticks at a step picked so labels never collide (the smallest of 1, 2 or
// 5 times a power of ten, of seconds or of frames), labels, and the playhead. A drag on it scrubs
// the playhead, the wheel zooms about the pointer and a middle drag pans. Time runs left to right
// in either direction of the text, as a ruler's numbers do.
//
// A ruler may show a marker source's markers (a clip's events), each a time and a label, as a flag
// at its time: a click chooses one, a drag moves it, one gesture through the source (begun,
// previewed, committed once, Escape giving it up), and the one under the pointer names itself in
// full. The undo is the source's, as every source's is.
//
// WHERE THE BEEF COUNTED REFERENCES: TimeAxis was RefCounted, and a view took a reference of its
// own. Here it is an ordinary object the views share: a view joins it and leaves it, and whoever
// made it keeps it alive.

public static partial class Toolkit
{
    /// `value` to the decimals of `step` (0.25 to two, 5 to none): a ruler's or a grid's label.
    public static string FormatStepped(float value, float step)
    {
        int decimals = 0;
        for (float s = step; (s < 0.999f) && (decimals < 6); s *= 10.0f)
        {
            decimals++;
        }

        double scale = 1.0;
        for (int d = 0; d < decimals; d++)
        {
            scale *= 10.0;
        }

        double rounded =
            (double)(long)(((double)value * scale) + ((value < 0.0f) ? -0.5 : 0.5)) / scale;
        return (decimals == 0)
            ? ((long)rounded).ToString(CultureInfo.InvariantCulture)
            : rounded.ToString(CultureInfo.InvariantCulture);
    }
}

/// What a time axis tells the views on it.
public interface ITimeAxisClient
{
    /// The scale, the scroll, the frame rate, the duration or the playhead changed: draw again.
    void OnTimeAxisChanged();
}

public sealed class TimeAxis
{
    public const float MinPixelsPerSecond = 1.0f;
    public const float MaxPixelsPerSecond = 20000.0f;

    // Not owned: each leaves as it goes.
    private readonly List<ITimeAxisClient> m_clients = [];

    private float m_pixelsPerSecond = 100.0f;
    private float m_scroll;
    private float m_duration = 10.0f;
    private float m_frameRate;
    private float m_playhead;
    private System.Action<float>? m_onPlayhead;

    public float PixelsPerSecond
    {
        get => m_pixelsPerSecond;
        set
        {
            float pixels = CoreMath.Clamp(value, MinPixelsPerSecond, MaxPixelsPerSecond);
            if (pixels == m_pixelsPerSecond)
            {
                return;
            }

            m_pixelsPerSecond = pixels;
            Changed();
        }
    }

    /// The time at a view's start.
    public float Scroll
    {
        get => m_scroll;
        set
        {
            float seconds = ClampScroll(value);
            if (seconds == m_scroll)
            {
                return;
            }

            m_scroll = seconds;
            Changed();
        }
    }

    /// How long what it shows lasts (seconds): where the scroll and the playhead stop.
    public float Duration
    {
        get => m_duration;
        set
        {
            float seconds = CoreMath.Max(value, 0.0f);
            if (seconds == m_duration)
            {
                return;
            }

            m_duration = seconds;
            m_scroll = ClampScroll(m_scroll);
            m_playhead = CoreMath.Clamp(m_playhead, 0.0f, m_duration);
            Changed();
        }
    }

    /// Frames per second, for labels and snapping in frames; 0: seconds, no snapping.
    public float FrameRate
    {
        get => m_frameRate;
        set
        {
            float framesPerSecond = CoreMath.Max(value, 0.0f);
            if (framesPerSecond == m_frameRate)
            {
                return;
            }

            m_frameRate = framesPerSecond;
            Changed();
        }
    }

    /// Moving it (kept in the clip) tells whoever plays it.
    public float Playhead
    {
        get => m_playhead;
        set
        {
            float seconds = CoreMath.Clamp(value, 0.0f, m_duration);
            if (seconds == m_playhead)
            {
                return;
            }

            m_playhead = seconds;
            m_onPlayhead?.Invoke(m_playhead);
            Changed();
        }
    }

    public int ClientCount => m_clients.Count;

    /// Scales by `factor` keeping `time` where it is in the view (the wheel's zoom about the
    /// pointer).
    public void ZoomAbout(float time, float factor)
    {
        float offset = TimeToOffset(time);
        float pixels = CoreMath.Clamp(
            m_pixelsPerSecond * factor, MinPixelsPerSecond, MaxPixelsPerSecond);
        float scroll = ClampScroll(time - (offset / pixels));
        if ((pixels == m_pixelsPerSecond) && (scroll == m_scroll))
        {
            return;
        }

        m_pixelsPerSecond = pixels;
        m_scroll = scroll;
        Changed();
    }

    /// Fits [start, end] into `width` pixels of a view.
    public void Frame(float start, float end, float width)
    {
        if (width <= 0.0f)
        {
            return;
        }

        float span = CoreMath.Max(end - start, 1.0f / MaxPixelsPerSecond * width);
        m_pixelsPerSecond = CoreMath.Clamp(
            width / span, MinPixelsPerSecond, MaxPixelsPerSecond);
        m_scroll = ClampScroll(start);
        Changed();
    }

    /// Pixels from a view's start to `time`, and back.
    public float TimeToOffset(float time) => (time - m_scroll) * m_pixelsPerSecond;

    public float OffsetToTime(float offset) => m_scroll + (offset / m_pixelsPerSecond);

    /// `time` on the nearest frame, with a frame rate; else as it is.
    public float Snap(float time) =>
        (m_frameRate <= 0.0f) ? time : (CoreMath.Round(time * m_frameRate) / m_frameRate);

    /// The playhead moved (a scrub, or code): what samples the clip there.
    public void SetOnPlayheadChanged(System.Action<float>? callback) => m_onPlayhead = callback;

    /// The step between labelled ticks (seconds): of 1, 2 or 5 times a power of ten, of seconds,
    /// or of frames with a frame rate (one frame the least), the smallest at least `minPixels`
    /// wide.
    public float TickStep(float minPixels)
    {
        // Seconds.
        float least = minPixels / m_pixelsPerSecond;
        return (m_frameRate > 0.0f)
            ? (PickStep(CoreMath.Max(least * m_frameRate, 1.0f)) / m_frameRate)
            : PickStep(least);
    }

    /// `time` as a label: seconds to the step's decimals, or a frame number with a frame rate.
    public string FormatTime(float time, float step) =>
        (m_frameRate > 0.0f)
            ? ((long)CoreMath.Round(time * m_frameRate)).ToString(CultureInfo.InvariantCulture)
            : Toolkit.FormatStepped(time, step);

    public void Join(ITimeAxisClient client) => m_clients.Add(client);

    public void Leave(ITimeAxisClient client)
    {
        for (int i = 0; i < m_clients.Count; i++)
        {
            if (ReferenceEquals(m_clients[i], client))
            {
                m_clients.RemoveAt(i);
                return;
            }
        }
    }

    // The smallest of 1, 2, 5 times a power of ten at least `least`.
    private static float PickStep(float least)
    {
        if (least <= 0.0f)
        {
            return 1.0f;
        }

        float magnitude = CoreMath.Pow(
            10.0f, CoreMath.Floor(CoreMath.Log(least) / CoreMath.Log(10.0f)));
        float[] multiples = [1.0f, 2.0f, 5.0f];
        foreach (float m in multiples)
        {
            if ((m * magnitude) >= (least * 0.9999f))
            {
                return m * magnitude;
            }
        }

        return 10.0f * magnitude;
    }

    private float ClampScroll(float seconds) => CoreMath.Clamp(seconds, 0.0f, m_duration);

    private void Changed()
    {
        for (int i = 0; i < m_clients.Count; i++)
        {
            m_clients[i].OnTimeAxisChanged();
        }
    }
}

/// A labelled tick of a ruler. A class: it owns its label.
public sealed class TimeTick
{
    public float Time { get; set; }

    /// From the ruler's content start.
    public float Offset { get; set; }

    /// Labelled.
    public bool Major { get; set; }

    public string Label { get; set; } = string.Empty;
}

/// A marker of a ruler (a clip's event): where it is and what it is called.
public sealed class TimeMarker
{
    public float Time { get; set; }

    public string Label { get; set; } = string.Empty;
}

/// What a marker source tells the rulers showing it.
public interface ITimeMarkerSourceClient
{
    /// The markers changed: read them again.
    void OnTimeMarkersChanged();
}

/// The markers a ruler shows, by their place in it; a move is a gesture as the other sources' are.
public abstract class ITimeMarkerSource
{
    // Not owned: each ruler leaves as it goes.
    private readonly List<ITimeMarkerSourceClient> m_markerClients = [];

    public abstract int MarkerCount { get; }

    /// Marker `marker`, into `outMarker`.
    public abstract void GetMarker(int marker, TimeMarker outMarker);

    /// A move begins: where the marker is now is what a cancel puts back.
    public abstract void BeginMarkerMove(int marker);

    /// The marker moved to `time`, live.
    public abstract void PreviewMarkerMove(int marker, float time);

    /// The move ends as last previewed: one change.
    public abstract void CommitMarkerMove();

    /// The move is given up: the marker as it was.
    public abstract void CancelMarkerMove();

    public void AddMarkerClient(ITimeMarkerSourceClient client) => m_markerClients.Add(client);

    public void RemoveMarkerClient(ITimeMarkerSourceClient client)
    {
        for (int i = 0; i < m_markerClients.Count; i++)
        {
            if (ReferenceEquals(m_markerClients[i], client))
            {
                m_markerClients.RemoveAt(i);
                return;
            }
        }
    }

    protected void NotifyTimeMarkersChanged()
    {
        for (int i = 0; i < m_markerClients.Count; i++)
        {
            m_markerClients[i].OnTimeMarkersChanged();
        }
    }
}

/// The axis drawn: ticks, labels and the playhead; a drag scrubs, the wheel zooms, a middle drag
/// pans.
[GuiReflect(true)]
public partial class TimeRuler : UIWidget, ITimeAxisClient, ITimeMarkerSourceClient
{
    /// Labelled ticks at least this far apart (pixels).
    public const float MinLabelSpacing = 60.0f;

    /// A marker is under the pointer this near its time (pixels).
    public const float MarkerHitRadius = 5.0f;

    public const float DragThreshold = 3.0f;

    // Each label in turn.
    private readonly Text m_text = new();

    private TimeAxis? m_axis;

    // Not owned: the source outlives the ruler or is set to null first.
    private ITimeMarkerSource? m_markers;
    private int m_chosen = -1;
    private int m_hover = -1;
    private string m_hoverTip = string.Empty;
    private MarkerDrag m_markerDrag = MarkerDrag.None;
    private float m_pressX;
    private System.Action<int>? m_onMarkerChosen;
    private bool m_scrubbing;
    private bool m_panning;
    private float m_panFrom;
    private float m_panScroll;

    public TimeRuler()
    {
        Tag = "timeruler";

        // Escape reaches it during a marker's move.
        TabFocusable = true;
        EditLayoutStyle(s => s.Height = LayoutLength.Px(22.0f));
    }

    private enum MarkerDrag : byte
    {
        None,

        /// Pressed, not yet past the threshold.
        Pending,

        Moving,
    }

    /// The axis it draws.
    public TimeAxis? TimeAxis
    {
        get => m_axis;
        set
        {
            m_axis?.Leave(this);
            m_axis = value;
            m_axis?.Join(this);
            Invalidate();
        }
    }

    /// The markers it shows (not owned: the source outlives the ruler or is set to null first).
    public ITimeMarkerSource? MarkerSource
    {
        get => m_markers;
        set
        {
            m_markers?.RemoveMarkerClient(this);
            m_markers = value;
            m_markers?.AddMarkerClient(this);
            m_chosen = -1;
            m_hover = -1;
            m_hoverTip = string.Empty;
            Invalidate();
        }
    }

    /// The marker chosen (-1: none).
    public int ChosenMarker => m_chosen;

    /// The marker under the pointer named in full, else its own tooltip.
    public override string TooltipText =>
        (m_hoverTip.Length != 0) ? m_hoverTip : base.TooltipText;

    public override Cursor CursorNow => m_panning ? Cursor.Grabbing : base.CursorNow;

    /// The parts it draws: a sheet reaches only the parts named here.
    public override void CollectStyleParts(List<string> outParts)
    {
        ArgumentNullException.ThrowIfNull(outParts);

        outParts.Add("tick");
        outParts.Add("marker");
        outParts.Add("marker-chosen");
        outParts.Add("playhead");
    }

    /// Chooses `marker` (-1: none), as a click on it does, telling the chosen callback.
    public void ChooseMarker(int marker)
    {
        int chosen = marker;
        if ((m_markers == null) || (chosen < 0) || (chosen >= m_markers.MarkerCount))
        {
            chosen = -1;
        }

        if (chosen == m_chosen)
        {
            return;
        }

        m_chosen = chosen;
        Invalidate();
        m_onMarkerChosen?.Invoke(m_chosen);
    }

    /// Told when the chosen marker changes (-1: none).
    public void SetOnMarkerChosen(System.Action<int>? callback) => m_onMarkerChosen = callback;

    /// The marker at `x` from its content start, the nearest within the hit radius; -1: none.
    public int MarkerAt(float x)
    {
        if ((m_markers == null) || (m_axis == null))
        {
            return -1;
        }

        int best = -1;
        float nearest = MarkerHitRadius;
        TimeMarker marker = new TimeMarker();
        for (int i = 0; i < m_markers.MarkerCount; i++)
        {
            m_markers.GetMarker(i, marker);
            float off = CoreMath.Abs(m_axis.TimeToOffset(marker.Time) - x);
            if (off <= nearest)
            {
                nearest = off;
                best = i;
            }
        }

        return best;
    }

    public void OnTimeMarkersChanged()
    {
        if ((m_markers != null) && (m_chosen >= 0) && (m_chosen >= m_markers.MarkerCount))
        {
            ChooseMarker(-1);
        }

        Invalidate();
    }

    /// The ticks across its width now: every minor tick, the major ones labelled. `outTicks` is
    /// emptied first.
    public void GetTicks(List<TimeTick> outTicks)
    {
        ArgumentNullException.ThrowIfNull(outTicks);

        outTicks.Clear();
        if (m_axis == null)
        {
            return;
        }

        Rect box = ContentBounds;
        float step = m_axis.TickStep(MinLabelSpacing);
        float minor = step / MinorDivisions(step);
        float end = m_axis.OffsetToTime(box.Width);
        long first = (long)CoreMath.Ceil((m_axis.Scroll / minor) - 0.001f);
        for (long i = first; ; i++)
        {
            float time = (float)i * minor;
            if ((time > (end + (minor * 0.001f)))
                || (time > (m_axis.Duration + (minor * 0.001f))))
            {
                break;
            }

            TimeTick tick = new TimeTick
            {
                Time = time,
                Offset = m_axis.TimeToOffset(time),
            };

            float steps = time / step;
            tick.Major = CoreMath.Abs(steps - CoreMath.Round(steps)) < 0.001f;
            if (tick.Major)
            {
                tick.Label = m_axis.FormatTime(time, step);
            }

            outTicks.Add(tick);
        }
    }

    public void OnTimeAxisChanged() => Invalidate();

    public override void OnDraw(DrawContext ctx, Rect localBounds)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        base.OnDraw(ctx, localBounds);
        if (m_axis == null)
        {
            return;
        }

        Rect box = ContentBounds;
        PartStyle tickPart = GetPartStyle("tick");
        Color tickColor = tickPart.HasBackground ? tickPart.Box.BackgroundColor : TextColor;
        tickColor.A *= tickPart.Opacity;
        List<TimeTick> ticks = [];
        GetTicks(ticks);
        ctx.PushClip(box);
        foreach (TimeTick tick in ticks)
        {
            float x = box.X + tick.Offset;
            float length = tick.Major ? (box.Height * 0.5f) : (box.Height * 0.25f);
            ctx.VG.FillRect(
                new Rectangle(CoreMath.Floor(x), box.Bottom - length, 1.0f, length), tickColor);
            if (tick.Major && m_text.HasFont)
            {
                m_text.SetString(tick.Label);
                m_text.Draw(ctx, new Float2(x + 3.0f, box.Y + 1.0f));
            }
        }

        if (m_markers != null)
        {
            // Each a line down the ruler and a flag at its foot, the chosen one in its own colour.
            PartStyle markerPart = GetPartStyle("marker");
            Color markerColor = markerPart.HasBackground
                ? markerPart.Box.BackgroundColor
                : TextColor;
            markerColor.A *= markerPart.Opacity;
            PartStyle chosenPart = GetPartStyle("marker-chosen");
            Color chosenColor = chosenPart.HasBackground
                ? chosenPart.Box.BackgroundColor
                : new Color(0.31f, 0.61f, 1.0f, 1.0f);
            chosenColor.A *= chosenPart.Opacity;
            TimeMarker marker = new TimeMarker();
            for (int i = 0; i < m_markers.MarkerCount; i++)
            {
                m_markers.GetMarker(i, marker);
                float mx = box.X + m_axis.TimeToOffset(marker.Time);
                if ((mx < (box.X - 6.0f)) || (mx > (box.Right + 6.0f)))
                {
                    continue;
                }

                Color color = (i == m_chosen) ? chosenColor : markerColor;
                ctx.VG.FillRect(
                    new Rectangle(CoreMath.Floor(mx), box.Y, 1.0f, box.Height), color);
                PathBuilder flag = new PathBuilder();
                flag.MoveTo(mx, box.Bottom - 9.0f);
                flag.LineTo(mx + 4.0f, box.Bottom - 4.5f);
                flag.LineTo(mx, box.Bottom);
                flag.LineTo(mx - 4.0f, box.Bottom - 4.5f);
                flag.Close();
                ctx.VG.FillPath(flag.ToPath(), color);
            }
        }

        PartStyle playheadPart = GetPartStyle("playhead");
        Color playhead = playheadPart.HasBackground
            ? playheadPart.Box.BackgroundColor
            : new Color(0.31f, 0.61f, 1.0f, 1.0f);
        playhead.A *= playheadPart.Opacity;
        float at = box.X + m_axis.TimeToOffset(m_axis.Playhead);
        ctx.VG.FillRect(
            new Rectangle(CoreMath.Floor(at) - 1.0f, box.Y, 2.0f, box.Height), playhead);
        PathBuilder head = new PathBuilder();
        head.MoveTo(at - 5.0f, box.Y);
        head.LineTo(at + 5.0f, box.Y);
        head.LineTo(at, box.Y + 6.0f);
        head.Close();
        ctx.VG.FillPath(head.ToPath(), playhead);
        ctx.PopClip();
    }

    protected override void OnMouseDown(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if (m_axis == null)
        {
            return;
        }

        if (e.Button == MouseButton.Left)
        {
            e.Handled = true;
            float x = LocalX(e.Position);
            int marker = MarkerAt(x);
            if (marker >= 0)
            {
                // A marker pressed is chosen; dragged past the threshold, it moves.
                ChooseMarker(marker);
                m_markerDrag = MarkerDrag.Pending;
                m_pressX = x;
                return;
            }

            m_scrubbing = true;
            ScrubTo(e.Position);
        }
        else if (e.Button == MouseButton.Middle)
        {
            e.Handled = true;
            m_panning = true;
            m_panFrom = e.Position.X;
            m_panScroll = m_axis.Scroll;
        }
    }

    protected override void OnMouseMove(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if (m_axis == null)
        {
            return;
        }

        float x = LocalX(e.Position);
        if ((m_markerDrag == MarkerDrag.Pending) && (m_markers != null) && (m_chosen >= 0)
            && (CoreMath.Abs(x - m_pressX) >= DragThreshold))
        {
            m_markerDrag = MarkerDrag.Moving;
            m_markers.BeginMarkerMove(m_chosen);
        }

        if (m_markerDrag == MarkerDrag.Moving)
        {
            m_markers!.PreviewMarkerMove(
                m_chosen,
                CoreMath.Clamp(
                    m_axis.Snap(m_axis.OffsetToTime(x)), 0.0f, m_axis.Duration));
            Invalidate();
        }
        else if ((m_markerDrag == MarkerDrag.None) && !m_scrubbing && !m_panning)
        {
            Hover(MarkerAt(x));
        }

        if (m_scrubbing)
        {
            ScrubTo(e.Position);
        }
        else if (m_panning)
        {
            m_axis.Scroll =
                m_panScroll - ((e.Position.X - m_panFrom) / m_axis.PixelsPerSecond);
        }
    }

    protected override void OnMouseUp(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if ((m_markerDrag != MarkerDrag.None) && (e.Button == MouseButton.Left))
        {
            EndMarkerDrag(true);
        }

        if (m_scrubbing && (e.Button == MouseButton.Left))
        {
            m_scrubbing = false;
        }

        if (m_panning && (e.Button == MouseButton.Middle))
        {
            m_panning = false;
        }
    }

    protected override void OnPointerCancel(MouseEvent e)
    {
        EndMarkerDrag(false);
        m_scrubbing = false;
        m_panning = false;
    }

    protected override void OnMouseLeave(MouseEvent e)
    {
        base.OnMouseLeave(e);
        if (m_markerDrag == MarkerDrag.None)
        {
            Hover(-1);
        }
    }

    protected override void OnKeyDown(KeyEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if (((KeyCode)e.KeyCode == KeyCode.Escape) && (m_markerDrag == MarkerDrag.Moving))
        {
            e.Handled = true;
            EndMarkerDrag(false);
        }
    }

    protected override void OnMouseWheel(WheelEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if ((m_axis == null) || (e.Delta.Y == 0.0f))
        {
            return;
        }

        e.Handled = true;
        m_axis.ZoomAbout(TimeAt(e.Position), CoreMath.Pow(1.2f, e.Delta.Y));
    }

    protected override void OnTextStyleChange()
    {
        m_text.Font = Font;
        m_text.SetFontSelection(
            FontService, GetTextStyle().FontFamily, GetTextStyle().Selection);
        m_text.Color = TextColor;
        m_text.SetAlignment(TextHAlign.Start, TextVAlign.Top);
    }

    // A labelled step's minor ticks: fifths of a 1 or 5, halves of a 2; a frame's none.
    private float MinorDivisions(float step)
    {
        float units = (m_axis!.FrameRate > 0.0f) ? (step * m_axis.FrameRate) : step;
        float lead = units / CoreMath.Pow(
            10.0f, CoreMath.Floor((CoreMath.Log(units) / CoreMath.Log(10.0f)) + 0.0001f));
        float divisions = (CoreMath.Abs(lead - 2.0f) < 0.01f) ? 2.0f : 5.0f;
        if ((m_axis.FrameRate > 0.0f) && ((units / divisions) < 1.0f))
        {
            // Never between frames.
            return CoreMath.Max(1.0f, CoreMath.Floor(units));
        }

        return divisions;
    }

    private float TimeAt(Float2 screen)
    {
        // Events come in screen space.
        Float2 local = ConvertToNodeSpace(screen);
        return m_axis!.OffsetToTime(local.X - ContentBounds.X);
    }

    private void ScrubTo(Float2 screen) => m_axis!.Playhead = m_axis.Snap(TimeAt(screen));

    private float LocalX(Float2 screen) => ConvertToNodeSpace(screen).X - ContentBounds.X;

    private void Hover(int marker)
    {
        if (marker == m_hover)
        {
            return;
        }

        m_hover = marker;
        m_hoverTip = string.Empty;
        if ((m_markers != null) && (marker >= 0))
        {
            TimeMarker shown = new TimeMarker();
            m_markers.GetMarker(marker, shown);
            StringBuilder tip = new StringBuilder(shown.Label);
            if (m_axis != null)
            {
                _ = tip.Append(" at ");
                _ = tip.Append(m_axis.FormatTime(shown.Time, 0.01f));
            }

            m_hoverTip = tip.ToString();
        }
    }

    private void EndMarkerDrag(bool commit)
    {
        bool moving = m_markerDrag == MarkerDrag.Moving;
        m_markerDrag = MarkerDrag.None;
        if (!moving || (m_markers == null))
        {
            return;
        }

        if (commit)
        {
            m_markers.CommitMarkerMove();
        }
        else
        {
            m_markers.CancelMarkerMove();
        }

        Invalidate();
    }
}
