using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;

namespace Diligent.Animation.Resource;

/// The root motion cook: bakes a clip's root travel into its curve and, for a root BONE, strips
/// what was extracted from its own tracks so the pose plays in place.
public static class RootMotionBake
{
    /// The rate the curve is baked at beside the root's own keys: a cubic or step track keeps its
    /// shape between sparse keys, the runtime reading the curve linearly.
    public const float BakeRate = 30.0f;

    /// The turn of q about +Y: where its forward (+Z) points, seen from above.
    public static float YawOf(Quaternion q)
    {
        Float3 forward = Core.Math.RotateVector(q, new Float3(0, 0, 1));
        return MathF.Atan2(forward.X, forward.Z);
    }

    /// The clip's track of kind for bone (minus one: a model track), or minus one.
    public static int FindTrack(AnimationClipSource clip, int bone, TrackKind kind)
    {
        ArgumentNullException.ThrowIfNull(clip);

        for (int i = 0; (i < clip.TrackBone.Count) && (i < clip.TrackKindValue.Count); i++)
        {
            if ((clip.TrackBone[i] == bone) && (clip.TrackKindValue[i] == (byte)kind))
            {
                return i;
            }
        }

        return -1;
    }

    /// Bakes and strips. root is a bone index in the clip's tracks, or minus one for the
    /// armature's own channels (model tracks: turned into model space by the inverse of the
    /// armature's rest transform modelRest, and never stripped, as the pose never plays them). The
    /// curve is the root's transform in its parent's space, which is model space for a skeleton
    /// root and for a model track; for a root under a parent it is model space only while its
    /// ancestors neither move nor turn, positions and yaw alike. Up is +Y; pitch and roll are
    /// never extracted, and the yaw is unwrapped, so a turn past half a circle keeps counting.
    /// False, and nothing changed, when the root has no track.
    public static bool Bake(AnimationClipSource clip, int root) =>
        Bake(clip, root, new Transform());

    public static bool Bake(AnimationClipSource clip, int root, Transform modelRest)
    {
        ArgumentNullException.ThrowIfNull(clip);

        clip.RootTimes.Clear();
        clip.RootPositions.Clear();
        clip.RootYaws.Clear();
        if (!clip.RootMotionAny)
        {
            return true;
        }

        int positionTrack = FindTrack(clip, root, TrackKind.Position);
        int rotationTrack = FindTrack(clip, root, TrackKind.Rotation);
        if ((positionTrack < 0) && (rotationTrack < 0))
        {
            return false;
        }

        AnimationTrack<Float3> position = new AnimationTrack<Float3>();
        AnimationTrack<Quaternion> rotation = new AnimationTrack<Quaternion>();
        ReadVec3Track(clip, positionTrack, position);
        ReadQuatTrack(clip, rotationTrack, rotation);

        // The times: the root's keys and a fixed rate across the clip, in order, once each.
        List<float> times = [];
        float duration = System.Math.Max(clip.Duration, 0.0f);
        int steps = (int)MathF.Ceiling(duration * BakeRate);
        for (int i = 0; i <= steps; i++)
        {
            times.Add(System.Math.Min(duration, i / BakeRate));
        }

        foreach (Keyframe<Float3> key in position.Keyframes)
        {
            times.Add(System.Math.Clamp(key.Time, 0.0f, duration));
        }

        foreach (Keyframe<Quaternion> key in rotation.Keyframes)
        {
            times.Add(System.Math.Clamp(key.Time, 0.0f, duration));
        }

        times.Sort();
        Float4x4 fromRest = Core.Math.Inverse(modelRest.ToMatrix());
        float previousYaw = 0.0f;
        for (int i = 0; i < times.Count; i++)
        {
            if ((i > 0) && (times[i] - times[i - 1] < 1.0e-5f))
            {
                continue;
            }

            Float3 p = AnimationSampler.SampleVec3(position, times[i], new Float3(0, 0, 0));
            Quaternion q = AnimationSampler.SampleQuat(rotation, times[i], Quaternion.Identity);
            if (root < 0)
            {
                // The armature moved within its parent; model space is the armature at rest.
                BoneTransform moved = new BoneTransform(p, q, new Float3(1, 1, 1));
                _ = Core.Math.Decompose(moved.ToMatrix() * fromRest, out p, out q, out _);
            }

            float yaw = YawOf(q);
            if (clip.RootTimes.Count != 0)
            {
                while (yaw - previousYaw > Core.Math.Pi)
                {
                    yaw -= Core.Math.TwoPi;
                }

                while (yaw - previousYaw < -Core.Math.Pi)
                {
                    yaw += Core.Math.TwoPi;
                }
            }

            previousYaw = yaw;
            clip.RootTimes.Add(times[i]);
            clip.RootPositions.Add(p);
            clip.RootYaws.Add(yaw);
        }

        if (root >= 0)
        {
            Strip(clip, positionTrack, rotationTrack);
        }

        return true;
    }

