using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.VG;
using CoreMath = Diligent.Core.Math;

namespace Diligent.GUI;

// The gradient view edits one of Core's gradients as a value: its colour stops (sRGB) and alpha
// stops apart, and the space they blend in, drawn with Core's EvaluateGradient so what is edited is
// what plays (no gradient model of the toolkit's).
//   - A strip: alpha stops above a bar of the gradient over a checkerboard, colour stops below it.
//   - A click on the strip adds a stop there (an alpha stop on its upper half, a colour stop on its
//     lower), of the gradient's colour or alpha at that place, and a drag moves it; a press on a
//     stop selects it and a drag moves it, the stops sorted again as it passes; a drag off the
//     strip takes it away (back on, it returns), though never a kind's last stop. Escape gives a
//     drag up.
//   - A double click on a colour stop, or a click on its swatch, opens the colour picker as a popup
//     (its drags preview, closing it is the change, Escape gives it up); an alpha stop has a number
//     field; the selected stop's place has one too; the interpolation is a drop-down.
// The value is the GUI's ColorGradient, as a property grid's gradient row carries it. It reports
// each step of a gesture (changing), its end (changed) and a gesture given up (cancelled, the value
// back as it was); whoever holds the gradient writes it.
//
// WHERE THE BEEF REACHED IN: the strip read and wrote the view's state through Beef's `[Friend]`.
// Here those members are `internal` to the toolkit, which the strip is part of.

/// A stop of a gradient: which kind, and its place among that kind's stops.
public readonly struct GradientStopRef : IEquatable<GradientStopRef>
{
    public GradientStopRef(bool alpha, int index)
    {
        Alpha = alpha;
        Index = index;
    }

    public bool Alpha { get; }

    /// -1: none.
    public int Index { get; init; }

    public bool IsValid => Index >= 0;

    public static GradientStopRef None => new GradientStopRef(false, -1);

    public static bool operator ==(GradientStopRef a, GradientStopRef b) =>
        (a.Alpha == b.Alpha) && (a.Index == b.Index);

    public static bool operator !=(GradientStopRef a, GradientStopRef b) => !(a == b);

    public bool Equals(GradientStopRef other) => this == other;

    public override bool Equals(object? obj) => (obj is GradientStopRef other) && Equals(other);

    public override int GetHashCode() => HashCode.Combine(Alpha, Index);
}

/// A gradient view's strip: the bar and the stops either side of it, and their gestures.
[GuiReflect]
public partial class GradientStrip : UIWidget
{
    // Each stop lane's height.
    public const float Lane = 12.0f;

    public const float HitRadius = 6.0f;

    // Past the strip by this much, a dragged stop goes.
    public const float PullOff = 24.0f;

    // The view it is a part of, which holds it.
    private readonly GradientView m_view;

    private bool m_dragging;

    public GradientStrip(GradientView view)
    {
        m_view = view;
        Tag = "gradientstrip";
        EditLayoutStyle(s => s.Height = LayoutLength.Px(48.0f));
    }

    /// The bar between the lanes.
    public Rect BarBounds
    {
        get
        {
            Rect box = ContentBounds;
            return new Rect(
                box.X,
                box.Y + Lane,
                box.Width,
                CoreMath.Max(0.0f, box.Height - (2.0f * Lane)));
        }
    }

    internal bool DraggingInternal
    {
        get => m_dragging;
        set => m_dragging = value;
    }

    /// The parts it draws: a sheet reaches only the parts named here.
    public override void CollectStyleParts(List<string> outParts)
    {
        ArgumentNullException.ThrowIfNull(outParts);

        outParts.Add("selected");
    }

    /// Where a time is across it, and back (its own space).
    public float XAt(float time)
    {
        Rect box = ContentBounds;
        return box.X + (CoreMath.Clamp(time, 0.0f, 1.0f) * box.Width);
    }

    public float TimeAt(float x)
    {
        Rect box = ContentBounds;
        return (box.Width > 0.0f)
            ? CoreMath.Clamp((x - box.X) / box.Width, 0.0f, 1.0f)
            : 0.0f;
    }

