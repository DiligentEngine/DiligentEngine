using System;
using Diligent.Content;
using Diligent.Core;
using Diligent.Resource;
using Xunit;

namespace Diligent.Animation.Resource.Tests;

/// Cooked animation content built into what a player runs.
public class AnimationResourceTests
{
    /// The DERIVED parts of a skeleton, the name map and the hierarchy, are rebuilt rather than
    /// stored: what comes back has to look up names and pose parents before children.
    [Fact]
    public void ASkeletonRoundTripsWithItsLookupsRebuilt()
    {
        using AnimationResourceFixture fixture =
            new AnimationResourceFixture("scratch_anim_skeleton");
        Guid id = fixture.CookSkeleton("skel");

        Proxy<Skeleton> skeleton = fixture.Manager.Bind<Skeleton>(id);
        Assert.NotNull(skeleton.Get);
        Assert.Equal(ResourceState.Ready, skeleton.State);

        Assert.Equal(2, skeleton.Get.BoneCount);
        Assert.True(skeleton.Get.FindBone("child") == 1, "the name map came back");
        Assert.True(skeleton.Get.RootBones.Length == 1, "the hierarchy came back");

        // The inverse bind poses survived, so skinning at the bind pose is still the identity: the
        // invariant an unanimated mesh depends on.
        Float4x4[] skin = new Float4x4[2];
        skeleton.Get.ComputeSkinningMatrices(default, skin);
        Assert.True(Near(skin[1].M[0][0], 1.0f));
        Assert.True(Near(skin[1].M[3][1], 0.0f));
    }

    [Fact]
    public void AClipRoundTripsItsTracksAndEvents()
    {
        using AnimationResourceFixture fixture = new AnimationResourceFixture("scratch_anim_clip");
        Guid id = fixture.CookClip("move");

        Proxy<AnimationClip> clip = fixture.Manager.Bind<AnimationClip>(id);
        Assert.NotNull(clip.Get);
        Assert.True(Near(clip.Get.Duration, 1.0f));
        Assert.True(clip.Get.IsLooping);
        Assert.Single(clip.Get.PositionTracks);
        Assert.Single(clip.Get.RotationTracks);
        Assert.Single(clip.Get.Events);
        Assert.Equal("Footstep", clip.Get.Events[0].Name);

        // And it still SAMPLES the same, which is the only thing the wire exists for.
        Skeleton skeleton = new Skeleton(2);
        skeleton.Bones[0].ParentIndex = -1;
        skeleton.Bones[1].ParentIndex = 0;
        skeleton.FindRootBones();
        skeleton.BuildChildIndices();

        BoneTransform[] poses = new BoneTransform[2];
        AnimationSampler.SampleClip(clip.Get, skeleton, 0.5f, poses);
        Assert.True(Near(poses[0].Position.Y, 5.0f));
    }

