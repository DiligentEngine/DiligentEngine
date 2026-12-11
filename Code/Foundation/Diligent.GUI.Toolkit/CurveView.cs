using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.VG;
using CoreMath = Diligent.Core.Math;

namespace Diligent.GUI;

// The curve view: a source's curves on one canvas, time across on a shared TimeAxis and value up on
// a range of its own, drawn with Core's EvaluateCurve so what is edited is what plays. Mouse first:
//   - a click selects a key (Shift or Ctrl adds or takes it away), a drag from nothing selects by a
//     box;
//   - a drag moves the selected keys (Shift locks it to the axis it moved along most), their times
//     on frames with a frame rate, their values in a curve's range, the keys sorted again as they
//     pass and their tangents set by their modes, so auto and smooth keys follow;
//   - a selected key's handles (where a cubic segment meets it) set its tangents; dragging an auto
//     or a flat key's handle makes it smooth;
//   - a double click on a curve adds a key there, on the curve;
//   - a key's menu sets the interpolation and the tangent mode of the selected keys, or deletes
//     them (Delete does too); the menu over nothing frames every curve or the selection;
//   - the wheel zooms about the pointer (Ctrl only time, Shift only value), a middle drag pans.
// Each gesture is one edit through the source (one undo entry, the application's).

/// What is under a point of a curve view.
public readonly struct CurveHit
{
    public CurveHit(CurveHitKind what, CurveKeyRef key)
    {
        What = what;
        Key = key;
    }

    public CurveHitKind What { get; }

    /// A key's, a handle's key; a curve's index in Key.Curve.
    public CurveKeyRef Key { get; }
}

/// What a point of a curve view is on. (The Beef nested this in CurveHit; C# cannot name a nested
/// enum before the struct is complete, so it stands beside it.)
public enum CurveHitKind : byte
{
    None,
    Key,
    TangentIn,
    TangentOut,
    Curve,
}

[GuiReflect(true)]
public partial class CurveView : UIWidget, ITimeAxisClient, ICurveSourceClient
{
    public const float HitRadius = 6.0f;
    public const float HandleLength = 40.0f;
    public const float DragThreshold = 3.0f;

    private readonly List<CurveKeyRef> m_selection = [];

    // Each curve's keys at the gesture's start.
    private readonly List<List<CurveKey>> m_original = [];
    private readonly List<CurveKeyRef> m_originalSelection = [];

    // Each value label in turn.
    private readonly Text m_text = new();

    private TimeAxis? m_axis;

    // Not owned: the source outlives the view or is set to null first.
    private ICurveSource? m_source;
    private float m_valueLow;
    private float m_valueHigh = 1.0f;
    private Drag m_drag = Drag.None;

    // Where the gesture began, its own space.
    private Float2 m_pressAt;

    // The key pressed (a move's or a handle's).
    private CurveKeyRef m_pressed;
    private bool m_handleOut;

    // Shift or Ctrl held at the press.
    private bool m_additive;
    private float m_panTime;
    private float m_panLow;
    private float m_panHigh = 1.0f;
    private Float2 m_boxTo;
    private Menu? m_menu;

    public CurveView()
    {
        Tag = "curveview";
        TabFocusable = true;
    }

    private enum Drag : byte
    {
        None,

        /// Pressed on a key, not moved past the threshold.
        Pending,

        Keys,
        Handle,
        Box,
        Pan,
    }

    /// The axis it reads its time from.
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

    /// The curves it edits (not owned: the source outlives the view or is set to null first).
    public ICurveSource? Source
    {
        get => m_source;
        set
        {
            m_source?.RemoveClient(this);
            m_source = value;
            m_source?.AddClient(this);
            m_selection.Clear();
            Invalidate();
        }
    }

    public float ValueLow => m_valueLow;

    public float ValueHigh => m_valueHigh;

    public IReadOnlyList<CurveKeyRef> Selection => m_selection;

    public Menu? KeyMenu => ((m_menu != null) && m_menu.IsOpen) ? m_menu : null;

    public override Cursor CursorNow => (m_drag == Drag.Pan) ? Cursor.Grabbing : base.CursorNow;

    /// Whether a key shows a handle on that side: a cubic segment meets it there.
    public static bool HasHandle(ReadOnlySpan<CurveKey> keys, int index, bool outward) =>
        outward
            ? (((index + 1) < keys.Length)
                && (keys[index].Interpolation == CurveKeyInterpolation.Cubic))
            : ((index > 0) && (index < keys.Length)
                && (keys[index - 1].Interpolation == CurveKeyInterpolation.Cubic));

    /// The parts it draws: a sheet reaches only the parts named here.
    public override void CollectStyleParts(List<string> outParts)
    {
        ArgumentNullException.ThrowIfNull(outParts);

        outParts.Add("grid");
        outParts.Add("selected");
        outParts.Add("playhead");
        outParts.Add("selection-box");
    }

