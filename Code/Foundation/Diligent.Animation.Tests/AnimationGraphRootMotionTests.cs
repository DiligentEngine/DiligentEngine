using System.Collections.Generic;
using Diligent.Core;
using Xunit;

namespace Diligent.Animation.Tests;

/// The cases over a graph that the player, root motion, overlay and modifier files each deferred
/// to this layer: a blend tree's motion blends by the pose's weights, a crossfade changes speed
/// without a step, only the base layer moves, a graph's pose takes a one-shot, and its modifiers
/// run after its layers combine.
///
/// They sit together here rather than scattered back, because what they have in common is the
/// graph player: the Beef kept each beside its own subject because its runner had no reason to
/// care, and this is where the port's layering put them.
public class AnimationGraphRootMotionTests
{
    [Fact]
    public void AHalfAndHalfBlendOfTwoWalksMovesAtTheMeanSpeed()
    {
        Gaits gaits = new Gaits(true);
        Skeleton skeleton = RootMotionTests.OneBone();
        AnimationGraphPlayer player = new AnimationGraphPlayer(gaits.Graph, skeleton);
        player.SetFloat(gaits.Speed, 0.5f);

        RootMotionDelta total = default;

        // 2 s.
        for (int frame = 0; frame < 60; frame++)
        {
            player.Update(1.0f / 30.0f);
            total = RootMotion.Compose(total, player.ConsumeRootMotion());
        }

        // 3 m/s.
        Near(6.0f, total.Translation.Z, 1e-3f);

        // All run.
        player.SetFloat(gaits.Speed, 1.0f);
        player.Update(0.5f);
        Near(2.0f, player.ConsumeRootMotion().Translation.Z, 1e-3f);
    }

    [Fact]
    public void ACrossfadeChangesSpeedWithoutAStepAtEitherEnd()
    {
        Gaits gaits = new Gaits(false);
        Skeleton skeleton = RootMotionTests.OneBone();
        AnimationGraphPlayer player = new AnimationGraphPlayer(gaits.Graph, skeleton);
        const float Dt = 1.0f / 60.0f;
        float previous = -1.0f;
        float largestJump = 0.0f;
        for (int frame = 0; frame < 120; frame++)
        {
            if (frame == 30)
            {
                // A half second fade from 2 to 4 m/s.
                player.SetBool(gaits.Running, true);
            }

            player.Update(Dt);
            float step = player.ConsumeRootMotion().Translation.Z;
            if (previous >= 0.0f)
            {
                largestJump = float.Max(largestJump, System.Math.Abs(step - previous));
            }

            previous = step;
        }

        // Running, after the fade.
        Near(4.0f * Dt, previous, 1e-3f);

        // The fade spreads the change over 30 frames: no frame differs from the one before by
        // more than a few times the even share (2 m/s * dt / 30 frames).
        Assert.True(largestJump < (3.0f * (2.0f * Dt / 30.0f)));
    }

    [Fact]
    public void OnlyTheBaseLayerMovesTheCharacter()
    {
        AnimationClip still = RootMotionTests.Walker("still", 0.0f);
        AnimationClip walk = RootMotionTests.Walker("walk", 2.0f);
        AnimationGraph graph = new AnimationGraph();

        AnimationLayer baseLayer = new AnimationLayer("Base");
        _ = baseLayer.AddState(new AnimationGraphState("Stand", new ClipStateNode(still)));
        _ = graph.AddLayer(baseLayer);

        AnimationLayer upper = new AnimationLayer("Upper");
        _ = upper.AddState(new AnimationGraphState("Walk", new ClipStateNode(walk)));
        _ = graph.AddLayer(upper);

        Skeleton skeleton = RootMotionTests.OneBone();
        AnimationGraphPlayer player = new AnimationGraphPlayer(graph, skeleton);
        player.Update(0.5f);
        Assert.True(player.ConsumeRootMotion().IsZero);
    }

    /// A graph's combined pose takes a one-shot the same way a single clip player's does.
    [Fact]
    public void AGraphsPoseTakesAOneShotTheSameWay()
    {
        Skeleton skeleton = AnimationGraphTests.OneBone();
        AnimationClip hop = new AnimationClip("Hop", 1.0f, false);
        hop.GetOrCreatePositionTrack(0).AddKeyframe(0.0f, new Float3(0, 1, 0));
        hop.GetOrCreatePositionTrack(0).AddKeyframe(1.0f, new Float3(0, 1, 0));

        // No layers: its pose is the bind pose.
        AnimationGraph graph = new AnimationGraph();
        AnimationGraphPlayer player = new AnimationGraphPlayer(graph, skeleton);
        player.Overlay.PlayOneShot(hop, new OneShotSettings(1.0f, 0.0f, 0.0f, 0));
        player.Update(0.5f);
        Near(1.0f, player.GetLocalPoses()[0].Position.Y, 0.001f);
        Assert.False(player.ConsumeOneShotEnded());
        player.Update(0.6f);
        Assert.True(player.ConsumeOneShotEnded());
        Near(0.0f, player.GetLocalPoses()[0].Position.Y, 0.001f);
    }