    /// The stop under `local`, if any.
    public GradientStopRef StopAt(Float2 local)
    {
        Rect box = ContentBounds;
        ColorGradient value = m_view.Value;
        bool alphaLane = local.Y < (box.Y + Lane + 2.0f);
        bool colorLane = local.Y > (box.Bottom - Lane - 2.0f);
        GradientStopRef best = GradientStopRef.None;
        float bestDistance = HitRadius + 1.0f;
        if (alphaLane)
        {
            for (int i = 0; i < value.Alphas.Count; i++)
            {
                float d = CoreMath.Abs(XAt(value.Alphas[i].Time) - local.X);
                if ((d <= HitRadius) && (d < bestDistance))
                {
                    best = new GradientStopRef(true, i);
                    bestDistance = d;
                }
            }
        }

        if (colorLane)
        {
            for (int i = 0; i < value.Colors.Count; i++)
            {
                float d = CoreMath.Abs(XAt(value.Colors[i].Time) - local.X);
                if ((d <= HitRadius) && (d < bestDistance))
                {
                    best = new GradientStopRef(false, i);
                    bestDistance = d;
                }
            }
        }

        return best;
    }

    public override void OnDraw(DrawContext ctx, Rect localBounds)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        base.OnDraw(ctx, localBounds);
        ColorGradient value = m_view.Value;
        Rect bar = BarBounds;
        if ((bar.Width <= 0.0f) || (bar.Height <= 0.0f))
        {
            return;
        }

        // The bar: the gradient over a checkerboard, a column a pixel or two wide at a time.
        ColorPickerDetail.DrawChecker(ctx, bar);
        for (float x = 0.0f; x < bar.Width; x += 2.0f)
        {
            Color color = value.Evaluate((x + 1.0f) / bar.Width);
            ctx.VG.FillRect(
                new Rectangle(
                    bar.X + x, bar.Y, CoreMath.Min(2.0f, bar.Width - x), bar.Height),
                color);
        }

        PartStyle selectedPart = GetPartStyle("selected");
        Color selected = selectedPart.HasBackground
            ? selectedPart.Box.BackgroundColor
            : new Color(1.0f, 1.0f, 1.0f, 1.0f);
        Color edge = TextColor;
        GradientStopRef chosen = m_view.Selected;

        // A stop: a triangle pointing at the bar, filled with its colour or its alpha as grey.
        void Marker(float time, bool above, Color fill, bool on)
        {
            float x = XAt(time);
            float tip = above ? bar.Y : bar.Bottom;
            float foot = above ? (bar.Y - Lane) : (bar.Bottom + Lane);
            PathBuilder shape = new PathBuilder();
            shape.MoveTo(x, tip);
            shape.LineTo(x + 5.0f, foot);
            shape.LineTo(x - 5.0f, foot);
            shape.Close();
            Path path = shape.ToPath();
            ctx.VG.FillPath(path, fill);
            ctx.VG.StrokePath(
                path, on ? selected : edge, new StrokeStyle(on ? 2.0f : 1.0f));
        }

        for (int i = 0; i < value.Alphas.Count; i++)
        {
            float a = value.Alphas[i].Alpha;
            Marker(
                value.Alphas[i].Time,
                true,
                new Color(a, a, a, 1.0f),
                chosen.Alpha && (chosen.Index == i));
        }