    /// The values from its bottom to its top.
    public void SetValueRange(float low, float high)
    {
        if (!float.IsFinite(low) || !float.IsFinite(high))
        {
            // A NaN or infinite range has no grid to draw: the view keeps its own.
            return;
        }

        float top = high;

        // The least span, relative to the values' size: a fixed 1e-6 is lost in float at 16 and
        // above (1000 + 1e-6 is 1000), which left a zero range and a grid step of zero.
        float size = CoreMath.Max(CoreMath.Abs(low), CoreMath.Abs(top));
        float least = CoreMath.Max(1e-6f, size * 1e-5f);
        if ((top - low) < least)
        {
            top = low + least;
        }

        m_valueLow = low;
        m_valueHigh = top;
        Invalidate();
    }

    /// Fits the time axis and the values to every curve's keys (and its range, where it has one).
    public void FrameAll() => Frame(false);

    /// Fits them to the selected keys; to every curve with none selected.
    public void FrameSelection() => Frame(m_selection.Count != 0);

    public void SetSelection(ReadOnlySpan<CurveKeyRef> keys)
    {
        m_selection.Clear();
        foreach (CurveKeyRef key in keys)
        {
            Select(key, true);
        }

        Invalidate();
    }

    public bool IsSelected(CurveKeyRef key)
    {
        foreach (CurveKeyRef at in m_selection)
        {
            if (at == key)
            {
                return true;
            }
        }

        return false;
    }

    public void SetInterpolation(CurveKeyInterpolation interpolation) =>
        EditSelected((ref CurveKey key) => key.Interpolation = interpolation);

    public void SetTangentMode(CurveTangentMode mode) =>
        EditSelected((ref CurveKey key) => key.TangentMode = mode);

    /// Deletes the selected keys; false when none were.
    public bool DeleteSelected()
    {
        if ((m_source == null) || (m_selection.Count == 0))
        {
            return false;
        }

        m_source.BeginKeysEdit();
        for (int c = 0; c < m_source.CurveCount; c++)
        {
            if (!HasSelectedOn(c))
            {
                continue;
            }

            List<CurveKey> keys = [];
            ReadOnlySpan<CurveKey> from = m_source.GetKeys(c);
            for (int i = 0; i < from.Length; i++)
            {
                if (!IsSelected(new CurveKeyRef(c, i)))
                {
                    keys.Add(from[i]);
                }
            }

            CoreMath.ApplyCurveTangentModes(CollectionsMarshal.AsSpan(keys));
            m_source.PreviewKeys(c, CollectionsMarshal.AsSpan(keys));
        }

        m_source.CommitKeysEdit();
        m_selection.Clear();
        Invalidate();
        return true;
    }

    /// Adds a key to `curve` at `time`, on the curve (its interpolation the segment's it splits);
    /// false when the curve is full or locked.
    public bool InsertKey(int curve, float time)
    {
        if ((m_source == null) || (curve < 0) || (curve >= m_source.CurveCount))
        {
            return false;
        }

        CurveInfo info = new CurveInfo();
        m_source.GetCurveInfo(curve, info);
        ReadOnlySpan<CurveKey> from = m_source.GetKeys(curve);
        if (info.Locked || ((info.MaxKeys != 0) && (from.Length >= (int)info.MaxKeys)))
        {
            return false;
        }

        float at = (m_axis != null)
            ? CoreMath.Clamp(m_axis.Snap(time), 0.0f, m_axis.Duration)
            : time;
        CurveKey key = new CurveKey
        {
            Time = at,
            Value = CoreMath.EvaluateCurve(from, at),
            Interpolation = CurveKeyInterpolation.Cubic,
            TangentMode = CurveTangentMode.Auto,
        };

        int index = 0;
        while ((index < from.Length) && (from[index].Time <= at))
        {
            index++;
        }

        if (index > 0)
        {
            key.Interpolation = from[index - 1].Interpolation;
        }

        List<CurveKey> keys = [];
        for (int i = 0; i < from.Length; i++)
        {
            if (i == index)
            {
                keys.Add(key);
            }

            keys.Add(from[i]);
        }

        if (index == from.Length)
        {
            keys.Add(key);
        }

        CoreMath.ApplyCurveTangentModes(CollectionsMarshal.AsSpan(keys));
        m_source.BeginKeysEdit();
        m_source.PreviewKeys(curve, CollectionsMarshal.AsSpan(keys));
        m_source.CommitKeysEdit();
        m_selection.Clear();
        m_selection.Add(new CurveKeyRef(curve, index));
        Invalidate();
        return true;
    }

    public Float2 KeyPoint(float time, float value)
    {
        Rect box = ContentBounds;
        float x = box.X + ((m_axis != null) ? m_axis.TimeToOffset(time) : 0.0f);
        float y = box.Bottom
            - ((value - m_valueLow) / (m_valueHigh - m_valueLow) * box.Height);
        return new Float2(x, y);
    }

    public float TimeAtX(float x) =>
        (m_axis != null) ? m_axis.OffsetToTime(x - ContentBounds.X) : 0.0f;

