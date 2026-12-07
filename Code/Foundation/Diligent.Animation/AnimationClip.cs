using System;
using System.Collections.Generic;
using Diligent.Core;

namespace Diligent.Animation;

/// The travel a clip carries for root motion, baked at cook: the root's position and its turn
/// about +Y at each time, in the space the motion is applied in (model space for a skeleton root
/// or the armature's own channels). Empty when the clip extracts none.
public sealed class RootMotionCurve
{
    public List<float> Times { get; } = [];

    public List<Float3> Positions { get; } = [];

    /// Radians about +Y.
    public List<float> Yaws { get; } = [];

    /// Which parts were extracted, and stripped from the pose.
    public bool Horizontal { get; set; }

    public bool Vertical { get; set; }

    public bool Yaw { get; set; }

    public bool IsEmpty => Times.Count == 0;

    public void Clear()
    {
        Times.Clear();
        Positions.Clear();
        Yaws.Clear();
        Horizontal = false;
        Vertical = false;
        Yaw = false;
    }
}

/// Every track and event of one animation.
public sealed class AnimationClip
{
    public AnimationClip()
    {
    }

    public AnimationClip(string name, float duration = 0.0f, bool isLooping = false)
    {
        Name = name;
        Duration = duration;
        IsLooping = isLooping;
    }

    public float Duration { get; set; }

    public bool IsLooping { get; set; }

    /// The Beef handed out its own String, which a caller could fill in place; a C# string cannot
    /// be written through, so a loader assigns it.
    public string Name { get; set; } = string.Empty;

    public List<AnimationTrack<Float3>> PositionTracks { get; } = [];

    public List<AnimationTrack<Quaternion>> RotationTracks { get; } = [];

    public List<AnimationTrack<Float3>> ScaleTracks { get; } = [];

    public List<AnimationEvent> Events { get; } = [];

    /// What root motion took from the clip at cook; empty when it took nothing.
    public RootMotionCurve RootMotion { get; } = new RootMotionCurve();

    public AnimationTrack<Float3> GetOrCreatePositionTrack(int boneIndex) =>
        GetOrCreate(PositionTracks, boneIndex);

    public AnimationTrack<Quaternion> GetOrCreateRotationTrack(int boneIndex) =>
        GetOrCreate(RotationTracks, boneIndex);

    public AnimationTrack<Float3> GetOrCreateScaleTrack(int boneIndex) =>
        GetOrCreate(ScaleTracks, boneIndex);

    public void SortAllKeyframes()
    {
        foreach (AnimationTrack<Float3> track in PositionTracks)
        {
            track.SortKeyframes();
        }

        foreach (AnimationTrack<Quaternion> track in RotationTracks)
        {
            track.SortKeyframes();
        }

        foreach (AnimationTrack<Float3> track in ScaleTracks)
        {
            track.SortKeyframes();
        }
    }

    public void AddEvent(float time, string name) => Events.Add(new AnimationEvent(time, name));

    /// A STABLE insertion sort, as for the keyframes: two events at one time keep the order they
    /// were authored in, which is the order they fire in.
    public void SortEvents()
    {
        for (int i = 1; i < Events.Count; i++)
        {
            AnimationEvent key = Events[i];
            int j = i;
            while ((j > 0) && (Events[j - 1].Time > key.Time))
            {
                Events[j] = Events[j - 1];
                j--;
            }

            Events[j] = key;
        }
    }

    /// Fires everything crossed in the half open span from the previous time to the current one,
    /// so an event exactly on the previous time does not fire twice.
    ///
    /// The current time may run PAST the duration, which is how a loop is reported: the tail of
    /// the clip fires, then the head that was wrapped into.
    public void FireEvents(float prevTime, float currentTime, AnimationEventHandler? handler)
    {
        if ((Events.Count == 0) || (Duration <= 0.0f) || (handler == null))
        {
            return;
        }

        if ((currentTime > prevTime) && (currentTime <= Duration))
        {
            foreach (AnimationEvent fired in Events)
            {
                if ((fired.Time > prevTime) && (fired.Time <= currentTime))
                {
                    handler(fired.Name, fired.Time);
                }
            }

            return;
        }

        if (currentTime <= Duration)
        {
            return;
        }

        // Past the end: the tail always fires.
        foreach (AnimationEvent fired in Events)
        {
            if ((fired.Time > prevTime) && (fired.Time <= Duration))
            {
                handler(fired.Name, fired.Time);
            }
        }

        if (!IsLooping)
        {
            return;
        }

        // And then whatever the wrap landed on. Subtracted rather than taken modulo so a duration
        // of nothing cannot divide, though the guard above already refuses one.
        float wrapped = currentTime;
        while (wrapped >= Duration)
        {
            wrapped -= Duration;
        }

        foreach (AnimationEvent fired in Events)
        {
            if (fired.Time <= wrapped)
            {
                handler(fired.Name, fired.Time);
            }
        }
    }

