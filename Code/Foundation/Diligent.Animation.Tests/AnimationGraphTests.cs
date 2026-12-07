using System.Collections.Generic;
using Diligent.Core;
using Xunit;

namespace Diligent.Animation.Tests;

/// The graph stack: masks, parameters, conditions, transitions, states, layers, the blend trees,
/// and the player that runs them.
public class AnimationGraphTests
{
    [Fact]
    public void ABoneMaskClampsAndRefusesWhatItDoesNotKnow()
    {
        BoneMask mask = new BoneMask(4, 1.0f);
        Assert.Equal(4, mask.BoneCount);
        Assert.Equal(1.0f, mask.GetWeight(0));

        mask.SetWeight(2, 0.75f);
        Assert.Equal(0.75f, mask.GetWeight(2));

        // Clamped high, and clamped low.
        mask.SetWeight(0, 2.0f);
        Assert.Equal(1.0f, mask.GetWeight(0));
        mask.SetWeight(1, -1.0f);
        Assert.Equal(0.0f, mask.GetWeight(1));

        // A bone outside the mask weighs nothing, so a layer never reaches it.
        Assert.Equal(0.0f, mask.GetWeight(-1));
        Assert.Equal(0.0f, mask.GetWeight(99));

        // Setting them all clamps too.
        BoneMask all = new BoneMask(2, 0.0f);
        all.SetAll(5.0f);
        Assert.Equal(1.0f, all.GetWeight(0));
    }

    /// Masking a bone masks everything BELOW it, which is how a limb is named by its root.
    [Fact]
    public void MaskingABoneChainFollowsTheHierarchy()
    {
        Skeleton skeleton = new Skeleton(3);
        skeleton.Bones[0].ParentIndex = -1;
        skeleton.Bones[1].ParentIndex = 0;
        skeleton.Bones[2].ParentIndex = 1;
        skeleton.FindRootBones();
        skeleton.BuildChildIndices();

        BoneMask mask = new BoneMask(3, 0.0f);
        mask.SetBoneChainWeight(skeleton, 0, 1.0f);
        Assert.Equal(1.0f, mask.GetWeight(0));
        Assert.Equal(1.0f, mask.GetWeight(1));
        Assert.Equal(1.0f, mask.GetWeight(2));
    }

    /// A TRIGGER clears itself once seen; a plain bool does not.
    [Fact]
    public void OnlyATriggerConsumesItself()
    {
        AnimationGraphParameter speed =
            new AnimationGraphParameter("Speed", AnimationParameterType.Float);
        Assert.Equal(0.0f, speed.FloatValue);
        Assert.Equal(AnimationParameterType.Float, speed.Type);
        Assert.Equal("Speed", speed.Name);
        speed.FloatValue = 1.5f;
        Assert.Equal(1.5f, speed.FloatValue);

        AnimationGraphParameter trigger =
            new AnimationGraphParameter("Fire", AnimationParameterType.Trigger)
            {
                BoolValue = true,
            };
        trigger.ConsumeTrigger();
        Assert.False(trigger.BoolValue);

        // A bool is the caller's to clear.
        AnimationGraphParameter flag =
            new AnimationGraphParameter("Flag", AnimationParameterType.Bool)
            {
                BoolValue = true,
            };
        flag.ConsumeTrigger();
        Assert.True(flag.BoolValue);
    }

    [Fact]
    public void ConditionsCompareEveryParameterKind()
    {
        AnimationGraphParameter speed =
            new AnimationGraphParameter("Speed", AnimationParameterType.Float)
            {
                FloatValue = 0.5f,
            };
        Assert.True(
            new AnimationGraphCondition(0, ComparisonOp.Greater, 0.1f).Evaluate(speed));
        speed.FloatValue = 0.05f;
        Assert.False(
            new AnimationGraphCondition(0, ComparisonOp.Greater, 0.1f).Evaluate(speed));
        speed.FloatValue = 0.1f;
        Assert.True(
            new AnimationGraphCondition(0, ComparisonOp.LessEqual, 0.1f).Evaluate(speed));
        speed.FloatValue = 1.0f;
        Assert.True(new AnimationGraphCondition(0, ComparisonOp.Equal, 1.0f).Evaluate(speed));

        AnimationGraphParameter level =
            new AnimationGraphParameter("Level", AnimationParameterType.Int) { IntValue = 5 };
        Assert.True(new AnimationGraphCondition(0, ComparisonOp.Greater, 3.0f).Evaluate(level));

        AnimationGraphParameter grounded =
            new AnimationGraphParameter("Grounded", AnimationParameterType.Bool)
            {
                BoolValue = true,
            };
        Assert.True(new AnimationGraphCondition(0, ComparisonOp.Equal, 1.0f).Evaluate(grounded));
        grounded.BoolValue = false;
        Assert.True(new AnimationGraphCondition(0, ComparisonOp.Equal, 0.0f).Evaluate(grounded));

        // A condition that cannot be evaluated must not let a transition through.
        Assert.False(new AnimationGraphCondition(0, ComparisonOp.Greater, 0.0f).Evaluate(null));
    }

