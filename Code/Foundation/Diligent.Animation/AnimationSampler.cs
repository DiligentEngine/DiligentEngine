using System;
using Diligent.Core;

namespace Diligent.Animation;

/// Sampling clips into poses, and blending poses together. STATELESS: every one of these is a pure
/// function of what it is handed, which is what lets the graph call them freely.
public static class AnimationSampler
{
    /// Hermite between two keys, with the tangents scaled by the interval they span: a tangent is
    /// a rate, so it means nothing until it is told over how long.
    public static Float3 CubicSplineVec3(Keyframe<Float3> prev, Keyframe<Float3> next, float t,
        float duration)
    {
        float t2 = t * t;
        float t3 = t2 * t;
        Float3 p0 = prev.Value;
        Float3 m0 = prev.OutTangent * duration;
        Float3 p1 = next.Value;
        Float3 m1 = next.InTangent * duration;

        float h00 = (2.0f * t3) - (3.0f * t2) + 1.0f;
        float h10 = t3 - (2.0f * t2) + t;
        float h01 = (-2.0f * t3) + (3.0f * t2);
        float h11 = t3 - t2;
        return (p0 * h00) + (m0 * h10) + (p1 * h01) + (m1 * h11);
    }

    /// The rotation's spline, glTF's rule: the same Hermite as a vector's, on the four components
    /// with their tangents, then normalized. The tangents had been ignored, so every key eased in
    /// and out.
    public static Quaternion CubicSplineQuat(Keyframe<Quaternion> prev, Keyframe<Quaternion> next,
        float t, float duration)
    {
        float t2 = t * t;
        float t3 = t2 * t;
        float h00 = (2.0f * t3) - (3.0f * t2) + 1.0f;
        float h10 = (t3 - (2.0f * t2) + t) * duration;
        float h01 = (-2.0f * t3) + (3.0f * t2);
        float h11 = (t3 - t2) * duration;
        Quaternion p0 = prev.Value;
        Quaternion m0 = prev.OutTangent;
        Quaternion m1 = next.InTangent;

        // The keys on one hemisphere, as a slerp would take them.
        float dot = (p0.X * next.Value.X) + (p0.Y * next.Value.Y) + (p0.Z * next.Value.Z)
            + (p0.W * next.Value.W);
        float side = (dot < 0.0f) ? -1.0f : 1.0f;
        Quaternion p1 = new Quaternion(next.Value.X * side, next.Value.Y * side,
            next.Value.Z * side, next.Value.W * side);

        return Core.Math.Normalized(new Quaternion(
            (p0.X * h00) + (m0.X * h10) + (p1.X * h01) + (m1.X * h11 * side),
            (p0.Y * h00) + (m0.Y * h10) + (p1.Y * h01) + (m1.Y * h11 * side),
            (p0.Z * h00) + (m0.Z * h10) + (p1.Z * h01) + (m1.Z * h11 * side),
            (p0.W * h00) + (m0.W * h10) + (p1.W * h01) + (m1.W * h11 * side)));
    }

    /// A vector track at a time. The default is answered for an empty track, so a bone with no
    /// track keeps whatever it already had.
    public static Float3 SampleVec3(AnimationTrack<Float3>? track, float time,
        Float3 defaultValue = default)
    {
        if ((track == null) || (track.Keyframes.Count == 0))
        {
            return defaultValue;
        }

        KeyframeLookup lookup = track.FindKeyframes(time);
        if (!lookup.IsValid)
        {
            return defaultValue;
        }

        Keyframe<Float3> prev = track.Keyframes[lookup.Prev];
        Keyframe<Float3> next = track.Keyframes[lookup.Next];
        return track.Interpolation switch
        {
            InterpolationMode.Step => prev.Value,
            InterpolationMode.CubicSpline =>
                CubicSplineVec3(prev, next, lookup.T, next.Time - prev.Time),
            _ => Core.Math.Lerp(prev.Value, next.Value, lookup.T),
        };
    }

    public static Quaternion SampleQuat(AnimationTrack<Quaternion>? track, float time) =>
        SampleQuat(track, time, Quaternion.Identity);

