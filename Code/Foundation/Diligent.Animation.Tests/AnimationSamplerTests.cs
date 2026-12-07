using Diligent.Core;
using Xunit;

namespace Diligent.Animation.Tests;

/// Sampling tracks and clips, and blending the poses that come out.
public class AnimationSamplerTests
{
    [Fact]
    public void AVectorTrackInterpolatesAndClamps()
    {
        AnimationTrack<Float3> track = new AnimationTrack<Float3>();
        track.AddKeyframe(0.0f, new Float3(0, 0, 0));
        track.AddKeyframe(1.0f, new Float3(10, 0, 0));

        Near(new Float3(0, 0, 0), AnimationSampler.SampleVec3(track, 0.0f));
        Near(new Float3(5, 0, 0), AnimationSampler.SampleVec3(track, 0.5f));
        Near(new Float3(10, 0, 0), AnimationSampler.SampleVec3(track, 1.0f));

        // Clamped.
        Near(new Float3(10, 0, 0), AnimationSampler.SampleVec3(track, 2.0f));

        // No track at all answers the default, which is what leaves a bone where it was.
        Near(new Float3(9, 9, 9),
            AnimationSampler.SampleVec3(null, 0.5f, new Float3(9, 9, 9)));
    }

    /// Step HOLDS the previous value until the next key, which is what a discrete switch between
    /// poses needs.
    [Fact]
    public void StepHoldsThePreviousValue()
    {
        AnimationTrack<Float3> track = new AnimationTrack<Float3>
        {
            Interpolation = InterpolationMode.Step,
        };

        track.AddKeyframe(0.0f, new Float3(0, 0, 0));
        track.AddKeyframe(1.0f, new Float3(10, 0, 0));

        Near(new Float3(0, 0, 0), AnimationSampler.SampleVec3(track, 0.5f));
    }

    /// A bone the clip says nothing about keeps its BIND pose rather than collapsing to nothing.
    [Fact]
    public void SamplingAClipLeavesUnanimatedBonesAtTheirBindPose()
    {
        Skeleton skeleton = new Skeleton(2);
        skeleton.Bones[0].LocalBindPose.Position = new Float3(0, 0, 0);
        skeleton.Bones[1].LocalBindPose.Position = new Float3(7, 7, 7);

        AnimationClip clip = new AnimationClip("move", 1.0f);
        AnimationTrack<Float3> track = clip.GetOrCreatePositionTrack(0);
        track.AddKeyframe(0.0f, new Float3(0, 0, 0));
        track.AddKeyframe(1.0f, new Float3(0, 10, 0));

        BoneTransform[] poses = new BoneTransform[2];
        AnimationSampler.SampleClip(clip, skeleton, 0.5f, poses);

        // Animated, and left at the bind pose.
        Near(new Float3(0, 5, 0), poses[0].Position);
        Near(new Float3(7, 7, 7), poses[1].Position);
    }

    /// A looping clip wraps with a POSITIVE modulo, so a time before the start reads from the end
    /// rather than sampling a negative one.
    [Fact]
    public void ALoopingClipWrapsInBothDirections()
    {
        Skeleton skeleton = new Skeleton(1);
        AnimationClip clip = new AnimationClip("spin", 2.0f, true);
        AnimationTrack<Float3> track = clip.GetOrCreatePositionTrack(0);
        track.AddKeyframe(0.0f, new Float3(0, 0, 0));
        track.AddKeyframe(2.0f, new Float3(20, 0, 0));

        BoneTransform[] poses = new BoneTransform[1];

        // Half a second in.
        AnimationSampler.SampleClip(clip, skeleton, 2.5f, poses);
        Near(new Float3(5, 0, 0), poses[0].Position);

        // Half a second from the end.
        AnimationSampler.SampleClip(clip, skeleton, -0.5f, poses);
        Near(new Float3(15, 0, 0), poses[0].Position);
    }

    [Fact]
    public void PosesBlendAndAdd()
    {
        BoneTransform[] a = new BoneTransform[1];
        a[0].Position = new Float3(0, 0, 0);
        a[0].Scale = new Float3(1, 1, 1);
        BoneTransform[] b = new BoneTransform[1];
        b[0].Position = new Float3(10, 0, 0);
        b[0].Scale = new Float3(3, 3, 3);
        BoneTransform[] result = new BoneTransform[1];

        AnimationSampler.BlendPoses(a, b, 0.5f, result);
        Near(new Float3(5, 0, 0), result[0].Position);
        Near(new Float3(2, 2, 2), result[0].Scale);

        BoneTransform[] basePose = new BoneTransform[1];
        basePose[0].Position = new Float3(1, 0, 0);
        basePose[0].Scale = new Float3(1, 1, 1);
        BoneTransform[] additive = new BoneTransform[1];
        additive[0].Position = new Float3(0, 5, 0);
        additive[0].Scale = new Float3(1, 1, 1);

        // The base plus the additive.
        AnimationSampler.AdditivePoses(basePose, additive, 1.0f, result);
        Near(new Float3(1, 5, 0), result[0].Position);

        // Half the weight is half the addition, which is what fading an overlay in means.
        AnimationSampler.AdditivePoses(basePose, additive, 0.5f, result);
        Near(new Float3(1, 2.5f, 0), result[0].Position);
    }

    /// A rotation's cubic ignored its tangents, easing in and out of every key whatever they said.
    /// Two keys of equal value with an out-tangent of one unit a second: the curve leaves the
    /// first key at that slope.
    [Fact]
    public void ACubicTrackFollowsItsTangentsARotationsIncluded()
    {
        AnimationTrack<Float3> move = new AnimationTrack<Float3>
        {
            Interpolation = InterpolationMode.CubicSpline,
        };

        move.AddKeyframe(0.0f, new Float3(0, 0, 0), new Float3(0, 0, 0), new Float3(1, 0, 0));
        move.AddKeyframe(1.0f, new Float3(0, 0, 0), new Float3(0, 0, 0), new Float3(0, 0, 0));
        float x = AnimationSampler.SampleVec3(move, 0.01f).X;
        Assert.True(System.Math.Abs(x - 0.01f) <= 0.0005f, $"x at 0.01 s: {x}");

        AnimationTrack<Quaternion> turn = new AnimationTrack<Quaternion>
        {
            Interpolation = InterpolationMode.CubicSpline,
        };

        turn.AddKeyframe(0.0f, Quaternion.Identity, new Quaternion(0, 0, 0, 0),
            new Quaternion(0, 1, 0, 0));
        turn.AddKeyframe(1.0f, Quaternion.Identity, new Quaternion(0, 0, 0, 0),
            new Quaternion(0, 0, 0, 0));
        Quaternion early = AnimationSampler.SampleQuat(turn, 0.1f);
        Assert.True(early.Y > 0.05f,
            $"turning about y, as the tangent says: {early.Y}");
        Assert.True(
            System.Math.Abs((early.Y * early.Y) + (early.W * early.W) - 1.0f) <= 0.001f,
            "normalized");
    }

    private static void Near(Float3 expected, Float3 actual, float epsilon = 0.001f) =>
        Assert.True(
            (System.Math.Abs(expected.X - actual.X) <= epsilon)
            && (System.Math.Abs(expected.Y - actual.Y) <= epsilon)
            && (System.Math.Abs(expected.Z - actual.Z) <= epsilon),
            $"expected {expected}, got {actual}");
}
