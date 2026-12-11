using System;
using System.Collections.Generic;

namespace Diligent.GUI;

// A widget whose style moves gets one of these: an action on its SceneRoot's clock, so a GUI's
// time is its own, holding the style the sheet wants and a track per moving property. Each tick it
// applies the target with the tracks' values over it.
//
// THE TARGET IS COPIED, NOT HELD. The style manager resolves into a style it reuses between
// widgets, so a reference would follow the next widget's cascade. That copy is also what a
// retarget reads: when a property changes mid-transition the new value is already the target, and
// the transition starts from whatever the track shows now.
//
// IT HOLDS ITS WIDGET WEAKLY, through the element table, so a destroyed widget ends the animation
// instead of keeping it alive. The weak hold is about IDENTITY, not memory: the slot's generation
// says whether the node in it is still the one this animation was made for.
//
// A TICK CAN APPLY TWICE. When tracks end, what they moved has to return to the target or to the
// property's initial value, and that return is a second apply in the same tick rather than a wait
// for the next one, so nothing shows a frame of the ended track's last value.
//
// ENDED ANIMATIONS ARE COLLECTED BEFORE ENDED TRACKS GO, because a forwards fill keeps its track
// alive past its end: asking afterwards would miss the animation whose tracks all still exist.
//
// AN END IS TOLD AFTER THE TICK IS DONE, never during it. A listener may restyle the widget,
// retarget it or remove it, and doing that inside the loop over the tracks would change what the
// loop walks. The Beef held a reference across those calls because a listener may be the thing
// that destroys the node; the local that resolved it does that here, so the hold is gone and the
// ordering is the part that still matters.
//
// AN ANIMATION TELLS ITS END ONCE, not once per tick, which is what the ended list remembers;
// restarting the animation forgets it again. A transition needs no such list because its track
// goes when it ends, unless a fill keeps it, and a kept track is not told twice either.
//
// IT MOVES ITS NODE ONLY THROUGH A PROPERTY THAT IS NOT PAINT ALONE. A colour or an opacity
// changes how the node looks where it is; a transform, a size or a shadow may change where its
// drawing reaches, which is what the action manager needs to know.

public partial class StyleAnimation : Action
{
    private readonly Element<UINode> m_node;
    private readonly ResolvedStyle m_targetStyle = new ResolvedStyle();
    private readonly List<AnimationTrack> m_tracks = [];
    private readonly List<string> m_animations = [];

    /// Properties whose tracks just went, to return on the next apply.
    private readonly List<string> m_resets = [];

    /// The animations that told their end, until they are restarted.
    private readonly List<string> m_ended = [];

    private StyleApplyContext m_context = new StyleApplyContext();
    private bool m_done;

    public StyleAnimation(UINode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        m_node = new Element<UINode>(node);
    }

    public override bool IsDone => m_done || (m_tracks.Count == 0);

    public override float CurrentProgress => 0.0f;

    public override TimeSpan TotalTime => default;

    /// See the file comment on paint-only properties.
    public override bool CanMoveTarget
    {
        get
        {
            foreach (AnimationTrack track in m_tracks)
            {
                if (!StyleProperties.IsPaintOnlyStyleProperty(track.Property))
                {
                    return true;
                }
            }

            return false;
        }
    }

    public ResolvedStyle TargetStyle => m_targetStyle;

    public IReadOnlyList<string> KeyframeAnimations => m_animations;

    public int TrackCount => m_tracks.Count;

