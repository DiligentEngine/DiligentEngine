using System;
using System.Collections.Generic;

namespace Diligent.Animation;

/// Blends clips along ONE axis: a speed parameter walking through idle, walk and run.
///
/// The entries are kept SORTED by threshold, so finding the pair around a value is a walk rather
/// than a search of everything.
public sealed class BlendTree1D : IAnimationStateNode
{
    /// The graph parameter that drives this, which the player syncs into the value below each
    /// update.
    public int ParameterIndex { get; set; } = -1;

    public float Parameter { get; set; }

    public List<BlendTree1DEntry> Entries { get; } = [];

    /// The NEAREST entry's duration, which is the same pick the events make, so the timing and the
    /// events never disagree about which clip is dominant.
    public float Duration => DominantClip?.Duration ?? 0.0f;

    private AnimationClip? DominantClip
    {
        get
        {
            float bestDistance = float.MaxValue;
            AnimationClip? best = null;
            foreach (BlendTree1DEntry entry in Entries)
            {
                float distance = System.Math.Abs(entry.Threshold - Parameter);
                if ((distance < bestDistance) && (entry.Clip != null))
                {
                    bestDistance = distance;
                    best = entry.Clip;
                }
            }

            return best;
        }
    }

    /// Appends, then walks it left into its sorted place.
    public void AddEntry(float threshold, AnimationClip? clip)
    {
        Entries.Add(new BlendTree1DEntry(threshold, clip));
        for (int i = Entries.Count - 1; i > 0; i--)
        {
            if (Entries[i - 1].Threshold <= Entries[i].Threshold)
            {
                break;
            }

            (Entries[i - 1], Entries[i]) = (Entries[i], Entries[i - 1]);
        }
    }

    public void Evaluate(Skeleton skeleton, float normalizedTime, Span<BoneTransform> outPoses)
    {
        ArgumentNullException.ThrowIfNull(skeleton);

        if (Entries.Count == 0)
        {
            return;
        }

        if (Entries.Count == 1)
        {
            SampleEntry(0, skeleton, normalizedTime, outPoses);
            return;
        }

        // Past either end, the end entry plays alone: the axis is CLAMPED, not extrapolated.
        if (Parameter <= Entries[0].Threshold)
        {
            SampleEntry(0, skeleton, normalizedTime, outPoses);
            return;
        }

        if (Parameter >= Entries[^1].Threshold)
        {
            SampleEntry(Entries.Count - 1, skeleton, normalizedTime, outPoses);
            return;
        }

        Bracket(out int lowIndex, out int highIndex);

        AnimationClip? clipA = Entries[lowIndex].Clip;
        AnimationClip? clipB = Entries[highIndex].Clip;

        // An empty slot on one side plays the other alone rather than blending toward nothing,
        // which would fade the character into its bind pose.
        if ((clipA == null) && (clipB == null))
        {
            return;
        }

        if (clipA == null)
        {
            SampleEntry(highIndex, skeleton, normalizedTime, outPoses);
            return;
        }

        if (clipB == null)
        {
            SampleEntry(lowIndex, skeleton, normalizedTime, outPoses);
            return;
        }

        float blend = BlendBetween(lowIndex, highIndex);

        int boneCount = skeleton.BoneCount;
        BoneTransform[] a = new BoneTransform[boneCount];
        BoneTransform[] b = new BoneTransform[boneCount];

        // Each clip is sampled at ITS OWN duration scaled by the shared normalised time, which is
        // what keeps a walk and a run in step through the blend.
        AnimationSampler.SampleClip(clipA, skeleton, normalizedTime * clipA.Duration, a);
        AnimationSampler.SampleClip(clipB, skeleton, normalizedTime * clipB.Duration, b);
        AnimationSampler.BlendPoses(a, b, blend, outPoses);
    }

    public void FireEvents(float prevNormalizedTime, float currentNormalizedTime, bool looping,
        AnimationEventHandler? handler) =>
        ClipEvents.Fire(DominantClip, prevNormalizedTime, currentNormalizedTime, looping,
            handler);

    /// The two entries around the parameter, by the same weights the pose blends them with.
    public RootMotionDelta RootMotion(float fromNormalized, float toNormalized, bool looping)
    {
        if (Entries.Count == 0)
        {
            return default;
        }

        if ((Entries.Count == 1) || (Parameter <= Entries[0].Threshold))
        {
            return Animation.RootMotion.ClipRootMotionNormalized(Entries[0].Clip, fromNormalized,
                toNormalized, looping);
        }

        if (Parameter >= Entries[^1].Threshold)
        {
            return Animation.RootMotion.ClipRootMotionNormalized(Entries[^1].Clip, fromNormalized,
                toNormalized, looping);
        }

        Bracket(out int lowIndex, out int highIndex);
        AnimationClip? a = Entries[lowIndex].Clip;
        AnimationClip? b = Entries[highIndex].Clip;
        if ((a == null) || (b == null))
        {
            return Animation.RootMotion.ClipRootMotionNormalized(a ?? b, fromNormalized, toNormalized, looping);
        }

        return Animation.RootMotion.Blend(
            Animation.RootMotion.ClipRootMotionNormalized(a, fromNormalized, toNormalized, looping),
            Animation.RootMotion.ClipRootMotionNormalized(b, fromNormalized, toNormalized, looping),
            BlendBetween(lowIndex, highIndex));
    }

    /// The pair of entries the parameter falls between.
    private void Bracket(out int lowIndex, out int highIndex)
    {
        lowIndex = 0;
        highIndex = 1;
        for (int i = 0; (i + 1) < Entries.Count; i++)
        {
            if ((Parameter >= Entries[i].Threshold) && (Parameter <= Entries[i + 1].Threshold))
            {
                lowIndex = i;
                highIndex = i + 1;
                return;
            }
        }
    }

    private float BlendBetween(int lowIndex, int highIndex)
    {
        float range = Entries[highIndex].Threshold - Entries[lowIndex].Threshold;
        return (range > 0.0f) ? ((Parameter - Entries[lowIndex].Threshold) / range) : 0.0f;
    }

    private void SampleEntry(int index, Skeleton skeleton, float normalizedTime,
        Span<BoneTransform> outPoses)
    {
        AnimationClip? clip = Entries[index].Clip;
        if (clip != null)
        {
            AnimationSampler.SampleClip(clip, skeleton, normalizedTime * clip.Duration, outPoses);
        }
    }
}
