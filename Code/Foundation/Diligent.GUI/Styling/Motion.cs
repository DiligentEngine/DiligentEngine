using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Diligent.GUI;

// What `transition` and `animation` declare: their lists, the shorthands expanded into their
// longhands (transition-property, -duration, -timing-function, -delay; animation-name, -duration,
// -timing-function, -delay, -iteration-count, -direction, -fill-mode, -play-state) so that each
// cascades on its own, and the specs composed back from the longhands, a shorter list repeating
// to the length of the property or name list, as CSS does.
//
// The Beef said the specs own their text, so they are classes, and that a list of them owns its
// items, which the parsers add and the caller deletes. They are still classes, a spec being a
// thing a style run holds on to, but nothing owns anything now: a list of specs is a list of
// specs, and a spec the parser decided against is simply never added.

/// One entry of `transition`: a property (or `all`), a duration, an easing, a delay.
public partial class TransitionSpec
{
    public string Property { get; set; } = string.Empty;

    public float Duration { get; set; }

    public float Delay { get; set; }

    public Easing Timing { get; set; } = Easing.Ease();

    public void Set(TransitionSpec other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(other, this))
        {
            return;
        }

        Property = other.Property;
        Duration = other.Duration;
        Delay = other.Delay;
        Timing = other.Timing;
    }
}

public enum AnimationDirection : byte
{
    Normal,
    Reverse,
    Alternate,
    AlternateReverse,
}

public enum AnimationFill : byte
{
    None,
    Forwards,
    Backwards,
    Both,
}

/// One entry of `animation`.
public partial class AnimationSpec
{
    public string Name { get; set; } = string.Empty;

    public float Duration { get; set; }

    public float Delay { get; set; }

    public Easing Timing { get; set; } = Easing.Ease();

    /// Negative: infinite.
    public float Iterations { get; set; } = 1.0f;

    public AnimationDirection Direction { get; set; } = AnimationDirection.Normal;

    public AnimationFill Fill { get; set; } = AnimationFill.None;

    /// animation-play-state: paused.
    public bool Paused { get; set; }

    public void Set(AnimationSpec other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(other, this))
        {
            return;
        }

        Name = other.Name;
        Duration = other.Duration;
        Delay = other.Delay;
        Timing = other.Timing;
        Iterations = other.Iterations;
        Direction = other.Direction;
        Fill = other.Fill;
        Paused = other.Paused;
    }
}

/// What Motion keeps out of the public surface: the longhands' text.
internal static partial class MotionDetail
{
    public static void AppendListItem(StringBuilder list, ReadOnlySpan<char> item)
    {
        if (list.Length != 0)
        {
            list.Append(", ");
        }

        list.Append(item);
    }

    /// A number in its shortest form that reads back as the same float ("0.3", "1"), which is
    /// what the Beef's float ToString gave and what this one gives.
    public static void AppendNumber(StringBuilder outText, float value) =>
        outText.Append(value.ToString(CultureInfo.InvariantCulture));

    public static void AppendTime(StringBuilder outText, float seconds)
    {
        AppendNumber(outText, seconds);
        outText.Append('s');
    }

    public static void AppendEasing(StringBuilder outText, Easing e)
    {
        switch (e.Kind)
        {
            case EasingKind.Linear:
                outText.Append("linear");
                break;

            case EasingKind.CubicBezier:
                outText.Append("cubic-bezier(");
                AppendNumber(outText, e.X1);
                outText.Append(", ");
                AppendNumber(outText, e.Y1);
                outText.Append(", ");
                AppendNumber(outText, e.X2);
                outText.Append(", ");
                AppendNumber(outText, e.Y2);
                outText.Append(')');
                break;

            case EasingKind.Steps:
                outText.Append("steps(")
                    .Append(e.Steps.ToString(CultureInfo.InvariantCulture))
                    .Append(", ");
                outText.Append((e.Position == StepPosition.JumpStart) ? "jump-start"
                    : ((e.Position == StepPosition.JumpEnd) ? "jump-end"
                        : ((e.Position == StepPosition.JumpNone) ? "jump-none" : "jump-both")));
                outText.Append(')');
                break;

            default:
                Easings.AppendNamed(e, outText);
                break;
        }
    }

    /// The `index`-th item of a comma list, the list repeating when it is shorter, which is CSS's
    /// rule for the longhands; empty when the list is.
    public static ReadOnlySpan<char> Cycled(ReadOnlySpan<char> source, List<Range> parts,
        int index) => (parts.Count == 0) ? default : source[parts[index % parts.Count]];
}

