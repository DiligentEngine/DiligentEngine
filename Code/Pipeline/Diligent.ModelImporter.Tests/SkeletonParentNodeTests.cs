using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Animation.Resource;
using Diligent.Core;
using Diligent.Models;
using Xunit;

namespace Diligent.ModelImporter.Tests;

/// The node a skeleton hangs from, which the prefab puts skinned meshes under at identity: it must
/// be the node the joints hang from, an armature object, not a joint.
[Collection("ModelImporter")]
public sealed class SkeletonParentNodeTests
{
    [Fact]
    public void TheSkeletonsParentNodeIsTheSkinsRootJointsParent()
    {
        Models.Model model = new Models.Model();
        int scene = Bone(model, "Scene", -1);
        int armature = Bone(model, "Armature", scene);
        int hips = Bone(model, "Hips", armature);
        int spine = Bone(model, "Spine", hips);
        _ = Bone(model, "Body", armature);

        // Joints listed child first: the root is found by its parent, not by its place in the list.
        ModelSkin skin = new ModelSkin();
        skin.AddJoint(spine, Float4x4.Identity());
        skin.AddJoint(hips, Float4x4.Identity());
        Assert.Equal(armature,
            AnimConvert.SkeletonParentNode(model,
                CollectionsMarshal.AsSpan(Joints(model, skin))));

        // A root joint at the top of the file has no parent node: the scene root (-1).
        ModelSkin top = new ModelSkin();
        top.AddJoint(scene, Float4x4.Identity());
        top.AddJoint(armature, Float4x4.Identity());
        Assert.Equal(-1, AnimConvert.SkeletonParentNode(model,
            CollectionsMarshal.AsSpan(Joints(model, top))));

        // No joints: unknown (-2), and the prefab keeps the file's placement.
        ModelSkin empty = new ModelSkin();
        Assert.Equal(-2, AnimConvert.SkeletonParentNode(model,
            CollectionsMarshal.AsSpan(Joints(model, empty))));
    }

    /// One authoring tool hangs a skeleton from a helper bone with no vertices of its own and
    /// animates it with the pose (a creature bobbing as it idles). Left outside the skeleton, as an
    /// armature object is, the bob was a model track the pose never played.
    [Fact]
    public void ABoneTheSkinsJointsHangFromJoinsTheSkeletonItsAnimationPlayedAnEmptyOneDoesNot()
    {
        foreach (bool helperIsBone in new[] { true, false })
        {
            Models.Model model = new Models.Model();
            int root = Bone(model, "300024", -1, false);
            int dummy = Bone(model, "Dummy001", root, helperIsBone);
            int spine = Bone(model, "Bone001", dummy, true);
            int arm = Bone(model, "Bone002", spine, true);
            ModelSkin skin = new ModelSkin();
            skin.AddJoint(spine, Float4x4.Identity());
            skin.AddJoint(arm, Float4x4.Identity());

            ModelAnimation idle = new ModelAnimation
            {
                Duration = 1.0f,
            };
            AnimationChannel bob = new AnimationChannel
            {
                TargetBone = dummy,
                Path = AnimationPath.Translation,
            };
            bob.AddKeyframe(0.0f, new Float4(0.0f, 1.0f, 0.0f, 0.0f));
            bob.AddKeyframe(1.0f, new Float4(0.0f, 1.6f, 0.0f, 0.0f));
            idle.AddChannel(bob);
            AnimationChannel wave = new AnimationChannel
            {
                TargetBone = arm,
                Path = AnimationPath.Rotation,
            };
            wave.AddKeyframe(0.0f, new Float4(0.0f, 0.0f, 0.0f, 1.0f));
            idle.AddChannel(wave);

            List<int> joints = Joints(model, skin);
            Dictionary<int, int> boneToJoint = [];
            AnimConvert.BuildBoneToJoint(CollectionsMarshal.AsSpan(joints), boneToJoint);
            SkeletonSource skeleton = new SkeletonSource();
            AnimConvert.SkeletonFromModel(model, skin, CollectionsMarshal.AsSpan(joints),
                boneToJoint, skeleton);
            int hangsFrom = AnimConvert.SkeletonParentNode(model,
                CollectionsMarshal.AsSpan(joints));
            AnimationClipSource clip = new AnimationClipSource();
            AnimConvert.ClipFromModel(idle, boneToJoint, "idle", clip, hangsFrom);
            Assert.Equal(2, clip.TrackBone.Count);
            if (helperIsBone)
            {
                // Appended after the skin's joints (no vertex's joint index moves), the skin's root
                // joint under it, the mesh's placement node above it, and its bob a track of the
                // pose.
                Assert.Equal(3, joints.Count);
                Assert.Equal(dummy, joints[2]);
                Assert.Equal("Dummy001", skeleton.BoneName[2]);
                Assert.Equal(2, skeleton.ParentIndex[0]);
                Assert.Equal(-1, skeleton.ParentIndex[2]);
                Assert.Equal(root, hangsFrom);
                Assert.Equal(2, clip.TrackBone[0]);
            }
            else
            {
                // An empty node: the node the skeleton hangs from, its channel the clip's model
                // track.
                Assert.Equal(2, joints.Count);
                Assert.Equal(-1, skeleton.ParentIndex[0]);
                Assert.Equal(dummy, hangsFrom);
                Assert.Equal(-1, clip.TrackBone[0]);
            }

            Assert.True(clip.TrackBone[1] == 1, "the arm, wherever the helper went");
        }
    }