    /// The graph is a COMPOSITE: each clip reference resolves through the manager, which is what
    /// records the graph to clip edge and keeps the clip alive while the graph holds it borrowed.
    [Fact]
    public void AGraphResolvesItsClipReferencesThroughTheManager()
    {
        using AnimationResourceFixture fixture = new AnimationResourceFixture("scratch_anim_graph");
        Guid walkId = fixture.CookClip("walk", 2.0f);

        AnimationGraphSource record = new AnimationGraphSource();
        record.ParamName.Add("Moving");
        record.ParamType.Add((byte)AnimationParameterType.Bool);

        record.LayerName.Add("Base");
        record.LayerDefaultState.Add(0);
        record.LayerBlendModeValue.Add((byte)LayerBlendMode.Override);
        record.LayerWeight.Add(1.0f);
        record.LayerMaskStart.Add(0);
        record.LayerMaskCount.Add(0);
        record.LayerStateStart.Add(0);
        record.LayerStateCount.Add(1);
        record.LayerTransitionStart.Add(0);
        record.LayerTransitionCount.Add(0);

        record.StateName.Add("Walk");
        record.StateSpeed.Add(1.0f);
        record.StateLoop.Add(true);
        record.StateNodeKind.Add(0);
        record.StateNodeClip.Add(walkId);
        record.StateNodeParamIndex.Add(-1);
        record.StateNodeParamIndexX.Add(-1);
        record.StateNodeParamIndexY.Add(-1);
        record.StateEntryStart.Add(0);
        record.StateEntryCount.Add(0);

        Instance instance = fixture.Database.RootGroup.CreateInstance("graph",
            AnimationResourceFixture.GraphTypeName)!;
        _ = instance.WriteObject(record);

        Proxy<AnimationGraph> graph = fixture.Manager.Bind<AnimationGraph>(instance.Id);
        Assert.NotNull(graph.Get);
        Assert.Single(graph.Get.Parameters);
        Assert.Single(graph.Get.Layers);

        AnimationGraphState? state = graph.Get.Layers[0].GetState(0);
        Assert.NotNull(state);
        Assert.NotNull(state.Node);
        _ = Assert.IsType<ClipStateNode>(state.Node);

        // The reference resolved to the real cooked clip, which is two seconds long.
        Assert.True(Near(state.Node.Duration, 2.0f));
    }

    /// A blend tree comes back with its entries in place and its parameter link intact, so the
    /// player can drive it.
    [Fact]
    public void AGraphRebuildsABlendTreeWithItsEntries()
    {
        using AnimationResourceFixture fixture =
            new AnimationResourceFixture("scratch_anim_graph_tree");
        Guid walkId = fixture.CookClip("walk", 1.0f);
        Guid runId = fixture.CookClip("run", 2.0f);

        AnimationGraphSource record = new AnimationGraphSource();
        record.ParamName.Add("Speed");
        record.ParamType.Add((byte)AnimationParameterType.Float);
        record.ParamFloat.Add(0.0f);

        record.LayerName.Add("Base");
        record.LayerDefaultState.Add(0);
        record.LayerBlendModeValue.Add((byte)LayerBlendMode.Override);
        record.LayerWeight.Add(1.0f);
        record.LayerMaskStart.Add(0);
        record.LayerMaskCount.Add(2);
        record.LayerStateStart.Add(0);
        record.LayerStateCount.Add(1);
        record.LayerTransitionStart.Add(0);
        record.LayerTransitionCount.Add(0);

        record.MaskWeight.Add(1.0f);
        record.MaskWeight.Add(0.25f);

        record.StateName.Add("Locomotion");
        record.StateSpeed.Add(1.0f);
        record.StateLoop.Add(true);

        // One is a blend tree along a single axis.
        record.StateNodeKind.Add(1);
        record.StateNodeClip.Add(Guid.Empty);
        record.StateNodeParamIndex.Add(0);
        record.StateNodeParamIndexX.Add(-1);
        record.StateNodeParamIndexY.Add(-1);
        record.StateEntryStart.Add(0);
        record.StateEntryCount.Add(2);

        record.EntryThreshold.Add(0.0f);
        record.EntryPosition.Add(new Float2(0, 0));
        record.EntryClip.Add(walkId);
        record.EntryThreshold.Add(1.0f);
        record.EntryPosition.Add(new Float2(0, 0));
        record.EntryClip.Add(runId);

        Instance instance = fixture.Database.RootGroup.CreateInstance("graph",
            AnimationResourceFixture.GraphTypeName)!;
        _ = instance.WriteObject(record);

        Proxy<AnimationGraph> graph = fixture.Manager.Bind<AnimationGraph>(instance.Id);
        Assert.NotNull(graph.Get);

        AnimationLayer layer = graph.Get.Layers[0];
        Assert.NotNull(layer.Mask);
        Assert.True(Near(layer.Mask.GetWeight(1), 0.25f));

        BlendTree1D tree = Assert.IsType<BlendTree1D>(layer.GetState(0)!.Node);
        Assert.Equal(0, tree.ParameterIndex);
        Assert.Equal(2, tree.Entries.Count);
        Assert.NotNull(tree.Entries[0].Clip);
        Assert.NotNull(tree.Entries[1].Clip);

        // The parameter drives which clip dominates, which is what the link is for.
        Skeleton skeleton = new Skeleton(2);
        skeleton.Bones[0].ParentIndex = -1;
        skeleton.Bones[1].ParentIndex = 0;
        skeleton.FindRootBones();
        skeleton.BuildChildIndices();
        skeleton.ComputeInverseBindPoses();

        AnimationGraphPlayer player = new AnimationGraphPlayer(graph.Get, skeleton);
        player.SetFloat("Speed", 1.0f);
        player.Update(0.016f);
        Assert.True(Near(tree.Parameter, 1.0f), "the player synced it into the tree");
        Assert.True(Near(tree.Duration, 2.0f), "the run is dominant now");
    }

