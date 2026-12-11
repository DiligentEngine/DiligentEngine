using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.Core;
using Diligent.VG;

namespace Diligent.GUI;

// NumberField: a number typed, stepped or scrubbed, on the text field's core with a RangeValue,
// after Godot's SpinBox and LunarSong's drag fields.
//
// - Its text is its value, written with the step's decimals (none for an `integer` field), between
//   its `prefix` and `suffix`.
// - Typed, the text is read as an expression when it commits (Return, or focus leaving): numbers,
//   the four operators, parentheses; then snapped to the step and kept in the range (unless
//   allowed past it). Text that is no number goes back to the value it had.
// - Not yet being edited, a press and a drag across scrubs it (past a few pixels; Shift fine, Ctrl
//   coarse), reporting `input` as it goes and `change` on release; a press let go without a drag
//   starts editing, all of it selected.
// - Its arrows (repeat buttons, the button core's) step it, as do Up and Down (Page Up and Down a
//   page) and the wheel while it is focused.
// - A value set from code reports nothing but to bindings, as a range's does.
// - Mixed (several objects' values differing, a property grid's): no number shows, its placeholder
//   does, and whatever the user does next sets one, even the value it holds.
// - Escape during a scrub puts the value back as it was before the press and reports the cancel.

/// What NumberField.cs keeps out of the public surface.
internal static partial class NumberFieldDetail
{
    /// A recursive descent over sums of products of primaries. A REF STRUCT, because it holds the
    /// text as a span: the Beef's StringView field is a borrow of the caller's text and this is
    /// how C# says that.
    public ref partial struct ExpressionParser
    {
        /// Signs and parentheses nest by recursion: past this depth the text is refused, rather
        /// than a field's typed text (or a paste) overflowing the stack.
        public const int MaxDepth = 64;

        public ExpressionParser(ReadOnlySpan<char> text)
        {
            Text = text;
        }

        public ReadOnlySpan<char> Text { get; }

        public int At { get; set; }

        public bool Ok { get; set; } = true;

        public int Depth { get; set; }

        public void Skip()
        {
            while ((At < Text.Length) && ((Text[At] == ' ') || (Text[At] == '\t')))
            {
                At++;
            }
        }

        public double Primary()
        {
            Skip();
            if (Depth >= MaxDepth)
            {
                Ok = false;
                return 0.0;
            }

            if ((At < Text.Length) && ((Text[At] == '-') || (Text[At] == '+')))
            {
                bool negative = Text[At++] == '-';
                Depth++;
                double signed = Primary();
                Depth--;
                return negative ? -signed : signed;
            }

            if ((At < Text.Length) && (Text[At] == '('))
            {
                At++;
                Depth++;
                double inner = Sum();
                Depth--;
                Skip();
                if ((At < Text.Length) && (Text[At] == ')'))
                {
                    At++;
                }
                else
                {
                    Ok = false;
                }

                return inner;
            }

            int start = At;
            while ((At < Text.Length)
                && (((Text[At] >= '0') && (Text[At] <= '9')) || (Text[At] == '.')))
            {
                At++;
            }

            double? v = (At > start) ? TextRunsDetail.ParseFloat(Text[start..At]) : null;
            if (!v.HasValue)
            {
                Ok = false;
                return 0.0;
            }

            return v.Value;
        }

        public double Product()
        {
            double v = Primary();
            while (true)
            {
                Skip();
                if ((At >= Text.Length) || ((Text[At] != '*') && (Text[At] != '/')))
                {
                    return v;
                }

                bool divide = Text[At++] == '/';
                double r = Primary();
                if (divide && (r == 0.0))
                {
                    Ok = false;
                }

                v = divide ? ((r != 0.0) ? (v / r) : 0.0) : (v * r);
            }
        }

        public double Sum()
        {
            double v = Product();
            while (true)
            {
                Skip();
                if ((At >= Text.Length) || ((Text[At] != '+') && (Text[At] != '-')))
                {
                    return v;
                }

                bool minus = Text[At++] == '-';
                double r = Product();
                v = minus ? (v - r) : (v + r);
            }
        }
    }
}

