using Diligent.Animation;
using Diligent.Core;
using Diligent.Engine.Render;
using Diligent.Geometry;
using Diligent.Render;
using Diligent.Scenes;
using Xunit;
using static Diligent.Core.Math;
using static Diligent.Engine.Animation.Tests.Near;

namespace Diligent.Engine.Animation.Tests;

/// The rest pose: a skinned mesh fed no palette draws its raw vertices, which an FBX file keeps in
/// its authoring tool's axes (the bind matrices carry the turn upright). So an animator feeds its
/// meshes the player's standing pose even while the scene stands still (the editor's edit mode, a
/// thumbnail), the clip waiting for the simulation, and a graph player starts in the rest pose.
public sealed class RestPoseTests
{
    [Fact]
    public void AStandingScenesAnimatorFeedsTheRestPoseAndHoldsItsClip()
    {
        Skeleton skeleton = TurnedRig();
        AnimationClip clip = new AnimationClip("Lift", 1.0f, true);
        clip.GetOrCreatePositionTrack(0).AddKeyframe(0.0f, new Float3(0, 2, 0));
        clip.GetOrCreatePositionTrack(0).AddKeyframe(1.0f, new Float3(0, 2, 0));

        using Scene level = new Scene("rest");
        MeshComponentManager meshes = level.AddSystem<MeshComponentManager>();
        AnimationScene.AddAnimationSceneManagers(level);
        EntityHandle body = level.CreateEntity("Body");
        _ = meshes.Add(body);
        SkeletalAnimationComponentManager animators =
            level.GetSystem<SkeletalAnimationComponentManager>()!;
        ref SkeletalAnimationComponent animator = ref animators.Add(body);
        animator.Skeleton.SetDirect(skeleton);
        animator.Clip.SetDirect(clip);

        level.SetSimulationEnabled(false);
        level.Update(0.5f);
        Assert.True(level.FindSkinningPalette(body, out SkinningPalette palette));
        Assert.Equal(1, palette.BoneCount);
        Float3 rest = Moved(Float4x4.RotationX(-HalfPi));
        Assert.True(IsNear(Moved(palette.Current.Span[0]).Y, rest.Y));
        Assert.True(IsNear(Moved(palette.Current.Span[0]).Z, rest.Z));
        AnimationPlayer? player = animators.Get(body).Player;
        Assert.NotNull(player);

        // The clip waits for the simulation.
        Assert.Null(player.CurrentClip);
        Assert.True(IsNear(player.CurrentTime, 0.0f));

        // Simulating, the clip plays: the bone lifts by two.
        level.SetSimulationEnabled(true);
        level.Update(0.25f);
        Assert.Same(clip, player.CurrentClip);
        Assert.True(IsNear(Moved(PosedBone(level, body)).Y, rest.Y + 2.0f));
    }

    [Fact]
    public void AnAnimatorWithNoClipFeedsTheRestPoseWhileSimulatingToo()
    {
        Skeleton skeleton = TurnedRig();
        using Scene level = new Scene("rest");
        MeshComponentManager meshes = level.AddSystem<MeshComponentManager>();
        AnimationScene.AddAnimationSceneManagers(level);
        EntityHandle body = level.CreateEntity("Body");
        _ = meshes.Add(body);
        level.GetSystem<SkeletalAnimationComponentManager>()!.Add(body).Skeleton
            .SetDirect(skeleton);
        level.Update(0.5f);
        Assert.True(IsPosed(level, body));
        Assert.True(IsNear(Moved(PosedBone(level, body)).Y,
            Moved(Float4x4.RotationX(-HalfPi)).Y));
    }

    [Fact]
    public void AGraphPlayerStartsInTheRigsRestPoseFedWhileTheSceneStandsStill()
    {
        Skeleton skeleton = TurnedRig();
        skeleton.Bones[0].LocalBindPose.Position = new Float3(0, 3, 0);
        AnimationGraph graph = new AnimationGraph();

        using Scene level = new Scene("rest");
        MeshComponentManager meshes = level.AddSystem<MeshComponentManager>();
        AnimationScene.AddAnimationSceneManagers(level);
        EntityHandle body = level.CreateEntity("Body");
        _ = meshes.Add(body);
        ref AnimationGraphComponent component =
            ref level.GetSystem<AnimationGraphComponentManager>()!.Add(body);
        component.Skeleton.SetDirect(skeleton);
        component.Graph.SetDirect(graph);
        level.SetSimulationEnabled(false);
        level.Update(0.5f);
        Assert.True(IsPosed(level, body));

        // Its rest position (three up) under the turn, not the identity a default pose gives.
        Assert.True(IsNear(Moved(PosedBone(level, body)).Y,
            Moved(Float4x4.RotationX(-HalfPi)).Y + 3.0f));
    }

    /// A mesh whose animator is removed draws static, never the animator's freed matrices: the
    /// mesh held its player's pointers, and the player went with the animator.
    [Fact]
    public void AMeshWhoseAnimatorIsRemovedDrawsStatic()
    {
        Skeleton skeleton = TurnedRig();
        StaticMesh quad = Primitives.Quad();
        using Scene level = new Scene("removed");
        MeshComponentManager meshes = level.AddSystem<MeshComponentManager>();
        AnimationScene.AddAnimationSceneManagers(level);
        EntityHandle body = level.CreateEntity("Body");
        meshes.Add(body).Mesh.SetDirect(quad);
        SkeletalAnimationComponentManager animators =
            level.GetSystem<SkeletalAnimationComponentManager>()!;
        animators.Add(body).Skeleton.SetDirect(skeleton);
        level.Update(0.5f);
        Assert.True(IsPosed(level, body));
        using (ExtractedScene posed = new ExtractedScene())
        {
            RenderExtract.ExtractSceneInto(level, posed);
            Assert.Equal(1, posed.Size);
            Assert.False(((MeshRenderData)posed.Items[0]!).BoneMatrices.IsEmpty);
        }

        // Its player, and the matrices, go with it.
        animators.RemoveComponent(body);
        Assert.False(IsPosed(level, body));
        using ExtractedScene still = new ExtractedScene();
        RenderExtract.ExtractSceneInto(level, still);
        Assert.Equal(1, still.Size);
        MeshRenderData data = (MeshRenderData)still.Items[0]!;
        Assert.True(data.BoneMatrices.IsEmpty);
        Assert.Equal(0, data.BoneCount);
    }

    /// One bone at the origin whose inverse bind turns a quarter about X: the palette at rest is
    /// that turn, what stands a Z up FBX mesh upright.
    private static Skeleton TurnedRig()
    {
        Skeleton skeleton = new Skeleton(1);
        skeleton.Bones[0].Index = 0;
        skeleton.Bones[0].ParentIndex = -1;
        skeleton.Bones[0].InverseBindPose = Float4x4.RotationX(-HalfPi);
        skeleton.FindRootBones();
        skeleton.BuildChildIndices();
        return skeleton;
    }

    private static Float3 Moved(Float4x4 m) => TransformPoint(new Float3(0, 0, 1), m);

    /// Whether something poses `mesh`, as drawing asks.
    private static bool IsPosed(Scene level, EntityHandle mesh) =>
        level.FindSkinningPalette(mesh, out _);

    /// The first bone's matrix `mesh` is posed with, as drawing asks for it.
    private static Float4x4 PosedBone(Scene level, EntityHandle mesh)
    {
        Assert.True(level.FindSkinningPalette(mesh, out SkinningPalette palette));
        return palette.Current.Span[0];
    }
}
