using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Diligent.Animation;

/// How a one-shot plays: its speed, how long it takes to blend in over the pose and back out, and
/// how many times it plays after the first (0: once; -1: until stopped).
///
/// CONSTRUCT IT WITH `new`: Speed, BlendIn and BlendOut all have non-zero defaults, and a
/// defaulted one would play at no speed with no blend at all.
public struct OneShotSettings
{
    public float Speed;
    public float BlendIn;
    public float BlendOut;
    public int Loops;

    public OneShotSettings()
    {
        Speed = 1.0f;
        BlendIn = 0.2f;
        BlendOut = 0.2f;
    }

    public OneShotSettings(float speed, float blendIn, float blendOut, int loops)
    {
        Speed = speed;
        BlendIn = blendIn;
        BlendOut = blendOut;
        Loops = loops;
    }
}

/// What plays over a player's own pose, whatever made it (a single clip, a state machine's
/// layers). Two things, both blended so nothing snaps:
///  - a one-shot: a clip played once (or a set number of times), whatever its own looping, that
///    blends in over the pose, plays, and blends out back to it (a wave, a flinch, a hop), then
///    says it ended. The pose underneath keeps moving all the while, so the character returns to
///    whatever it is doing by then, with no clip to return to.
///  - a fade from a held pose: the pose as it was shown, held and faded into the pose underneath
///    (a crossfade when a player's clip changes: the old clip's last pose eases into the new clip).
///
/// A player owns one and applies it after its own pose and before its pose modifiers, so inverse
/// kinematics still holds a foot to the ground during a one-shot. A one-shot moves no root: it is
/// a look laid over the character, not its locomotion. It fires its clip's events as it passes
/// them (an attack's hit), through the player's handler; one driven from outside or being stopped
/// fires none.
public sealed class PoseOverlay
{
    /// The pose a fade starts from.
    private readonly List<BoneTransform> m_held = [];

    /// Scratch: the one-shot's pose.
    private readonly List<BoneTransform> m_sampled = [];

    /// What was shown last, while a one-shot plays.
    private readonly List<BoneTransform> m_shown = [];

    /// BORROWED; null when none plays.
    private AnimationClip? m_clip;

    private OneShotSettings m_settings = new OneShotSettings();

    /// Into the one-shot, in clip seconds, over all its plays.
    private float m_time;

    /// How much of it shows.
    private float m_weight;

    private bool m_stopping;
    private float m_stopFrom;
    private float m_stopLeft;
    private float m_stopSeconds;

    /// Stopped at once: Update reports it.
    private bool m_endedNow;

    /// DriveOneShot's: its time and weight are set from outside.
    private bool m_driven;

    private float m_holdLeft;
    private float m_holdSeconds;

    /// Whether the one-shot showing is driven from outside (DriveOneShot).
    public bool IsDriven => (m_clip != null) && m_driven;

    /// From the play until it has blended out.
    public bool IsPlayingOneShot => m_clip != null;

    public AnimationClip? OneShotClip => m_clip;

    /// How much of the one-shot shows over the pose now (0 to 1).
    public float OneShotWeight => (m_clip != null) ? m_weight : 0.0f;

    /// Whether its player must update it: a one-shot playing, a fade under way, or a stop at once
    /// whose end Update has still to report.
    public bool Active => (m_clip != null) || (m_holdLeft > 0.0f) || m_endedNow;

    /// Plays clip over the pose, BORROWED (it must outlive the play). A one-shot already playing
    /// gives way at once: the pose it showed is held and faded from over this one's blend-in, so
    /// the change does not snap.
    public void PlayOneShot(AnimationClip clip, OneShotSettings settings)
    {
        if (clip == null)
        {
            return;
        }

        if ((m_clip != null) && (m_weight > 0.0f) && (m_shown.Count != 0))
        {
            FadeFrom(CollectionsMarshal.AsSpan(m_shown), settings.BlendIn);

            // The held pose carries the change; this one is in at once.
            m_weight = 1.0f;
        }
        else
        {
            m_weight = (settings.BlendIn > 0.0f) ? 0.0f : 1.0f;
        }

        m_clip = clip;
        m_settings = settings;
        m_settings.Speed = (settings.Speed > 0.0f) ? settings.Speed : 1.0f;
        m_time = 0.0f;
        m_stopping = false;
        m_driven = false;
    }