/// Reading and writing `transition` and `animation`. The Beef's free functions, which it wrote in
/// a `static {}` block; the name was free here, no type in the file having taken it.
public static class Motion
{
    /// `transition`: a comma list of `PROPERTY DURATION [EASING] [DELAY]`, in any order past the
    /// property, the first time being the duration and the second the delay; `none` is empty.
    public static void ParseTransitionList(ReadOnlySpan<char> value,
        List<TransitionSpec> outSpecs)
    {
        ArgumentNullException.ThrowIfNull(outSpecs);

        if (ParseUtil.Trim(value).Equals("none", StringComparison.Ordinal))
        {
            return;
        }

        List<Range> entries = [];
        ParseUtil.SplitTopLevel(value, ',', entries);
        foreach (Range at in entries)
        {
            ReadOnlySpan<char> entry = value[at];
            TransitionSpec spec = new TransitionSpec { Property = "all" };
            bool haveDuration = false;
            bool haveProperty = false;

            List<Range> tokens = [];
            ParseUtil.SplitTopLevel(entry, ' ', tokens);
            foreach (Range tokenAt in tokens)
            {
                ReadOnlySpan<char> token = entry[tokenAt];

                float? time = Easings.ParseTime(token);
                if (time.HasValue)
                {
                    if (!haveDuration)
                    {
                        spec.Duration = time.Value;
                        haveDuration = true;
                    }
                    else
                    {
                        spec.Delay = time.Value;
                    }

                    continue;
                }

                Easing? easing = Easings.Parse(token);
                if (easing.HasValue)
                {
                    spec.Timing = easing.Value;
                }
                else if (!haveProperty)
                {
                    spec.Property = new string(token);
                    haveProperty = true;
                }
            }

            outSpecs.Add(spec);
        }
    }

    /// `animation`: a comma list of `NAME DURATION [EASING] [DELAY] [COUNT | infinite]
    /// [DIRECTION] [FILL]`, the keywords in any order; `none` is empty.
    public static void ParseAnimationList(ReadOnlySpan<char> value, List<AnimationSpec> outSpecs)
    {
        ArgumentNullException.ThrowIfNull(outSpecs);

        if (ParseUtil.Trim(value).Equals("none", StringComparison.Ordinal))
        {
            return;
        }

        List<Range> entries = [];
        ParseUtil.SplitTopLevel(value, ',', entries);
        foreach (Range at in entries)
        {
            ReadOnlySpan<char> entry = value[at];
            AnimationSpec spec = new AnimationSpec();
            bool haveDuration = false;

            List<Range> tokens = [];
            ParseUtil.SplitTopLevel(entry, ' ', tokens);
            foreach (Range tokenAt in tokens)
            {
                ReadOnlySpan<char> token = entry[tokenAt];

                float? time = Easings.ParseTime(token);
                if (time.HasValue)
                {
                    if (haveDuration)
                    {
                        spec.Delay = time.Value;
                    }
                    else
                    {
                        spec.Duration = time.Value;
                    }

                    haveDuration = true;
                    continue;
                }

                if (token.Equals("infinite", StringComparison.Ordinal))
                {
                    spec.Iterations = -1.0f;
                    continue;
                }

                float? count = CSSValues.ParseLength(token);
                if (count.HasValue && (token.Length > 0)
                    && (ParseUtil.IsDigit(token[0]) || (token[0] == '.')))
                {
                    spec.Iterations = MathF.Max(0.0f, count.Value);
                    continue;
                }

                if (token.Equals("normal", StringComparison.Ordinal))
                {
                    spec.Direction = AnimationDirection.Normal;
                }
                else if (token.Equals("reverse", StringComparison.Ordinal))
                {
                    spec.Direction = AnimationDirection.Reverse;
                }
                else if (token.Equals("alternate", StringComparison.Ordinal))
                {
                    spec.Direction = AnimationDirection.Alternate;
                }
                else if (token.Equals("alternate-reverse", StringComparison.Ordinal))
                {
                    spec.Direction = AnimationDirection.AlternateReverse;
                }
                else if (token.Equals("forwards", StringComparison.Ordinal))
                {
                    spec.Fill = AnimationFill.Forwards;
                }
                else if (token.Equals("backwards", StringComparison.Ordinal))
                {
                    spec.Fill = AnimationFill.Backwards;
                }
                else if (token.Equals("both", StringComparison.Ordinal))
                {
                    spec.Fill = AnimationFill.Both;
                }
                else if (token.Equals("paused", StringComparison.Ordinal))
                {
                    spec.Paused = true;
                }
                else if (token.Equals("running", StringComparison.Ordinal))
                {
                    spec.Paused = false;
                }
                else
                {
                    Easing? easing = Easings.Parse(token);
                    if (easing.HasValue)
                    {
                        spec.Timing = easing.Value;
                    }
                    else if (spec.Name.Length == 0)
                    {
                        spec.Name = new string(token);
                    }
                }
            }

            // A nameless entry is not an animation. The Beef deleted the spec at this point;
            // here it is simply never added.
            if (spec.Name.Length != 0)
            {
                outSpecs.Add(spec);
            }
        }
    }