        for (int i = 0; i < value.Colors.Count; i++)
        {
            Color c = value.Colors[i].Color;
            c.A = 1.0f;
            Marker(value.Colors[i].Time, false, c, !chosen.Alpha && (chosen.Index == i));
        }
    }

    protected override void OnMouseDown(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if (e.Button != MouseButton.Left)
        {
            return;
        }

        e.Handled = true;
        m_view.RequestFocus();

        // Events come in screen space.
        Float2 local = ConvertToNodeSpace(e.Position);
        GradientStopRef stop = StopAt(local);
        if ((e.ClickCount == 2) && stop.IsValid)
        {
            m_view.Select(stop);
            if (!stop.Alpha)
            {
                m_view.OpenPicker();
            }

            return;
        }

        m_view.BeginGestureInternal();
        if (!stop.IsValid)
        {
            // A click on nothing adds a stop there, and the drag goes on with it.
            Rect box = ContentBounds;
            bool alpha = local.Y < (box.Y + (box.Height * 0.5f));
            if ((m_view.MaxStops != 0)
                && (m_view.CountInternal(alpha) >= (int)m_view.MaxStops))
            {
                m_view.GestureInternal = false;
                return;
            }

            stop = m_view.InsertInternal(alpha, TimeAt(local.X));
        }

        m_view.BeginStripDragInternal(stop);
        m_view.Invalidate();
        m_dragging = true;
    }

    protected override void OnMouseMove(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if (!m_dragging)
        {
            return;
        }

        Float2 local = ConvertToNodeSpace(e.Position);
        Rect box = ContentBounds;
        bool off = (local.Y < (box.Y - PullOff)) || (local.Y > (box.Bottom + PullOff));
        m_view.DragStopInternal(TimeAt(local.X), off);
    }

    protected override void OnMouseUp(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if (!m_dragging || (e.Button != MouseButton.Left))
        {
            return;
        }

        m_dragging = false;
        m_view.EndStopDragInternal();
    }

    protected override void OnPointerCancel(MouseEvent e)
    {
        if (!m_dragging)
        {
            return;
        }

        m_dragging = false;
        m_view.CancelGestureInternal();
    }
}

[GuiReflect(true)]
public partial class GradientView : UIWidget
{
    private readonly GradientStrip m_strip;
    private readonly UIWidget m_controls;
    private readonly ComboBox m_interpolation;
    private readonly Label m_timeLabel;
    private readonly NumberField m_time;
    private readonly Label m_alphaLabel;
    private readonly NumberField m_alpha;
    private readonly ColorSwatch m_swatch;
    private readonly PropertyColorPopup m_popup;
    private readonly ColorGradient m_value = new();

    // The value when the gesture began.
    private readonly ColorGradient m_before = new();

    // The value the drag works from.
    private readonly ColorGradient m_dragBase = new();

    private GradientStopRef m_selected = GradientStopRef.None;
    private uint m_maxStops;

    // The controls are being set from the value.
    private bool m_showing;

    // A gesture under way.
    private bool m_gesture;

    // The open picker has changed the colour.
    private bool m_picking;
    private GradientStopRef m_beforeSelected = GradientStopRef.None;

    // The stop the strip drags, in m_dragBase.
    private GradientStopRef m_dragStop = GradientStopRef.None;
    private bool m_pulledOff;
    private System.Action<ColorGradient>? m_onChanging;
    private System.Action<ColorGradient>? m_onChanged;
    private System.Action? m_onCancelled;

    public GradientView()
    {
        Tag = "gradientview";
        TabFocusable = true;
        EditLayoutStyle(s =>
        {
            s.Direction = FlexDirection.Column;
            s.RowGap = 6.0f;
        });

        m_strip = new GradientStrip(this);
        AddChild(m_strip);

        m_controls = new UIWidget();
        m_controls.EditLayoutStyle(s =>
        {
            s.Direction = FlexDirection.Row;
            s.ColumnGap = 6.0f;
            s.AlignItems = Align.Center;
        });

        AddChild(m_controls);
        m_interpolation = new ComboBox();

        // GradientInterpolation's order.
        string[] spaces = ["sRGB", "Linear light", "OKLab", "Constant"];
        foreach (string name in spaces)
        {
            m_interpolation.AddItem(name);
        }

        m_interpolation.EditLayoutStyle(s => s.Width = LayoutLength.Px(110.0f));
        m_interpolation.SetOnSelectionChanged(PickedInterpolation);
        m_controls.AddChild(m_interpolation);

        m_timeLabel = MakeLabel("At");
        m_time = MakeField(0.0, 1.0, 0.01);
        m_time.SetOnValueChanging(value => TypedTime(value, false));
        m_time.SetOnValueChanged(value => TypedTime(value, true));
        m_time.SetOnValueCancelled(CancelGestureInternal);

        m_alphaLabel = MakeLabel("Alpha");
        m_alpha = MakeField(0.0, 1.0, 0.01);
        m_alpha.SetOnValueChanging(value => TypedAlpha(value, false));
        m_alpha.SetOnValueChanged(value => TypedAlpha(value, true));
        m_alpha.SetOnValueCancelled(CancelGestureInternal);

        m_swatch = new ColorSwatch();
        m_swatch.EditLayoutStyle(s =>
        {
            s.Width = LayoutLength.Px(40.0f);
            s.Height = LayoutLength.Px(20.0f);
            s.Shrink = 0.0f;
        });

        m_swatch.ShowsAlpha = false;
        m_swatch.SetOnClick(OpenPicker);
        m_controls.AddChild(m_swatch);

        m_popup = new PropertyColorPopup();

        // A gradient's alpha is its alpha stops'.
        m_popup.Picker.ShowsAlpha = false;
        m_popup.Picker.SetOnColorChanging(PickedColor);
        m_popup.Picker.SetOnColorChanged(PickedColor);
        ShowSelection();
    }