    public float ValueAtY(float y)
    {
        Rect box = ContentBounds;
        return (box.Height > 0.0f)
            ? (m_valueLow + ((box.Bottom - y) / box.Height * (m_valueHigh - m_valueLow)))
            : m_valueLow;
    }

    /// Where a key's handle is drawn (`outward`: the one leaving it).
    public Float2 HandlePoint(CurveKey key, bool outward)
    {
        Rect box = ContentBounds;
        float pixelsPerSecond = (m_axis != null) ? m_axis.PixelsPerSecond : 1.0f;
        float pixelsPerValue = box.Height / (m_valueHigh - m_valueLow);
        float slope = outward ? key.TangentOut : key.TangentIn;
        Float2 direction = new Float2(pixelsPerSecond, -slope * pixelsPerValue);
        float length = CoreMath.Sqrt(
            (direction.X * direction.X) + (direction.Y * direction.Y));
        if (length <= 0.0f)
        {
            return KeyPoint(key.Time, key.Value);
        }

        float sign = outward ? 1.0f : -1.0f;
        Float2 at = KeyPoint(key.Time, key.Value);
        return new Float2(
            at.X + (sign * direction.X / length * HandleLength),
            at.Y + (sign * direction.Y / length * HandleLength));
    }

    /// What is at `local` (its own space): a selected key's handle first, then a key, then a curve.
    public CurveHit HitTest(Float2 local)
    {
        CurveHit hit = default;
        if (m_source == null)
        {
            return hit;
        }

        CurveInfo info = new CurveInfo();
        foreach (CurveKeyRef at in m_selection)
        {
            ReadOnlySpan<CurveKey> keys = m_source.GetKeys(at.Curve);
            m_source.GetCurveInfo(at.Curve, info);
            if ((at.Index >= keys.Length) || info.Locked)
            {
                continue;
            }

            if (HasHandle(keys, at.Index, true)
                && Near(HandlePoint(keys[at.Index], true), local))
            {
                return new CurveHit(CurveHitKind.TangentOut, at);
            }

            if (HasHandle(keys, at.Index, false)
                && Near(HandlePoint(keys[at.Index], false), local))
            {
                return new CurveHit(CurveHitKind.TangentIn, at);
            }
        }

        for (int c = m_source.CurveCount - 1; c >= 0; c--)
        {
            m_source.GetCurveInfo(c, info);
            if (info.Locked)
            {
                continue;
            }

            ReadOnlySpan<CurveKey> keys = m_source.GetKeys(c);
            for (int i = keys.Length - 1; i >= 0; i--)
            {
                if (Near(KeyPoint(keys[i].Time, keys[i].Value), local))
                {
                    return new CurveHit(CurveHitKind.Key, new CurveKeyRef(c, i));
                }
            }
        }

        float time = TimeAtX(local.X);
        for (int c = m_source.CurveCount - 1; c >= 0; c--)
        {
            m_source.GetCurveInfo(c, info);
            if (info.Locked)
            {
                continue;
            }

            float y = KeyPoint(
                time, CoreMath.EvaluateCurve(m_source.GetKeys(c), time)).Y;
            if (CoreMath.Abs(y - local.Y) <= HitRadius)
            {
                return new CurveHit(CurveHitKind.Curve, new CurveKeyRef(c, 0));
            }
        }

        return hit;
    }

    public void OnTimeAxisChanged() => Invalidate();

    public void OnCurvesChanged()
    {
        if (m_source == null)
        {
            return;
        }

        // An undo may take keys away.
        for (int i = m_selection.Count - 1; i >= 0; i--)
        {
            if ((m_selection[i].Curve >= m_source.CurveCount)
                || (m_selection[i].Index >= m_source.GetKeys(m_selection[i].Curve).Length))
            {
                m_selection.RemoveAt(i);
            }
        }

        Invalidate();
    }

    public override void OnDraw(DrawContext ctx, Rect localBounds)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        base.OnDraw(ctx, localBounds);
        if (m_axis == null)
        {
            return;
        }

        Rect box = ContentBounds;
        ctx.PushClip(box);

        // The grid: a line at each labelled time, and at each value step, labelled.
        Color grid = PartColor("grid", new Color(1.0f, 1.0f, 1.0f, 0.08f));
        float timeStep = m_axis.TickStep(TimeRuler.MinLabelSpacing);
        for (long i = (long)CoreMath.Ceil(m_axis.Scroll / timeStep); ; i++)
        {
            float offset = m_axis.TimeToOffset((float)i * timeStep);
            if (offset > box.Width)
            {
                break;
            }

            ctx.VG.FillRect(
                new Rectangle(CoreMath.Floor(box.X + offset), box.Y, 1.0f, box.Height), grid);
        }

        float range = m_valueHigh - m_valueLow;
        float valueStep = 1.0f;
        if (box.Height > 0.0f)
        {
            // Labels 30 px apart at least.
            float least = range * 30.0f / box.Height;
            float magnitude = CoreMath.Pow(
                10.0f, CoreMath.Floor(CoreMath.Log(least) / CoreMath.Log(10.0f)));
            valueStep = 10.0f * magnitude;
            float[] multiples = [1.0f, 2.0f, 5.0f];
            foreach (float m in multiples)
            {
                if ((m * magnitude) >= (least * 0.9999f))
                {
                    valueStep = m * magnitude;
                    break;
                }
            }
        }

