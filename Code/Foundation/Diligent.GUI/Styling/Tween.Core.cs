using System;
using Diligent.Core;

namespace Diligent.GUI;

// Motion as an API: a tween moves one property of a node toward a value on its GUI's clock, eased
// by a CSS easing or a named curve.
//
// IT TAKES ONE OF THREE ROUTES, AND WHICH ONE IS DECIDED AT ITS FIRST FRAME, not when it is made,
// because the answer depends on the node it resolves to and on what the sheets know. A property a
// sheet names on a node a sheet styles goes through the STYLE route: the tween writes its progress
// into the node's animated layer and the style pass interpolates there, as CSS's animation origin
// composes over the cascade. Any other name is a REFLECTED property, read and written through its
// accessors. A tween of a GUI's data value has no node at all and takes the DATA route.
//
// A PROPERTY CODE PINNED IS NOT THE STYLE ROUTE EVEN WHERE A SHEET NAMES IT. Code's value is the
// node's own, which the style pass leaves alone, so the tween moves it as code would, through the
// reflected property, from where it is. Going through the layer would write a value the style pass
// then ignored.
//
// IT HOLDS ITS NODE WEAKLY, through the action's weak target, so a destroyed node ends it.
//
// A SPRING IS NOT A TIMED TWEEN WITH A CURVE. Its duration, easing, repeats and ping-pong stop
// applying once Spring is called; it integrates toward 1 and ends once settled. The integration is
// semi-implicit Euler in steps of a 240th of a second, because one big step on a stiff spring
// flies off rather than settling.
//
// RETARGETING CARRIES THE SPEED. A drag that settles or a menu that follows the pointer changes
// its end mid-flight, and starting again from zero speed would jolt. The carry scales the velocity
// by the ratio of the old span to the new where both have a measure, so the value keeps moving at
// the same rate in its own units.
//
// A TIMED TWEEN RETARGETED RUNS ITS WHOLE TIME AGAIN from where it is, which is why Retarget
// resets the elapsed clock to the delay rather than preserving progress.
//
// DISTANCE IS ZERO WHERE A VALUE HAS NO MEASURE, and the carry then keeps the same speed in
// progress instead. Two lengths in different units have no measure either, which is deliberate:
// their difference is not a number until something resolves them.
//
// CANCEL GIVES THE PROPERTY BACK TO THE SHEET; REPLACE DOES NOT. Cancel removes the tween's mark
// from the layer, so the next style pass shows the cascade's value again; Replace just stops, so
// the tween that took the property starts from the value showing.
//
// THE OWNER MARK IS WHAT MAKES THOSE SAFE. Every tween takes a number no other has had, writes it
// beside its value in the layer or the data model, and checks on every frame that the mark is
// still its own. A tween whose property was taken by another stops rather than fighting for it.
//
// WHAT CANNOT BE INTERPOLATED SWITCHES HALFWAY, as CSS's discrete values do.
//
// THE SCRIPT HALF IS NOT HERE, by the no-scripting decision: EaseScript, OnFinishedScript,
// AddScript, AddGroupScript and CallScript were each the native verb with a ScriptDelegate in
// place of a native callback, and the counted-handle rules they documented belong to the same
// machinery.

public partial class Tween : Action
{
    private readonly ulong m_owner = TweenDetail.NextTweenOwner();

    private readonly string m_property;
    private readonly float m_seconds;

    private string m_toText;
    private string m_fromText = string.Empty;
    private bool m_hasFrom;
    private float m_delay;
    private int m_iterations = 1;
    private bool m_pingPong;
    private Easing m_easing;
    private System.Action? m_onFinished;

    private bool m_spring;
    private float m_stiffness = 170.0f;
    private float m_damping = 26.0f;
    private float m_mass = 1.0f;

    /// Progress, past 1 when it overshoots.
    private float m_springX;

    /// Its speed, in progress per second.
    private float m_springV;

    private Route m_route = Route.Unbound;
    private GuiPropertyInfo? m_reflected;

    /// The model whose value it moves, or none.
    private DataModel? m_data;

    /// The value's type, kept as it moves.
    private Type? m_dataType;

    /// A data value's: whole numbers only.
    private bool m_whole;

    private object? m_from;
    private object? m_to;

    private float m_elapsed;
    private float m_overrun;
    private float m_progress;
    private bool m_done;

