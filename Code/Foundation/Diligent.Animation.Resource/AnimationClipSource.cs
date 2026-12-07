using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.Serialization;

namespace Diligent.Animation.Resource;

/// The cooked WIRE for a clip: per track metadata indexing ONE dense keyframe pool.
///
/// Every value is a Float4, whatever the track drives: a position or a scale uses three of it and
/// a rotation all four. One pool rather than two keeps the indexing single, and the wasted float
/// is cheaper than a second set of parallel arrays to keep in step.
///
/// A track whose bone is minus one is a MODEL track: the armature node's own channels, kept by the
/// importer for root motion; the pose never plays it. Appended last: the root motion settings
/// authored on the clip and the curve the cook baked, each its own key, so a text clip from before
/// them reads with root motion off. Cooked clips are positional and re-cook: the clip builder's
/// version moved.
[Serialized]
public sealed partial class AnimationClipSource
{
    public string Name = string.Empty;
    public float Duration;
    public bool IsLooping;

    // Per track.
    public List<int> TrackBone = [];
    public List<byte> TrackKindValue = [];
    public List<byte> TrackInterp = [];
    public List<uint> TrackStart = [];
    public List<uint> TrackCount = [];

    // The shared keyframe pool.
    public List<float> KeyTime = [];
    public List<Float4> KeyValue = [];

    // The events.
    public List<float> EventTime = [];
    public List<string> EventName = [];

    // Root motion: the root (a bone name; empty is the armature's own channels when the clip has
    // them, else the skeleton's first root) and which parts of its travel, every part OFF.
    [Appended]
    public string RootBone = string.Empty;

    /// The ground plane translation.
    [Appended]
    public bool RootHorizontal;

    /// Height: a climb; off for a walk, which keeps its bob.
    [Appended]
    public bool RootVertical;

    /// The turn about up, never pitch or roll.
    [Appended]
    public bool RootYaw;

    /// Baked at cook; empty unless root motion is on.
    [Appended]
    public List<float> RootTimes = [];

    [Appended]
    public List<Float3> RootPositions = [];

    [Appended]
    public List<float> RootYaws = [];

    /// A cubic spline's tangents (per second), parallel to KeyValue; empty when the clip has no
    /// cubic track.
    [Appended]
    public List<Float4> KeyInTangent = [];

    [Appended]
    public List<Float4> KeyOutTangent = [];

    public bool RootMotionAny => RootHorizontal || RootVertical || RootYaw;

    /// Whether the clip carries tangents for every key (it does when a track is cubic).
    public bool HasTangents => (KeyValue.Count != 0) && (KeyInTangent.Count == KeyValue.Count)
        && (KeyOutTangent.Count == KeyValue.Count);

    public static void FromClip(AnimationClip clip, AnimationClipSource outSource)
    {
        ArgumentNullException.ThrowIfNull(clip);
        ArgumentNullException.ThrowIfNull(outSource);

        outSource.Name = clip.Name;
        outSource.Duration = clip.Duration;
        outSource.IsLooping = clip.IsLooping;

        outSource.TrackBone.Clear();
        outSource.TrackKindValue.Clear();
        outSource.TrackInterp.Clear();
        outSource.TrackStart.Clear();
        outSource.TrackCount.Clear();
        outSource.KeyTime.Clear();
        outSource.KeyValue.Clear();
        outSource.KeyInTangent.Clear();
        outSource.KeyOutTangent.Clear();

        bool cubic = false;
        foreach (AnimationTrack<Float3> track in clip.PositionTracks)
        {
            cubic |= track.Interpolation == InterpolationMode.CubicSpline;
        }

        foreach (AnimationTrack<Quaternion> track in clip.RotationTracks)
        {
            cubic |= track.Interpolation == InterpolationMode.CubicSpline;
        }

        foreach (AnimationTrack<Float3> track in clip.ScaleTracks)
        {
            cubic |= track.Interpolation == InterpolationMode.CubicSpline;
        }

        foreach (AnimationTrack<Float3> track in clip.PositionTracks)
        {
            AppendVec3Track(outSource, track, TrackKind.Position);
        }

        foreach (AnimationTrack<Quaternion> track in clip.RotationTracks)
        {
            AppendQuatTrack(outSource, track);
        }

        foreach (AnimationTrack<Float3> track in clip.ScaleTracks)
        {
            AppendVec3Track(outSource, track, TrackKind.Scale);
        }

        if (!cubic)
        {
            // No cubic track: the tangents carry nothing.
            outSource.KeyInTangent.Clear();
            outSource.KeyOutTangent.Clear();
        }

        outSource.EventTime.Clear();
        outSource.EventName.Clear();
        foreach (AnimationEvent clipEvent in clip.Events)
        {
            outSource.EventTime.Add(clipEvent.Time);
            outSource.EventName.Add(clipEvent.Name);
        }

        RootMotionCurve curve = clip.RootMotion;
        outSource.RootHorizontal = curve.Horizontal;
        outSource.RootVertical = curve.Vertical;
        outSource.RootYaw = curve.Yaw;
        Replace(outSource.RootTimes, curve.Times);
        Replace(outSource.RootPositions, curve.Positions);
        Replace(outSource.RootYaws, curve.Yaws);
    }