    /// Shows clip (BORROWED) at clipTime by weight (0 to 1), driven from outside: a sequence's
    /// clip section sets both every step, so a seek or a scrub lands exactly, and Update does not
    /// move it. clipTime is within the clip (the driver wraps a loop). It takes over from a
    /// one-shot at once (the driver blends by its weight), and ends with StopOneShot, which plays
    /// on from where it was while it blends out.
    public void DriveOneShot(AnimationClip clip, float clipTime, float weight)
    {
        if (clip == null)
        {
            return;
        }

        m_clip = clip;
        m_settings = new OneShotSettings();
        m_time = float.Max(0.0f, clipTime);
        m_weight = Core.Math.Clamp(weight, 0.0f, 1.0f);
        m_stopping = false;
        m_driven = true;
    }

    /// Blends the one-shot out over blendOut seconds from where it is now (0: at once). It ends,
    /// and Update says so, once it is out.
    public void StopOneShot(float blendOut)
    {
        if (m_clip == null)
        {
            return;
        }

        if ((blendOut <= 0.0f) || (m_weight <= 0.0f))
        {
            m_weight = 0.0f;
            m_endedNow = true;
            m_clip = null;
            return;
        }

        // It blends out on its own.
        m_driven = false;
        m_stopping = true;
        m_stopFrom = m_weight;
        m_stopLeft = blendOut;
        m_stopSeconds = blendOut;
    }

    /// Holds pose and fades from it into the pose underneath over seconds (0: no fade).
    public void FadeFrom(ReadOnlySpan<BoneTransform> pose, float seconds)
    {
        if ((seconds <= 0.0f) || pose.IsEmpty)
        {
            m_holdLeft = 0.0f;
            return;
        }

        CopyInto(m_held, pose);
        m_holdLeft = seconds;
        m_holdSeconds = seconds;
    }

    /// Advances by deltaTime, firing through `handler` the one-shot's clip events it passes. True
    /// when a one-shot ended in this step (it played its last loop and blended out, or a stop
    /// finished blending it out).
    public bool Update(float deltaTime, AnimationEventHandler? handler = null)
    {
        bool ended = m_endedNow;
        m_endedNow = false;
        if (m_holdLeft > 0.0f)
        {
            m_holdLeft = float.Max(0.0f, m_holdLeft - deltaTime);
        }

        // A driven one-shot moves only when its driver says.
        if ((m_clip == null) || m_driven)
        {
            return ended;
        }

        float from = m_time;
        m_time += deltaTime * m_settings.Speed;
        if (!m_stopping)
        {
            FireEvents(from, m_time, handler);
        }

        if (m_stopping)
        {
            m_stopLeft = float.Max(0.0f, m_stopLeft - deltaTime);
            m_weight = m_stopFrom * (m_stopLeft / m_stopSeconds);
            if (m_stopLeft <= 0.0f)
            {
                m_clip = null;
                return true;
            }

            return ended;
        }

        float total = TotalSeconds();
        if ((total >= 0.0f) && (m_time >= total))
        {
            m_weight = 0.0f;
            m_clip = null;
            return true;
        }

        // In over BlendIn from the start; out over BlendOut before the end (in real seconds, so a
        // fast one-shot blends as long as a slow one).
        float elapsed = m_time / m_settings.Speed;
        float weight = (m_settings.BlendIn > 0.0f)
            ? float.Min(1.0f, elapsed / m_settings.BlendIn)
            : 1.0f;
        if ((total >= 0.0f) && (m_settings.BlendOut > 0.0f))
        {
            float left = (total - m_time) / m_settings.Speed;
            weight = float.Min(weight, left / m_settings.BlendOut);
        }

        m_weight = Core.Math.Clamp(weight, 0.0f, 1.0f);
        return ended;
    }