    [Fact]
    public void ATransitionNeedsEveryConditionAndAValidIndex()
    {
        List<AnimationGraphParameter> parameters =
        [
            new AnimationGraphParameter("Speed", AnimationParameterType.Float)
            {
                FloatValue = 1.0f,
            },
            new AnimationGraphParameter("Grounded", AnimationParameterType.Bool)
            {
                BoolValue = true,
            },
        ];

        AnimationGraphTransition transition = new AnimationGraphTransition();

        // Any state by default, and no conditions is unconditional.
        Assert.Equal(-1, transition.SourceStateIndex);
        Assert.Equal(0.25f, transition.Duration);
        Assert.True(transition.EvaluateConditions(parameters));

        transition.AddFloatCondition(0, ComparisonOp.Greater, 0.1f);
        transition.AddBoolCondition(1, true);
        Assert.True(transition.EvaluateConditions(parameters));

        // One fails, so all fail.
        parameters[1].BoolValue = false;
        Assert.False(transition.EvaluateConditions(parameters));

        // An index nothing answers to.
        AnimationGraphTransition bad = new AnimationGraphTransition();
        bad.AddFloatCondition(5, ComparisonOp.Greater, 0.0f);
        Assert.False(bad.EvaluateConditions(parameters));
    }

    /// A state holds its node and how it is played.
    ///
    /// The Beef's case was AStateOwnsOrBorrowsItsNode, and the half about OWNERSHIP has no
    /// counterpart: the Beef state carried an `ownsNode` flag and deleted the node when it was
    /// set, which is the collector's work here. What is left is what the state says about itself.
    [Fact]
    public void AStateHoldsItsNodeAndHowItIsPlayed()
    {
        AnimationGraphState idle = new AnimationGraphState("Idle", null);
        Assert.Equal("Idle", idle.Name);
        Assert.Null(idle.Node);
        Assert.Equal(1.0f, idle.Speed);
        Assert.True(idle.Loop);
        Assert.Equal(0.0f, idle.Duration);

        // A node outlives the state that held it, because both are the collector's.
        ClipStateNode node = new ClipStateNode(null);
        AnimationGraphState borrow = new AnimationGraphState("Borrow", node);
        Assert.Same(node, borrow.Node);
        Assert.Equal(0.0f, node.Duration);
    }

    [Fact]
    public void ALayerHoldsItsStatesTransitionsAndMask()
    {
        AnimationLayer layer = new AnimationLayer("Base");
        Assert.Equal("Base", layer.Name);
        Assert.Equal(0, layer.DefaultStateIndex);
        Assert.Equal(LayerBlendMode.Override, layer.BlendMode);
        Assert.Equal(1.0f, layer.Weight);
        Assert.Null(layer.Mask);

        Assert.Equal(0, layer.AddState(new AnimationGraphState("Idle", null)));
        Assert.Equal(1, layer.AddState(new AnimationGraphState("Walk", null)));
        Assert.Equal(2, layer.States.Count);
        Assert.Equal("Walk", layer.GetState(1)?.Name);
        Assert.Null(layer.GetState(-1));
        Assert.Null(layer.GetState(99));
        Assert.Equal(1, layer.FindStateIndex("Walk"));

        layer.AddTransition(new AnimationGraphTransition());
        Assert.Single(layer.Transitions);

        layer.Mask = new BoneMask(4, 0.0f);
        layer.Mask.SetWeight(0, 1.0f);
        Assert.Equal(1.0f, layer.Mask.GetWeight(0));
        Assert.Equal(0.0f, layer.Mask.GetWeight(1));
    }