    public Tween(ReadOnlySpan<char> property, ReadOnlySpan<char> to, float seconds, Easing easing)
    {
        m_property = property.ToString();
        m_toText = to.ToString();
        m_seconds = Diligent.Core.Math.Max(0.0f, seconds);
        m_easing = easing;
    }

    public bool MovesData => m_data != null;

    public bool IsSpring => m_spring;

    public string Property => m_property;

    /// Whether it composes over the cascade rather than through a reflected property. Known once
    /// it has run a frame.
    public bool MovesStyle => m_route == Route.Style;

    public override bool IsDone => m_done;

    public override float CurrentProgress => m_progress;

    public override TimeSpan TotalTime => TweenDetail.SecondsSpan(
        m_delay + (m_seconds * Diligent.Core.Math.Max(m_iterations, 1)));

    public override bool CanMoveTarget => !StyleProperties.IsPaintOnlyStyleProperty(m_property);

    public override TimeSpan Overrun => TweenDetail.SecondsSpan(m_overrun);

    /// Moves the data value its property names in `model`, rather than a node's property.
    public void TargetData(DataModel? model) => m_data = model;

    /// Where it starts, as a value of its property; else the value showing.
    public Tween From(ReadOnlySpan<char> text)
    {
        m_fromText = text.ToString();
        m_hasFrom = true;
        return this;
    }

    /// How long it waits first, in seconds.
    public Tween Delay(float seconds)
    {
        m_delay = Diligent.Core.Math.Max(0.0f, seconds);
        return this;
    }

    /// How many times it runs; a negative count runs until stopped.
    public Tween Repeat(int count)
    {
        m_iterations = count;
        return this;
    }

    /// Every other run goes back from the end to the start.
    public Tween PingPong(bool on = true)
    {
        m_pingPong = on;
        return this;
    }

    public Tween Ease(Easing easing)
    {
        m_easing = easing;
        return this;
    }

    /// A data value's tween counts in whole numbers, each value it writes rounded to the nearest.
    public Tween Whole(bool on = true)
    {
        m_whole = on;
        return this;
    }

    /// Moves as a damped spring toward its end rather than over a time: `stiffness` pulls,
    /// `damping` slows, `mass` resists, and little damping overshoots and rings. See the file
    /// comment: its duration, easing, repeats and ping-pong no longer apply.
    public Tween Spring(float stiffness = 170.0f, float damping = 26.0f, float mass = 1.0f)
    {
        m_spring = true;
        m_stiffness = Diligent.Core.Math.Max(0.0f, stiffness);
        m_damping = Diligent.Core.Math.Max(0.0f, damping);
        m_mass = Diligent.Core.Math.Max(1e-4f, mass);
        return this;
    }

    /// Called once it reaches its end, not when stopped or replaced.
    public Tween OnFinished(System.Action? callback)
    {
        m_onFinished = callback;
        return this;
    }

    /// Sends it toward another end from where it is now, its speed carried over. See the file
    /// comment.
    public void Retarget(ReadOnlySpan<char> to)
    {
        m_toText = to.ToString();

        Node? target = ResolveTarget();
        if (((target == null) && (m_data == null)) || (m_route == Route.Unbound))
        {
            // It reads its end at its first frame.
            return;
        }

        if (!m_spring)
        {
            // A timed tween runs its time again, from where it is. See the file comment.
            m_elapsed = m_delay;
        }

        if (m_route == Route.Style)
        {
            UINode? node = target as UINode;
            MotionValue? motion = node?.FindMotion(m_property);

            StyleValue nextValue = new StyleValue();
            ResolvedStyle.ParseLonghand(m_property, m_toText, nextValue);
            if ((motion == null) || (motion.Owner != m_owner)
                || (nextValue.Kind == StyleValueKind.None))
            {
                return;
            }

            StyleValue nowValue = new StyleValue();
            if (motion.HasUnder)
            {
                StyleInterpolation.InterpolateStyleValue(motion.Under, motion.To, motion.Progress,
                    nowValue);
            }
            else
            {
                nowValue.Set(motion.Shown);
            }

            float before = motion.HasUnder ? Distance(motion.Under, motion.To) : 0.0f;
            CarrySpeed(before, Distance(nowValue, nextValue));

            motion.From.Set(nowValue);
            motion.HasFrom = true;
            motion.To.Set(nextValue);
            motion.Progress = 0.0f;
            node!.MarkStyleMotionDirty();
            return;
        }

        if (m_route == Route.Data)
        {
            double? end = TextRunsDetail.ParseFloat(ParseUtil.Trim(m_toText));
            if (!end.HasValue)
            {
                return;
            }

            // From the value showing, a whole number's rounding aside.
            object? shown = Mix(m_from, m_to,
                m_spring ? m_springX : m_easing.Evaluate(m_progress));
            object ending = end.Value;
            CarrySpeed(Distance(m_from, m_to), Distance(shown, ending));
            m_from = shown;
            m_to = ending;
            return;
        }

        object? next = StyleApplierDetail.ParseForProperty(m_reflected!, m_toText,
            new LengthContext());
        if (next == null)
        {
            return;
        }

        object? now = Mix(m_from, m_to, m_springX);
        CarrySpeed(Distance(m_from, m_to), Distance(now, next));
        m_from = now;
        m_to = next;
    }