    /// Key key's in or out tangent, zero for a clip without them.
    public Float4 TangentAt(List<Float4> from, int key)
    {
        ArgumentNullException.ThrowIfNull(from);

        return HasTangents ? from[key] : Float4.Zero;
    }

    /// Every field of other: a cook's working copy, which the builder bakes and strips while the
    /// authored asset stays as it was.
    public void CopyFrom(AnimationClipSource other)
    {
        ArgumentNullException.ThrowIfNull(other);

        Name = other.Name;
        Duration = other.Duration;
        IsLooping = other.IsLooping;
        Replace(TrackBone, other.TrackBone);
        Replace(TrackKindValue, other.TrackKindValue);
        Replace(TrackInterp, other.TrackInterp);
        Replace(TrackStart, other.TrackStart);
        Replace(TrackCount, other.TrackCount);
        Replace(KeyTime, other.KeyTime);
        Replace(KeyValue, other.KeyValue);
        Replace(EventTime, other.EventTime);
        Replace(EventName, other.EventName);
        RootBone = other.RootBone;
        RootHorizontal = other.RootHorizontal;
        RootVertical = other.RootVertical;
        RootYaw = other.RootYaw;
        Replace(RootTimes, other.RootTimes);
        Replace(RootPositions, other.RootPositions);
        Replace(RootYaws, other.RootYaws);
        Replace(KeyInTangent, other.KeyInTangent);
        Replace(KeyOutTangent, other.KeyOutTangent);
    }

    /// Rebuilds a clip IN PLACE, answering false when the record is malformed and leaving the clip
    /// EMPTY.
    ///
    /// FAIL CLOSED rather than salvage what parses. A clip quietly missing keyframes still
    /// animates, wrongly: a limb stops halfway through a swing, and tracing that back to a bad
    /// cook is far harder than reading a resource that refused to bind. Cooked bytes reach the
    /// runtime by paths no cook ever saw, so the check is here rather than there.
    public bool FillClip(AnimationClip clip)
    {
        ArgumentNullException.ThrowIfNull(clip);

        clip.ClearForReload();

        int trackTotal = TrackBone.Count;
        if ((TrackStart.Count < trackTotal) || (TrackCount.Count < trackTotal))
        {
            return false;
        }

        int pool = System.Math.Min(KeyTime.Count, KeyValue.Count);
        for (int i = 0; i < trackTotal; i++)
        {
            int start = (int)TrackStart[i];
            int count = (int)TrackCount[i];

            // Subtracted FROM the pool rather than added to the start, so a huge count cannot wrap
            // the sum back into range.
            if ((start > pool) || (count > pool - start))
            {
                return false;
            }
        }

        clip.Name = Name;
        clip.Duration = Duration;
        clip.IsLooping = IsLooping;

        for (int i = 0; i < trackTotal; i++)
        {
            // A model track: root motion's, baked into the curve, never the pose's.
            if (TrackBone[i] < 0)
            {
                continue;
            }

            byte kindValue = (i < TrackKindValue.Count) ? TrackKindValue[i] : (byte)0;
            TrackKind kind = (TrackKind)kindValue;

            // One is Linear, which is the sane default for a record that lost its modes.
            byte interpValue = (i < TrackInterp.Count) ? TrackInterp[i] : (byte)1;
            InterpolationMode interp = (InterpolationMode)interpValue;

            int from = (int)TrackStart[i];
            int to = from + (int)TrackCount[i];

            if (kind == TrackKind.Rotation)
            {
                AnimationTrack<Quaternion> track = clip.GetOrCreateRotationTrack(TrackBone[i]);
                track.Interpolation = interp;
                for (int j = from; j < to; j++)
                {
                    Float4 value = KeyValue[j];
                    Float4 tin = TangentAt(KeyInTangent, j);
                    Float4 tout = TangentAt(KeyOutTangent, j);
                    track.AddKeyframe(KeyTime[j],
                        new Quaternion(value.X, value.Y, value.Z, value.W),
                        new Quaternion(tin.X, tin.Y, tin.Z, tin.W),
                        new Quaternion(tout.X, tout.Y, tout.Z, tout.W));
                }
            }
            else
            {
                AnimationTrack<Float3> track = (kind == TrackKind.Scale)
                    ? clip.GetOrCreateScaleTrack(TrackBone[i])
                    : clip.GetOrCreatePositionTrack(TrackBone[i]);
                track.Interpolation = interp;
                for (int j = from; j < to; j++)
                {
                    Float4 value = KeyValue[j];
                    Float4 tin = TangentAt(KeyInTangent, j);
                    Float4 tout = TangentAt(KeyOutTangent, j);
                    track.AddKeyframe(KeyTime[j], new Float3(value.X, value.Y, value.Z),
                        new Float3(tin.X, tin.Y, tin.Z), new Float3(tout.X, tout.Y, tout.Z));
                }
            }
        }

        for (int i = 0; i < EventTime.Count; i++)
        {
            clip.AddEvent(EventTime[i], (i < EventName.Count) ? EventName[i] : string.Empty);
        }

        int roots = System.Math.Min(RootTimes.Count, System.Math.Min(RootPositions.Count, RootYaws.Count));
        for (int i = 0; i < roots; i++)
        {
            clip.RootMotion.Times.Add(RootTimes[i]);
            clip.RootMotion.Positions.Add(RootPositions[i]);
            clip.RootMotion.Yaws.Add(RootYaws[i]);
        }

        clip.RootMotion.Horizontal = (roots > 0) && RootHorizontal;
        clip.RootMotion.Vertical = (roots > 0) && RootVertical;
        clip.RootMotion.Yaw = (roots > 0) && RootYaw;

        return true;
    }

