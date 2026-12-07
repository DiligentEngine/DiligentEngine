using System;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Xml;
using Diligent.Xml.Serialization;
using Xunit;

namespace Diligent.Animation.Resource.Tests;

/// The root motion cook: a root's travel bakes into the clip's curve (at its keys and a fixed rate)
/// and leaves the pose in place, keeping what was not extracted; yaw is unwrapped; the armature's
/// own channels (model tracks, bone minus one) bake through the armature's rest and never reach the
/// pose; a text clip from before root motion reads with it off.
public class RootMotionTests
{
    [Fact]
    public void ARootThatWalksTwoMetresBakesATwoMetreCurveAndThePosePlaysInPlace()
    {
        AnimationClipSource clip = new AnimationClipSource();
        Walk(clip);
        clip.RootHorizontal = true;
        Assert.True(RootMotionBake.Bake(clip, 0));
        Assert.NotEmpty(clip.RootTimes);
        Assert.Equal(clip.RootTimes.Count, clip.RootPositions.Count);
        Assert.Equal(0.0f, clip.RootTimes[0]);
        Assert.True(Near(clip.RootTimes[^1], 1.0f));
        Assert.True(Near(clip.RootPositions[^1].Z - clip.RootPositions[0].Z, 2.0f));
        Assert.True(clip.RootTimes.Count >= 31, "the 30 Hz bake, not only the five keys");

        float[] times = [0.0f, 0.3f, 0.5f, 0.9f];
        foreach (float t in times)
        {
            Assert.True(Near(Pose(clip, 0, t).Position.Z, 0.0f), "in place");
        }

        // Vertical off: the bob is the pose's still.
        Assert.True(Near(Pose(clip, 0, 0.25f).Position.Y, 1.1f));
        Assert.True(Near(Pose(clip, 0, 0.5f).Position.Y, 1.0f));

        // Another bone is untouched.
        Assert.True(Near(Pose(clip, 1, 1.0f).Rotation.Y, 0.0998f));

        // The runtime clip carries the curve and what it extracted.
        AnimationClip runtime = new AnimationClip();
        Assert.True(clip.FillClip(runtime));
        Assert.True(runtime.RootMotion.Horizontal);
        Assert.False(runtime.RootMotion.Vertical);
        Assert.Equal(clip.RootTimes.Count, runtime.RootMotion.Times.Count);

        // Vertical on: the height is the curve's as well, held at frame 0's in the pose.
        AnimationClipSource climb = new AnimationClipSource();
        Walk(climb);
        climb.RootVertical = true;
        Assert.True(RootMotionBake.Bake(climb, 0));
        Assert.True(Near(Pose(climb, 0, 0.25f).Position.Y, 1.0f));
        Assert.True(Near(Pose(climb, 0, 0.25f).Position.Z, 0.5f),
            "horizontal off: still travels");
    }

    [Fact]
    public void ATurnBakesAsYawPastHalfACircleAndIsStrippedFromThePose()
    {
        AnimationClipSource clip = new AnimationClipSource
        {
            Duration = 2.0f,
        };
        float[] t = [0.0f, 1.0f, 2.0f];
        Quaternion a = Quaternion.FromAxisAngle(new Float3(0, 1, 0), 0.0f);
        Quaternion b = Quaternion.FromAxisAngle(new Float3(0, 1, 0), 2.0f);

        // Past pi.
        Quaternion c = Quaternion.FromAxisAngle(new Float3(0, 1, 0), 4.0f);
        Float4[] keys =
        [
            new Float4(a.X, a.Y, a.Z, a.W),
            new Float4(b.X, b.Y, b.Z, b.W),
            new Float4(c.X, c.Y, c.Z, c.W),
        ];
        AddTrack(clip, 0, TrackKind.Rotation, t, keys);
        clip.RootYaw = true;
        Assert.True(RootMotionBake.Bake(clip, 0));
        Assert.True(Near(clip.RootYaws[^1], 4.0f, 4e-3f), "unwrapped");

        float[] ats = [0.5f, 1.0f, 2.0f];
        foreach (float at in ats)
        {
            Float3 forward = Core.Math.RotateVector(Pose(clip, 0, at).Rotation,
                new Float3(0, 0, 1));
            Assert.True(Near(forward.Z, 1.0f), "faces where frame 0 did");
        }
    }