    /// Stops it and gives its property back to the sheet; a reflected property keeps the value it
    /// has. See the file comment.
    public void Cancel()
    {
        if ((m_data != null) && (m_data.TweenOwnerOf(m_property) == m_owner))
        {
            // The value stays as it is.
            m_data.ClaimTween(m_property, 0);
        }

        if ((m_route == Route.Style) && (ResolveTarget() is UINode node))
        {
            MotionValue? motion = node.FindMotion(m_property);
            if ((motion != null) && (motion.Owner == m_owner))
            {
                node.RemoveMotion(m_property);
            }
        }

        m_done = true;
    }

    /// Another tween took its property: it stops where it is, leaving the value to the new one.
    public void Replace() => m_done = true;

    /// Starting it takes its property from any other tween moving it, and reads its values afresh
    /// at its first frame.
    public override void Start()
    {
        m_elapsed = 0.0f;
        m_overrun = 0.0f;
        m_done = false;
        m_route = Route.Unbound;
        m_springX = 0.0f;
        m_springV = 0.0f;

        if (m_data != null)
        {
            // The one moving it gives way.
            m_data.ClaimTween(m_property, m_owner);
        }
        else
        {
            TweenImplDetail.ReplaceOthersOf(this);
        }
    }

    public override void Stop() => m_done = true;

    public override void Update(TimeSpan elapsed)
    {
        if (m_done)
        {
            return;
        }

        Node? target = ResolveTarget();
        if ((target == null) && (m_data == null))
        {
            m_done = true;
            return;
        }

        float step = (float)elapsed.TotalSeconds;
        m_elapsed += step;

        float active = m_elapsed - m_delay;
        if (active < 0.0f)
        {
            // Waiting: the property shows what it did.
            return;
        }

        if ((m_route == Route.Unbound) && !((m_data != null) ? BindData() : Bind(target!)))
        {
            m_done = true;
            return;
        }

        // Another tween took the data value: stop where it is. See the file comment on the mark.
        if ((m_route == Route.Data) && (m_data!.TweenOwnerOf(m_property) != m_owner))
        {
            m_done = true;
            return;
        }

        // Superseded through the layer, another writer having taken the property.
        if (m_route == Route.Style)
        {
            UINode? node = target as UINode;
            MotionValue? motion = node?.FindMotion(m_property);
            if ((motion == null) || (motion.Owner != m_owner))
            {
                m_done = true;
                return;
            }
        }

        if (m_spring)
        {
            StepSpring(Diligent.Core.Math.Min(active, step));

            bool settled = (Diligent.Core.Math.Abs(1.0f - m_springX) < 1e-3f)
                && (Diligent.Core.Math.Abs(m_springV) < 1e-3f);
            if (settled)
            {
                m_springX = 1.0f;
            }

            m_progress = Diligent.Core.Math.Clamp(m_springX, 0.0f, 1.0f);
            Write(target, m_springX);

            if (settled)
            {
                m_done = true;
                m_onFinished?.Invoke();
                FireDone();
            }

            return;
        }

        bool finished = false;
        float local = 1.0f;
        uint run = 0;

        if (m_seconds <= 0.0f)
        {
            finished = true;
            run = (m_iterations > 0) ? (uint)(m_iterations - 1) : 0;
            m_overrun = active;
        }
        else
        {
            float runs = active / m_seconds;
            int count = Diligent.Core.Math.Max(m_iterations, 1);
            if ((m_iterations >= 0) && (runs >= count))
            {
                finished = true;
                run = (uint)(count - 1);
                m_overrun = active - (m_seconds * count);
            }
            else
            {
                run = (uint)Diligent.Core.Math.Floor(runs);
                local = runs - run;
            }
        }

        if (m_pingPong && ((run % 2) == 1))
        {
            local = 1.0f - local;
        }

        m_progress = local;
        Write(target, m_easing.Evaluate(local));

        if (finished)
        {
            m_done = true;
            m_onFinished?.Invoke();
            FireDone();
        }
    }

