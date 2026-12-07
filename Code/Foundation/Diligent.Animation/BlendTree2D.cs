using System;
using System.Collections.Generic;
using Diligent.Core;

namespace Diligent.Animation;

/// One clip placed in a two dimensional parameter space.
public struct BlendTree2DEntry
{
    public Float2 Position;

    /// BORROWED.
    public AnimationClip? Clip;

    public BlendTree2DEntry(Float2 position, AnimationClip? clip)
    {
        Position = position;
        Clip = clip;
    }
}

/// Blends clips across a TWO dimensional space, which is what a directional locomotion set is:
/// forward and strafe on two axes, with a clip at each compass point.
///
/// The weights are INVERSE DISTANCE: an entry close to the parameter dominates, and one far away
/// contributes almost nothing, with no triangulation of the space to maintain.
public sealed class BlendTree2D : IAnimationStateNode
{
    public int ParameterIndexX { get; set; } = -1;

    public int ParameterIndexY { get; set; } = -1;

    public float ParameterX { get; set; }

    public float ParameterY { get; set; }

    public List<BlendTree2DEntry> Entries { get; } = [];

    /// The weighted average duration, so the whole tree's clock runs at the pace the blend
    /// actually looks like rather than at one clip's.
    public float Duration
    {
        get
        {
            Float2 parameter = new Float2(ParameterX, ParameterY);
            float totalWeight = 0.0f;
            float totalDuration = 0.0f;

            foreach (BlendTree2DEntry entry in Entries)
            {
                if (entry.Clip == null)
                {
                    continue;
                }

                float distance = Core.Math.Length(parameter - entry.Position);
                if (distance < 0.0001f)
                {
                    return entry.Clip.Duration;
                }

                float weight = 1.0f / distance;
                totalWeight += weight;
                totalDuration += weight * entry.Clip.Duration;
            }

            return (totalWeight > 0.0f) ? (totalDuration / totalWeight) : 0.0f;
        }
    }

    public void AddEntry(Float2 position, AnimationClip? clip) =>
        Entries.Add(new BlendTree2DEntry(position, clip));

    public void AddEntry(float x, float y, AnimationClip? clip) =>
        Entries.Add(new BlendTree2DEntry(new Float2(x, y), clip));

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

        Float2 parameter = new Float2(ParameterX, ParameterY);
        float[] weights = new float[Entries.Count];
        float totalWeight = 0.0f;

        for (int i = 0; i < Entries.Count; i++)
        {
            float distance = Core.Math.Length(parameter - Entries[i].Position);

            // Sitting ON an entry plays it alone: the inverse of nothing is not a number.
            if (distance < 0.0001f)
            {
                SampleEntry(i, skeleton, normalizedTime, outPoses);
                return;
            }

            weights[i] = 1.0f / distance;
            totalWeight += weights[i];
        }

        if (totalWeight > 0.0f)
        {
            for (int i = 0; i < weights.Length; i++)
            {
                weights[i] /= totalWeight;
            }
        }

        int boneCount = skeleton.BoneCount;
        BoneTransform[] temp = new BoneTransform[boneCount];
        bool firstSample = true;

        for (int i = 0; i < Entries.Count; i++)
        {
            // Below a thousandth an entry cannot be seen, and sampling a whole clip to contribute
            // that is the most expensive thing a tree can do for nothing.
            if ((weights[i] < 0.001f) || (Entries[i].Clip == null))
            {
                continue;
            }

            AnimationClip clip = Entries[i].Clip!;
            AnimationSampler.SampleClip(clip, skeleton, normalizedTime * clip.Duration, temp);

            if (firstSample)
            {
                for (int b = 0; (b < boneCount) && (b < outPoses.Length); b++)
                {
                    outPoses[b] = temp[b];
                }

                firstSample = false;

                // One entry carrying essentially all of the weight is the answer already.
                if (weights[i] > 0.999f)
                {
                    return;
                }

                continue;
            }

            // Folded in one at a time, each against the weight ACCUMULATED so far, which is what
            // makes a running blend equal to the weighted average of them all.
            float accumulated = 0.0f;
            for (int j = 0; j < i; j++)
            {
                if ((weights[j] >= 0.001f) && (Entries[j].Clip != null))
                {
                    accumulated += weights[j];
                }
            }

            float relative = weights[i] / (accumulated + weights[i]);
            AnimationSampler.BlendPoses(outPoses, temp, relative, outPoses);
        }
    }

    public void FireEvents(float prevNormalizedTime, float currentNormalizedTime, bool looping,
        AnimationEventHandler? handler) =>

        // The nearest entry, which is the largest inverse distance weight.
        ClipEvents.Fire(Nearest(), prevNormalizedTime, currentNormalizedTime, looping, handler);

    /// Every entry by its inverse distance weight, as the pose; on an entry, that one alone.
    public RootMotionDelta RootMotion(float fromNormalized, float toNormalized, bool looping)
    {
        Float2 parameter = new Float2(ParameterX, ParameterY);
        float total = 0.0f;
        RootMotionDelta sum = default;
        foreach (BlendTree2DEntry entry in Entries)
        {
            if (entry.Clip == null)
            {
                continue;
            }

            float distance = Core.Math.Length(parameter - entry.Position);
            if (distance < 0.0001f)
            {
                return Animation.RootMotion.ClipRootMotionNormalized(entry.Clip, fromNormalized,
                    toNormalized, looping);
            }

            float w = 1.0f / distance;
            RootMotionDelta d = Animation.RootMotion.ClipRootMotionNormalized(entry.Clip,
                fromNormalized, toNormalized, looping);
            sum.Translation += d.Translation * w;
            sum.Yaw += d.Yaw * w;
            total += w;
        }

        if (total > 0.0f)
        {
            sum.Translation *= 1.0f / total;
            sum.Yaw /= total;
        }

        return sum;
    }

    /// The entry nearest the parameter, which is the dominant one.
    private AnimationClip? Nearest()
    {
        Float2 parameter = new Float2(ParameterX, ParameterY);
        float bestDistance = float.MaxValue;
        AnimationClip? best = null;
        foreach (BlendTree2DEntry entry in Entries)
        {
            if (entry.Clip == null)
            {
                continue;
            }

            float distance = Core.Math.Length(parameter - entry.Position);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = entry.Clip;
            }
        }

        return best;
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
