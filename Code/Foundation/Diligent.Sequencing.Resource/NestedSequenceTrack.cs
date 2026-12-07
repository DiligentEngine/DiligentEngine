using System;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.Core.Reflection;
using Diligent.Core.Serialization;
using Diligent.Resource;
using Diligent.Scenes;

using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Sequencing.Resource;

/// Another sequence, played inside this one over a section of its timeline, on the same cast:
/// each of its names is filled by this play's entity of that name. Its events reach this play's
/// listener; its holds are not kept (the outer timeline holds).
[DisplayName("Sequence")]
[Reflect]
public sealed class NestedSequenceTrack : SequenceTrack
{
    /// The sequence played.
    [DisplayName("Sequence")]
    public Ref<SequenceResource> Nested = new Ref<SequenceResource>(default);

    public float Start { get; set; }

    /// 0: the nested sequence's own duration.
    public float Length { get; set; }

    /// Repeat it over the section; otherwise it stays at its end.
    public bool Loop { get; set; }

    public override float Duration => Start + SectionLength;

    public override int Order => SequenceTrackOrder.Property;

    public override bool NeedsBinding => false;

    // === Editing: the one section it plays over ===

    public override int SectionCount => 1;

    /// The section's length: Length, or the nested sequence's duration.
    public float SectionLength
    {
        get
        {
            if (Length > 0.0f)
            {
                return Length;
            }

            SequenceResource? nested = Nested.Get;
            return (nested != null) ? nested.Sequence.Duration : 0.0f;
        }
    }

    public override void GetSection(int index, out float start, out float length,
        out string label)
    {
        start = Start;
        length = SectionLength;
        label = (Name.Length == 0) ? "Sequence" : Name;
    }

    public override void SetSection(int index, float start, float length)
    {
        Start = System.Math.Max(0.0f, start);
        Length = System.Math.Max(0.0f, length);
    }

    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "The nested play's tracks resolve their targets by reflection; see open question 6.")]
    public override SequenceTrackRunner? Begin(SequenceTrackContext context)
    {
        SequenceResource? nested = Nested.Get;
        if (nested == null)
        {
            GlobalLogger.Log(LogLevel.Warning,
                $"Sequence: track '{Name}' has no sequence to play, skipped");
            return null;
        }

        // A sequence inside itself, directly or through others, would nest without end.
        if ((context.Play != null) && context.Play.Plays(nested.Sequence))
        {
            GlobalLogger.Log(LogLevel.Warning,
                $"Sequence: track '{Name}' plays a sequence it is already inside, skipped");
            return null;
        }

        return new NestedRunner(context.Scene!, this, nested, context.Play, context.Listener);
    }

    public override void ResolveResources(ResourceManager manager) => Nested.Bind(manager);

    public override void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        base.Serialize(ar);
        ar.Key("sequence");
        Nested.Serialize(ar);
        float start = Start;
        SerializeValue(ar, "start", ref start);
        Start = start;
        float length = Length;
        SerializeValue(ar, "length", ref length);
        Length = length;
        bool loop = Loop;
        SerializeValue(ar, "loop", ref loop);
        Loop = loop;
    }

    /// Plays the nested sequence as a play of its own, stepped by the outer playhead mapped into
    /// the section.
    private sealed class NestedRunner : SequenceTrackRunner
    {
        /// BORROWED, both.
        private readonly NestedSequenceTrack m_track;
        private readonly SequenceResource m_nested;

        /// Keeps the nested sequence loaded while it plays.
        private readonly ResourceHold m_hold;

        private readonly SequencePlay m_play;

        private bool m_applied;

        [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
            "Binds the nested play's cast, which begins tracks; see open question 6.")]
        public NestedRunner(Scene scene, NestedSequenceTrack track, SequenceResource nested,
            SequencePlay? parent, ISequenceListener? listener)
        {
            m_track = track;
            m_nested = nested;
            m_hold = new ResourceHold(track.Nested.Handle);
            m_play = new SequencePlay(scene, nested.Sequence);
            m_play.SetParent(parent);
            m_play.SetListener(listener);

            // The same cast: each name the nested sequence has is filled by the outer play's
            // entity of that name.
            if (parent != null)
            {
                foreach (SequenceBinding binding in nested.Sequence.Bindings)
                {
                    _ = m_play.Bind(binding.Name, parent.BoundEntity(binding.Name));
                }
            }
        }

        [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
            "Steps the nested play, whose tracks write by reflection; see open question 6.")]
        public override void Evaluate(SequenceStep sequenceStep)
        {
            float duration = m_nested.Sequence.Duration;
            float length = m_track.SectionLength;
            float now = System.Math.Min(sequenceStep.Time - m_track.Start, length);
            float previous = System.Math.Min(sequenceStep.PreviousTime - m_track.Start, length);
            if ((now < 0.0f) && (previous < 0.0f))
            {
                return; // the section is not reached
            }

            SequenceStep inner = sequenceStep;
            if (!m_track.Loop || (duration <= 0.0f))
            {
                if (m_applied && !sequenceStep.Jumped
                    && (previous >= System.Math.Min(length, duration)))
                {
                    return; // past its end, already applied there
                }

                inner.Time = System.Math.Clamp(now, 0.0f, duration);
                inner.PreviousTime = (previous < 0.0f)
                    ? -1.0f
                    : System.Math.Min(previous, duration);
                m_play.EvaluateStep(inner);
                m_applied = true;
                return;
            }

            // Looping: a step that crosses the nested sequence's end plays to it, then from its
            // start again.
            float nowWrapped = Wrap(System.Math.Max(now, 0.0f), duration);
            if (!sequenceStep.Jumped && (previous >= 0.0f)
                && (System.Math.Floor(previous / duration)
                    != System.Math.Floor(System.Math.Max(now, 0.0f) / duration)))
            {
                SequenceStep toEnd = sequenceStep;
                toEnd.PreviousTime = Wrap(previous, duration);
                toEnd.Time = duration;
                m_play.EvaluateStep(toEnd);
                inner.PreviousTime = -1.0f;
            }
            else
            {
                inner.PreviousTime = (previous < 0.0f) ? -1.0f : Wrap(previous, duration);
            }

            inner.Time = nowWrapped;
            m_play.EvaluateStep(inner);
            m_applied = true;
        }

        /// The nested play's runners pause with the outer play.
        public override void SetPaused(bool paused)
        {
            if (paused)
            {
                m_play.Pause();
            }
            else
            {
                m_play.Resume();
            }
        }

        [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
            "Stops the nested play, whose tracks write by reflection; see open question 6.")]
        public override void Release(bool restore)
        {
            m_play.Finish = restore ? SequenceFinish.Restore : SequenceFinish.Release;
            m_play.Stop();
            m_applied = false;
        }

        /// The play lets go before the hold on what it plays does, which is the order the Beef's
        /// destructor stated. A release does not give the hold back: a released runner may be
        /// stepped again (a rebind, a replay), and only the play letting go of it ends it.
        public override void Dispose()
        {
            m_play.Abandon();
            m_hold.Dispose();
            base.Dispose();
        }

        private static float Wrap(float time, float duration) =>
            time - ((float)System.Math.Floor(time / duration) * duration);
    }
}
