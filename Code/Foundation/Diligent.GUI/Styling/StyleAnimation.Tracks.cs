using System;
using System.Collections.Generic;
using Diligent.Fonts;

namespace Diligent.GUI;

// What a moving property is made of: a key at an offset, and the track through those keys.
//
// A TRACK IS THE SAME SHAPE FOR A TRANSITION AND FOR AN ANIMATION. A transition is two keys with
// one iteration; a keyframe animation is its stops, with the animation's count, direction and
// fill. Nothing downstream has to tell them apart, which is why ValueNow has no second form.
//
// WHAT MOVES SMOOTHLY IS DECIDED BY THE PROPERTY TABLE, not by a list of names: a property whose
// grammar parses into numbers, lengths, colours, shadows, transforms, origins, layers or filters
// interpolates, and a keyword or a text property does not. `Size` is in because lengths move,
// while `auto` and the content sizes simply switch.
//
// A TRACK SHOWS NOTHING OUTSIDE ITS RUN unless its fill says so: before its delay without a
// backwards fill, and after its end without a forwards one, ValueNow returns false and the target
// style stands. That is what makes a fill a property of the track rather than of the applier.
//
// AN ODD ITERATION OF AN ALTERNATING ANIMATION RUNS BACKWARDS, and `alternate-reverse` is the same
// rule with the parity flipped, which is why the four directions collapse to one boolean here.
//
// A WHOLE ITERATION COUNT ENDS AT ITS FULL PROGRESS, not at zero. At the end of three iterations
// the progress is 1 of the third, not 0 of a fourth, so the ceiling is taken and one subtracted;
// a count of zero is the one case that shows its start.
//
// A SEGMENT IS EASED BY THE KEY IT STARTS FROM, which is how a stop's own
// animation-timing-function applies to the span after it rather than before it.

/// One key of a track: an offset in the unit range, the value there, and the easing of the segment
/// that starts at it.
public partial class AnimationKey
{
    public AnimationKey()
    {
    }

    /// A key at `offset` holding a copy of `value`.
    public AnimationKey(float offset, StyleValue value, Easing timing)
    {
        Offset = offset;
        Value.Set(value);
        Timing = timing;
    }

    public float Offset { get; set; }

    public StyleValue Value { get; } = new StyleValue();

    /// The segment from this key to the next. See the file comment.
    public Easing Timing { get; set; } = new Easing();
}

/// One moving property: a transition, which is two keys, or a keyframe animation's track.
public partial class AnimationTrack
{
    public string Property { get; set; } = string.Empty;

    /// The @keyframes name; empty for a transition.
    public string Animation { get; set; } = string.Empty;

    public List<AnimationKey> Keys { get; } = [];

    public float Duration { get; set; }

    public float Delay { get; set; }

    /// Negative means infinite.
    public float Iterations { get; set; } = 1.0f;

    public AnimationDirection Direction { get; set; } = AnimationDirection.Normal;

    public AnimationFill Fill { get; set; } = AnimationFill.None;

    /// animation-play-state: its clock stands still.
    public bool Paused { get; set; }

    public float Elapsed { get; set; }

    public bool Ended => (Iterations >= 0.0f) && (Elapsed >= (Delay + (Duration * Iterations)));