    /// The gradient (borrowed: read it, never change it). Set from code it is copied, shown, and
    /// nothing is reported.
    public ColorGradient Value
    {
        get => m_value;
        set
        {
            m_value.Set(value);
            if (m_selected.IsValid && (m_selected.Index >= CountInternal(m_selected.Alpha)))
            {
                m_selected = GradientStopRef.None;
            }

            ShowSelection();
            Invalidate();
        }
    }

    /// The most stops of each kind (a particle gradient's eight); 0: no limit.
    public uint MaxStops
    {
        get => m_maxStops;
        set => m_maxStops = value;
    }

    public GradientStopRef Selected => m_selected;

    public GradientStrip Strip => m_strip;

    public ComboBox InterpolationBox => m_interpolation;

    public NumberField TimeField => m_time;

    public NumberField AlphaField => m_alpha;

    public ColorSwatch Swatch => m_swatch;

    /// The picker, while it is open.
    public ColorPicker? Picker
    {
        get
        {
            EventDispatcher? dispatcher = m_popup.EventDispatcher;
            return ((dispatcher != null) && dispatcher.IsPopupOpen(m_popup))
                ? m_popup.Picker
                : null;
        }
    }

    internal bool GestureInternal
    {
        get => m_gesture;
        set => m_gesture = value;
    }

    public void SetOnGradientChanging(System.Action<ColorGradient>? callback) =>
        m_onChanging = callback;

    public void SetOnGradientChanged(System.Action<ColorGradient>? callback) =>
        m_onChanged = callback;

    /// A gesture given up: the value is as it was before it.
    public void SetOnGradientCancelled(System.Action? callback) => m_onCancelled = callback;

    public void Select(GradientStopRef stop)
    {
        GradientStopRef chosen = stop;
        if (chosen.IsValid && (chosen.Index >= CountInternal(chosen.Alpha)))
        {
            chosen = GradientStopRef.None;
        }

        m_selected = chosen;
        ShowSelection();
        Invalidate();
    }

    /// Adds a stop at `time` of the gradient's colour or alpha there; false when the kind is full.
    public bool AddStop(bool alpha, float time)
    {
        if ((m_maxStops != 0) && (CountInternal(alpha) >= (int)m_maxStops))
        {
            return false;
        }

        Select(InsertInternal(alpha, time));
        Changed(true);
        return true;
    }

    /// Takes the selected stop away; false when there is none, or it is its kind's last.
    public bool RemoveSelected()
    {
        if (!m_selected.IsValid || (CountInternal(m_selected.Alpha) <= 1))
        {
            return false;
        }

        Erase(m_selected);
        m_selected = GradientStopRef.None;
        ShowSelection();
        Changed(true);
        return true;
    }

    /// Opens the picker on the selected colour stop.
    public void OpenPicker()
    {
        EventDispatcher? dispatcher = EventDispatcher;
        if ((dispatcher == null) || !m_selected.IsValid || m_selected.Alpha
            || (Picker != null))
        {
            return;
        }

        ShareTextStyle(m_popup, false);
        Color color = m_value.Colors[m_selected.Index].Color;
        color.A = 1.0f;
        m_popup.Picker.ColorValue = color;
        m_picking = false;
        PopupOptions options = new PopupOptions
        {
            Anchor = m_swatch,
            TakesFocus = true,
            FitContent = true,
            OnClosed = reason => PickerClosed(reason == PopupCloseReason.Escape),
        };

        PopupPlacement placement = options.Placement;
        placement.Side = PopupSide.Below;
        placement.Align = PopupAlign.Start;
        placement.Gap = 2.0f;
        placement.Shrink = true;
        options.Placement = placement;
        dispatcher.OpenPopup(this, m_popup, options);
    }