    /// A rig whose second spine bone carries no vertices: the skin's joints are the pelvis and the
    /// ribcage, with the spine between them. Left out, the ribcage rooted a skeleton of its own and
    /// the upper body ignored the spine's rest and its sway.
    [Fact]
    public void ABoneBetweenTwoJointsThatNoVertexIsBoundToJoinsTheSkeletonItsAnimationPlayed()
    {
        Models.Model model = new Models.Model();
        int pelvis = Bone(model, "RigPelvis", -1, true);
        int spine1 = Bone(model, "RigSpine1", pelvis, true);
        int spine2 = Bone(model, "RigSpine2", spine1, true);
        int ribcage = Bone(model, "RigRibcage", spine2, true);
        int head = Bone(model, "RigHead", ribcage, true);
        int apart = Bone(model, "Apart", -1, true);

        // A joint under a node the skeleton does not reach.
        int tail = Bone(model, "RigTail", apart, true);
        ModelSkin skin = new ModelSkin();
        skin.AddJoint(pelvis, Float4x4.Identity());
        skin.AddJoint(ribcage, Float4x4.Identity());
        skin.AddJoint(head, Float4x4.Identity());
        skin.AddJoint(tail, Float4x4.Identity());

        ModelAnimation idle = new ModelAnimation
        {
            Duration = 1.0f,
        };
        AnimationChannel sway = new AnimationChannel
        {
            TargetBone = spine2,
            Path = AnimationPath.Rotation,
        };
        sway.AddKeyframe(0.0f, new Float4(0.0f, 0.0f, 0.0f, 1.0f));
        sway.AddKeyframe(1.0f, new Float4(0.0f, 0.0f, 0.38f, 0.92f));
        idle.AddChannel(sway);

        List<int> joints = Joints(model, skin);
        Assert.True(joints.Count == 6,
            "the skin's four (no vertex's joint index moves), then the spine, parents first");
        Assert.Equal(pelvis, joints[0]);
        Assert.Equal(tail, joints[3]);
        Assert.Equal(spine1, joints[4]);
        Assert.Equal(spine2, joints[5]);
        Dictionary<int, int> boneToJoint = [];
        AnimConvert.BuildBoneToJoint(CollectionsMarshal.AsSpan(joints), boneToJoint);
        SkeletonSource skeleton = new SkeletonSource();
        AnimConvert.SkeletonFromModel(model, skin, CollectionsMarshal.AsSpan(joints),
            boneToJoint, skeleton);
        Assert.True(skeleton.ParentIndex[4] == 0, "spine 1 under the pelvis");
        Assert.True(skeleton.ParentIndex[5] == 4, "spine 2 under spine 1");
        Assert.True(skeleton.ParentIndex[1] == 5, "the ribcage under spine 2, not a root");
        Assert.True(skeleton.ParentIndex[2] == 1, "the head under the ribcage");
        Assert.True(skeleton.ParentIndex[3] < 0,
            "the tail's chain never reaches the skeleton: a root, as before");
        AnimationClipSource clip = new AnimationClipSource();
        AnimConvert.ClipFromModel(idle, boneToJoint, "idle", clip,
            AnimConvert.SkeletonParentNode(model, CollectionsMarshal.AsSpan(joints)));
        Assert.Single(clip.TrackBone);
        Assert.True(clip.TrackBone[0] == 5, "the spine's sway is a track of the pose");
    }