/// A number field's arrow: a repeat button acting on the press, its triangle the
/// `spinbutton::arrow` part's background colour.
[GuiReflect]
public partial class SpinButton : ButtonBase
{
    private readonly bool m_up;

    public SpinButton(bool up)
    {
        m_up = up;
        Tag = "spinbutton";
        AddClass(up ? "up" : "down");

        // The field keeps the focus.
        TabFocusable = false;

        Repeat = true;
        RepeatDelay = 0.4f;
        RepeatInterval = 0.06f;
    }

    public bool IsUp => m_up;

    public override void CollectStyleParts(List<string> outParts)
    {
        ArgumentNullException.ThrowIfNull(outParts);

        outParts.Add("arrow");
    }

    public override void OnDraw(DrawContext ctx, Rect localBounds)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        Rect b = ContentBounds;
        PartStyle arrow = GetPartStyle("arrow");
        Color color = arrow.HasBackground
            ? arrow.Box.BackgroundColor
            : new Color(0.70f, 0.74f, 0.80f, 1.0f);

        color.A *= arrow.Opacity;

        float w = Diligent.Core.Math.Min(8.0f, b.Width * 0.6f);
        float h = w * 0.55f;
        float x = b.X + ((b.Width - w) * 0.5f);
        float y = b.Y + ((b.Height - h) * 0.5f);

        PathBuilder pb = new PathBuilder();
        if (m_up)
        {
            pb.MoveTo(x, y + h);
            pb.LineTo(x + w, y + h);
            pb.LineTo(x + (w * 0.5f), y);
        }
        else
        {
            pb.MoveTo(x, y);
            pb.LineTo(x + w, y);
            pb.LineTo(x + (w * 0.5f), y + h);
        }

        pb.Close();
        ctx.VG.FillPath(pb.ToPath(), color);
    }
}

[GuiReflect(true)]
public partial class NumberField : TextField
{
    private const float SpinWidth = 16.0f;

    /// Between its text and its arrows.
    private const float SpinGap = 2.0f;

    /// The least room its number keeps beside its arrows.
    private const float NumberRoom = 32.0f;

    /// Pixels a press moves before it scrubs.
    private const float ScrubThreshold = 4.0f;

    private const float PixelsPerStep = 4.0f;

    private readonly Observable m_valueChanged = new Observable();
    private readonly SpinButton m_up;
    private readonly SpinButton m_down;

    private RangeValue m_range = new RangeValue();
    private double m_committedValue;
    private bool m_integer;
    private bool m_editing;

    // A press not yet a click or a scrub.
    private bool m_pressing;

    private bool m_scrubbing;
    private bool m_mixed;
    private bool m_scrubFromMixed;

    // A mixed field's first change commits whatever its value.
    private bool m_commitAlways;

    private bool m_stepsOnWheel = true;
    private float m_pressX;
    private double m_scrubFrom;
    private string m_prefix = string.Empty;
    private string m_suffix = string.Empty;
    private System.Action<double>? m_onValueChanging;
    private System.Action<double>? m_onValueChanged;
    private System.Action? m_onValueCancelled;

    public NumberField()
    {
        Tag = "numberfield";

        // What a screen reader takes it for.
        AccessRoleName = "spinbutton";

        m_up = new SpinButton(true);
        m_down = new SpinButton(false);
        m_up.SetOnClick(() => StepBy(1.0));
        m_down.SetOnClick(() => StepBy(-1.0));
        AddChild(m_up);
        AddChild(m_down);
        m_range.Max = 100.0;
        m_range.Step = 1.0;
        ShowValue();
    }