    internal int CountInternal(bool alpha) =>
        alpha ? m_value.Alphas.Count : m_value.Colors.Count;

    // Puts a stop at `time` of what the gradient has there; where it went.
    internal GradientStopRef InsertInternal(bool alpha, float time)
    {
        Color here = m_value.Evaluate(time);
        if (alpha)
        {
            int alphaAt = 0;
            while ((alphaAt < m_value.Alphas.Count) && (m_value.Alphas[alphaAt].Time <= time))
            {
                alphaAt++;
            }

            m_value.Alphas.Insert(alphaAt, new GradientAlphaStop(time, here.A));
            return new GradientStopRef(true, alphaAt);
        }

        int at = 0;
        while ((at < m_value.Colors.Count) && (m_value.Colors[at].Time <= time))
        {
            at++;
        }

        m_value.Colors.Insert(
            at, new GradientColorStop(time, new Color(here.R, here.G, here.B, 1.0f)));
        return new GradientStopRef(false, at);
    }

    // A gesture's start: what a cancel puts back.
    internal void BeginGestureInternal()
    {
        if (m_gesture)
        {
            return;
        }

        m_gesture = true;
        m_before.Set(m_value);
        m_beforeSelected = m_selected;
    }

    // The strip picked `stop` up: the drag works from the value as it is now.
    internal void BeginStripDragInternal(GradientStopRef stop)
    {
        m_selected = stop;
        m_dragStop = stop;
        m_dragBase.Set(m_value);
        ShowSelection();
    }

    internal void CancelGestureInternal()
    {
        if (!m_gesture)
        {
            return;
        }

        m_gesture = false;
        m_value.Set(m_before);
        m_selected = m_beforeSelected;
        m_pulledOff = false;
        ShowSelection();
        Invalidate();
        m_onCancelled?.Invoke();
    }

    // The strip's drag: the stop to `time`, or off the strip (gone while it stays off).
    internal void DragStopInternal(float time, bool off)
    {
        if (!m_dragStop.IsValid)
        {
            return;
        }

        m_value.Set(m_dragBase);
        m_pulledOff = off && (CountInternal(m_dragStop.Alpha) > 1);
        if (m_pulledOff)
        {
            Erase(m_dragStop);
            m_selected = GradientStopRef.None;
        }
        else
        {
            m_selected = MoveStop(m_dragStop, time);
        }

        ShowSelection();
        Changed(false);
    }

    internal void EndStopDragInternal()
    {
        m_dragStop = GradientStopRef.None;
        m_pulledOff = false;
        if (m_gesture)
        {
            if (m_value.Equals(m_before))
            {
                // A click on a stop: nothing changed.
                m_gesture = false;
            }
            else
            {
                Changed(true);
            }
        }
    }

    protected override void OnKeyDown(KeyEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        KeyCode key = (KeyCode)e.KeyCode;
        if ((key == KeyCode.Escape) && m_strip.DraggingInternal)
        {
            e.Handled = true;
            m_strip.DraggingInternal = false;
            CancelGestureInternal();
            return;
        }

        if ((e.Modifiers == 0) && ((key == KeyCode.Delete) || (key == KeyCode.Backspace))
            && !m_strip.DraggingInternal && (e.Target == this))
        {
            e.Handled = RemoveSelected();
        }
    }

    protected override void OnTextStyleChange()
    {
        ShareTextStyle(m_interpolation);
        ShareTextStyle(m_time);
        ShareTextStyle(m_alpha);
        ShareTextStyle(m_timeLabel);
        ShareTextStyle(m_alphaLabel);
    }

    private Label MakeLabel(string text)
    {
        Label label = new Label
        {
            Text = text,
            HitTestVisible = false,
        };

        m_controls.AddChild(label);
        return label;
    }

    private NumberField MakeField(double low, double high, double step)
    {
        NumberField field = new NumberField
        {
            Min = low,
            Max = high,
            Step = step,
        };

        field.EditLayoutStyle(s => s.Width = LayoutLength.Px(72.0f));
        m_controls.AddChild(field);
        return field;
    }

