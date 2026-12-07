using System;
using System.Collections.Generic;
using Diligent.Core;
using Xunit;

namespace Diligent.Animation.Tests;

/// The pose modifier stage: a modifier changes the pose between the sample and the palette, every
/// evaluation, so its change survives the next sample and the sampled pose stays as sampled;
/// modifiers run in their order over one model space build; and a partial rebuild matches a full
/// one.
///
/// The case that pairs this with the graph player lands with the graph layer.
public class PoseModifierTests
{
    [Fact]
    public void AChangeSurvivesTheNextSampleAndTheSampledPoseStaysAsSampled()
    {
        Skeleton skeleton = Tree();
        AnimationClip clip = Climb();
        AnimationPlayer player = new AnimationPlayer(skeleton);
        Lift lift = new Lift(2, 1.0f);
        player.Modifiers.Add(lift);
        player.Play(clip);

        for (int frame = 0; frame < 3; frame++)
        {
            player.Update(0.25f);
            _ = player.GetSkinningMatrices();
            float sampledChildY = player.GetLocalPoses()[1].Position.Y;

            // Sampled: untouched. Modified, every time.
            Near(2.0f, player.GetLocalPoses()[2].Position.Y);
            Near(3.0f, player.GetFinalPoses()[2].Position.Y);
            Near(10.0f + sampledChildY + 3.0f, WorldY(skeleton, player.GetFinalPoses(), 2));
        }

        // A paused player still re-runs its modifiers: a target moves whether or not the clip
        // does.
        player.Pause();
        Lift more = new Lift(2, 2.0f);
        player.Modifiers.Add(more);
        _ = player.GetSkinningMatrices();
        Near(5.0f, player.GetFinalPoses()[2].Position.Y);
        player.Modifiers.Remove(more);
        player.Modifiers.Remove(lift);
    }

    [Fact]
    public void TheyRunLowestOrderFirstOverOneModelSpaceBuildAnEvaluation()
    {
        Skeleton skeleton = Tree();
        AnimationPlayer player = new AnimationPlayer(skeleton);
        List<int> log = [];
        Lift late = new Lift(1, 1.0f, log, 2);
        Lift early = new Lift(1, 1.0f, log, 1);
        Lift tie = new Lift(1, 1.0f, log, 3);
        player.Modifiers.Add(late, 5);
        player.Modifiers.Add(early, -1);

        // Equal orders keep the order they were added in.
        player.Modifiers.Add(tie, 5);
        uint before = player.Modifiers.Model.FullBuilds;
        _ = player.GetSkinningMatrices();
        Assert.Equal([1, 2, 3], log);
        Assert.Equal(before + 1, player.Modifiers.Model.FullBuilds);

        // Each saw the pose the ones before it left: the grandchild rose one more each time.
        Near(18.0f, early.SeenGrandchildY);
        Near(19.0f, late.SeenGrandchildY);
        Near(20.0f, tie.SeenGrandchildY);

        // Already there: not added twice.
        player.Modifiers.Add(early, 0);
        Assert.Equal(3, player.Modifiers.Count);
    }

    [Fact]
    public void APartialRebuildMatchesAFullOneAndLeavesTheRestAlone()
    {
        Skeleton skeleton = Tree();
        BoneTransform[] pose = new BoneTransform[4];
        for (int i = 0; i < 4; i++)
        {
            pose[i] = skeleton.GetBone(i)!.LocalBindPose;
        }

        ModelPoseCache cache = new ModelPoseCache();
        cache.Build(skeleton, pose);
        Float4x4 rootBefore = cache.At(0);
        Float4x4 branchBefore = cache.At(3);

        pose[1].Position.Y = 8.0f;
        pose[1].Rotation = Quaternion.FromAxisAngle(new Float3(0, 0, 1), 0.5f);
        cache.RebuildFrom(skeleton, pose, 1);

        ModelPoseCache full = new ModelPoseCache();
        full.Build(skeleton, pose);
        for (int bone = 0; bone < 4; bone++)
        {
            for (int r = 0; r < 4; r++)
            {
                for (int c = 0; c < 4; c++)
                {
                    Near(full.At(bone).M[r][c], cache.At(bone).M[r][c]);
                }
            }
        }

        // Above the change, and beside it.
        Assert.Equal(rootBefore.M[3][1], cache.At(0).M[3][1]);
        Assert.Equal(branchBefore.M[3][1], cache.At(3).M[3][1]);
    }