        // A line per step, at most one a pixel: a step too small for the values' float precision
        // (or not finite) would otherwise never reach the top.
        long maxLines = (long)box.Height + 2;
        bool stepUsable = float.IsFinite(valueStep) && (valueStep > 0.0f);
        long drawn = 0;
        for (long i = stepUsable ? (long)CoreMath.Ceil(m_valueLow / valueStep) : 0;
            stepUsable && (drawn < maxLines) && (((float)i * valueStep) <= m_valueHigh);
            i++, drawn++)
        {
            float value = (float)i * valueStep;
            float y = KeyPoint(0.0f, value).Y;
            ctx.VG.FillRect(
                new Rectangle(box.X, CoreMath.Floor(y), box.Width, 1.0f), grid);
            if (m_text.HasFont)
            {
                m_text.SetString(Toolkit.FormatStepped(value, valueStep));
                m_text.Draw(ctx, new Float2(box.X + 3.0f, y + 1.0f));
            }
        }

        if (m_source != null)
        {
            Color selected = PartColor("selected", new Color(1.0f, 1.0f, 1.0f, 1.0f));
            CurveInfo info = new CurveInfo();
            for (int c = 0; c < m_source.CurveCount; c++)
            {
                m_source.GetCurveInfo(c, info);
                ReadOnlySpan<CurveKey> keys = m_source.GetKeys(c);
                Color stroke = info.StrokeColor;
                if (info.Locked)
                {
                    stroke.A *= 0.45f;
                }

                if (!keys.IsEmpty)
                {
                    PathBuilder line = new PathBuilder();
                    for (float x = 0.0f; x <= (box.Width + 2.0f); x += 2.0f)
                    {
                        float t = m_axis.OffsetToTime(x);
                        Float2 on = KeyPoint(t, CoreMath.EvaluateCurve(keys, t));
                        if (x == 0.0f)
                        {
                            line.MoveTo(on.X, on.Y);
                        }
                        else
                        {
                            line.LineTo(on.X, on.Y);
                        }
                    }

                    ctx.VG.StrokePath(line.ToPath(), stroke, new StrokeStyle(1.5f));
                }

                for (int i = 0; i < keys.Length; i++)
                {
                    bool on = IsSelected(new CurveKeyRef(c, i));
                    Float2 at = KeyPoint(keys[i].Time, keys[i].Value);
                    if (on)
                    {
                        bool[] sides = [false, true];
                        foreach (bool outward in sides)
                        {
                            if (!HasHandle(keys, i, outward))
                            {
                                continue;
                            }

                            Float2 handle = HandlePoint(keys[i], outward);
                            PathBuilder arm = new PathBuilder();
                            arm.MoveTo(at.X, at.Y);
                            arm.LineTo(handle.X, handle.Y);
                            ctx.VG.StrokePath(
                                arm.ToPath(), selected, new StrokeStyle(1.0f));
                            PathBuilder knob = new PathBuilder();
                            ShapeBuilder.BuildCircle(handle, 3.0f, knob);
                            ctx.VG.FillPath(knob.ToPath(), selected);
                        }
                    }

                    PathBuilder diamond = new PathBuilder();
                    float r = on ? 5.0f : 4.0f;
                    diamond.MoveTo(at.X, at.Y - r);
                    diamond.LineTo(at.X + r, at.Y);
                    diamond.LineTo(at.X, at.Y + r);
                    diamond.LineTo(at.X - r, at.Y);
                    diamond.Close();
                    ctx.VG.FillPath(diamond.ToPath(), on ? selected : stroke);
                }
            }
        }

        Color playhead = PartColor("playhead", new Color(0.31f, 0.61f, 1.0f, 1.0f));
        ctx.VG.FillRect(
            new Rectangle(
                CoreMath.Floor(box.X + m_axis.TimeToOffset(m_axis.Playhead)),
                box.Y,
                1.0f,
                box.Height),
            playhead);
        if (m_drag == Drag.Box)
        {
            Color fill = PartColor("selection-box", new Color(0.31f, 0.61f, 1.0f, 0.2f));
            Rect area = new Rect(
                CoreMath.Min(m_pressAt.X, m_boxTo.X),
                CoreMath.Min(m_pressAt.Y, m_boxTo.Y),
                CoreMath.Abs(m_boxTo.X - m_pressAt.X),
                CoreMath.Abs(m_boxTo.Y - m_pressAt.Y));
            ctx.VG.FillRect(area.ToRectangle(), fill);
        }