    private float TimeOf(GradientStopRef stop) =>
        stop.Alpha ? m_value.Alphas[stop.Index].Time : m_value.Colors[stop.Index].Time;

    private void Erase(GradientStopRef stop)
    {
        if (stop.Alpha)
        {
            m_value.Alphas.RemoveAt(stop.Index);
        }
        else
        {
            m_value.Colors.RemoveAt(stop.Index);
        }
    }

    // Moves a stop to `time`, sorted again; where it went.
    private GradientStopRef MoveStop(GradientStopRef stop, float time)
    {
        float to = CoreMath.Clamp(time, 0.0f, 1.0f);
        if (stop.Alpha)
        {
            GradientAlphaStop movedAlpha = m_value.Alphas[stop.Index];
            movedAlpha.Time = to;
            m_value.Alphas.RemoveAt(stop.Index);
            int alphaAt = 0;
            while ((alphaAt < m_value.Alphas.Count) && (m_value.Alphas[alphaAt].Time <= to))
            {
                alphaAt++;
            }

            m_value.Alphas.Insert(alphaAt, movedAlpha);
            return new GradientStopRef(true, alphaAt);
        }

        GradientColorStop moved = m_value.Colors[stop.Index];
        moved.Time = to;
        m_value.Colors.RemoveAt(stop.Index);
        int at = 0;
        while ((at < m_value.Colors.Count) && (m_value.Colors[at].Time <= to))
        {
            at++;
        }

        m_value.Colors.Insert(at, moved);
        return new GradientStopRef(false, at);
    }

    private void Changed(bool done)
    {
        Invalidate();
        if (done)
        {
            m_gesture = false;
            m_onChanged?.Invoke(m_value);
        }
        else
        {
            m_onChanging?.Invoke(m_value);
        }
    }

    private void ShowSelection()
    {
        m_showing = true;
        m_interpolation.SelectedIndex = (int)m_value.Interpolation;
        bool any = m_selected.IsValid;
        bool alpha = any && m_selected.Alpha;
        m_timeLabel.Displayed = any;
        m_time.Displayed = any;
        m_alphaLabel.Displayed = alpha;
        m_alpha.Displayed = alpha;
        m_swatch.Displayed = any && !alpha;
        if (any)
        {
            m_time.Value = TimeOf(m_selected);
            if (alpha)
            {
                m_alpha.Value = m_value.Alphas[m_selected.Index].Alpha;
            }
            else
            {
                m_swatch.ColorValue = m_value.Colors[m_selected.Index].Color;
            }
        }

        m_showing = false;
    }

    private void PickedInterpolation(int index)
    {
        if (m_showing || (index < 0) || (index > (int)GradientInterpolation.Constant))
        {
            return;
        }

        m_value.Interpolation = (GradientInterpolation)index;
        Changed(true);
    }

    private void TypedTime(double value, bool done)
    {
        if (m_showing || !m_selected.IsValid)
        {
            return;
        }

        BeginGestureInternal();
        m_selected = MoveStop(m_selected, (float)value);
        Changed(done);
    }

    private void TypedAlpha(double value, bool done)
    {
        if (m_showing || !m_selected.IsValid || !m_selected.Alpha)
        {
            return;
        }

        BeginGestureInternal();
        GradientAlphaStop stop = m_value.Alphas[m_selected.Index];
        stop.Alpha = CoreMath.Clamp((float)value, 0.0f, 1.0f);
        m_value.Alphas[m_selected.Index] = stop;
        Changed(done);
    }

    private void PickedColor(Color picked)
    {
        if (!m_selected.IsValid || m_selected.Alpha)
        {
            return;
        }

        if (!m_picking)
        {
            m_picking = true;
            BeginGestureInternal();
        }

        Color color = picked;
        color.A = 1.0f;
        GradientColorStop stop = m_value.Colors[m_selected.Index];
        stop.Color = color;
        m_value.Colors[m_selected.Index] = stop;
        m_swatch.ColorValue = color;
        Changed(false);
    }

    private void PickerClosed(bool escaped)
    {
        if (!m_picking)
        {
            return;
        }

        m_picking = false;
        if (escaped)
        {
            CancelGestureInternal();
        }
        else
        {
            Changed(true);
        }
    }
}