    /// How far apart two values are, where that has a measure. See the file comment.
    private static float Distance(StyleValue a, StyleValue b)
    {
        if (a.Kind != b.Kind)
        {
            return 0.0f;
        }

        switch (a.Kind)
        {
            case StyleValueKind.Number:
                return Diligent.Core.Math.Abs(b.Number - a.Number);

            case StyleValueKind.Length:
                return (a.Length.Unit == b.Length.Unit)
                    ? Diligent.Core.Math.Abs(b.Length.Value - a.Length.Value)
                    : 0.0f;

            case StyleValueKind.ColorValue:
            {
                float r = b.ColorValue.R - a.ColorValue.R;
                float g = b.ColorValue.G - a.ColorValue.G;
                float bl = b.ColorValue.B - a.ColorValue.B;
                float al = b.ColorValue.A - a.ColorValue.A;
                return MathF.Sqrt((r * r) + (g * g) + (bl * bl) + (al * al));
            }

            default:
                return 0.0f;
        }
    }

    private static float Distance(object? a, object? b)
    {
        if ((a == null) || (b == null) || (a.GetType() != b.GetType()))
        {
            return 0.0f;
        }

        switch (a)
        {
            case float x when b is float y:
                return Diligent.Core.Math.Abs(y - x);

            case double x when b is double y:
                return (float)((y > x) ? y - x : x - y);

            case int x when b is int y:
                return Diligent.Core.Math.Abs((float)(y - x));

            case Float2 x when b is Float2 y:
                return Diligent.Core.Math.Length(new Float2(y.X - x.X, y.Y - x.Y));

            default:
                return 0.0f;
        }
    }

    /// Numbers, colours and points move; anything else switches halfway.
    private static object? Mix(object? a, object? b, float t)
    {
        if ((a != null) && (b != null) && (a.GetType() == b.GetType()))
        {
            switch (a)
            {
                case float x when b is float y:
                    return Lerp(x, y);

                case double x when b is double y:
                    return x + ((y - x) * t);

                case int x when b is int y:
                    return (int)Diligent.Core.Math.Round(Lerp(x, y));

                case Color x when b is Color y:
                    return new Color(Lerp(x.R, y.R), Lerp(x.G, y.G), Lerp(x.B, y.B),
                        Lerp(x.A, y.A));

                case Float2 x when b is Float2 y:
                    return new Float2(Lerp(x.X, y.X), Lerp(x.Y, y.Y));

                default:
                    break;
            }
        }

        return (t < 0.5f) ? a : b;

        float Lerp(float x, float y) => x + ((y - x) * t);
    }

    /// Whether code set `name` on the node, its slot pinned as an inline style. See the file
    /// comment.
    private static bool PinnedByCode(Node node, ReadOnlySpan<char> name)
    {
        for (uint slot = 0; slot < (uint)StyleSlot.SlotCount; slot++)
        {
            if (name.Equals(StyleSlots.StyleSlotProperty((StyleSlot)slot),
                StringComparison.Ordinal))
            {
                return node.IsStylePinned((StyleSlot)slot);
            }
        }

        return false;
    }

    /// The spring's progress toward 1 over `seconds`, in small steps. See the file comment.
    private void StepSpring(float seconds)
    {
        const float Step = 1.0f / 240.0f;

        float left = seconds;
        while (left > 0.0f)
        {
            float h = Diligent.Core.Math.Min(left, Step);
            float force = (-m_stiffness * (m_springX - 1.0f)) - (m_damping * m_springV);
            m_springV += force / m_mass * h;
            m_springX += m_springV * h;
            left -= h;
        }
    }