    /// The Beef's `List.Set`, which has no C# counterpart: clear, then take the other's items.
    private static void Replace<T>(List<T> into, List<T> from)
    {
        into.Clear();
        into.AddRange(from);
    }

    private static void AppendVec3Track(AnimationClipSource outSource,
        AnimationTrack<Float3> track, TrackKind kind)
    {
        outSource.TrackBone.Add(track.BoneIndex);
        outSource.TrackKindValue.Add((byte)kind);
        outSource.TrackInterp.Add((byte)track.Interpolation);
        outSource.TrackStart.Add((uint)outSource.KeyTime.Count);
        outSource.TrackCount.Add((uint)track.Keyframes.Count);

        foreach (Keyframe<Float3> key in track.Keyframes)
        {
            outSource.KeyTime.Add(key.Time);
            outSource.KeyValue.Add(new Float4(key.Value.X, key.Value.Y, key.Value.Z, 0.0f));
            outSource.KeyInTangent.Add(
                new Float4(key.InTangent.X, key.InTangent.Y, key.InTangent.Z, 0.0f));
            outSource.KeyOutTangent.Add(
                new Float4(key.OutTangent.X, key.OutTangent.Y, key.OutTangent.Z, 0.0f));
        }
    }

    private static void AppendQuatTrack(AnimationClipSource outSource,
        AnimationTrack<Quaternion> track)
    {
        outSource.TrackBone.Add(track.BoneIndex);
        outSource.TrackKindValue.Add((byte)TrackKind.Rotation);
        outSource.TrackInterp.Add((byte)track.Interpolation);
        outSource.TrackStart.Add((uint)outSource.KeyTime.Count);
        outSource.TrackCount.Add((uint)track.Keyframes.Count);

        foreach (Keyframe<Quaternion> key in track.Keyframes)
        {
            outSource.KeyTime.Add(key.Time);
            outSource.KeyValue.Add(
                new Float4(key.Value.X, key.Value.Y, key.Value.Z, key.Value.W));
            outSource.KeyInTangent.Add(new Float4(key.InTangent.X, key.InTangent.Y,
                key.InTangent.Z, key.InTangent.W));
            outSource.KeyOutTangent.Add(new Float4(key.OutTangent.X, key.OutTangent.Y,
                key.OutTangent.Z, key.OutTangent.W));
        }
    }
}