    /// The value (a read a binding records). Set from code: constrained, shown, reported to
    /// bindings, no events.
    [GuiProperty("value", GuiPropertyFlags.TwoWay, "value")]
    public double Value
    {
        get
        {
            m_valueChanged.Track();
            return m_range.Value;
        }

        set
        {
            m_mixed = false;
            m_commitAlways = false;
            if (Apply(value))
            {
                m_committedValue = m_range.Value;
            }

            ShowValue();
        }
    }

    [GuiProperty("min", GuiPropertyFlags.None, "min")]
    public double Min
    {
        get => m_range.Min;
        set
        {
            RangeValue r = m_range;
            r.Min = value;
            EditRange(r);
        }
    }

    [GuiProperty("max", GuiPropertyFlags.None, "max")]
    public double Max
    {
        get => m_range.Max;
        set
        {
            RangeValue r = m_range;
            r.Max = value;
            EditRange(r);
        }
    }

    [GuiProperty("step", GuiPropertyFlags.None, "step")]
    public double Step
    {
        get => m_range.Step;
        set
        {
            RangeValue r = m_range;
            r.Step = (value < 0.0) ? 0.0 : value;
            EditRange(r);
        }
    }

    /// Page Up and Down's step (0: a tenth of the range).
    [GuiProperty("page")]
    public double Page
    {
        get => m_range.Page;
        set
        {
            RangeValue r = m_range;
            r.Page = (value < 0.0) ? 0.0 : value;
            EditRange(r);
        }
    }

    [GuiProperty("allow-greater")]
    public bool AllowGreater
    {
        get => m_range.AllowGreater;
        set
        {
            RangeValue r = m_range;
            r.AllowGreater = value;
            EditRange(r);
        }
    }

    [GuiProperty("allow-lesser")]
    public bool AllowLesser
    {
        get => m_range.AllowLesser;
        set
        {
            RangeValue r = m_range;
            r.AllowLesser = value;
            EditRange(r);
        }
    }

    /// Whole numbers only: snapped to them and written without decimals.
    [GuiProperty("integer")]
    public bool IsInteger
    {
        get => m_integer;
        set
        {
            m_integer = value;
            Value = m_range.Value;
        }
    }

    public RangeValue Range => m_range;

    /// Text before and after the number ("$", " px").
    [GuiProperty("prefix")]
    public string Prefix
    {
        get => m_prefix;
        set
        {
            m_prefix = value ?? string.Empty;
            ShowValue();
        }
    }

    [GuiProperty("suffix")]
    public string Suffix
    {
        get => m_suffix;
        set
        {
            m_suffix = value ?? string.Empty;
            ShowValue();
        }
    }

    /// Neither value shown: the values it stands for differ. Set after Value, which clears it.
    public bool IsMixed
    {
        get => m_mixed;
        set
        {
            if (m_mixed == value)
            {
                return;
            }

            m_mixed = value;
            m_commitAlways = false;
            m_committedValue = m_range.Value;
            ShowValue();
        }
    }

    /// Whether the wheel steps it while it is focused (on); off, the wheel goes on to what scrolls.
    public bool StepsOnWheel
    {
        get => m_stepsOnWheel;
        set => m_stepsOnWheel = value;
    }

    /// Being edited as text (typed into, or a press let go on it); otherwise a press scrubs.
    public bool IsEditing => m_editing;

    /// Whether its arrows show: only while its number keeps room beside them. A field too narrow
    /// for both (a vector's part in a narrow inspector) gives the arrows' room to the number; a
    /// drag still scrubs it and the arrow keys still step it.
    public bool ShowsArrows
    {
        get
        {
            Thickness b = BorderThickness;
            Thickness p = Padding;
            float text = Size.X - b.TotalHorizontal - p.TotalHorizontal - SpinWidth - SpinGap;
            return text >= NumberRoom;
        }
    }

    public SpinButton UpButton => m_up;

    public SpinButton DownButton => m_down;

