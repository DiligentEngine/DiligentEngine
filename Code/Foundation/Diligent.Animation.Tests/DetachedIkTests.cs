using Diligent.Core;
using Xunit;

namespace Diligent.Animation.Tests;

/// Detached ends, the asset pack shape: a foot or a hand exported as an IK target bone off the
/// root, the shin or forearm with no child. The end moves itself and the chain bends to meet it
/// with the tip it had in the animated pose; a foot solve does the same for each detached foot.
public class DetachedIkTests
{
    // Root(0); Hips(1) at 1 under it; per side a Thigh under the hips and a Shin 0.45 below with
    // no child; the Foot an IK target bone under the ROOT, 0.1 up, where the shin's tip (0.45
    // below it) meets it.
    private const int Root = 0;
    private const int Hips = 1;
    private const int ThighL = 2;
    private const int ShinL = 3;
    private const int FootL = 4;
    private const int ThighR = 5;
    private const int ShinR = 6;
    private const int FootR = 7;
    private const int BoneCount = 8;

    [Fact]
    public void ADetachedFootMovesItselfAndTheLegBendsToMeetIt()
    {
        Skeleton skeleton = BuildDetached();
        FootIkLeg[] legs =
        [
            new FootIkLeg(new TwoBoneIkChain(ThighL, ShinL, FootL), default),
            new FootIkLeg(new TwoBoneIkChain(ThighR, ShinR, FootR), default),
        ];

        ModelPoseCache cache = new ModelPoseCache();
        float[] steps = [0.2f, -0.2f];
        foreach (float step in steps)
        {
            BoneTransform[] pose = BindPose(skeleton);
            cache.Build(skeleton, pose);

            // Where each shin's tip meets its foot in the animated pose, in the shin's space.
            Float3 tipL = Core.Math.TransformPoint(At(cache, FootL),
                Core.Math.Inverse(cache.At(ShinL)));
            Float3 tipR = Core.Math.TransformPoint(At(cache, FootR),
                Core.Math.Inverse(cache.At(ShinR)));

            FootIkState state = default;
            FootIkSettings settings = new FootIkSettings();
            FootGround[] grounds =
            [
                new FootGround(new Float3(0.15f, step, 0), new Float3(0, 1, 0)),
                new FootGround(new Float3(-0.15f, 0, 0), new Float3(0, 1, 0)),
            ];

            FootIkResult r = InverseKinematics.SolveFootIk(skeleton, pose, cache, Hips, legs,
                grounds, settings, ref state, 0.0f);
            Assert.True(r.Valid);

            // The foot on its ground, and the leg meets it.
            Near(0.1f + step, At(cache, FootL).Y);
            Near(0.1f, At(cache, FootR).Y);
            Assert.True(Core.Math.Length(
                Core.Math.TransformPoint(tipL, cache.At(ShinL)) - At(cache, FootL)) < 1.0e-3f);
            Assert.True(Core.Math.Length(
                Core.Math.TransformPoint(tipR, cache.At(ShinR)) - At(cache, FootR)) < 1.0e-3f);
            Near(float.Min(step, 0.0f), r.PelvisOffset);

            foreach (BoneTransform t in pose)
            {
                Assert.False(float.IsNaN(t.Rotation.X));
                Assert.False(float.IsNaN(t.Position.Y));
            }
        }
    }