    /// Strips from the root bone's own keys what was extracted, relative to frame 0.
    ///
    /// The Beef took `ref` into its key lists straight, its List indexer giving a reference. A C#
    /// indexer gives a copy, so the three pools are taken as SPANS once and written through those.
    private static void Strip(AnimationClipSource clip, int positionTrack, int rotationTrack)
    {
        Float3 first = clip.RootPositions[0];
        float firstYaw = clip.RootYaws[0];
        Span<Float4> values = CollectionsMarshal.AsSpan(clip.KeyValue);

        if ((positionTrack >= 0) && (clip.RootHorizontal || clip.RootVertical))
        {
            int start = (int)clip.TrackStart[positionTrack];
            bool tangents = clip.HasTangents;
            Span<Float4> inTangents = CollectionsMarshal.AsSpan(clip.KeyInTangent);
            Span<Float4> outTangents = CollectionsMarshal.AsSpan(clip.KeyOutTangent);
            for (int k = 0; k < (int)clip.TrackCount[positionTrack]; k++)
            {
                ref Float4 v = ref values[start + k];
                if (clip.RootHorizontal)
                {
                    v.X = first.X;
                    v.Z = first.Z;
                }

                if (clip.RootVertical)
                {
                    v.Y = first.Y;
                }

                if (!tangents)
                {
                    continue;
                }

                // A stripped axis is held still: its cubic tangents go with its motion.
                ref Float4 tin = ref inTangents[start + k];
                ref Float4 tout = ref outTangents[start + k];
                if (clip.RootHorizontal)
                {
                    tin.X = 0.0f;
                    tin.Z = 0.0f;
                    tout.X = 0.0f;
                    tout.Z = 0.0f;
                }

                if (clip.RootVertical)
                {
                    tin.Y = 0.0f;
                    tout.Y = 0.0f;
                }
            }
        }

        if ((rotationTrack >= 0) && clip.RootYaw)
        {
            int start = (int)clip.TrackStart[rotationTrack];

            // Each key turned back by its own yaw: the tangents no longer fit the keys, so the
            // track plays linearly between them (the baked curve keeps the motion's shape).
            if ((rotationTrack < clip.TrackInterp.Count)
                && (clip.TrackInterp[rotationTrack] == (byte)InterpolationMode.CubicSpline))
            {
                clip.TrackInterp[rotationTrack] = (byte)InterpolationMode.Linear;
            }

            for (int k = 0; k < (int)clip.TrackCount[rotationTrack]; k++)
            {
                ref Float4 v = ref values[start + k];
                Quaternion q = new Quaternion(v.X, v.Y, v.Z, v.W);
                Quaternion back = Quaternion.FromAxisAngle(new Float3(0, 1, 0),
                    -(YawOf(q) - firstYaw));
                Quaternion kept = Core.Math.Normalized(back * q);
                v = new Float4(kept.X, kept.Y, kept.Z, kept.W);
            }
        }
    }

    /// One track of the record as a runtime track, sampled exactly as the pose samples it.
    private static void ReadVec3Track(AnimationClipSource clip, int track,
        AnimationTrack<Float3> outTrack)
    {
        if (track < 0)
        {
            return;
        }

        outTrack.Interpolation = InterpolationOf(clip, track);
        int start = (int)clip.TrackStart[track];
        for (int k = 0; (k < (int)clip.TrackCount[track])
            && (start + k < clip.KeyTime.Count); k++)
        {
            Float4 v = clip.KeyValue[start + k];
            Float4 tin = clip.TangentAt(clip.KeyInTangent, start + k);
            Float4 tout = clip.TangentAt(clip.KeyOutTangent, start + k);
            outTrack.AddKeyframe(clip.KeyTime[start + k], new Float3(v.X, v.Y, v.Z),
                new Float3(tin.X, tin.Y, tin.Z), new Float3(tout.X, tout.Y, tout.Z));
        }
    }

    private static void ReadQuatTrack(AnimationClipSource clip, int track,
        AnimationTrack<Quaternion> outTrack)
    {
        if (track < 0)
        {
            return;
        }

        outTrack.Interpolation = InterpolationOf(clip, track);
        int start = (int)clip.TrackStart[track];
        for (int k = 0; (k < (int)clip.TrackCount[track])
            && (start + k < clip.KeyTime.Count); k++)
        {
            Float4 v = clip.KeyValue[start + k];
            Float4 tin = clip.TangentAt(clip.KeyInTangent, start + k);
            Float4 tout = clip.TangentAt(clip.KeyOutTangent, start + k);
            outTrack.AddKeyframe(clip.KeyTime[start + k],
                new Quaternion(v.X, v.Y, v.Z, v.W),
                new Quaternion(tin.X, tin.Y, tin.Z, tin.W),
                new Quaternion(tout.X, tout.Y, tout.Z, tout.W));
        }
    }

    /// One is Linear, the sane default for a record that lost its modes.
    private static InterpolationMode InterpolationOf(AnimationClipSource clip, int track) =>
        (InterpolationMode)((track < clip.TrackInterp.Count) ? clip.TrackInterp[track] : (byte)1);
}