    /// A run pointing past its pool yields LESS rather than a read past the end of an array:
    /// cooked bytes reach the runtime by paths a cook never saw.
    [Fact]
    public void ARunPastThePoolIsClampedRatherThanRead()
    {
        using AnimationResourceFixture fixture =
            new AnimationResourceFixture("scratch_anim_graph_short");

        AnimationGraphSource record = new AnimationGraphSource();
        record.LayerName.Add("Base");
        record.LayerDefaultState.Add(0);
        record.LayerBlendModeValue.Add(0);
        record.LayerWeight.Add(1.0f);
        record.LayerMaskStart.Add(0);

        // A mask, a set of states and a set of transitions all claimed, with empty pools.
        record.LayerMaskCount.Add(8);
        record.LayerStateStart.Add(0);
        record.LayerStateCount.Add(4);
        record.LayerTransitionStart.Add(0);
        record.LayerTransitionCount.Add(4);

        Instance instance = fixture.Database.RootGroup.CreateInstance("graph",
            AnimationResourceFixture.GraphTypeName)!;
        _ = instance.WriteObject(record);

        Proxy<AnimationGraph> graph = fixture.Manager.Bind<AnimationGraph>(instance.Id);
        Assert.NotNull(graph.Get);
        Assert.Single(graph.Get.Layers);
        Assert.Empty(graph.Get.Layers[0].States);
        Assert.Empty(graph.Get.Layers[0].Transitions);
        Assert.True(graph.Get.Layers[0].Mask == null, "no weights, so no mask");
    }

    /// Something else stored under the type name is not a clip rather than a clip that failed to
    /// read, so nothing is built from it.
    [Fact]
    public void ARecordOfTheWrongTypeBuildsNothing()
    {
        using AnimationResourceFixture fixture =
            new AnimationResourceFixture("scratch_anim_mismatch");
        Guid id = fixture.CookSkeleton("skel");

        Proxy<AnimationClip> clip = fixture.Manager.Bind<AnimationClip>(id);
        Assert.Null(clip.Get);
    }