    [Fact]
    public void ABlendTree1DSortsItsEntriesAndSurvivesBeingEmpty()
    {
        BlendTree1D tree = new BlendTree1D();
        tree.AddEntry(1.0f, null);
        tree.AddEntry(0.0f, null);
        tree.AddEntry(0.5f, null);

        Assert.Equal(3, tree.Entries.Count);
        Assert.Equal(0.0f, tree.Entries[0].Threshold);
        Assert.Equal(0.5f, tree.Entries[1].Threshold);
        Assert.Equal(1.0f, tree.Entries[2].Threshold);
        Assert.Equal(0.0f, tree.Parameter);

        // No clips, no duration.
        Assert.Equal(0.0f, tree.Duration);

        // A repeated threshold is allowed.
        tree.AddEntry(0.5f, null);
        Assert.Equal(4, tree.Entries.Count);

        Skeleton empty = new Skeleton(0);
        BoneTransform[] poses = new BoneTransform[4];
        new BlendTree1D().Evaluate(empty, 0.0f, poses);
    }

    [Fact]
    public void ABlendTree2DKeepsItsEntriesWhereTheyWerePlaced()
    {
        BlendTree2D tree = new BlendTree2D();
        tree.AddEntry(0.0f, 0.0f, null);
        tree.AddEntry(new Float2(1, 0), null);
        tree.AddEntry(-1.0f, 2.5f, null);

        Assert.Equal(3, tree.Entries.Count);
        Assert.Equal(1.0f, tree.Entries[1].Position.X);
        Assert.Equal(-1.0f, tree.Entries[2].Position.X);
        Assert.Equal(2.5f, tree.Entries[2].Position.Y);
        Assert.Equal(0.0f, tree.ParameterX);
        Assert.Equal(0.0f, tree.Duration);
    }

    [Fact]
    public void AGraphResolvesItsParametersByNameCaseSensitively()
    {
        AnimationGraph graph = new AnimationGraph();
        Assert.Equal(0, graph.AddParameter("Speed", AnimationParameterType.Float));
        Assert.Equal(1, graph.AddParameter("Grounded", AnimationParameterType.Bool));
        Assert.Equal(2, graph.Parameters.Count);
        Assert.Equal(0, graph.FindParameter("Speed"));
        Assert.Equal(-1, graph.FindParameter("Missing"));

        // Case sensitive.
        Assert.Equal(-1, graph.FindParameter("speed"));
        Assert.Equal(AnimationParameterType.Float, graph.GetParameter(0)?.Type);
        Assert.Null(graph.GetParameter(-1));

        Assert.Equal(0, graph.AddLayer(new AnimationLayer("Base")));
        Assert.Equal(1, graph.AddLayer(new AnimationLayer("Upper")));
        Assert.Equal(2, graph.Layers.Count);
    }

    /// The state machine end to end: a parameter goes true and the layer moves.
    [Fact]
    public void ThePlayerTransitionsOnAParameter()
    {
        Skeleton skeleton = OneBone();

        // Both clips need a real duration: a state with none does not advance at all.
        AnimationClip idleClip = Held("idle", 0.0f);
        AnimationClip walkClip = Held("walk", 0.0f);

        AnimationGraph graph = new AnimationGraph();
        int moving = graph.AddParameter("Moving", AnimationParameterType.Bool);

        AnimationLayer layer = new AnimationLayer("Base");
        _ = layer.AddState(new AnimationGraphState("Idle", new ClipStateNode(idleClip)));
        _ = layer.AddState(new AnimationGraphState("Walk", new ClipStateNode(walkClip)));

        AnimationGraphTransition toWalk = new AnimationGraphTransition
        {
            SourceStateIndex = 0,
            DestStateIndex = 1,
            Duration = 0.001f,
        };
        toWalk.AddBoolCondition(moving, true);
        layer.AddTransition(toWalk);
        _ = graph.AddLayer(layer);

        AnimationGraphPlayer player = new AnimationGraphPlayer(graph, skeleton);

        // It starts at the default state.
        Assert.Equal(0, player.GetCurrentStateIndex());

        // The condition is false, so it stays.
        player.Update(0.016f);
        Assert.Equal(0, player.GetCurrentStateIndex());

        player.SetBool(moving, true);
        player.Update(0.016f);
        Assert.Equal(1, player.GetCurrentStateIndex());

        Assert.Equal(1, player.GetSkinningMatrices().Length);
    }