    /// The graph player runs its modifiers AFTER its layers combine, once per update: the layers
    /// combine afresh each time, so the modifier never compounds on its own last result.
    [Fact]
    public void TheGraphPlayerRunsItsModifiersAfterItsLayers()
    {
        Skeleton skeleton = Tree();
        AnimationClip clip = new AnimationClip("Climb", 1.0f, true);
        clip.GetOrCreatePositionTrack(1).AddKeyframe(0.0f, new Float3(0, 5, 0));
        clip.GetOrCreatePositionTrack(1).AddKeyframe(1.0f, new Float3(0, 6, 0));

        AnimationGraph graph = new AnimationGraph();
        AnimationLayer layer = new AnimationLayer("Base");
        _ = layer.AddState(new AnimationGraphState("Climb", new ClipStateNode(clip)));
        _ = graph.AddLayer(layer);

        AnimationGraphPlayer player = new AnimationGraphPlayer(graph, skeleton);
        Lift lift = new Lift(2, 1.0f);
        player.Modifiers.Add(lift);
        player.Update(0.25f);
        Near(3.0f, player.GetLocalPoses()[2].Position.Y, 0.001f);

        // The layers combine afresh; the modifier applies again, once.
        player.Update(0.25f);
        Near(3.0f, player.GetLocalPoses()[2].Position.Y, 0.001f);
        player.Modifiers.Remove(lift);
    }

    /// root(0) to child(1) to grandchild(2), plus a branch(3) off the root.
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

        skeleton.FindRootBones();
        skeleton.BuildChildIndices();
        skeleton.ComputeInverseBindPoses();
        return skeleton;
    }

    private static void Near(float expected, float actual, float relative)
    {
        float tolerance = float.Max(
            relative * float.Max(System.Math.Abs(expected), System.Math.Abs(actual)), 1e-5f);
        Assert.True(System.Math.Abs(expected - actual) <= tolerance,
            $"expected {expected}, got {actual}");
    }

    /// Moves one bone's local position up by lift and keeps the model pose current.
    private sealed class Lift : IPoseModifier
    {
        private readonly int m_bone;
        private readonly float m_lift;

        public Lift(int bone, float lift)
        {
            m_bone = bone;
            m_lift = lift;
        }

        public void Apply(Skeleton skeleton, System.Span<BoneTransform> localPoses,
            ModelPoseCache model)
        {
            localPoses[m_bone].Position.Y += m_lift;
            model.RebuildFrom(skeleton, localPoses, m_bone);
        }
    }

    /// Walk (2 m/s) and Run (4 m/s) in a 1D tree on Speed (0..1), or the same clips as two states
    /// with a half second fade on Running.
    private sealed class Gaits
    {
        public Gaits(bool tree)
        {
            AnimationClip walk = RootMotionTests.Walker("walk", 2.0f);
            AnimationClip run = RootMotionTests.Walker("run", 4.0f);
            Clips.Add(walk);
            Clips.Add(run);

            Speed = Graph.AddParameter("Speed", AnimationParameterType.Float);
            Running = Graph.AddParameter("Running", AnimationParameterType.Bool);

            AnimationLayer layer = new AnimationLayer("Base");
            if (tree)
            {
                BlendTree1D blend = new BlendTree1D { ParameterIndex = Speed };
                blend.AddEntry(0.0f, walk);
                blend.AddEntry(1.0f, run);
                _ = layer.AddState(new AnimationGraphState("Move", blend));
            }
            else
            {
                _ = layer.AddState(new AnimationGraphState("Walk", new ClipStateNode(walk)));
                _ = layer.AddState(new AnimationGraphState("Run", new ClipStateNode(run)));
                AnimationGraphTransition toRun = new AnimationGraphTransition
                {
                    SourceStateIndex = 0,
                    DestStateIndex = 1,
                    Duration = 0.5f,
                };
                toRun.AddBoolCondition(Running, true);
                layer.AddTransition(toRun);
            }

            _ = Graph.AddLayer(layer);
        }

        public List<AnimationClip> Clips { get; } = [];

        public AnimationGraph Graph { get; } = new AnimationGraph();

        public int Speed { get; }

        public int Running { get; }
    }
}