    /// No modifier at all leaves the matrices byte for byte what a player without one produces.
    [Fact]
    public void NoneChangesNothing()
    {
        Skeleton skeleton = Tree();
        AnimationClip clip = Climb();
        AnimationPlayer plain = new AnimationPlayer(skeleton);
        AnimationPlayer emptied = new AnimationPlayer(skeleton);
        Lift lift = new Lift(2, 1.0f);
        emptied.Modifiers.Add(lift);
        emptied.Modifiers.Remove(lift);
        plain.Play(clip);
        emptied.Play(clip);
        plain.Update(0.4f);
        emptied.Update(0.4f);

        Span<Float4x4> a = plain.GetSkinningMatrices();
        Span<Float4x4> b = emptied.GetSkinningMatrices();
        Assert.Equal(a.Length, b.Length);

        // Byte for byte, which the Beef did with a MemCmp.
        Assert.True(
            System.Runtime.InteropServices.MemoryMarshal.AsBytes(a)
                .SequenceEqual(System.Runtime.InteropServices.MemoryMarshal.AsBytes(b)));
    }

    /// root(0) to child(1) to grandchild(2), each +Y from its parent, plus a branch(3) off the
    /// root.
    private static Skeleton Tree()
    {
        Skeleton skeleton = new Skeleton(4);
        int[] parents = [-1, 0, 1, 0];
        float[] ys = [10.0f, 5.0f, 2.0f, 3.0f];
        for (int i = 0; i < 4; i++)
        {
            Bone bone = skeleton.Bones[i];
            bone.Index = i;
            bone.ParentIndex = parents[i];
            bone.LocalBindPose.Position = new Float3(0, ys[i], 0);
        }

        skeleton.BuildNameMap();
        skeleton.FindRootBones();
        skeleton.BuildChildIndices();
        skeleton.ComputeInverseBindPoses();
        return skeleton;
    }

    /// The child's y climbs 5 to 6 over the second.
    private static AnimationClip Climb()
    {
        AnimationClip clip = new AnimationClip("Climb", 1.0f, true);
        clip.GetOrCreatePositionTrack(1).AddKeyframe(0.0f, new Float3(0, 5, 0));
        clip.GetOrCreatePositionTrack(1).AddKeyframe(1.0f, new Float3(0, 6, 0));
        return clip;
    }

    private static float WorldY(Skeleton skeleton, ReadOnlySpan<BoneTransform> pose, int bone)
    {
        ModelPoseCache cache = new ModelPoseCache();
        cache.Build(skeleton, pose);
        return cache.At(bone).M[3][1];
    }

    private static void Near(float expected, float actual, float epsilon = 0.001f) =>
        Assert.True(System.Math.Abs(expected - actual) <= epsilon,
            $"expected {expected}, got {actual}");

    /// Moves one bone's local position up by lift and keeps the model pose current.
    private sealed class Lift : IPoseModifier
    {
        private readonly int m_bone;
        private readonly float m_lift;
        private readonly List<int>? m_log;
        private readonly int m_tag;

        public Lift(int bone, float lift, List<int>? log = null, int tag = 0)
        {
            m_bone = bone;
            m_lift = lift;
            m_log = log;
            m_tag = tag;
        }

        public float SeenGrandchildY { get; private set; }

        public void Apply(Skeleton skeleton, Span<BoneTransform> localPoses,
            ModelPoseCache model)
        {
            m_log?.Add(m_tag);
            localPoses[m_bone].Position.Y += m_lift;
            model.RebuildFrom(skeleton, localPoses, m_bone);
            SeenGrandchildY = model.At(2).M[3][1];
        }
    }
}
