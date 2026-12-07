using System;
using System.Runtime.InteropServices;
using Diligent.Core;
using Xunit;

namespace Diligent.Animation.Tests;

/// Feet that stand on the ground under them, on grounds given rather than probed: flat ground
/// leaves the pose, a step up raises a foot, a step down lowers the pelvis (clamped), a lifted
/// foot is the animation's, a foot turns to its slope up to MaxTilt, and the corrections ease at
/// their rates while a zero step holds them.
public class FootIkTests
{
    // A biped's hips and legs, its origin at its feet: Hips(0) at 1; per side a Thigh at the hip,
    // a Shin 0.45 below (the knee bound a little forward) and a Foot 0.45 below that, the ankle
    // 0.1 above the ground.
    private const int Hips = 0;
    private const int ThighL = 1;
    private const int ShinL = 2;
    private const int FootL = 3;
    private const int ThighR = 4;
    private const int ShinR = 5;
    private const int FootR = 6;
    private const int BipedBones = 7;

    [Fact]
    public void FlatGroundAtTheAnimationsOwnLeavesThePoseAndAStepUpRaisesThatFoot()
    {
        FootRun run = new FootRun();
        ModelPoseCache bound = new ModelPoseCache();
        bound.Build(run.Skeleton, run.Pose);
        FootIkResult flat = run.Solve(Ground(0.15f, 0.0f), Ground(-0.15f, 0.0f));
        Assert.True(flat.Valid);
        Assert.Equal(0.0f, flat.PelvisOffset);
        for (int i = 0; i < BipedBones; i++)
        {
            Assert.True(Core.Math.Length(At(run.Cache, i) - At(bound, i)) < 1.0e-5f);
        }

        FootRun step = new FootRun();
        FootIkResult up = step.Solve(Ground(0.15f, 0.2f), Ground(-0.15f, 0.0f));

        // Nothing lower than the animation's ground, and the ankle 0.1 above.
        Assert.Equal(0.0f, up.PelvisOffset);
        Near(0.3f, At(step.Cache, FootL).Y);
        Near(0.1f, At(step.Cache, FootR).Y);
        Assert.True(up.FootError[0] < 1.0e-3f);
    }

    [Fact]
    public void AStepDownLowersThePelvisByTheDeepestCorrectionClamped()
    {
        FootRun run = new FootRun();
        FootIkResult down = run.Solve(Ground(0.15f, -0.2f), Ground(-0.15f, 0.0f));
        Near(-0.2f, down.PelvisOffset);
        Near(0.8f, At(run.Cache, Hips).Y);

        // On the lower ground, and the other knee bends.
        Near(-0.1f, At(run.Cache, FootL).Y);
        Near(0.1f, At(run.Cache, FootR).Y);
        Assert.True(down.FootError[0] < 1.0e-3f);
        Assert.True(down.FootError[1] < 1.0e-3f);

        FootRun deep = new FootRun();
        deep.Settings.PelvisDropMax = 0.3f;
        FootIkResult clamped = deep.Solve(Ground(0.15f, -0.6f), Ground(-0.15f, 0.0f));
        Near(-0.3f, clamped.PelvisOffset);
        Near(0.7f, At(deep.Cache, Hips).Y);

        // The leg reaches as far as it can.
        Assert.True(clamped.FootError[0] > 0.0f);
        foreach (BoneTransform t in deep.Pose)
        {
            Assert.False(float.IsNaN(t.Rotation.X));
            Assert.False(float.IsNaN(t.Position.Y));
        }
    }

    [Fact]
    public void ALiftedFootIsTheAnimationsAndNoGroundLeavesAFootAlone()
    {
        FootRun run = new FootRun();
        run.Reset();

        // The animation swings the left leg forward and up: its foot is well above LiftHeight.
        run.Pose[ThighL].Rotation = Quaternion.FromAxisAngle(new Float3(1, 0, 0), -0.9f);
        run.Cache.Build(run.Skeleton, run.Pose);

        BoneTransform[] swung = new BoneTransform[BipedBones];
        for (int i = 0; i < BipedBones; i++)
        {
            swung[i] = run.Pose[i];
        }

        Assert.True(At(run.Cache, FootL).Y > (2.0f * run.Settings.LiftHeight));
        FootGround[] grounds = [Ground(0.15f, 0.2f), Ground(-0.15f, 0.1f)];
        FootIkResult r = InverseKinematics.SolveFootIk(run.Skeleton, run.Pose, run.Cache, Hips,
            Legs, grounds, run.Settings, ref run.State, 0.0f);
        Assert.True(r.Valid);
        foreach (int bone in new[] { ThighL, ShinL, FootL })
        {
            BoneTransform now = run.Pose[bone];
            Assert.True(
                MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(ref now, 1))
                    .SequenceEqual(MemoryMarshal.AsBytes(
                        new ReadOnlySpan<BoneTransform>(swung, bone, 1))));
        }

        // The planted one still stands.
        Near(0.2f, At(run.Cache, FootR).Y);

