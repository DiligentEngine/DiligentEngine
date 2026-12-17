using System;
using System.Collections;
using System.Reflection;
using Diligent.Animation;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Engine.Render;
using Diligent.Render;
using Diligent.Resource;
using Diligent.Scenes;
using Diligent.Scenes.Resource;
using Xunit;
using static Diligent.Engine.Animation.Tests.Near;

namespace Diligent.Engine.Animation.Tests;

/// Instanced skinning with several clips: the pose pool holds a block of phases per clip, each
/// clip on its own clock, and the sets it feeds learn how many poses a clip has, so an instance's
/// clip picks its block. The skeleton and clips are resource references and the targets entity
/// references, saved with the scene.
public sealed class InstancedSkinningTests
{
    [Fact]
    public void ABlockOfPosesPerClipAndTheSetToldHowManyAClipHas()
    {
        Skeleton skeleton = new Skeleton(1);
        OneBone(skeleton);
        AnimationClip idle = new AnimationClip("Idle", 1.0f, true);
        HoldAt(idle, 1.0f);
        AnimationClip dance = new AnimationClip("Dance", 1.0f, true);
        HoldAt(dance, 2.0f);

        using Scene level = CrowdScene();
        EntityHandle crowd = level.CreateEntity("Guests");
        _ = level.GetSystem<InstancedMeshComponentManager>()!.Add(crowd);
        ref InstancedSkinningComponent skinning =
            ref level.GetSystem<InstancedSkinningComponentManager>()!.Add(crowd);
        skinning.Skeleton.SetDirect(skeleton);
        foreach (AnimationClip clip in new AnimationClip[] { idle, dance })
        {
            Ref<AnimationClip> reference = new Ref<AnimationClip>(Guid.Empty);
            reference.SetDirect(clip);
            skinning.Clips!.Add(reference);
        }

        skinning.PoseCount = 3;

        level.Update(1.0f / 30.0f);
        ref readonly InstancedMeshComponent mesh =
            ref level.GetSystem<InstancedMeshComponentManager>()!.Get(crowd);
        Assert.False(mesh.PosePool.IsEmpty);

        // Two clips by three phases.
        Assert.Equal(6u, mesh.PoseCount);

        // So an instance's clip picks its block.
        Assert.Equal(3u, mesh.PosesPerClip);
        Assert.Equal(1u, mesh.BoneCount);
        for (uint pose = 0; pose < 6; pose++)
        {
            // Idle's block, then Dance's.
            float x = mesh.PosePool.Span[(int)pose].M[3][0];
            Assert.True(IsNear(x, (pose < 3) ? 1.0f : 2.0f), $"pose {pose} at {x}");
        }

        // An instance on clip 1 draws from Dance's block, whatever the policy picks for its phase.
        Assert.True(SelectPose(PoseAssignment.Hashed, 7, mesh.PoseCount, 1, mesh.PosesPerClip)
            >= 3);
    }

    /// A target named by id is fed; one naming no entity is skipped, not a crash.
    [Fact]
    public void TargetsAreFedByIdAndAMissingOneIsSkipped()
    {
        Skeleton skeleton = new Skeleton(1);
        OneBone(skeleton);
        AnimationClip idle = new AnimationClip("Idle", 1.0f, true);
        HoldAt(idle, 1.0f);

        using Scene level = CrowdScene();
        InstancedMeshComponentManager sets = level.GetSystem<InstancedMeshComponentManager>()!;
        EntityHandle animator = level.CreateEntity("Animator");
        EntityHandle masks = level.CreateEntity("Masks");
        _ = sets.Add(animator);
        _ = sets.Add(masks);
        ref InstancedSkinningComponent skinning =
            ref level.GetSystem<InstancedSkinningComponentManager>()!.Add(animator);
        skinning.Skeleton.SetDirect(skeleton);
        Ref<AnimationClip> reference = new Ref<AnimationClip>(Guid.Empty);
        reference.SetDirect(idle);
        skinning.Clips!.Add(reference);
        skinning.PoseCount = 2;
        skinning.Targets!.Add(new EntityRef(Guid.NewGuid()));
        skinning.Targets.Add(new EntityRef(level.GetEntityId(masks)));

        level.Update(1.0f / 30.0f);

        // The target by id.
        ref readonly InstancedMeshComponent fed = ref sets.Get(masks);
        Assert.False(fed.PosePool.IsEmpty);
        Assert.Equal(2u, fed.PoseCount);

        // With targets named, its own set is not fed.
        Assert.True(sets.Get(animator).PosePool.IsEmpty);
    }