    /// The duration is the LAST keyframe across every track: a clip is as long as its longest
    /// track, not as long as whatever was authored in a field.
    public void ComputeDuration()
    {
        Duration = 0.0f;
        Duration = LongestOf(PositionTracks, Duration);
        Duration = LongestOf(RotationTracks, Duration);
        Duration = LongestOf(ScaleTracks, Duration);
    }

    /// Resets THIS instance rather than answering a new one, so a hot reload keeps every reference
    /// to the clip valid.
    public void ClearForReload()
    {
        PositionTracks.Clear();
        RotationTracks.Clear();
        ScaleTracks.Clear();
        Events.Clear();
        RootMotion.Clear();
        Duration = 0.0f;
        IsLooping = false;
        Name = string.Empty;
    }

    private static float LongestOf<T>(List<AnimationTrack<T>> tracks, float duration)
        where T : struct
    {
        float longest = duration;
        foreach (AnimationTrack<T> track in tracks)
        {
            if (track.Keyframes.Count != 0)
            {
                longest = float.Max(longest, track.Keyframes[^1].Time);
            }
        }

        return longest;
    }

    /// The track for a bone, made if there is not one yet.
    ///
    /// Generic on the VALUE rather than on the track, so one body serves the vector tracks and the
    /// rotation ones.
    private static AnimationTrack<T> GetOrCreate<T>(List<AnimationTrack<T>> tracks, int boneIndex)
        where T : struct
    {
        foreach (AnimationTrack<T> existing in tracks)
        {
            if (existing.BoneIndex == boneIndex)
            {
                return existing;
            }
        }

        AnimationTrack<T> track = new AnimationTrack<T> { BoneIndex = boneIndex };
        tracks.Add(track);
        return track;
    }
}

/// Firing a clip's events from NORMALISED times, which is what every state node reports in.
public static class ClipEvents
{
    /// Fires what the span crossed, aware of a wrap.
    ///
    /// A blend tree fires its DOMINANT clip's events rather than every blended one: two walk clips
    /// both carrying a footstep would otherwise fire it twice for one step.
    public static void Fire(AnimationClip? clip, float prevNorm, float currentNorm, bool looping,
        AnimationEventHandler? handler)
    {
        if ((handler == null) || (clip == null) || (clip.Events.Count == 0)
            || (clip.Duration <= 0.0f))
        {
            return;
        }

        float prevAbs = prevNorm * clip.Duration;
        float currentAbs = currentNorm * clip.Duration;

        // The normalised time going BACKWARDS is how a wrap shows up here: the clip's own firing
        // takes an absolute time that ran past the end, which this one never sees.
        if (looping && (currentNorm < prevNorm))
        {
            foreach (AnimationEvent fired in clip.Events)
            {
                if ((fired.Time > prevAbs) && (fired.Time <= clip.Duration))
                {
                    handler(fired.Name, fired.Time);
                }
            }

            foreach (AnimationEvent fired in clip.Events)
            {
                if (fired.Time <= currentAbs)
                {
                    handler(fired.Name, fired.Time);
                }
            }

            return;
        }

        clip.FireEvents(prevAbs, currentAbs, handler);
    }
}

/// A per bone weight, which is how a layer is confined to part of the skeleton: an upper body
/// layer masks the legs to nothing so the walk underneath keeps them.
public sealed class BoneMask
{
    private readonly float[] m_weights;

    public BoneMask(int boneCount, float defaultWeight = 1.0f)
    {
        m_weights = new float[int.Max(boneCount, 0)];
        Array.Fill(m_weights, defaultWeight);
    }

    public int BoneCount => m_weights.Length;

    public Span<float> Weights => m_weights;

    /// A bone outside the mask weighs NOTHING, so a layer never reaches a bone the mask does not
    /// know about.
    public float GetWeight(int boneIndex) =>
        ((boneIndex >= 0) && (boneIndex < m_weights.Length)) ? m_weights[boneIndex] : 0.0f;

    public void SetWeight(int boneIndex, float weight)
    {
        if ((boneIndex >= 0) && (boneIndex < m_weights.Length))
        {
            m_weights[boneIndex] = Core.Math.Clamp(weight, 0.0f, 1.0f);
        }
    }

    public void SetAll(float weight) =>
        Array.Fill(m_weights, Core.Math.Clamp(weight, 0.0f, 1.0f));

    /// A bone and everything below it, which is how a limb is masked by naming its root.
    public void SetBoneChainWeight(Skeleton skeleton, int boneIndex, float weight)
    {
        ArgumentNullException.ThrowIfNull(skeleton);

        if ((boneIndex < 0) || (boneIndex >= skeleton.BoneCount))
        {
            return;
        }

        float clamped = Core.Math.Clamp(weight, 0.0f, 1.0f);
        SetWeight(boneIndex, clamped);

        Bone? bone = skeleton.GetBone(boneIndex);
        if (bone == null)
        {
            return;
        }

        foreach (int child in bone.Children)
        {
            SetBoneChainWeight(skeleton, child, clamped);
        }
    }
}