    /// `text` read as arithmetic: numbers (with a decimal point), the four operators, unary minus
    /// and parentheses; none when it is not one (or divides by zero).
    public static double? EvaluateExpression(ReadOnlySpan<char> text)
    {
        NumberFieldDetail.ExpressionParser p = new NumberFieldDetail.ExpressionParser(text);
        double v = p.Sum();
        p.Skip();
        if (!p.Ok || (p.At != text.Length) || (text.Length == 0))
        {
            return null;
        }

        return v;
    }

    // Markup's prefix and suffix as written: a suffix's leading space is part of it.
    public override bool SetMarkupAttribute(ReadOnlySpan<char> name, ReadOnlySpan<char> value)
    {
        if (name.Equals("prefix", StringComparison.Ordinal))
        {
            Prefix = value.ToString();
        }
        else if (name.Equals("suffix", StringComparison.Ordinal))
        {
            Suffix = value.ToString();
        }
        else
        {
            return base.SetMarkupAttribute(name, value);
        }

        return true;
    }

    /// Each change the user makes, as it goes (a scrub's steps).
    public void SetOnValueChanging(System.Action<double>? callback) => m_onValueChanging = callback;

    /// A change the user committed (a typed value, a step, a scrub's release).
    public void SetOnValueChanged(System.Action<double>? callback) => m_onValueChanged = callback;

    /// A scrub given up with Escape: the value is back as it was before it.
    public void SetOnValueCancelled(System.Action? callback) => m_onValueCancelled = callback;

    /// The value as it is written: the step's decimals, between the prefix and the suffix, appended
    /// to `outText`.
    public void FormatValue(double value, StringBuilder outText)
    {
        ArgumentNullException.ThrowIfNull(outText);

        int decimals = m_integer ? 0 : m_range.Decimals;
        double scale = 1.0;
        for (int d = 0; d < decimals; d++)
        {
            scale *= 10.0;
        }

        double rounded = (double)(long)((value * scale) + ((value < 0.0) ? -0.5 : 0.5)) / scale;
        _ = outText.Append(m_prefix);
        if (decimals == 0)
        {
            _ = outText.Append(((long)rounded).ToString(CultureInfo.InvariantCulture));
        }
        else if ((System.Math.Abs(rounded) < 1e15) && (rounded == (long)rounded))
        {
            // A whole number without a fraction.
            _ = outText.Append(((long)rounded).ToString(CultureInfo.InvariantCulture));
        }
        else
        {
            // The shortest form that reads back as the same number.
            _ = outText.Append(rounded.ToString("R", CultureInfo.InvariantCulture));
        }

        _ = outText.Append(m_suffix);
    }

    // Its arrows stacked at its inline end, inside its border.
    public override void OnLayout()
    {
        Thickness b = BorderThickness;
        Float2 size = Size;
        float h = Diligent.Core.Math.Max(0.0f, size.Y - b.TotalVertical);
        float x = IsRightToLeft ? b.Left : (size.X - b.Right - SpinWidth);
        bool arrows = ShowsArrows;
        m_up.Visible = arrows;
        m_down.Visible = arrows;
        m_up.Arrange(new Rect(x, b.Top, SpinWidth, h * 0.5f));
        m_down.Arrange(new Rect(x, b.Top + (h * 0.5f), SpinWidth, h - (h * 0.5f)));
    }

    // The text read as an expression; a number committed, else the old value back.
    protected override void OnCommitting()
    {
        ReadOnlySpan<char> text = ParseUtil.Trim(Model.Text);
        if ((m_prefix.Length != 0) && (text.Length >= m_prefix.Length)
            && text[..m_prefix.Length].Equals(m_prefix, StringComparison.Ordinal))
        {
            text = ParseUtil.Trim(text[m_prefix.Length..]);
        }

        if ((m_suffix.Length != 0) && (text.Length >= m_suffix.Length)
            && text[^m_suffix.Length..].Equals(m_suffix, StringComparison.Ordinal))
        {
            text = ParseUtil.Trim(text[..^m_suffix.Length]);
        }

        double? v = EvaluateExpression(text);
        if (v.HasValue)
        {
            ChangeByUser(v.Value, false);
        }
        else if (m_mixed)
        {
            // Nothing typed into a mixed field: still mixed.
            return;
        }

        ShowValue();
        CommitValue();
    }