    /// One rig animates a weapon's prop node with the hand; the file does not make it a bone and no
    /// vertex is bound to it. Left outside the skeleton, its channels were dropped and the weapon
    /// rode the pelvis.
    [Fact]
    public void TheNodeAnUnskinnedMeshHangsUnderJoinsTheSkeletonItsAnimationPlayed()
    {
        Models.Model model = new Models.Model();
        for (int i = 0; i < 4; i++)
        {
            // No joints or weights: unskinned.
            _ = model.AddMesh(new ModelMesh());
        }

        int root = Bone(model, "100001", -1, false);
        int bip = Bone(model, "Bip001", root, true);
        int hand = Bone(model, "Bip001 R Hand", bip, true);

        // Not a file bone.
        int prop = Bone(model, "Bip001 Prop1", bip, false);

        // The node the weapon hangs under.
        int grip = Bone(model, "Grip", prop, false);
        _ = Bone(model, "Weapon", grip, false, 1);

        // A node the skeleton does not reach.
        int apart = Bone(model, "Stand", root, false);
        _ = Bone(model, "Banner", apart, false, 2);

        // Under a joint already: nothing to add.
        _ = Bone(model, "Hilt", hand, false, 3);
        ModelSkin skin = new ModelSkin();
        skin.AddJoint(bip, Float4x4.Identity());
        skin.AddJoint(hand, Float4x4.Identity());

        ModelAnimation swing = new ModelAnimation
        {
            Duration = 1.0f,
        };
        AnimationChannel lift = new AnimationChannel
        {
            TargetBone = prop,
            Path = AnimationPath.Translation,
        };
        lift.AddKeyframe(0.0f, new Float4(0.0f, 0.0f, 0.0f, 0.0f));
        lift.AddKeyframe(1.0f, new Float4(0.0f, 1.0f, 0.0f, 0.0f));
        swing.AddChannel(lift);

        List<int> joints = Joints(model, skin);
        Assert.True(joints.Count == 4,
            "the skin's two, then the prop and the grip; not the stand");
        Assert.Equal(bip, joints[0]);
        Assert.Equal(hand, joints[1]);
        Assert.Equal(prop, joints[2]);
        Assert.Equal(grip, joints[3]);
        Dictionary<int, int> boneToJoint = [];
        AnimConvert.BuildBoneToJoint(CollectionsMarshal.AsSpan(joints), boneToJoint);
        SkeletonSource skeleton = new SkeletonSource();
        AnimConvert.SkeletonFromModel(model, skin, CollectionsMarshal.AsSpan(joints),
            boneToJoint, skeleton);
        Assert.Equal("Bip001 Prop1", skeleton.BoneName[2]);
        Assert.True(skeleton.ParentIndex[2] == 0, "under the pelvis's joint");
        AnimationClipSource clip = new AnimationClipSource();
        AnimConvert.ClipFromModel(swing, boneToJoint, "swing", clip,
            AnimConvert.SkeletonParentNode(model, CollectionsMarshal.AsSpan(joints)));
        Assert.Single(clip.TrackBone);
        Assert.True(clip.TrackBone[0] == 2, "the prop's swing is a track of the pose");
    }

    private static int Bone(Models.Model model, string name, int parent, bool isBone = false,
        int mesh = -1)
    {
        ModelBone bone = new ModelBone
        {
            Name = name,
            ParentIndex = parent,
            IsSkeletonBone = isBone,
            MeshIndex = mesh,
        };
        return model.AddBone(bone);
    }

    private static List<int> Joints(Models.Model model, ModelSkin skin)
    {
        List<int> joints = [];
        AnimConvert.SkeletonJoints(model, skin, joints);
        return joints;
    }
}