    /// The value now, into `outValue`; false when the track shows nothing. See the file comment on
    /// fills.
    public bool ValueNow(StyleValue outValue, StyleInterpolationContext? ctx = null)
    {
        ArgumentNullException.ThrowIfNull(outValue);

        if (Keys.Count == 0)
        {
            return false;
        }

        float active = Elapsed - Delay;
        float iterationProgress = 0.0f;
        float iteration = 0.0f;

        if (active < 0.0f)
        {
            if ((Fill != AnimationFill.Backwards) && (Fill != AnimationFill.Both))
            {
                return false;
            }
        }
        else if (Ended || (Duration <= 0.0f))
        {
            if ((Fill != AnimationFill.Forwards) && (Fill != AnimationFill.Both))
            {
                return false;
            }

            // The end of the last iteration. See the file comment.
            float total = (Iterations < 0.0f) ? 1.0f : Iterations;
            iteration = Diligent.Core.Math.Max(0.0f, Diligent.Core.Math.Ceil(total) - 1.0f);
            iterationProgress = total - iteration;
            if (total == 0.0f)
            {
                iteration = 0.0f;
                iterationProgress = 0.0f;
            }
        }
        else
        {
            float cycles = active / Duration;
            iteration = Diligent.Core.Math.Floor(cycles);
            iterationProgress = cycles - iteration;
        }

        // The four directions as one question. See the file comment.
        bool odd = ((long)iteration % 2) != 0;
        bool reversed = (Direction == AnimationDirection.Reverse)
            || ((Direction == AnimationDirection.Alternate) && odd)
            || ((Direction == AnimationDirection.AlternateReverse) && !odd);
        float p = reversed ? 1.0f - iterationProgress : iterationProgress;

        if (p <= Keys[0].Offset)
        {
            outValue.Set(Keys[0].Value);
            return true;
        }

        for (int i = 0; (i + 1) < Keys.Count; i++)
        {
            AnimationKey a = Keys[i];
            AnimationKey b = Keys[i + 1];
            if (p <= b.Offset)
            {
                float span = b.Offset - a.Offset;
                float local = (span > 0.0f) ? (p - a.Offset) / span : 1.0f;
                StyleInterpolation.InterpolateStyleValue(a.Value, b.Value,
                    a.Timing.Evaluate(local), outValue, ctx);
                return true;
            }
        }

        outValue.Set(Keys[^1].Value);
        return true;
    }
}

/// What applying a style needs besides the style. Neither service is owned.
public partial struct StyleApplyContext
{
    public StyleApplyContext()
    {
    }

    public ResourceProvider? Resources { get; set; }

    public IFontService? FontService { get; set; }

    public LengthContext Lengths { get; set; } = new LengthContext();
}

public static partial class StyleMotion
{
    /// Whether a property's values move smoothly in a transition, which `all` covers. See the file
    /// comment: the property table decides, not a list of names.
    public static bool IsTransitionable(ReadOnlySpan<char> property)
    {
        StylePropertySpec? spec = StyleProperties.FindStyleProperty(property);
        if (spec == null)
        {
            return false;
        }

        return spec.Value.Grammar switch
        {
            StyleGrammar.Number
                or StyleGrammar.Length

                // Lengths move; auto and the content sizes switch.
                or StyleGrammar.Size
                or StyleGrammar.Color
                or StyleGrammar.Shadows
                or StyleGrammar.Transforms
                or StyleGrammar.Origin
                or StyleGrammar.Layers
                or StyleGrammar.Filters
                or StyleGrammar.BackdropFilters
                or StyleGrammar.TextOutline
                or StyleGrammar.TextGlow => true,
            _ => false,
        };
    }

    /// The node's animated layer over `style`: each value a tween moves, from its start or the
    /// value underneath toward its end, as CSS's animation origin outranks the rest. Each value
    /// shown is kept, so a tween that replaces it starts there.
    public static void OverlayMotion(UINode node, ResolvedStyle style,
        StyleInterpolationContext? ctx)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(style);

        StyleValue initial = new StyleValue();
        StyleValue value = new StyleValue();

        foreach (MotionValue motion in node.MotionValues)
        {
            string property = motion.Property;
            StyleValue? under = style.Value(property);
            if (under == null)
            {
                StylePropertySpec? spec = StyleProperties.FindStyleProperty(property);
                if ((spec != null) && (spec.Value.Initial != null))
                {
                    ResolvedStyle.ParseLonghand(property, spec.Value.Initial, initial);
                    if (initial.Kind != StyleValueKind.None)
                    {
                        under = initial;
                    }
                }
            }

            StyleValue? from = motion.HasFrom ? motion.From : under;
            if (from != null)
            {
                StyleInterpolation.InterpolateStyleValue(from, motion.To, motion.Progress, value,
                    ctx);
            }
            else
            {
                // Nothing to move from, so it shows its end.
                value.Set(motion.To);
            }

            // Kept before the override, which writes over the value `from` may point at.
            motion.HasUnder = from != null;
            if (from != null)
            {
                motion.Under.Set(from);
            }

            style.Override(property, value);
            motion.Shown.Set(value);
            motion.HasShown = true;
        }
    }
}