    protected override void OnKeyDown(KeyEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if (ReferenceEquals(e.Target, this) && (e.Modifiers == 0) && IsTreeEnabled)
        {
            KeyCode key = (KeyCode)e.KeyCode;
            if ((key == KeyCode.Escape) && m_pressing)
            {
                CancelScrub();
                e.Handled = true;
                return;
            }

            double by = 0.0;
            if (key == KeyCode.Up)
            {
                by = m_range.KeyStep;
            }
            else if (key == KeyCode.Down)
            {
                by = -m_range.KeyStep;
            }
            else if (key == KeyCode.PageUp)
            {
                by = m_range.PageStep;
            }
            else if (key == KeyCode.PageDown)
            {
                by = -m_range.PageStep;
            }

            if (by != 0.0)
            {
                StepValue(by);
                e.Handled = true;
                return;
            }

            if ((key == KeyCode.Space) || ((key >= KeyCode.A) && (key <= KeyCode.Num9)))
            {
                // Typing into it.
                m_editing = true;
            }
        }

        base.OnKeyDown(e);
    }

    protected override void OnTextInput(TextInputEvent e)
    {
        m_editing = true;
        base.OnTextInput(e);
    }

    protected override void OnMouseWheel(WheelEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if (!m_stepsOnWheel || !IsFocused || (e.Delta.Y == 0.0f))
        {
            return;
        }

        StepValue(m_range.KeyStep * e.Delta.Y);
        e.Handled = true;
    }

    protected override void OnMouseDown(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if (m_editing || (e.Button != MouseButton.Left))
        {
            base.OnMouseDown(e);
            return;
        }

        // Not editing: a press may become a scrub, or a click that starts editing.
        RequestFocus();
        e.Handled = true;
        m_pressing = true;
        m_scrubbing = false;
        m_pressX = e.Position.X;
        m_scrubFrom = m_range.Value;
        m_scrubFromMixed = m_mixed;
    }

    protected override void OnMouseMove(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if (!m_pressing)
        {
            base.OnMouseMove(e);
            return;
        }

        // Toward the inline end raises it, as a slider's does.
        float dx = (e.Position.X - m_pressX) * (IsRightToLeft ? -1.0f : 1.0f);
        if (!m_scrubbing && (MathF.Abs(dx) < ScrubThreshold))
        {
            return;
        }

        m_scrubbing = true;

        // A step per few pixels; Shift a tenth as fast, Ctrl ten times.
        double rate = ((m_range.Step > 0.0)
            ? m_range.Step
            : ((m_range.Max - m_range.Min) / 200.0)) / PixelsPerStep;

        if ((e.Modifiers & Events.KeyModShift) != 0)
        {
            rate *= 0.1;
        }

        if ((e.Modifiers & Events.KeyModCtrl) != 0)
        {
            rate *= 10.0;
        }

        ChangeByUser(m_scrubFrom + (dx * rate), true);
        ShowValue();
    }

    protected override void OnMouseUp(MouseEvent e)
    {
        if (!m_pressing)
        {
            base.OnMouseUp(e);
            return;
        }

        m_pressing = false;
        if (m_scrubbing)
        {
            m_scrubbing = false;
            CommitValue();
            return;
        }

        // A click: editing, all of it selected.
        m_editing = true;
        Model.SelectAll();
        Synced();
    }

    protected override void OnPointerCancel(MouseEvent e)
    {
        if (m_scrubbing)
        {
            CommitValue();
        }

        m_pressing = false;
        m_scrubbing = false;
        base.OnPointerCancel(e);
    }