    [Fact]
    public void TheSkeletonClipsAndTargetsAreSavedWithTheScene()
    {
        Guid skeletonId = Guid.NewGuid();
        Guid idleId = Guid.NewGuid();
        Guid danceId = Guid.NewGuid();
        Core.IO.MemoryStream blob = new Core.IO.MemoryStream();
        Guid partId;
        using (Scene level = CrowdScene())
        {
            EntityHandle crowd = level.CreateEntity("Guests");
            EntityHandle part = level.CreateEntity("Masks");
            partId = level.GetEntityId(part);
            ref InstancedSkinningComponent skinning =
                ref level.GetSystem<InstancedSkinningComponentManager>()!.Add(crowd);
            skinning.Skeleton.SetId(skeletonId);
            skinning.Clips!.Add(new Ref<AnimationClip>(idleId));
            skinning.Clips.Add(new Ref<AnimationClip>(danceId));
            skinning.PoseCount = 5;
            skinning.Speed = 1.5f;
            skinning.Targets!.Add(new EntityRef(partId));
            BinarySerializer writer = new BinarySerializer(blob, SerializeMode.Write);
            SceneSerializer.SerializeScene(writer, level);
            Assert.True(writer.IsOk);
        }

        using Scene loaded = CrowdScene();
        _ = blob.Seek(0, System.IO.SeekOrigin.Begin);
        BinarySerializer reader = new BinarySerializer(blob, SerializeMode.Read);
        SceneSerializer.SerializeScene(reader, loaded);
        Assert.True(reader.IsOk);

        InstancedSkinningComponent? read = null;
        loaded.GetSystem<InstancedSkinningComponentManager>()!
            .ForEach((in InstancedSkinningComponent component, EntityHandle owner) =>
                read = component);
        Assert.NotNull(read);
        InstancedSkinningComponent skinningRead = read.Value;
        Assert.Equal(skeletonId, skinningRead.Skeleton.Id);
        Assert.Equal(2, skinningRead.Clips!.Count);
        Assert.Equal(idleId, skinningRead.Clips[0].Id);
        Assert.Equal(danceId, skinningRead.Clips[1].Id);
        Assert.Equal(5u, skinningRead.PoseCount);
        Assert.True(IsNear(skinningRead.Speed, 1.5f));
        Assert.Single(skinningRead.Targets!);
        Assert.Equal(partId, skinningRead.Targets![0].Id);
    }

    /// The clips reflect as a list of clip references, as an instanced mesh's materials do, so the
    /// inspector's list editor, the MCP tools and the reference walks read them by element.
    ///
    /// The Beef read the list through IReflectedList and a member offset, neither of which the
    /// port has. It reads the field itself instead: the SHAPE being checked (a list whose element
    /// is a bound reference to a clip, and an element's id) is the same, and it is what a reader
    /// of this component actually goes through.
    [Fact]
    public void ItsClipsReflectAsAListOfClipReferences()
    {
        FieldInfo? field = typeof(InstancedSkinningComponent).GetField("Clips");
        Assert.NotNull(field);
        Guid second = new Guid(0x21, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0x22);
        InstancedSkinningComponent skinning = new InstancedSkinningComponent
        {
            Clips = [new Ref<AnimationClip>(Guid.Empty), new Ref<AnimationClip>(second)],
        };

        Type elementType = field.FieldType.GetGenericArguments()[0];
        Assert.True(ReferenceShape.IsBound(elementType));
        Assert.Equal(typeof(AnimationClip), ReferenceShape.Target(elementType));
        IList list = (IList)field.GetValue(skinning)!;
        Assert.Equal(2, list.Count);
        Result<Guid> id = ReferenceShape.Id(list[1]);
        Assert.True(id.IsOk);
        Assert.Equal(second, id.Value);
    }

    /// A clip holding the one bone at `x` the whole time.
    private static void HoldAt(AnimationClip clip, float x)
    {
        AnimationTrack<Float3> track = clip.GetOrCreatePositionTrack(0);
        track.AddKeyframe(0.0f, new Float3(x, 0, 0));
        track.AddKeyframe(1.0f, new Float3(x, 0, 0));
    }

    private static void OneBone(Skeleton skeleton)
    {
        skeleton.Bones[0].ParentIndex = -1;
        skeleton.Bones[0].Name = "root";
        skeleton.BuildNameMap();
        skeleton.FindRootBones();
        skeleton.BuildChildIndices();
        skeleton.ComputeInverseBindPoses();
    }

    private static Scene CrowdScene()
    {
        Scene scene = new Scene();
        _ = scene.AddSystem<InstancedMeshComponentManager>();
        AnimationScene.AddAnimationSceneManagers(scene);
        return scene;
    }

    /// The pose pick, whose explicit indices the Beef passed as a null pointer.
    private static unsafe uint SelectPose(PoseAssignment policy, uint index, uint poseCount,
        uint clip, uint posesPerClip) =>
        PoseSelection.SelectPose(policy, index, poseCount, null, clip, posesPerClip);
}