    public static Quaternion SampleQuat(AnimationTrack<Quaternion>? track, float time,
        Quaternion defaultValue)
    {
        if ((track == null) || (track.Keyframes.Count == 0))
        {
            return defaultValue;
        }

        KeyframeLookup lookup = track.FindKeyframes(time);
        if (!lookup.IsValid)
        {
            return defaultValue;
        }

        Keyframe<Quaternion> prev = track.Keyframes[lookup.Prev];
        Keyframe<Quaternion> next = track.Keyframes[lookup.Next];
        return track.Interpolation switch
        {
            InterpolationMode.Step => prev.Value,
            InterpolationMode.CubicSpline =>
                CubicSplineQuat(prev, next, lookup.T, next.Time - prev.Time),
            _ => Core.Math.Slerp(prev.Value, next.Value, lookup.T),
        };
    }

    /// Samples a clip into a set of poses.
    ///
    /// Every bone starts at its BIND pose, so a bone the clip says nothing about keeps the shape
    /// the skeleton was built with rather than collapsing to nothing.
    public static void SampleClip(AnimationClip clip, Skeleton skeleton, float time,
        Span<BoneTransform> outPoses)
    {
        ArgumentNullException.ThrowIfNull(clip);
        ArgumentNullException.ThrowIfNull(skeleton);

        int boneCount = skeleton.BoneCount;
        for (int i = 0; (i < boneCount) && (i < outPoses.Length); i++)
        {
            Bone? bone = skeleton.GetBone(i);
            outPoses[i] = (bone != null) ? bone.LocalBindPose : new BoneTransform();
        }

        float sampleTime;
        if (clip.IsLooping && (clip.Duration > 0.0f))
        {
            // A POSITIVE modulo, so a time before the start wraps to the end of the clip rather
            // than sampling a negative one.
            sampleTime = time - (clip.Duration * Core.Math.Floor(time / clip.Duration));
            if (sampleTime < 0.0f)
            {
                sampleTime += clip.Duration;
            }
        }
        else
        {
            sampleTime = Core.Math.Clamp(time, 0.0f, clip.Duration);
        }

        foreach (AnimationTrack<Float3> track in clip.PositionTracks)
        {
            int bone = track.BoneIndex;
            if ((bone >= 0) && (bone < outPoses.Length))
            {
                outPoses[bone].Position = SampleVec3(track, sampleTime, outPoses[bone].Position);
            }
        }

        foreach (AnimationTrack<Quaternion> track in clip.RotationTracks)
        {
            int bone = track.BoneIndex;
            if ((bone >= 0) && (bone < outPoses.Length))
            {
                outPoses[bone].Rotation = SampleQuat(track, sampleTime, outPoses[bone].Rotation);
            }
        }

        foreach (AnimationTrack<Float3> track in clip.ScaleTracks)
        {
            int bone = track.BoneIndex;
            if ((bone >= 0) && (bone < outPoses.Length))
            {
                outPoses[bone].Scale = SampleVec3(track, sampleTime, outPoses[bone].Scale);
            }
        }
    }

    /// A straight blend of two poses: nought is all of the first, one is all of the second.
    public static void BlendPoses(ReadOnlySpan<BoneTransform> a, ReadOnlySpan<BoneTransform> b,
        float factor, Span<BoneTransform> outPoses)
    {
        int count = int.Min(int.Min(a.Length, b.Length), outPoses.Length);
        for (int i = 0; i < count; i++)
        {
            outPoses[i] = BoneTransform.Lerp(a[i], b[i], factor);
        }
    }

    /// An ADDITIVE blend: the base, plus the additive scaled by the weight.
    ///
    /// Additive because that is what an overlay is: a wave played over a walk adds to the arm's
    /// motion rather than replacing it. The rotation composes rather than lerping, and the scale
    /// multiplies, since neither is a difference you can simply add.
    public static void AdditivePoses(ReadOnlySpan<BoneTransform> basePose,
        ReadOnlySpan<BoneTransform> additive, float weight, Span<BoneTransform> outPoses)
    {
        int count = int.Min(int.Min(basePose.Length, additive.Length), outPoses.Length);
        for (int i = 0; i < count; i++)
        {
            outPoses[i].Position = basePose[i].Position + (additive[i].Position * weight);
            outPoses[i].Rotation =
                Core.Math.Slerp(Quaternion.Identity, additive[i].Rotation, weight)
                * basePose[i].Rotation;
            outPoses[i].Scale =
                basePose[i].Scale * Core.Math.Lerp(Float3.One, additive[i].Scale, weight);
        }
    }
}