    /// Whether something it runs will end and has not, which a leaving node waits for. An infinite
    /// animation or a paused one is not waited for.
    public bool WaitsForEnd
    {
        get
        {
            foreach (AnimationTrack t in m_tracks)
            {
                if (!t.Paused && (t.Iterations >= 0.0f) && !t.Ended)
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// The style the sheet wants now, copied, and what applying it needs. See the file comment.
    public void SetTargetStyle(ResolvedStyle target, StyleApplyContext context)
    {
        m_targetStyle.Set(target);
        m_context = context;
    }

    /// The value a track shows for `property` now; false when none moves it. A transition
    /// retargets from here, the target style being already the new one.
    public bool TrackValue(ReadOnlySpan<char> property, StyleValue outValue)
    {
        StyleInterpolationContext ctx = InterpolationContext();
        for (int i = m_tracks.Count - 1; i >= 0; i--)
        {
            if (property.Equals(m_tracks[i].Property, StringComparison.Ordinal)
                && m_tracks[i].ValueNow(outValue, ctx))
            {
                return true;
            }
        }

        return false;
    }

    /// A transition of `property` from `from` to `to`, replacing one already running on it.
    public void StartTransition(ReadOnlySpan<char> property, StyleValue from, StyleValue to,
        TransitionSpec spec)
    {
        RemoveTracks(property, default);

        AnimationTrack track = new AnimationTrack
        {
            Property = property.ToString(),
            Duration = spec.Duration,
            Delay = spec.Delay,

            // The old value shows through the delay.
            Fill = AnimationFill.Backwards,
        };

        track.Keys.Add(new AnimationKey(0.0f, from, spec.Timing));
        track.Keys.Add(new AnimationKey(1.0f, to, Easing.Linear()));
        m_tracks.Add(track);
    }

    /// A keyframe animation: one track per property its stops set, each stop's declarations
    /// expanded and parsed. A property missing from the first or last stop takes the target's
    /// value there, which is CSS's implicit keyframes. A stop's animation-timing-function eases
    /// the segment it starts, the animation's timing the others.
    public void StartKeyframes(AnimationSpec spec, Keyframes keyframes)
    {
        ArgumentNullException.ThrowIfNull(keyframes);

        StopKeyframes(spec.Name);
        ForgetEnded(spec.Name);

        List<AnimationTrack> tracks = [];
        List<StyleLonghand> longhands = [];
        StyleValue value = new StyleValue();

        foreach (KeyframeStop stop in keyframes.Stops)
        {
            Easing timing = spec.Timing;
            foreach (StyleProperty declared in stop.Properties)
            {
                if (string.Equals(declared.Name, "animation-timing-function",
                    StringComparison.Ordinal))
                {
                    Easing? e = Easings.Parse(declared.Value);
                    if (e.HasValue)
                    {
                        timing = e.Value;
                    }
                }
            }

            foreach (StyleProperty declared in stop.Properties)
            {
                if (string.Equals(declared.Name, "animation-timing-function",
                    StringComparison.Ordinal))
                {
                    continue;
                }

                longhands.Clear();
                if (!StyleProperties.ExpandStyleShorthand(declared.Name, declared.Value,
                    longhands))
                {
                    continue;
                }

                foreach (StyleLonghand longhand in longhands)
                {
                    ResolvedStyle.ParseLonghand(longhand.Name, longhand.Text, value);
                    if (value.Kind == StyleValueKind.None)
                    {
                        continue;
                    }

                    TrackFor(longhand.Name).Keys.Add(new AnimationKey(stop.Offset, value,
                        timing));
                }
            }
        }

        foreach (AnimationTrack track in tracks)
        {
            SortKeys(track.Keys);

            // CSS's implicit keyframes: the ends the stops did not set.
            StyleValue? underlying = m_targetStyle.Value(track.Property);
            if (underlying != null)
            {
                if (track.Keys[0].Offset > 0.0f)
                {
                    track.Keys.Insert(0, new AnimationKey(0.0f, underlying, spec.Timing));
                }

                if (track.Keys[^1].Offset < 1.0f)
                {
                    track.Keys.Add(new AnimationKey(1.0f, underlying, spec.Timing));
                }
            }

            m_tracks.Add(track);
        }

        m_animations.Add(spec.Name);

        AnimationTrack TrackFor(ReadOnlySpan<char> property)
        {
            foreach (AnimationTrack t in tracks)
            {
                if (property.Equals(t.Property, StringComparison.Ordinal))
                {
                    return t;
                }
            }

            AnimationTrack made = new AnimationTrack
            {
                Property = property.ToString(),
                Animation = spec.Name,
                Duration = spec.Duration,
                Delay = spec.Delay,
                Iterations = spec.Iterations,
                Direction = spec.Direction,
                Fill = spec.Fill,
                Paused = spec.Paused,
            };

            tracks.Add(made);
            return made;
        }
    }

    public void StopKeyframes(ReadOnlySpan<char> name)
    {
        RemoveTracks(default, name);
        for (int i = 0; i < m_animations.Count; i++)
        {
            if (name.Equals(m_animations[i], StringComparison.Ordinal))
            {
                m_animations.RemoveAt(i);
                break;
            }
        }
    }

    /// Pauses or resumes a keyframe animation, which is animation-play-state.
    public void SetPaused(ReadOnlySpan<char> name, bool paused)
    {
        foreach (AnimationTrack t in m_tracks)
        {
            if (name.Equals(t.Animation, StringComparison.Ordinal))
            {
                t.Paused = paused;
            }
        }
    }

    public bool RunsKeyframes(ReadOnlySpan<char> name)
    {
        foreach (string n in m_animations)
        {
            if (name.Equals(n, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// Applies the target with every track's value now over it.
    public void ApplyNow()
    {
        UINode? node = m_node.Get();
        if (node == null)
        {
            m_done = true;
            return;
        }

        ResolvedStyle effective = new ResolvedStyle();
        effective.Set(m_targetStyle);

        StyleInterpolationContext ctx = InterpolationContext();

        // A track in its delay or past its end shows the target: the sheet's value, or the node's
        // own where the sheet sets none, which the applier returns there.
        StyleValue value = new StyleValue();
        foreach (AnimationTrack track in m_tracks)
        {
            if (track.ValueNow(value, ctx))
            {
                effective.Override(track.Property, value);
            }
        }

        // The tweens go over the sheet's motion.
        StyleMotion.OverlayMotion(node, effective, ctx);

        m_resets.Clear();
        StyleApplier.ApplyStyle(node, effective, m_context.Resources, m_context.FontService,
            m_context.Lengths);
    }

    public override void Start() => ApplyNow();

    public override void Stop() => m_done = true;

    public override void Update(TimeSpan elapsed)
    {
        if (m_done)
        {
            return;
        }

        float seconds = (float)elapsed.TotalSeconds;
        foreach (AnimationTrack track in m_tracks)
        {
            if (!track.Paused)
            {
                track.Elapsed += seconds;
            }
        }

        ApplyNow();

        List<MotionEnd> ends = [];

        // Collected before the ended tracks go. See the file comment.
        foreach (string name in m_animations)
        {
            bool any = false;
            bool ended = true;
            float ran = 0.0f;
            foreach (AnimationTrack t in m_tracks)
            {
                if (string.Equals(t.Animation, name, StringComparison.Ordinal))
                {
                    any = true;
                    ended = ended && t.Ended;
                    ran = t.Duration * t.Iterations;
                }
            }

            if (any && ended && !HasEnded(name))
            {
                m_ended.Add(name);
                ends.Add(new MotionEnd
                {
                    Type = EventType.AnimationEnd,
                    Name = name,
                    Elapsed = ran,
                });
            }
        }

        // An ended track that holds nothing goes; a forwards fill keeps its track, showing its end.
        for (int i = 0; i < m_tracks.Count;)
        {
            AnimationTrack t = m_tracks[i];
            bool holds = (t.Fill == AnimationFill.Forwards) || (t.Fill == AnimationFill.Both);
            if (t.Ended && (!holds || (t.Animation.Length == 0)))
            {
                if (t.Animation.Length == 0)
                {
                    ends.Add(new MotionEnd
                    {
                        Type = EventType.TransitionEnd,
                        Name = t.Property,
                        Elapsed = t.Duration,
                    });
                }

                m_resets.Add(t.Property);
                m_tracks.RemoveAt(i);
            }
            else
            {
                i++;
            }
        }

        if (m_resets.Count != 0)
        {
            // What the ended tracks moved returns to the target, or to its initial value.
            ApplyNow();
        }

        UINode? node = m_node.Get();
        if (node == null)
        {
            return;
        }

        // Told after the tick is done. See the file comment: `node` is the local that keeps it
        // reachable, where the Beef took a reference across these calls.
        foreach (MotionEnd end in ends)
        {
            node.SendEvent(new MotionEndEvent(end.Type, node, end.Name, end.Elapsed));
        }

        if (node.WatchesMotion && !WaitsForEnd)
        {
            node.MotionSettled();
        }
    }

    private static void SortKeys(List<AnimationKey> keys)
    {
        for (int a = 1; a < keys.Count; a++)
        {
            AnimationKey key = keys[a];
            int b = a;
            while ((b > 0) && (keys[b - 1].Offset > key.Offset))
            {
                keys[b] = keys[b - 1];
                b--;
            }

            keys[b] = key;
        }
    }

    private bool HasEnded(ReadOnlySpan<char> animation)
    {
        foreach (string name in m_ended)
        {
            if (animation.Equals(name, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private void ForgetEnded(ReadOnlySpan<char> animation)
    {
        for (int i = 0; i < m_ended.Count; i++)
        {
            if (animation.Equals(m_ended[i], StringComparison.Ordinal))
            {
                m_ended.RemoveAt(i);
                return;
            }
        }
    }

    private StyleInterpolationContext InterpolationContext()
    {
        StyleInterpolationContext ctx = new StyleInterpolationContext
        {
            Lengths = m_context.Lengths,
        };

        UINode? node = m_node.Get();
        if (node != null)
        {
            ctx.BoxSize = node.Size;
        }

        return ctx;
    }

    /// Removes the tracks of `property`, any when empty, belonging to `animation`: transitions
    /// when that is empty, unless `property` is empty too.
    private void RemoveTracks(ReadOnlySpan<char> property, ReadOnlySpan<char> animation)
    {
        for (int i = 0; i < m_tracks.Count;)
        {
            AnimationTrack t = m_tracks[i];
            bool match = (property.Length == 0)
                ? animation.Equals(t.Animation, StringComparison.Ordinal)
                : (property.Equals(t.Property, StringComparison.Ordinal)
                    && (t.Animation.Length == 0));

            if (match)
            {
                m_resets.Add(t.Property);
                m_tracks.RemoveAt(i);
            }
            else
            {
                i++;
            }
        }
    }

    // One end to tell, once the tick is done.
    private partial class MotionEnd
    {
        public EventType Type { get; set; } = EventType.TransitionEnd;

        public string Name { get; set; } = string.Empty;

        public float Elapsed { get; set; }
    }
}
