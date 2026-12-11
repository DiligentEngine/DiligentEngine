using System;
using Diligent.Animation;
using Diligent.Core;
using Diligent.Engine.Render;
using Diligent.Scenes;
using Xunit;
using static Diligent.Engine.Animation.Tests.Near;

namespace Diligent.Engine.Animation.Tests;

/// Bone attachments: an entity that follows one bone of the animator above it (a weapon in a
/// hand), its children riding along, while the scene runs. Standing still it stays where its node
/// put it (the rest pose's place); an unknown bone leaves it there.
public sealed class BoneAttachmentTests
{
    [Fact]
    public void AnEntityFollowsItsBoneWhileTheSceneRunsItsChildrenAlong()
    {
        using Stage stage = new Stage("Hand");
        stage.Level.Update(1.0f / 30.0f);

        // The root bone slid two along X, so the hand stands at 12,1,0 in the world, the sword at
        // 12,1,1.
        Float3 hand = Position(stage.Level.GetWorldMatrix(stage.Hand));
        Assert.True(IsNear(hand.X, 12.0f));
        Assert.True(IsNear(hand.Y, 1.0f));
        Float3 sword = Position(stage.Level.GetWorldMatrix(stage.Sword));
        Assert.True(IsNear(sword.X, 12.0f));
        Assert.True(IsNear(sword.Z, 1.0f));
        Assert.Equal(BoneAttachmentStatus.Following,
            stage.Attachments.Get(stage.Hand).Runtime!.Status);

        // The character moves: the hand comes along the same frame.
        stage.Level.SetLocalTransform(stage.Root,
            new Transform(new Float3(20, 0, 0), Quaternion.Identity, new Float3(1, 1, 1)));
        stage.Level.Update(1.0f / 30.0f);
        Assert.True(IsNear(Position(stage.Level.GetWorldMatrix(stage.Hand)).X, 22.0f));
    }

    [Fact]
    public void StandingStillOrNamingNoBoneItStaysWhereItsNodePutIt()
    {
        using (Stage still = new Stage("Hand"))
        {
            still.Level.SetSimulationEnabled(false);
            still.Level.Update(1.0f / 30.0f);
            Assert.True(IsNear(Position(still.Level.GetWorldMatrix(still.Hand)).X, 10.0f));
        }

        using Stage unknown = new Stage("Tail");
        unknown.Level.Update(1.0f / 30.0f);
        Assert.True(IsNear(Position(unknown.Level.GetWorldMatrix(unknown.Hand)).X, 10.0f));
        Assert.Equal(BoneAttachmentStatus.UnknownBone,
            unknown.Attachments.Get(unknown.Hand).Runtime!.Status);
    }

    private static Float3 Position(Float4x4 m) => new Float3(m.M[3][0], m.M[3][1], m.M[3][2]);

    /// A character moved ten along X: an animator on its root playing a clip that slides the root
    /// bone two along X; a hand bone one above it; the hand's node with an attachment, a sword one
    /// along Z under it; the skinned body (the model entity) under the root at identity.
    private sealed class Stage : IDisposable
    {
        public Stage(string bone)
        {
            Skeleton.Bones[0].Index = 0;
            Skeleton.Bones[0].ParentIndex = -1;
            Skeleton.Bones[0].Name = "Root";
            Skeleton.Bones[1].Index = 1;
            Skeleton.Bones[1].ParentIndex = 0;
            Skeleton.Bones[1].Name = "Hand";
            Skeleton.Bones[1].LocalBindPose.Position = new Float3(0, 1, 0);
            Skeleton.BuildNameMap();
            Skeleton.FindRootBones();
            Skeleton.BuildChildIndices();
            Skeleton.ComputeInverseBindPoses();
            Clip.GetOrCreatePositionTrack(0).AddKeyframe(0.0f, new Float3(2, 0, 0));
            Clip.GetOrCreatePositionTrack(0).AddKeyframe(1.0f, new Float3(2, 0, 0));

            _ = Level.AddSystem<MeshComponentManager>();
            AnimationScene.AddAnimationSceneManagers(Level);
            Root = Level.CreateEntity("Knight");
            Level.SetLocalTransform(Root,
                new Transform(new Float3(10, 0, 0), Quaternion.Identity, new Float3(1, 1, 1)));
            EntityHandle body = Level.CreateEntity("Body");
            Level.SetParent(body, Root);
            ref SkeletalAnimationComponent animator =
                ref Level.GetSystem<SkeletalAnimationComponentManager>()!.Add(Root);
            animator.Skeleton.SetDirect(Skeleton);
            animator.Clip.SetDirect(Clip);
            animator.MeshEntities!.Add(new EntityRef(Level.GetEntityId(body)));

            Hand = Level.CreateEntity("Hand");
            Level.SetParent(Hand, Root);
            Level.SetLocalTransform(Hand,
                new Transform(new Float3(0, 1, 0), Quaternion.Identity, new Float3(1, 1, 1)));
            Attachments.Add(Hand).Bone = bone;
            Sword = Level.CreateEntity("Sword");
            Level.SetParent(Sword, Hand);
            Level.SetLocalTransform(Sword,
                new Transform(new Float3(0, 0, 1), Quaternion.Identity, new Float3(1, 1, 1)));
            Level.UpdateTransforms();
        }

        public Skeleton Skeleton { get; } = new Skeleton(2);

        public AnimationClip Clip { get; } = new AnimationClip("Slide", 1.0f, true);

        public Scene Level { get; } = new Scene("attach");

        public EntityHandle Root { get; }

        public EntityHandle Hand { get; }

        public EntityHandle Sword { get; }

        public BoneAttachmentComponentManager Attachments =>
            Level.GetSystem<BoneAttachmentComponentManager>()!;

        /// The scene first: its animator borrows the skeleton and the clip.
        public void Dispose() => Level.Dispose();
    }
}