    [Fact]
    public void ADetachedEndMovesToTheTargetAndTheChainMeetsIt()
    {
        Skeleton skeleton = BuildDetached();
        BoneTransform[] pose = BindPose(skeleton);
        ModelPoseCache cache = new ModelPoseCache();
        cache.Build(skeleton, pose);
        Float3 tip = Core.Math.TransformPoint(At(cache, FootL),
            Core.Math.Inverse(cache.At(ShinL)));

        TwoBoneIkSettings settings = new TwoBoneIkSettings
        {
            Target = new Float3(0.3f, 0.35f, 0.25f),
            MatchRotation = true,
            TargetRotation = Quaternion.FromAxisAngle(new Float3(1, 0, 0), 0.4f),
        };

        TwoBoneIkChain chain = new TwoBoneIkChain(ThighL, ShinL, FootL);
        IkResult r = InverseKinematics.SolveTwoBone(skeleton, pose, cache, chain, settings);
        Assert.True(r.Valid);
        Assert.True(r.Reached);
        Assert.True(Core.Math.Length(At(cache, FootL) - settings.Target) < 1.0e-4f);

        // The leg meets it.
        Assert.True(Core.Math.Length(
            Core.Math.TransformPoint(tip, cache.At(ShinL)) - settings.Target) < 1.0e-3f);
        Assert.True(System.Math.Abs(Dot(
            InverseKinematics.RotationOf(cache.At(FootL)), settings.TargetRotation))
            > (1.0f - 1.0e-5f));

        // Half weight: the foot goes half way and the leg still meets it.
        BoneTransform[] half = BindPose(skeleton);
        ModelPoseCache halfCache = new ModelPoseCache();
        halfCache.Build(skeleton, half);
        Float3 from = At(halfCache, FootL);
        settings.Weight = 0.5f;
        _ = InverseKinematics.SolveTwoBone(skeleton, half, halfCache, chain, settings);
        Assert.True(Core.Math.Length(
            At(halfCache, FootL) - (from + ((settings.Target - from) * 0.5f))) < 1.0e-4f);
        Assert.True(Core.Math.Length(
            Core.Math.TransformPoint(tip, halfCache.At(ShinL)) - At(halfCache, FootL))
            < 1.0e-3f);

        // An end the start carries but the mid does not, or the mid itself, has no meeting point.
        settings.Weight = 1.0f;
        Assert.False(InverseKinematics.SolveTwoBone(skeleton, pose, cache,
            new TwoBoneIkChain(Hips, ThighL, ThighR), settings).Valid);
        Assert.False(InverseKinematics.SolveTwoBone(skeleton, pose, cache,
            new TwoBoneIkChain(ThighL, ShinL, ShinL), settings).Valid);
        Assert.False(InverseKinematics.SolveTwoBone(skeleton, pose, cache,
            new TwoBoneIkChain(ThighL, ShinL, -1), settings).Valid);
    }

    private static Skeleton BuildDetached()
    {
        Skeleton skeleton = new Skeleton(BoneCount);
        int[] parents = [-1, Root, Hips, ThighL, Root, Hips, ThighR, Root];
        Float3[] offsets =
        [
            new Float3(0, 0, 0), new Float3(0, 1, 0), new Float3(0.15f, 0, 0),
            new Float3(0, -0.45f, 0.02f), new Float3(0.15f, 0.1f, 0),
            new Float3(-0.15f, 0, 0), new Float3(0, -0.45f, 0.02f),
            new Float3(-0.15f, 0.1f, 0),
        ];

        for (int i = 0; i < BoneCount; i++)
        {
            Bone bone = skeleton.Bones[i];
            bone.Index = i;
            bone.ParentIndex = parents[i];
            bone.LocalBindPose.Position = offsets[i];
        }

        skeleton.BuildNameMap();
        skeleton.FindRootBones();
        skeleton.BuildChildIndices();
        skeleton.ComputeInverseBindPoses();
        return skeleton;
    }

    private static BoneTransform[] BindPose(Skeleton skeleton)
    {
        BoneTransform[] pose = new BoneTransform[skeleton.BoneCount];
        for (int i = 0; i < skeleton.BoneCount; i++)
        {
            pose[i] = skeleton.GetBone(i)!.LocalBindPose;
        }

        return pose;
    }

    private static Float3 At(ModelPoseCache cache, int bone) =>
        InverseKinematics.Position(cache.At(bone));

    private static float Dot(Quaternion a, Quaternion b) =>
        (a.X * b.X) + (a.Y * b.Y) + (a.Z * b.Z) + (a.W * b.W);

    private static void Near(float expected, float actual, float relative = 1e-4f)
    {
        float tolerance = float.Max(
            relative * float.Max(System.Math.Abs(expected), System.Math.Abs(actual)), 1e-6f);
        Assert.True(System.Math.Abs(expected - actual) <= tolerance,
            $"expected {expected}, got {actual}");
    }
}
