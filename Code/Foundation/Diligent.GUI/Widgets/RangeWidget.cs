namespace Diligent.GUI;

// RangeWidget: what a slider, a scroll bar, a progress bar and a number field share: a RangeValue
// and the reflected properties over it (value, min, max, step, exponential, allow-greater,
// allow-lesser). The page is protected: the controls a page means something to (a scroll bar's
// visible part, a slider's and a number field's page keys) expose it; a progress bar does not. A
// value set from code reports nothing (a binding follows it); the user's changes report `input`
// as they go and `change` when committed (a drag's release, a key, a typed value's commit), as a
// text field's do.

[GuiReflect]
public partial class RangeWidget : UIWidget
{
    private readonly Observable m_valueChanged = new Observable();

    private RangeValue m_range = new RangeValue();

    /// The value last committed (a change reports once).
    private double m_committed;

    private System.Action<double>? m_onChanging;
    private System.Action<double>? m_onChanged;

    protected RangeWidget()
    {
    }

    /// The value (a read a binding records). Set from code: constrained, reported to bindings, no
    /// events.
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
            if (Apply(value))
            {
                m_committed = m_range.Value;
            }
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
            Edit(r);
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
            Edit(r);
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
            Edit(r);
        }
    }

    [GuiProperty("exponential")]
    public bool Exponential
    {
        get => m_range.Exponential;
        set
        {
            RangeValue r = m_range;
            r.Exponential = value;
            Edit(r);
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
            Edit(r);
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
            Edit(r);
        }
    }

    public RangeValue Range => m_range;

    /// The value's place along the range, 0 to 1.
    public double Ratio => m_range.Ratio;

    protected double PageSize
    {
        get => m_range.Page;
        set
        {
            RangeValue r = m_range;
            r.Page = (value < 0.0) ? 0.0 : value;
            Edit(r);
        }
    }

    /// Each change the user makes, as it goes (the `input` event).
    public void SetOnValueChanging(System.Action<double>? callback) => m_onChanging = callback;

    /// A change the user committed (the `change` event).
    public void SetOnValueChanged(System.Action<double>? callback) => m_onChanged = callback;

    /// The page is a visible part (a scroll bar's): the value stops short of the maximum by it.
    protected void SetPageShown(bool shown)
    {
        RangeValue r = m_range;
        r.PageShown = shown;
        Edit(r);
    }

    /// The user moved it to `value`: reported as `input`, and committed (`change`) now or later.
    protected void ChangeByUser(double value, bool commit)
    {
        if (Apply(value))
        {
            m_onChanging?.Invoke(m_range.Value);
            SendEvent(new Event(EventType.Input, this));
        }

        if (commit)
        {
            Commit();
        }
    }

    /// A gesture ended (a drag released): its change, if any, is committed.
    protected void Commit()
    {
        if (m_range.Value == m_committed)
        {
            return;
        }

        m_committed = m_range.Value;
        m_onChanged?.Invoke(m_range.Value);
        SendEvent(new Event(EventType.Changed, this));
    }

    /// The range or the value changed: redraw (a control with parts of its own does more).
    protected virtual void OnRangeChange() => Invalidate();

    private bool Apply(double value)
    {
        double constrained = m_range.Constrain(value);
        if (constrained == m_range.Value)
        {
            return false;
        }

        m_range.Value = constrained;
        OnRangeChange();
        m_valueChanged.Notify();
        return true;
    }

    // `next` is the range edited: its value constrained by its new bounds, it takes the range's
    // place, and a value it moved counts as committed.
    private void Edit(RangeValue next)
    {
        next.Value = next.Constrain(next.Value);
        if (next == m_range)
        {
            return;
        }

        bool moved = next.Value != m_range.Value;
        m_range = next;
        OnRangeChange();
        if (moved)
        {
            m_committed = m_range.Value;
            m_valueChanged.Notify();
        }
    }
}