    /// `transition` as its four longhands, each a comma list with one item per entry: their names
    /// and their values appended to `names` and `values`.
    public static void ExpandTransition(ReadOnlySpan<char> value, List<string> names,
        List<string> values)
    {
        ArgumentNullException.ThrowIfNull(names);
        ArgumentNullException.ThrowIfNull(values);

        StringBuilder properties = new StringBuilder();
        StringBuilder durations = new StringBuilder();
        StringBuilder timings = new StringBuilder();
        StringBuilder delays = new StringBuilder();

        List<TransitionSpec> specs = [];
        ParseTransitionList(value, specs);
        if (specs.Count == 0)
        {
            properties.Append("none");
        }

        StringBuilder item = new StringBuilder();
        foreach (TransitionSpec spec in specs)
        {
            MotionDetail.AppendListItem(properties, spec.Property);

            item.Clear();
            MotionDetail.AppendTime(item, spec.Duration);
            MotionDetail.AppendListItem(durations, item.ToString());

            item.Clear();
            MotionDetail.AppendEasing(item, spec.Timing);
            MotionDetail.AppendListItem(timings, item.ToString());

            item.Clear();
            MotionDetail.AppendTime(item, spec.Delay);
            MotionDetail.AppendListItem(delays, item.ToString());
        }

        string[] longhands =
        [
            "transition-property", "transition-duration", "transition-timing-function",
            "transition-delay",
        ];
        StringBuilder[] texts = [properties, durations, timings, delays];
        for (int i = 0; i < longhands.Length; i++)
        {
            names.Add(longhands[i]);
            values.Add((texts[i].Length == 0) ? "0s" : texts[i].ToString());
        }
    }

    /// `animation` as its eight longhands, appended to `names` and `values`.
    public static void ExpandAnimation(ReadOnlySpan<char> value, List<string> names,
        List<string> values)
    {
        ArgumentNullException.ThrowIfNull(names);
        ArgumentNullException.ThrowIfNull(values);

        StringBuilder n = new StringBuilder();
        StringBuilder durations = new StringBuilder();
        StringBuilder timings = new StringBuilder();
        StringBuilder delays = new StringBuilder();
        StringBuilder counts = new StringBuilder();
        StringBuilder directions = new StringBuilder();
        StringBuilder fills = new StringBuilder();
        StringBuilder states = new StringBuilder();

        List<AnimationSpec> specs = [];
        ParseAnimationList(value, specs);
        if (specs.Count == 0)
        {
            n.Append("none");
        }

        StringBuilder item = new StringBuilder();
        foreach (AnimationSpec spec in specs)
        {
            MotionDetail.AppendListItem(n, spec.Name);

            item.Clear();
            MotionDetail.AppendTime(item, spec.Duration);
            MotionDetail.AppendListItem(durations, item.ToString());

            item.Clear();
            MotionDetail.AppendEasing(item, spec.Timing);
            MotionDetail.AppendListItem(timings, item.ToString());

            item.Clear();
            MotionDetail.AppendTime(item, spec.Delay);
            MotionDetail.AppendListItem(delays, item.ToString());

            item.Clear();
            if (spec.Iterations < 0.0f)
            {
                item.Append("infinite");
            }
            else
            {
                MotionDetail.AppendNumber(item, spec.Iterations);
            }

            MotionDetail.AppendListItem(counts, item.ToString());

            MotionDetail.AppendListItem(directions,
                (spec.Direction == AnimationDirection.Reverse) ? "reverse"
                : ((spec.Direction == AnimationDirection.Alternate) ? "alternate"
                    : ((spec.Direction == AnimationDirection.AlternateReverse)
                        ? "alternate-reverse" : "normal")));

            MotionDetail.AppendListItem(fills,
                (spec.Fill == AnimationFill.Forwards) ? "forwards"
                : ((spec.Fill == AnimationFill.Backwards) ? "backwards"
                    : ((spec.Fill == AnimationFill.Both) ? "both" : "none")));

            MotionDetail.AppendListItem(states, spec.Paused ? "paused" : "running");
        }

        string[] longhands =
        [
            "animation-name", "animation-duration", "animation-timing-function",
            "animation-delay", "animation-iteration-count", "animation-direction",
            "animation-fill-mode", "animation-play-state",
        ];
        StringBuilder[] texts =
            [n, durations, timings, delays, counts, directions, fills, states];
        string[] defaults = ["none", "0s", "ease", "0s", "1", "normal", "none", "running"];
        for (int i = 0; i < longhands.Length; i++)
        {
            names.Add(longhands[i]);
            values.Add((texts[i].Length == 0) ? defaults[i] : texts[i].ToString());
        }
    }