    /// The speed carried to a new span. See the file comment.
    private void CarrySpeed(float before, float after)
    {
        if ((before > 0.0f) && (after > 0.0f))
        {
            m_springV *= before / after;
        }

        m_springX = 0.0f;
    }

    /// Its first frame: which way it writes, and its values parsed.
    private bool Bind(Node target)
    {
        // A sheet's property on a node a sheet styles. See the file comment on the pinned case.
        if ((target is UINode node)
            && (StyleProperties.FindStyleProperty(m_property) != null)
            && !PinnedByCode(node, m_property))
        {
            MotionValue motion = new MotionValue { Property = m_property };
            ResolvedStyle.ParseLonghand(m_property, m_toText, motion.To);
            if (motion.To.Kind == StyleValueKind.None)
            {
                return false;
            }

            if (m_hasFrom)
            {
                ResolvedStyle.ParseLonghand(m_property, m_fromText, motion.From);
                motion.HasFrom = motion.From.Kind != StyleValueKind.None;
            }
            else
            {
                MotionValue? before = node.FindMotion(m_property);
                if ((before != null) && before.HasShown)
                {
                    // FROM WHERE THE TWEEN BEFORE IT IS NOW: its progress may have moved since the
                    // style pass last showed it, as when it ended this frame before the pass.
                    if (before.HasUnder)
                    {
                        StyleInterpolation.InterpolateStyleValue(before.Under, before.To,
                            before.Progress, motion.From);
                    }
                    else
                    {
                        motion.From.Set(before.Shown);
                    }

                    motion.HasFrom = true;
                }
            }

            motion.Owner = m_owner;
            node.SetMotion(motion);
            m_route = Route.Style;
            return true;
        }

        // A property a sheet does not name, by its CSS name or its reflected one.
        m_reflected = target.GuiType.Find(m_property);
        if ((m_reflected == null) || !m_reflected.CanWrite)
        {
            return false;
        }

        m_to = StyleApplierDetail.ParseForProperty(m_reflected, m_toText, new LengthContext());
        if (m_to == null)
        {
            return false;
        }

        m_from = m_hasFrom
            ? StyleApplierDetail.ParseForProperty(m_reflected, m_fromText, new LengthContext())
            : m_reflected.Get(target);

        m_from ??= m_reflected.Get(target);

        m_route = Route.Reflected;
        return true;
    }

    /// Its first frame, for a data value: from the value now, or the start given, toward its end,
    /// both numbers, keeping the value's own type.
    private bool BindData()
    {
        double? to = TextRunsDetail.ParseFloat(ParseUtil.Trim(m_toText));
        if (!to.HasValue)
        {
            return false;
        }

        object? now = m_data!.Peek(m_property);
        GuiValue.TryNumber(now, out double from);
        if (m_hasFrom)
        {
            from = TextRunsDetail.ParseFloat(ParseUtil.Trim(m_fromText)) ?? from;
        }

        m_dataType = ((now != null) && GuiValue.TryNumber(now, out _) && (now is not bool))
            ? now.GetType()
            : typeof(double);

        m_from = from;
        m_to = to.Value;
        m_route = Route.Data;
        return true;
    }

    /// The value at eased progress `t`.
    private void Write(Node? target, float t)
    {
        if (m_route == Route.Data)
        {
            object? mixed = Mix(m_from, m_to, t);
            if (m_whole && (mixed is double n))
            {
                mixed = (n < 0.0)
                    ? -System.Math.Floor(-n + 0.5)
                    : System.Math.Floor(n + 0.5);
            }

            object? typed = null;
            if ((m_dataType != null) && GuiValue.TryCoerce(mixed, m_dataType, out object? coerced))
            {
                typed = coerced;
            }

            m_data!.Set(m_property, typed ?? mixed);
            return;
        }

        if (target == null)
        {
            return;
        }

        if (m_route == Route.Style)
        {
            UINode? node = target as UINode;
            MotionValue? motion = node?.FindMotion(m_property);
            if (motion != null)
            {
                motion.Progress = t;
                node!.MarkStyleMotionDirty();
            }

            return;
        }

        m_reflected!.Set(target, Mix(m_from, m_to, t));
    }
}

/// What Tween keeps out of the public surface.
internal static partial class TweenDetail
{
    public static TimeSpan SecondsSpan(double seconds) =>
        new TimeSpan((long)(seconds * TimeSpan.TicksPerSecond));
}