    [Fact]
    public void AStepRootKeepsItsShapeThroughTheFixedBakeRate()
    {
        AnimationClipSource clip = new AnimationClipSource
        {
            Duration = 1.0f,
        };
        float[] t = [0.0f, 0.5f];
        Float4[] hop = [new Float4(0, 0, 0, 0), new Float4(0, 0, 1, 0)];
        AddTrack(clip, 0, TrackKind.Position, t, hop, InterpolationMode.Step);
        clip.RootHorizontal = true;
        Assert.True(RootMotionBake.Bake(clip, 0));

        // Just before the step the curve still stands at 0; at and after it, at 1.
        for (int i = 0; i < clip.RootTimes.Count; i++)
        {
            Assert.True(Near(clip.RootPositions[i].Z,
                (clip.RootTimes[i] < 0.5f) ? 0.0f : 1.0f));
        }
    }

    /// The armature moves 3 m along its parent's +X; at rest it is turned a quarter about +Y, so in
    /// model space (the armature at rest) that travel is +X turned by the rest's inverse.
    [Fact]
    public void TheArmaturesOwnChannelsBakeThroughItsRestAndNeverReachThePose()
    {
        AnimationClipSource clip = new AnimationClipSource();
        Walk(clip);
        float[] t = [0.0f, 1.0f];
        Float4[] moved = [new Float4(0, 0, 0, 0), new Float4(3, 0, 0, 0)];
        AddTrack(clip, -1, TrackKind.Position, t, moved);
        Quaternion turn = Quaternion.FromAxisAngle(new Float3(0, 1, 0), Core.Math.HalfPi);
        Float4[] still =
        [
            new Float4(turn.X, turn.Y, turn.Z, turn.W),
            new Float4(turn.X, turn.Y, turn.Z, turn.W),
        ];
        AddTrack(clip, -1, TrackKind.Rotation, t, still);
        clip.RootHorizontal = true;
        Transform rest = new Transform(new Float3(0, 0, 0), turn, new Float3(1, 1, 1));
        Assert.True(RootMotionBake.Bake(clip, -1, rest));

        Float3 travel = clip.RootPositions[^1] - clip.RootPositions[0];
        Assert.True(Near(Core.Math.Length(travel), 3.0f));
        Assert.True(Core.Math.Length(travel
            - Core.Math.RotateVector(Core.Math.Inverse(turn), new Float3(3, 0, 0))) < 1.0e-3f);
        Assert.True(Near(clip.RootYaws[^1], 0.0f), "at rest: no turn");

        // The bone tracks were not touched (the hips still walk), and the model tracks reach no
        // bone.
        Assert.True(Near(Pose(clip, 0, 1.0f).Position.Z, 2.0f));
        AnimationClip runtime = new AnimationClip();
        Assert.True(clip.FillClip(runtime));
        foreach (AnimationTrack<Float3> track in runtime.PositionTracks)
        {
            Assert.True(track.BoneIndex >= 0);
        }
    }

    [Fact]
    public void OffLeavesTheClipAsItWasAndARootWithNoTrackSaysSo()
    {
        AnimationClipSource clip = new AnimationClipSource();
        Walk(clip);
        Assert.True(RootMotionBake.Bake(clip, 0));
        Assert.Empty(clip.RootTimes);
        Assert.True(Near(Pose(clip, 0, 1.0f).Position.Z, 2.0f));
        clip.RootHorizontal = true;
        Assert.False(RootMotionBake.Bake(clip, 2), "bone 2 has no track");
        Assert.Empty(clip.RootTimes);
    }