    /// Every update consumed every trigger, and no transition is looked at mid-fade: a trigger set
    /// while a layer crossfaded was gone before anything could test it.
    [Fact]
    public void ATriggerSetDuringACrossfadeFiresOnceTheFadeIsDoneAndIsSpent()
    {
        Skeleton skeleton = OneBone();
        AnimationClip clip = Held("pose", 0.0f);

        AnimationGraph graph = new AnimationGraph();
        int go = graph.AddParameter("Go", AnimationParameterType.Bool);
        int jump = graph.AddParameter("Jump", AnimationParameterType.Trigger);
        AnimationLayer layer = new AnimationLayer("Base");
        _ = layer.AddState(new AnimationGraphState("Idle", new ClipStateNode(clip)));
        _ = layer.AddState(new AnimationGraphState("Walk", new ClipStateNode(clip)));
        _ = layer.AddState(new AnimationGraphState("Jump", new ClipStateNode(clip)));

        // A long fade.
        AnimationGraphTransition toWalk = new AnimationGraphTransition
        {
            SourceStateIndex = 0,
            DestStateIndex = 1,
            Duration = 0.5f,
        };
        toWalk.AddBoolCondition(go, true);
        layer.AddTransition(toWalk);

        AnimationGraphTransition toJump = new AnimationGraphTransition
        {
            SourceStateIndex = 1,
            DestStateIndex = 2,
            Duration = 0.001f,
        };
        toJump.AddBoolCondition(jump, true);
        layer.AddTransition(toJump);
        _ = graph.AddLayer(layer);

        AnimationGraphPlayer player = new AnimationGraphPlayer(graph, skeleton);
        player.SetBool(go, true);
        player.Update(0.016f);

        // Fading into Walk.
        Assert.Equal(1, player.GetCurrentStateIndex());

        // Mid-fade.
        player.SetTrigger(jump);
        player.Update(0.1f);

        // Still fading: nothing transitions yet.
        Assert.Equal(1, player.GetCurrentStateIndex());
        for (int i = 0; i < 10; i++)
        {
            player.Update(0.1f);
        }

        // The trigger fired once the fade was done, and is spent.
        Assert.Equal(2, player.GetCurrentStateIndex());
        Assert.False(player.GetBool(jump));
    }

    /// A state machine looked at no transitions while a crossfade ran. An interruptible fade gives
    /// way to its destination's transition, which fades on from the pose of that moment.
    [Fact]
    public void AnInterruptibleFadeGivesWayFadingOnFromThePoseOfThatMoment()
    {
        ThreeStates bed = new ThreeStates(true);
        AnimationGraphPlayer player = new AnimationGraphPlayer(bed.Graph, bed.Skeleton);
        player.SetBool(bed.Go, true);
        player.Update(0.25f);
        Assert.True(player.IsTransitioning());

        // A quarter of Idle to Walk.
        Near(2.5f, player.GetLocalPoses()[0].Position.X);
        player.SetBool(bed.Fast, true);

        // Walk to Run starts mid-fade, from x = 2.5.
        player.Update(0.25f);
        Assert.Equal(2, player.GetCurrentStateIndex());
        Near(2.5f + (0.25f * 17.5f), player.GetLocalPoses()[0].Position.X);
        player.Update(0.75f);
        Assert.False(player.IsTransitioning());
        Near(20.0f, player.GetLocalPoses()[0].Position.X);
    }

    /// Off by default: the fade finishes before its destination may leave.
    [Fact]
    public void AFadeThatIsNotInterruptibleFinishesBeforeItsDestinationMayLeave()
    {
        ThreeStates bed = new ThreeStates(false);
        AnimationGraphPlayer player = new AnimationGraphPlayer(bed.Graph, bed.Skeleton);
        player.SetBool(bed.Go, true);
        player.Update(0.25f);
        player.SetBool(bed.Fast, true);
        player.Update(0.25f);
        Assert.Equal(1, player.GetCurrentStateIndex());
        Near(5.0f, player.GetLocalPoses()[0].Position.X);

        // The fade ends, then Walk may leave.
        player.Update(0.5f);
        player.Update(0.0f);
        Assert.Equal(2, player.GetCurrentStateIndex());
    }