    /// Lays the overlay over pose (the player's own, in; what to show, out): the held pose fading
    /// into it, then the one-shot blended over that by its weight.
    public void Apply(Skeleton skeleton, Span<BoneTransform> pose)
    {
        if ((m_holdLeft > 0.0f) && (m_holdSeconds > 0.0f))
        {
            // 1 just held, 0 faded out.
            float held = m_holdLeft / m_holdSeconds;
            int count = int.Min(pose.Length, m_held.Count);
            for (int i = 0; i < count; i++)
            {
                pose[i] = BoneTransform.Lerp(pose[i], m_held[i], held);
            }
        }

        if ((m_clip != null) && (m_weight > 0.0f))
        {
            // The whole body (a bone the clip does not move takes its bind pose, as any clip's
            // sample does): a one-shot is a full-body look, not a layer of some bones.
            Resize(m_sampled, pose.Length);
            Span<BoneTransform> sampled = CollectionsMarshal.AsSpan(m_sampled);
            AnimationSampler.SampleClip(m_clip, skeleton, ClipTime(), sampled);
            for (int i = 0; i < pose.Length; i++)
            {
                pose[i] = BoneTransform.Lerp(pose[i], sampled[i], m_weight);
            }
        }

        // What was shown, for a one-shot that takes over from this one.
        if (m_clip != null)
        {
            CopyInto(m_shown, pose);
        }
    }

    private static void Resize(List<BoneTransform> list, int count)
    {
        while (list.Count < count)
        {
            list.Add(default);
        }

        if (list.Count > count)
        {
            list.RemoveRange(count, list.Count - count);
        }
    }

    private static void CopyInto(List<BoneTransform> list, ReadOnlySpan<BoneTransform> pose)
    {
        Resize(list, pose.Length);
        pose.CopyTo(CollectionsMarshal.AsSpan(list));
    }

    /// Fires the events between two of its times (all plays, in clip seconds), in order: each
    /// after `from` and up to `to`, as a clip player fires them, and none past its last play. A
    /// later play's event at its start fires as that play begins.
    private void FireEvents(float from, float to, AnimationEventHandler? handler)
    {
        AnimationClip clip = m_clip!;
        float duration = clip.Duration;
        if ((handler == null) || (clip.Events.Count == 0) || (duration <= 0.0f))
        {
            return;
        }

        int first = (int)MathF.Floor(from / duration);
        int last = (int)MathF.Floor(to / duration);
        if (m_settings.Loops >= 0)
        {
            to = float.Min(to, TotalSeconds());
            last = int.Min(last, m_settings.Loops);
        }

        for (int play = first; play <= last; play++)
        {
            foreach (AnimationEvent fired in clip.Events)
            {
                float at = (play * duration) + fired.Time;
                if ((at > from) && (at <= to))
                {
                    handler(fired.Name, fired.Time);
                }
            }
        }
    }

    /// All its plays, in clip seconds; -1 while it loops until stopped.
    private float TotalSeconds()
    {
        if (m_clip == null)
        {
            return 0.0f;
        }

        return (m_settings.Loops < 0) ? -1.0f : m_clip.Duration * (m_settings.Loops + 1);
    }

    /// Where in the clip it is: each play from its start, the last held at its end.
    private float ClipTime()
    {
        float duration = m_clip!.Duration;
        if (duration <= 0.0f)
        {
            return 0.0f;
        }

        float total = TotalSeconds();
        if ((total >= 0.0f) && (m_time >= total))
        {
            return duration;
        }

        float t = m_time;
        while (t >= duration)
        {
            t -= duration;
        }

        return t;
    }
}