    protected override void OnFocusLost()
    {
        // Commits.
        base.OnFocusLost();
        m_editing = false;
    }

    // Its text kept clear of its arrows, at its inline end.
    protected override Rect EditBounds()
    {
        Rect content = ContentBounds;
        Thickness b = BorderThickness;
        if (!ShowsArrows)
        {
            return content;
        }

        if (IsRightToLeft)
        {
            float left = Diligent.Core.Math.Max(content.X, b.Left + SpinWidth + SpinGap);
            return new Rect(left, content.Y,
                Diligent.Core.Math.Max(0.0f, content.Right - left), content.Height);
        }

        float right = Diligent.Core.Math.Min(content.Right,
            Size.X - b.Right - SpinWidth - SpinGap);

        return new Rect(content.X, content.Y,
            Diligent.Core.Math.Max(0.0f, right - content.X), content.Height);
    }

    private bool Apply(double value)
    {
        double v = value;
        if (m_integer)
        {
            v = (double)(long)(v + ((v < 0.0) ? -0.5 : 0.5));
        }

        v = m_range.Constrain(v);
        if ((v == m_range.Value) && !m_mixed)
        {
            return false;
        }

        // The user set one value, whatever it is.
        m_mixed = false;
        m_range.Value = v;
        m_valueChanged.Notify();
        return true;
    }

    // `next` is the range edited: its value constrained by its new bounds, a value it moved
    // counting as committed.
    private void EditRange(RangeValue next)
    {
        m_range = next;
        double before = m_range.Value;
        m_range.Value = m_range.Constrain(m_range.Value);
        if (m_range.Value != before)
        {
            m_committedValue = m_range.Value;
            m_valueChanged.Notify();
        }

        ShowValue();
    }

    // The user moved it: `input`, and `change` now or at the gesture's end.
    private void ChangeByUser(double value, bool reportInput)
    {
        bool wasMixed = m_mixed;
        if (!Apply(value))
        {
            return;
        }

        if (wasMixed)
        {
            // Committed even at the value it held.
            m_commitAlways = true;
        }

        if (reportInput)
        {
            m_onValueChanging?.Invoke(m_range.Value);
            SendEvent(new Event(EventType.Input, this));
        }
    }

    private void CommitValue()
    {
        if ((m_range.Value == m_committedValue) && !m_commitAlways)
        {
            return;
        }

        m_commitAlways = false;
        m_committedValue = m_range.Value;
        m_onValueChanged?.Invoke(m_range.Value);
        SendEvent(new Event(EventType.Changed, this));
    }

    // A step from an arrow, a key or the wheel: committed at once, any typing dropped.
    private void StepBy(double steps) => StepValue(m_range.KeyStep * steps);

    private void StepValue(double by)
    {
        if (!IsTreeEnabled)
        {
            return;
        }

        ChangeByUser(m_range.Value + by, true);
        m_editing = false;
        ShowValue();
        CommitValue();
    }

    // The text shows the value (and is the committed text, so the field reports no edit); mixed,
    // it is empty and the placeholder shows.
    private void ShowValue()
    {
        if (m_mixed)
        {
            Text = string.Empty;
            return;
        }

        StringBuilder text = new StringBuilder();
        FormatValue(m_range.Value, text);
        Text = text.ToString();
    }

    // Escape mid-scrub: the value and the mixed state back, the press over, the cancel told.
    private void CancelScrub()
    {
        bool scrubbed = m_scrubbing;
        m_pressing = false;
        m_scrubbing = false;
        EventDispatcher? dispatcher = EventDispatcher;
        dispatcher?.ReleasePointer(this);
        if (!scrubbed)
        {
            return;
        }

        _ = Apply(m_scrubFrom);
        m_mixed = m_scrubFromMixed;
        m_commitAlways = false;
        m_committedValue = m_range.Value;
        ShowValue();
        m_onValueCancelled?.Invoke();
    }
}