    /// A clip record whose track table claims more keys than its pool holds must FAIL CLOSED, and
    /// bind nothing through the manager.
    ///
    /// Salvaging what parses would hand back a clip quietly short of keyframes, which still
    /// animates and so looks like an authoring mistake rather than a corrupt cook. The run ending
    /// exactly ON the pool is the boundary that must still be accepted.
    [Fact]
    public void AClipRunPastItsPoolRefusesToBuild()
    {
        AnimationClipSource source = new AnimationClipSource();
        source.TrackBone.Add(0);
        source.TrackKindValue.Add(0);
        source.TrackInterp.Add(1);
        source.TrackStart.Add(0);

        // The pool below holds two.
        source.TrackCount.Add(3);
        source.KeyTime.Add(0.0f);
        source.KeyTime.Add(1.0f);
        source.KeyValue.Add(new Float4(0, 0, 0, 0));
        source.KeyValue.Add(new Float4(0, 1, 0, 0));

        AnimationClip clip = new AnimationClip();
        Assert.False(source.FillClip(clip), "a run past the pool is refused");
        Assert.True(clip.PositionTracks.Count == 0, "and leaves nothing half built");

        // A track table shorter than its bone list is the same refusal.
        AnimationClipSource ragged = new AnimationClipSource();
        ragged.TrackBone.Add(0);
        ragged.TrackBone.Add(1);
        ragged.TrackStart.Add(0);
        ragged.TrackCount.Add(0);
        Assert.False(ragged.FillClip(clip), "a ragged track table is refused");

        // Ending exactly at the pool is well formed and still fills.
        source.TrackCount[0] = 2;
        Assert.True(source.FillClip(clip));
        Assert.Single(clip.PositionTracks);
        Assert.Equal(2, clip.PositionTracks[0].Keyframes.Count);
    }

    /// And through the manager the malformed record binds NOTHING, rather than a corrupt clip
    /// something downstream would sample.
    [Fact]
    public void AMalformedClipRecordBindsNothing()
    {
        using AnimationResourceFixture fixture =
            new AnimationResourceFixture("scratch_anim_clip_overrun");

        AnimationClipSource source = new AnimationClipSource();
        source.TrackBone.Add(0);
        source.TrackKindValue.Add(0);
        source.TrackInterp.Add(1);
        source.TrackStart.Add(0);
        source.TrackCount.Add(3);
        source.KeyTime.Add(0.0f);
        source.KeyTime.Add(1.0f);
        source.KeyValue.Add(new Float4(0, 0, 0, 0));
        source.KeyValue.Add(new Float4(0, 1, 0, 0));

        Instance instance = fixture.Database.RootGroup.CreateInstance("clip",
            AnimationResourceFixture.ClipTypeName)!;
        _ = instance.WriteObject(source);

        Proxy<AnimationClip> bound = fixture.Manager.Bind<AnimationClip>(instance.Id);
        Assert.True(bound.Get == null, "a malformed record binds nothing");
    }

    /// The record kept values only: a cubic clip came back with zero tangents everywhere.
    [Fact]
    public void ACubicTracksTangentsSurviveTheCookedRecord()
    {
        AnimationClip clip = new AnimationClip("swing", 1.0f, true);
        AnimationTrack<Float3> pos = clip.GetOrCreatePositionTrack(0);
        pos.Interpolation = InterpolationMode.CubicSpline;
        pos.AddKeyframe(0.0f, new Float3(0, 0, 0), new Float3(0, 0, 0), new Float3(2, 0, 0));
        pos.AddKeyframe(1.0f, new Float3(1, 0, 0), new Float3(0, 3, 0), new Float3(0, 0, 0));
        AnimationClipSource source = new AnimationClipSource();
        AnimationClipSource.FromClip(clip, source);
        Assert.True(source.HasTangents);

        AnimationClip back = new AnimationClip();
        Assert.True(source.FillClip(back));
        Assert.Single(back.PositionTracks);
        AnimationTrack<Float3> read = back.PositionTracks[0];
        Assert.Equal(2, read.Keyframes.Count);
        Assert.True(Near(read.Keyframes[0].OutTangent.X, 2.0f));
        Assert.True(Near(read.Keyframes[1].InTangent.Y, 3.0f));

        // A clip with no cubic track carries none.
        AnimationClip linear = new AnimationClip("walk", 1.0f, true);
        linear.GetOrCreatePositionTrack(0).AddKeyframe(0.0f, new Float3(0, 0, 0));
        AnimationClipSource plain = new AnimationClipSource();
        AnimationClipSource.FromClip(linear, plain);
        Assert.Empty(plain.KeyInTangent);
    }

    private static bool Near(float a, float b, float epsilon = 0.001f) =>
        System.Math.Abs(a - b) <= epsilon;
}