        FootRun bare = new FootRun();
        FootIkResult none = bare.Solve(default, default);
        Assert.True(none.Valid);
        Near(0.1f, At(bare.Cache, FootL).Y);
    }

    [Fact]
    public void AFootTurnsToItsSlopeUpToMaxTilt()
    {
        float slope = 20.0f * Core.Math.DegToRad;
        FootRun run = new FootRun();
        _ = run.Solve(
            Ground(0.15f, 0.0f,
                new Float3(0, Core.Math.Cos(slope), Core.Math.Sin(slope))),
            Ground(-0.15f, 0.0f));
        Float3 footUp = Core.Math.Normalized(Core.Math.RotateVector(
            InverseKinematics.RotationOf(run.Cache.At(FootL)), new Float3(0, 1, 0)));
        Assert.True(Core.Math.Dot(footUp,
            new Float3(0, Core.Math.Cos(slope), Core.Math.Sin(slope))) > (1.0f - 1.0e-5f));

        float steep = 50.0f * Core.Math.DegToRad;
        FootRun limited = new FootRun();
        _ = limited.Solve(
            Ground(0.15f, 0.0f,
                new Float3(0, Core.Math.Cos(steep), Core.Math.Sin(steep))),
            Ground(-0.15f, 0.0f));
        Float3 tilted = Core.Math.Normalized(Core.Math.RotateVector(
            InverseKinematics.RotationOf(limited.Cache.At(FootL)), new Float3(0, 1, 0)));
        Near(30.0f * Core.Math.DegToRad,
            Core.Math.Acos(Core.Math.Clamp(
                Core.Math.Dot(tilted, new Float3(0, 1, 0)), -1.0f, 1.0f)),
            1e-3f);
    }

    [Fact]
    public void CorrectionsEaseAtTheirRatesAndAZeroStepHoldsThem()
    {
        FootRun run = new FootRun();

        // Primed on flat ground.
        _ = run.Solve(Ground(0.15f, 0.0f), Ground(-0.15f, 0.0f));
        const float Dt = 1.0f / 60.0f;
        _ = run.Solve(Ground(0.15f, 0.2f), Ground(-0.15f, 0.0f), Dt);
        float risen = 0.2f * (1.0f - Core.Math.Exp(-run.Settings.RaiseRate * Dt));
        Near(risen, run.State.Offset[0]);
        Near(0.1f + risen, At(run.Cache, FootL).Y);

        // Paused: held.
        _ = run.Solve(Ground(0.15f, 0.2f), Ground(-0.15f, 0.0f), 0.0f);
        Near(risen, run.State.Offset[0]);

        // Lowering is slower.
        _ = run.Solve(Ground(0.15f, 0.0f), Ground(-0.15f, 0.0f), Dt);
        Near(risen * Core.Math.Exp(-run.Settings.LowerRate * Dt), run.State.Offset[0]);
    }

    private static FootIkLeg[] Legs =>
    [
        new FootIkLeg(new TwoBoneIkChain(ThighL, ShinL, FootL), default),
        new FootIkLeg(new TwoBoneIkChain(ThighR, ShinR, FootR), default),
    ];

    private static FootGround Ground(float x, float height) =>
        Ground(x, height, new Float3(0, 1, 0));

    private static FootGround Ground(float x, float height, Float3 normal) =>
        new FootGround(new Float3(x, height, 0), Core.Math.Normalized(normal));

    private static Float3 At(ModelPoseCache cache, int bone) =>
        InverseKinematics.Position(cache.At(bone));

    private static void Near(float expected, float actual, float relative = 1e-4f)
    {
        float tolerance = float.Max(
            relative * float.Max(System.Math.Abs(expected), System.Math.Abs(actual)), 1e-6f);
        Assert.True(System.Math.Abs(expected - actual) <= tolerance,
            $"expected {expected}, got {actual}");
    }

    private sealed class FootRun
    {
        public FootRun()
        {
            Skeleton = new Skeleton(BipedBones);
            int[] parents = [-1, Hips, ThighL, ShinL, Hips, ThighR, ShinR];
            Float3[] offsets =
            [
                new Float3(0, 1, 0), new Float3(0.15f, 0, 0), new Float3(0, -0.45f, 0.02f),
                new Float3(0, -0.45f, -0.02f), new Float3(-0.15f, 0, 0),
                new Float3(0, -0.45f, 0.02f), new Float3(0, -0.45f, -0.02f),
            ];

            for (int i = 0; i < BipedBones; i++)
            {
                Bone bone = Skeleton.Bones[i];
                bone.Index = i;
                bone.ParentIndex = parents[i];
                bone.LocalBindPose.Position = offsets[i];
            }

            Skeleton.BuildNameMap();
            Skeleton.FindRootBones();
            Skeleton.BuildChildIndices();
            Skeleton.ComputeInverseBindPoses();

            Pose = new BoneTransform[BipedBones];
            Reset();
        }

        public Skeleton Skeleton { get; }

        public BoneTransform[] Pose { get; }

        public ModelPoseCache Cache { get; } = new ModelPoseCache();

        public FootIkState State;

        public FootIkSettings Settings = new FootIkSettings();

        public void Reset()
        {
            for (int i = 0; i < Skeleton.BoneCount; i++)
            {
                Pose[i] = Skeleton.GetBone(i)!.LocalBindPose;
            }

            Cache.Build(Skeleton, Pose);
        }

        public FootIkResult Solve(FootGround left, FootGround right, float seconds = 0.0f)
        {
            Reset();
            FootGround[] grounds = [left, right];
            return InverseKinematics.SolveFootIk(Skeleton, Pose, Cache, Hips, Legs, grounds,
                Settings, ref State, seconds);
        }
    }
}