    /// The transitions the longhands declare: one per item of transition-property (none: no
    /// transitions), the other lists repeating to its length; an item that does not parse takes
    /// the longhand's initial value.
    public static void ComposeTransitions(ReadOnlySpan<char> properties,
        ReadOnlySpan<char> durations, ReadOnlySpan<char> timings, ReadOnlySpan<char> delays,
        List<TransitionSpec> outSpecs)
    {
        ArgumentNullException.ThrowIfNull(outSpecs);

        if (properties.IsEmpty
            || ParseUtil.Trim(properties).Equals("none", StringComparison.Ordinal))
        {
            return;
        }

        List<Range> p = [];
        List<Range> d = [];
        List<Range> t = [];
        List<Range> l = [];
        ParseUtil.SplitTopLevel(properties, ',', p);
        ParseUtil.SplitTopLevel(durations, ',', d);
        ParseUtil.SplitTopLevel(timings, ',', t);
        ParseUtil.SplitTopLevel(delays, ',', l);

        for (int i = 0; i < p.Count; i++)
        {
            outSpecs.Add(new TransitionSpec
            {
                Property = new string(properties[p[i]]),
                Duration = Easings.ParseTime(MotionDetail.Cycled(durations, d, i)) ?? 0.0f,
                Timing = Easings.Parse(MotionDetail.Cycled(timings, t, i)) ?? Easing.Ease(),
                Delay = Easings.ParseTime(MotionDetail.Cycled(delays, l, i)) ?? 0.0f,
            });
        }
    }

    /// The animations the longhands declare: one per item of animation-name (none: none).
    public static void ComposeAnimations(ReadOnlySpan<char> names, ReadOnlySpan<char> durations,
        ReadOnlySpan<char> timings, ReadOnlySpan<char> delays, ReadOnlySpan<char> counts,
        ReadOnlySpan<char> directions, ReadOnlySpan<char> fills, ReadOnlySpan<char> states,
        List<AnimationSpec> outSpecs)
    {
        ArgumentNullException.ThrowIfNull(outSpecs);

        if (names.IsEmpty || ParseUtil.Trim(names).Equals("none", StringComparison.Ordinal))
        {
            return;
        }

        List<Range> n = [];
        List<Range> d = [];
        List<Range> t = [];
        List<Range> l = [];
        List<Range> c = [];
        List<Range> r = [];
        List<Range> f = [];
        List<Range> s = [];
        ParseUtil.SplitTopLevel(names, ',', n);
        ParseUtil.SplitTopLevel(durations, ',', d);
        ParseUtil.SplitTopLevel(timings, ',', t);
        ParseUtil.SplitTopLevel(delays, ',', l);
        ParseUtil.SplitTopLevel(counts, ',', c);
        ParseUtil.SplitTopLevel(directions, ',', r);
        ParseUtil.SplitTopLevel(fills, ',', f);
        ParseUtil.SplitTopLevel(states, ',', s);

        for (int i = 0; i < n.Count; i++)
        {
            ReadOnlySpan<char> name = names[n[i]];
            if (name.Equals("none", StringComparison.Ordinal))
            {
                continue;
            }

            ReadOnlySpan<char> count = MotionDetail.Cycled(counts, c, i);
            ReadOnlySpan<char> dir = MotionDetail.Cycled(directions, r, i);
            ReadOnlySpan<char> fill = MotionDetail.Cycled(fills, f, i);

            outSpecs.Add(new AnimationSpec
            {
                Name = new string(name),
                Duration = Easings.ParseTime(MotionDetail.Cycled(durations, d, i)) ?? 0.0f,
                Timing = Easings.Parse(MotionDetail.Cycled(timings, t, i)) ?? Easing.Ease(),
                Delay = Easings.ParseTime(MotionDetail.Cycled(delays, l, i)) ?? 0.0f,
                Iterations = count.Equals("infinite", StringComparison.Ordinal)
                    ? -1.0f
                    : MathF.Max(0.0f, CSSValues.ParseLength(count) ?? 1.0f),
                Direction = dir.Equals("reverse", StringComparison.Ordinal)
                    ? AnimationDirection.Reverse
                    : (dir.Equals("alternate", StringComparison.Ordinal)
                        ? AnimationDirection.Alternate
                        : (dir.Equals("alternate-reverse", StringComparison.Ordinal)
                            ? AnimationDirection.AlternateReverse : AnimationDirection.Normal)),
                Fill = fill.Equals("forwards", StringComparison.Ordinal)
                    ? AnimationFill.Forwards
                    : (fill.Equals("backwards", StringComparison.Ordinal)
                        ? AnimationFill.Backwards
                        : (fill.Equals("both", StringComparison.Ordinal)
                            ? AnimationFill.Both : AnimationFill.None)),
                Paused = MotionDetail.Cycled(states, s, i)
                    .Equals("paused", StringComparison.Ordinal),
            });
        }
    }
}