        ctx.PopClip();
    }

    protected override void OnMouseDown(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if ((m_source == null) || (m_axis == null))
        {
            return;
        }

        // Events come in screen space.
        Float2 local = ConvertToNodeSpace(e.Position);
        if (e.Button == MouseButton.Middle)
        {
            e.Handled = true;
            m_drag = Drag.Pan;
            m_pressAt = local;
            m_panTime = m_axis.Scroll;
            m_panLow = m_valueLow;
            m_panHigh = m_valueHigh;
            return;
        }

        if (e.Button != MouseButton.Left)
        {
            return;
        }

        e.Handled = true;
        RequestFocus();
        m_pressAt = local;
        m_boxTo = local;
        m_additive = (e.Modifiers & (Events.KeyModShift | Events.KeyModCtrl)) != 0;
        CurveHit hit = HitTest(local);

        // A double click on the curve adds a key; on a key it is a click (a Shift+click soon after
        // selecting a key takes it away again).
        if ((e.ClickCount == 2) && (hit.What == CurveHitKind.Curve))
        {
            _ = InsertKey(hit.Key.Curve, TimeAtX(local.X));
            m_drag = Drag.None;
            return;
        }

        switch (hit.What)
        {
            case CurveHitKind.TangentIn:
            case CurveHitKind.TangentOut:
                m_pressed = hit.Key;
                m_handleOut = hit.What == CurveHitKind.TangentOut;
                m_drag = Drag.Handle;
                BeginMove();
                break;

            case CurveHitKind.Key:
                m_pressed = hit.Key;
                if (m_additive)
                {
                    Select(hit.Key, !IsSelected(hit.Key));
                }
                else if (!IsSelected(hit.Key))
                {
                    m_selection.Clear();
                    m_selection.Add(hit.Key);
                }

                m_drag = IsSelected(hit.Key) ? Drag.Pending : Drag.None;
                break;

            default:
                if (!m_additive)
                {
                    m_selection.Clear();
                }

                m_drag = Drag.Box;
                break;
        }

        Invalidate();
    }

    protected override void OnMouseMove(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if ((m_drag == Drag.None) || (m_source == null) || (m_axis == null))
        {
            return;
        }

        Float2 local = ConvertToNodeSpace(e.Position);
        switch (m_drag)
        {
            case Drag.Pending:
                if ((CoreMath.Abs(local.X - m_pressAt.X) < DragThreshold)
                    && (CoreMath.Abs(local.Y - m_pressAt.Y) < DragThreshold))
                {
                    return;
                }

                m_drag = Drag.Keys;
                BeginMove();
                MoveTo(local, (e.Modifiers & Events.KeyModShift) != 0);
                break;

            case Drag.Keys:
                MoveTo(local, (e.Modifiers & Events.KeyModShift) != 0);
                break;

            case Drag.Handle:
                DragHandle(local);
                break;

            case Drag.Box:
                m_boxTo = local;
                Invalidate();
                break;

            case Drag.Pan:
                {
                    Rect box = ContentBounds;
                    float perPixel = (box.Height > 0.0f)
                        ? ((m_panHigh - m_panLow) / box.Height)
                        : 0.0f;
                    float shift = (local.Y - m_pressAt.Y) * perPixel;
                    m_valueLow = m_panLow + shift;
                    m_valueHigh = m_panHigh + shift;
                    m_axis.Scroll =
                        m_panTime - ((local.X - m_pressAt.X) / m_axis.PixelsPerSecond);
                    Invalidate();
                    break;
                }

            default:
                break;
        }
    }

    protected override void OnMouseUp(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if (m_drag == Drag.Pan)
        {
            if (e.Button == MouseButton.Middle)
            {
                m_drag = Drag.None;
            }

            return;
        }

        if (e.Button != MouseButton.Left)
        {
            return;
        }

        if ((m_drag == Drag.Box) && (m_source != null))
        {
            Float2 to = ConvertToNodeSpace(e.Position);
            float left = CoreMath.Min(m_pressAt.X, to.X);
            float right = CoreMath.Max(m_pressAt.X, to.X);
            float top = CoreMath.Min(m_pressAt.Y, to.Y);
            float bottom = CoreMath.Max(m_pressAt.Y, to.Y);
            CurveInfo info = new CurveInfo();
            for (int c = 0; c < m_source.CurveCount; c++)
            {
                m_source.GetCurveInfo(c, info);
                if (info.Locked)
                {
                    continue;
                }

                ReadOnlySpan<CurveKey> keys = m_source.GetKeys(c);
                for (int i = 0; i < keys.Length; i++)
                {
                    Float2 at = KeyPoint(keys[i].Time, keys[i].Value);
                    if ((at.X >= left) && (at.X <= right) && (at.Y >= top)
                        && (at.Y <= bottom))
                    {
                        Select(new CurveKeyRef(c, i), true);
                    }
                }
            }

            m_drag = Drag.None;
            Invalidate();
            return;
        }

        if ((m_drag == Drag.Pending) && !m_additive)
        {
            // A click on a key of several selected selects it alone.
            m_selection.Clear();
            m_selection.Add(m_pressed);
            Invalidate();
        }

        EndDrag(true);
    }

    protected override void OnPointerCancel(MouseEvent e) => EndDrag(false);

    protected override void OnKeyDown(KeyEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        KeyCode key = (KeyCode)e.KeyCode;
        if ((key == KeyCode.Escape) && ((m_drag == Drag.Keys) || (m_drag == Drag.Handle)))
        {
            e.Handled = true;
            EndDrag(false);
            return;
        }

        if ((e.Modifiers == 0) && ((key == KeyCode.Delete) || (key == KeyCode.Backspace))
            && (m_drag == Drag.None))
        {
            e.Handled = DeleteSelected();
        }
    }

    protected override void OnMouseWheel(WheelEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if (m_axis == null)
        {
            return;
        }

        // Shift may turn the wheel sideways.
        float steps = (e.Delta.Y != 0.0f) ? e.Delta.Y : e.Delta.X;
        if (steps == 0.0f)
        {
            return;
        }

        e.Handled = true;
        Float2 local = ConvertToNodeSpace(e.Position);
        float factor = CoreMath.Pow(1.2f, steps);
        bool timeOnly = (e.Modifiers & Events.KeyModCtrl) != 0;
        bool valueOnly = (e.Modifiers & Events.KeyModShift) != 0;
        if (!valueOnly)
        {
            m_axis.ZoomAbout(TimeAtX(local.X), factor);
        }

        if (!timeOnly)
        {
            float value = ValueAtY(local.Y);
            SetValueRange(
                value - ((value - m_valueLow) / factor),
                value + ((m_valueHigh - value) / factor));
        }

        Invalidate();
    }

    protected override void OnContextMenu(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if (m_source == null)
        {
            return;
        }

        e.Handled = true;
        OpenMenu(ConvertToNodeSpace(e.Position), e.Position);
    }

    protected override void OnTextStyleChange()
    {
        m_text.Font = Font;
        m_text.SetFontSelection(
            FontService, GetTextStyle().FontFamily, GetTextStyle().Selection);
        m_text.Color = TextColor;
        m_text.SetAlignment(TextHAlign.Start, TextVAlign.Top);
    }

    private static bool Near(Float2 a, Float2 b) =>
        (CoreMath.Abs(a.X - b.X) <= HitRadius) && (CoreMath.Abs(a.Y - b.Y) <= HitRadius);

    private Color PartColor(string name, Color fallback)
    {
        PartStyle part = GetPartStyle(name);
        Color color = part.HasBackground ? part.Box.BackgroundColor : fallback;
        color.A *= part.Opacity;
        return color;
    }

    private bool HasSelectedOn(int curve)
    {
        foreach (CurveKeyRef at in m_selection)
        {
            if (at.Curve == curve)
            {
                return true;
            }
        }

        return false;
    }

    private void Select(CurveKeyRef key, bool on)
    {
        for (int i = 0; i < m_selection.Count; i++)
        {
            if (m_selection[i] == key)
            {
                if (!on)
                {
                    m_selection.RemoveAt(i);
                }

                return;
            }
        }

        if (on)
        {
            m_selection.Add(key);
        }
    }

    private void EditSelected(CurveKeyChange change)
    {
        if ((m_source == null) || (m_selection.Count == 0))
        {
            return;
        }

        m_source.BeginKeysEdit();
        for (int c = 0; c < m_source.CurveCount; c++)
        {
            if (!HasSelectedOn(c))
            {
                continue;
            }

            List<CurveKey> keys = [];
            foreach (CurveKey key in m_source.GetKeys(c))
            {
                keys.Add(key);
            }

            Span<CurveKey> span = CollectionsMarshal.AsSpan(keys);
            foreach (CurveKeyRef at in m_selection)
            {
                if ((at.Curve == c) && (at.Index < keys.Count))
                {
                    change(ref span[at.Index]);
                }
            }

            CoreMath.ApplyCurveTangentModes(span);
            m_source.PreviewKeys(c, span);
        }

        m_source.CommitKeysEdit();
    }

    private void BeginMove()
    {
        m_original.Clear();
        for (int c = 0; c < m_source!.CurveCount; c++)
        {
            List<CurveKey> keys = [];
            foreach (CurveKey key in m_source.GetKeys(c))
            {
                keys.Add(key);
            }

            m_original.Add(keys);
        }

        m_originalSelection.Clear();
        m_originalSelection.AddRange(m_selection);
        m_source.BeginKeysEdit();
    }

    private void MoveTo(Float2 local, bool lockAxis)
    {
        if ((m_pressed.Curve >= m_original.Count)
            || (m_pressed.Index >= m_original[m_pressed.Curve].Count))
        {
            return;
        }

        CurveKey anchor = m_original[m_pressed.Curve][m_pressed.Index];
        float dt = TimeAtX(local.X) - TimeAtX(m_pressAt.X);
        float dv = ValueAtY(local.Y) - ValueAtY(m_pressAt.Y);
        if (lockAxis)
        {
            if (CoreMath.Abs(local.X - m_pressAt.X) >= CoreMath.Abs(local.Y - m_pressAt.Y))
            {
                dv = 0.0f;
            }
            else
            {
                dt = 0.0f;
            }
        }

        // The pressed key lands on a frame; the rest keep their spacing.
        dt = m_axis!.Snap(anchor.Time + dt) - anchor.Time;
        List<CurveKeyRef> selection = [];
        CurveInfo info = new CurveInfo();
        for (int c = 0; c < m_original.Count; c++)
        {
            bool any = false;
            foreach (CurveKeyRef at in m_originalSelection)
            {
                any = any || (at.Curve == c);
            }

            if (!any)
            {
                continue;
            }

            m_source!.GetCurveInfo(c, info);
            List<CurveKey> keys = [];
            List<bool> moved = [];
            for (int i = 0; i < m_original[c].Count; i++)
            {
                CurveKey key = m_original[c][i];
                bool selected = false;
                foreach (CurveKeyRef at in m_originalSelection)
                {
                    selected = selected || ((at.Curve == c) && (at.Index == i));
                }

                if (selected)
                {
                    key.Time = CoreMath.Clamp(key.Time + dt, 0.0f, m_axis.Duration);
                    key.Value += dv;
                    if (info.HasRange)
                    {
                        key.Value = CoreMath.Clamp(key.Value, info.Min, info.Max);
                    }
                }

                keys.Add(key);
                moved.Add(selected);
            }

            // Sorted by time again, stably: a moved key passes the others, ties keep their order.
            for (int i = 1; i < keys.Count; i++)
            {
                for (int j = i; (j > 0) && (keys[j].Time < keys[j - 1].Time); j--)
                {
                    (keys[j - 1], keys[j]) = (keys[j], keys[j - 1]);
                    (moved[j - 1], moved[j]) = (moved[j], moved[j - 1]);
                }
            }

            Span<CurveKey> span = CollectionsMarshal.AsSpan(keys);
            CoreMath.ApplyCurveTangentModes(span);
            m_source.PreviewKeys(c, span);
            for (int n = 0; n < keys.Count; n++)
            {
                if (moved[n])
                {
                    selection.Add(new CurveKeyRef(c, n));
                }
            }
        }

        // The selection follows its keys to their places; each step starts again from the
        // originals.
        m_selection.Clear();
        m_selection.AddRange(selection);
        Invalidate();
    }

    private void DragHandle(Float2 local)
    {
        if ((m_pressed.Curve >= m_original.Count)
            || (m_pressed.Index >= m_original[m_pressed.Curve].Count))
        {
            return;
        }

        List<CurveKey> keys = [];
        foreach (CurveKey key in m_original[m_pressed.Curve])
        {
            keys.Add(key);
        }

        Span<CurveKey> span = CollectionsMarshal.AsSpan(keys);
        ref CurveKey at = ref span[m_pressed.Index];
        float dt = TimeAtX(local.X) - at.Time;
        float dv = ValueAtY(local.Y) - at.Value;

        // A handle stays on its side of its key: past it, nearly upright.
        const float least = 1e-4f;
        dt = m_handleOut ? CoreMath.Max(dt, least) : CoreMath.Min(dt, -least);
        float slope = dv / dt;
        if ((at.TangentMode == CurveTangentMode.Auto)
            || (at.TangentMode == CurveTangentMode.Flat))
        {
            at.TangentMode = CurveTangentMode.Smooth;
        }

        if (at.TangentMode == CurveTangentMode.Smooth)
        {
            at.TangentIn = slope;
            at.TangentOut = slope;
        }
        else if (m_handleOut)
        {
            at.TangentOut = slope;
        }
        else
        {
            at.TangentIn = slope;
        }

        CoreMath.ApplyCurveTangentModes(span);
        m_source!.PreviewKeys(m_pressed.Curve, span);
        Invalidate();
    }

    private void EndDrag(bool commit)
    {
        Drag drag = m_drag;
        m_drag = Drag.None;
        if ((drag != Drag.Keys) && (drag != Drag.Handle))
        {
            return;
        }

        if (m_source == null)
        {
            return;
        }

        if (commit)
        {
            m_source.CommitKeysEdit();
        }
        else
        {
            m_source.CancelKeysEdit();
            m_selection.Clear();
            m_selection.AddRange(m_originalSelection);
            m_originalSelection.Clear();
        }

        m_original.Clear();
        Invalidate();
    }

    private void Frame(bool selectionOnly)
    {
        if ((m_source == null) || (m_axis == null))
        {
            return;
        }

        bool any = false;
        float t0 = 0.0f;
        float t1 = 0.0f;
        float v0 = 0.0f;
        float v1 = 0.0f;
        bool rangedAny = false;
        float ranged = 0.0f;
        float rangedHigh = 0.0f;

        void Take(float t, float v)
        {
            if (!any)
            {
                t0 = t;
                t1 = t;
                v0 = v;
                v1 = v;
                any = true;
                return;
            }

            t0 = CoreMath.Min(t0, t);
            t1 = CoreMath.Max(t1, t);
            v0 = CoreMath.Min(v0, v);
            v1 = CoreMath.Max(v1, v);
        }

        CurveInfo info = new CurveInfo();
        for (int c = 0; c < m_source.CurveCount; c++)
        {
            ReadOnlySpan<CurveKey> keys = m_source.GetKeys(c);
            if (selectionOnly)
            {
                foreach (CurveKeyRef at in m_selection)
                {
                    if ((at.Curve == c) && (at.Index < keys.Length))
                    {
                        Take(keys[at.Index].Time, keys[at.Index].Value);
                    }
                }

                continue;
            }

            m_source.GetCurveInfo(c, info);
            foreach (CurveKey key in keys)
            {
                Take(key.Time, key.Value);
            }

            // The curve between its keys, an overshoot seen.
            if (keys.Length > 1)
            {
                for (int s = 0; s <= 64; s++)
                {
                    float t = keys[0].Time
                        + ((keys[^1].Time - keys[0].Time) * (float)s / 64.0f);
                    Take(t, CoreMath.EvaluateCurve(keys, t));
                }
            }

            if (info.HasRange)
            {
                ranged = !rangedAny ? info.Min : CoreMath.Min(ranged, info.Min);
                rangedHigh = !rangedAny ? info.Max : CoreMath.Max(rangedHigh, info.Max);
                rangedAny = true;
            }
        }

        if (!any)
        {
            return;
        }

        // A framing shows at least the ranges.
        if (rangedAny)
        {
            v0 = CoreMath.Min(v0, ranged);
            v1 = CoreMath.Max(v1, rangedHigh);
        }

        if ((t1 - t0) < 1e-4f)
        {
            t0 -= 0.5f;
            t1 += 0.5f;
        }

        if ((v1 - v0) < 1e-4f)
        {
            v0 -= 1.0f;
            v1 += 1.0f;
        }

        float timeMargin = (t1 - t0) * 0.05f;
        float valueMargin = (v1 - v0) * 0.1f;
        m_axis.Frame(t0 - timeMargin, t1 + timeMargin, ContentBounds.Width);
        SetValueRange(v0 - valueMargin, v1 + valueMargin);
    }

    private void OpenMenu(Float2 local, Float2 screen)
    {
        Node? top = RootNode;
        if (top == null)
        {
            return;
        }

        CurveHit hit = HitTest(local);
        if ((hit.What == CurveHitKind.Key) && !IsSelected(hit.Key))
        {
            m_selection.Clear();
            m_selection.Add(hit.Key);
            Invalidate();
        }

        m_menu = new Menu();
        ShareTextStyle(m_menu, false);
        m_menu.SetAutoWidth(true);
        if (hit.What == CurveHitKind.Key)
        {
            // Checked where every selected key agrees.
            bool sameInterp = true;
            bool sameMode = true;
            CurveKeyInterpolation interp = CurveKeyInterpolation.Cubic;
            CurveTangentMode mode = CurveTangentMode.Auto;
            for (int n = 0; n < m_selection.Count; n++)
            {
                CurveKey key = m_source!.GetKeys(m_selection[n].Curve)[m_selection[n].Index];
                if (n == 0)
                {
                    interp = key.Interpolation;
                    mode = key.TangentMode;
                }

                sameInterp = sameInterp && (key.Interpolation == interp);
                sameMode = sameMode && (key.TangentMode == mode);
            }

            string[] interpNames = ["Constant", "Linear", "Cubic"];
            CurveKeyInterpolation[] interps =
            [
                CurveKeyInterpolation.Constant,
                CurveKeyInterpolation.Linear,
                CurveKeyInterpolation.Cubic,
            ];

            for (int i = 0; i < 3; i++)
            {
                CurveKeyInterpolation value = interps[i];
                _ = m_menu.AddCheckItem(
                    interpNames[i],
                    sameInterp && (interp == value),
                    on => SetInterpolation(value));
            }

            m_menu.AddSeparator();
            string[] modeNames = ["Auto", "Smooth", "Flat", "Broken"];
            CurveTangentMode[] modes =
            [
                CurveTangentMode.Auto,
                CurveTangentMode.Smooth,
                CurveTangentMode.Flat,
                CurveTangentMode.Broken,
            ];

            for (int i = 0; i < 4; i++)
            {
                CurveTangentMode value = modes[i];
                _ = m_menu.AddCheckItem(
                    modeNames[i], sameMode && (mode == value), on => SetTangentMode(value));
            }

            m_menu.AddSeparator();
            _ = m_menu.AddItem("Delete", () => _ = DeleteSelected());
        }
        else
        {
            _ = m_menu.AddItem("Frame all", FrameAll);
            MenuItem selected = m_menu.AddItem("Frame selection", FrameSelection);
            selected.Enabled = m_selection.Count != 0;
        }

        m_menu.Open(this, top.ConvertToNodeSpace(screen));
    }
}

/// One change to a key in place, as the curve view's EditSelected applies it.
public delegate void CurveKeyChange(ref CurveKey key);