    [Fact]
    public void ATextClipFromBeforeRootMotionReadsWithItOff()
    {
        AnimationClipSource walk = new AnimationClipSource();
        Walk(walk);
        walk.RootHorizontal = true;
        Assert.True(RootMotionBake.Bake(walk, 0));

        XmlSerializer writer = new XmlSerializer();
        ((ISerializable)walk).Serialize(writer);
        string text = writer.GetOutput();

        // The same record as a build before root motion wrote it: no settings, no curve.
        int cut = text.IndexOf("<string name=\"rootBone\"", StringComparison.Ordinal);
        Assert.True(cut > 0, text);

        // The record is one object in the document's root: close both after the cut.
        string old = string.Concat(text.AsSpan(0, cut), "</object></root>");
        XmlDocument document = new XmlDocument();
        Assert.True(document.Parse(old) == XmlResult.Ok, old);
        XmlSerializer reader = new XmlSerializer(document);
        AnimationClipSource loaded = new AnimationClipSource();
        ((ISerializable)loaded).Serialize(reader);
        Assert.True(reader.IsOk);
        Assert.False(loaded.RootMotionAny);
        Assert.Empty(loaded.RootTimes);
        Assert.True(loaded.TrackBone.Count == 2, "the rest still reads");

        // And the current record reads its settings and curve back.
        XmlDocument current = new XmlDocument();
        Assert.Equal(XmlResult.Ok, current.Parse(text));
        XmlSerializer again = new XmlSerializer(current);
        AnimationClipSource round = new AnimationClipSource();
        ((ISerializable)round).Serialize(again);
        Assert.True(again.IsOk);
        Assert.True(round.RootHorizontal);
        Assert.Equal(walk.RootTimes.Count, round.RootTimes.Count);
    }

    private static bool Near(float a, float b, float epsilon = 1e-4f) =>
        System.Math.Abs(a - b) <= epsilon;

    private static void AddTrack(AnimationClipSource clip, int bone, TrackKind kind,
        ReadOnlySpan<float> times, ReadOnlySpan<Float4> values,
        InterpolationMode interp = InterpolationMode.Linear)
    {
        clip.TrackBone.Add(bone);
        clip.TrackKindValue.Add((byte)kind);
        clip.TrackInterp.Add((byte)interp);
        clip.TrackStart.Add((uint)clip.KeyTime.Count);
        clip.TrackCount.Add((uint)times.Length);
        for (int i = 0; i < times.Length; i++)
        {
            clip.KeyTime.Add(times[i]);
            clip.KeyValue.Add(values[i]);
        }
    }

    /// A one second clip: the hips (bone 0) walk 2 m forward with a bob, and a spine (bone 1)
    /// sways. Not looping, so it is sampled at its end rather than wrapped to its start.
    private static void Walk(AnimationClipSource clip)
    {
        clip.Name = "Walk";
        clip.Duration = 1.0f;
        clip.IsLooping = false;
        float[] t = [0.0f, 0.25f, 0.5f, 0.75f, 1.0f];
        Float4[] hips =
        [
            new Float4(0, 1.0f, 0, 0),
            new Float4(0, 1.1f, 0.5f, 0),
            new Float4(0, 1.0f, 1.0f, 0),
            new Float4(0, 1.1f, 1.5f, 0),
            new Float4(0, 1.0f, 2.0f, 0),
        ];
        AddTrack(clip, 0, TrackKind.Position, t, hips);
        float[] s = [0.0f, 1.0f];
        Float4[] sway = [new Float4(0, 0, 0, 1), new Float4(0, 0.0998f, 0, 0.995f)];
        AddTrack(clip, 1, TrackKind.Rotation, s, sway);
    }

    private static BoneTransform Pose(AnimationClipSource clip, int bone, float time)
    {
        AnimationClip runtime = new AnimationClip();
        Assert.True(clip.FillClip(runtime));
        Skeleton skeleton = new Skeleton(3);
        BoneTransform[] poses = new BoneTransform[3];
        AnimationSampler.SampleClip(runtime, skeleton, time, poses);
        return poses[bone];
    }
}