    /// A blend tree fires its DOMINANT clip's events, once. Two walk clips both carrying a
    /// footstep would otherwise fire it twice for one step.
    [Fact]
    public void ABlendTree1DFiresOnlyTheDominantClipsEvents()
    {
        AnimationClip walk = new AnimationClip("walk", 1.0f);
        walk.AddEvent(0.5f, "step.walk");
        AnimationClip run = new AnimationClip("run", 1.0f);
        run.AddEvent(0.5f, "step.run");

        BlendTree1D tree = new BlendTree1D();
        tree.AddEntry(0.0f, walk);
        tree.AddEntry(1.0f, run);

        List<string> fired = [];
        void Handler(string name, float time) => fired.Add(name);

        tree.Parameter = 0.2f;
        tree.FireEvents(0.4f, 0.6f, false, Handler);
        Assert.Equal(["step.walk"], fired);

        // The parameter decides WHICH clip's events fire.
        fired.Clear();
        tree.Parameter = 0.9f;
        tree.FireEvents(0.4f, 0.6f, false, Handler);
        Assert.Equal(["step.run"], fired);

        // A wrap fires what sits in the wrapped span, and nothing else.
        fired.Clear();
        tree.FireEvents(0.9f, 0.1f, true, Handler);
        Assert.Empty(fired);

        tree.FireEvents(0.4f, 0.1f, true, Handler);
        Assert.Equal(["step.run"], fired);

        fired.Clear();
        tree.FireEvents(0.6f, 0.8f, false, Handler);
        Assert.Empty(fired);
    }

    [Fact]
    public void ABlendTree2DFiresOnlyTheNearestEntrysEvents()
    {
        AnimationClip idle = new AnimationClip("idle", 1.0f);
        idle.AddEvent(0.25f, "breath");
        AnimationClip strafe = new AnimationClip("strafe", 1.0f);
        strafe.AddEvent(0.25f, "scuff");

        BlendTree2D tree = new BlendTree2D();
        tree.AddEntry(0.0f, 0.0f, idle);
        tree.AddEntry(1.0f, 0.0f, strafe);

        List<string> fired = [];
        void Handler(string name, float time) => fired.Add(name);

        tree.ParameterX = 0.1f;
        tree.ParameterY = 0.0f;
        tree.FireEvents(0.2f, 0.3f, false, Handler);

        // The dominant one only.
        Assert.Equal(["breath"], fired);

        fired.Clear();
        tree.ParameterX = 0.9f;
        tree.FireEvents(0.2f, 0.3f, false, Handler);
        Assert.Equal(["scuff"], fired);
    }

    internal static Skeleton OneBone()
    {
        Skeleton skeleton = new Skeleton(1);
        skeleton.Bones[0].ParentIndex = -1;
        skeleton.FindRootBones();
        skeleton.BuildChildIndices();
        skeleton.ComputeInverseBindPoses();
        return skeleton;
    }

    /// A one second looping clip that holds the bone at x.
    internal static AnimationClip Held(string name, float x)
    {
        AnimationClip clip = new AnimationClip(name, 1.0f, true);
        clip.GetOrCreatePositionTrack(0).AddKeyframe(0.0f, new Float3(x, 0, 0));
        clip.GetOrCreatePositionTrack(0).AddKeyframe(1.0f, new Float3(x, 0, 0));
        return clip;
    }

    private static void Near(float expected, float actual, float epsilon = 0.001f) =>
        Assert.True(System.Math.Abs(expected - actual) <= epsilon,
            $"expected {expected}, got {actual}");

    /// Idle, Walk and Run each hold the bone at x = 0, 10 and 20; Go fades Idle to Walk, Fast
    /// fades Walk to Run, each over one second.
    private sealed class ThreeStates
    {
        public ThreeStates(bool interruptible)
        {
            Skeleton = OneBone();
            Go = Graph.AddParameter("Go", AnimationParameterType.Bool);
            Fast = Graph.AddParameter("Fast", AnimationParameterType.Bool);

            AnimationLayer layer = new AnimationLayer("Base");
            string[] names = ["Idle", "Walk", "Run"];
            for (int i = 0; i < 3; i++)
            {
                AnimationClip clip = Held(names[i], 10.0f * i);
                Clips.Add(clip);
                _ = layer.AddState(
                    new AnimationGraphState(names[i], new ClipStateNode(clip)));
            }

            AnimationGraphTransition toWalk = new AnimationGraphTransition
            {
                SourceStateIndex = 0,
                DestStateIndex = 1,
                Duration = 1.0f,
                Interruptible = interruptible,
            };
            toWalk.AddBoolCondition(Go, true);
            layer.AddTransition(toWalk);

            AnimationGraphTransition toRun = new AnimationGraphTransition
            {
                SourceStateIndex = 1,
                DestStateIndex = 2,
                Duration = 1.0f,
            };
            toRun.AddBoolCondition(Fast, true);
            layer.AddTransition(toRun);
            _ = Graph.AddLayer(layer);
        }

        public Skeleton Skeleton { get; }

        public List<AnimationClip> Clips { get; } = [];

        public AnimationGraph Graph { get; } = new AnimationGraph();

        public int Go { get; }

        public int Fast { get; }
    }
}
