using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Animation;
using Diligent.Animation.Resource;
using Diligent.Core;
using Diligent.Models;

namespace Diligent.ModelImporter;

/// A loaded model's skin and animations into the cooked animation sources.
///
/// Everything here is remapped from the model's BONE indices into the skeleton's JOINT indices: the
/// skin's joints in its order, then the bones they hang from (SkeletonJoints), are what the
/// skeleton and every animation track are keyed by.
internal static class AnimConvert
{
    /// The skeleton's joints, as model bone indices, into `outJoints`: the skin's, in its order (a
    /// skinned vertex's joint indices address them), then each node the skeleton hangs from while
    /// the file makes it a bone (ModelBone.IsSkeletonBone). One authoring tool hangs a skeleton from
    /// a helper bone with no vertices of its own, and animates it with the pose (a creature's bob):
    /// it is a joint, its channels played. An empty node above (another tool's armature object,
    /// whose animation is the character's travel) stays outside: the node the skeleton hangs from,
    /// its channels the clip's model tracks. Then the bones between a joint and the skeleton above
    /// it: a bone no vertex is bound to, between two that are (a spine bone under the ribcage, a
    /// neck under the head), is not among the skin's joints, so without it the joint under it rooted
    /// a skeleton of its own and its pose left out the bone's rest and animation. Then the node each
    /// unskinned mesh hangs under, with the nodes between it and the skeleton, when its chain
    /// reaches the skeleton: a rig animates a weapon's prop node with the hand (the file does not
    /// make it a bone), and no vertex is bound to it, so without it the clip's prop channels were
    /// dropped and the weapon's bone attachment rode the pelvis. Each is appended after the skin's
    /// joints, so no vertex's joint index moves.
    public static void SkeletonJoints(Models.Model model, ModelSkin skin, List<int> outJoints)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(skin);
        ArgumentNullException.ThrowIfNull(outJoints);

        outJoints.Clear();
        foreach (int joint in skin.Joints)
        {
            outJoints.Add(joint);
        }

        ReadOnlySpan<ModelBone> bones = model.Bones;

        // A malformed cycle cannot loop for ever.
        for (int guard = 0; guard < bones.Length; guard++)
        {
            int hang = JointsParentNode(model, CollectionsMarshal.AsSpan(outJoints));
            if ((hang < 0) || (hang >= bones.Length) || (bones[hang] == null)
                || !bones[hang].IsSkeletonBone)
            {
                break;
            }

            outJoints.Add(hang);
        }

        ReadOnlySpan<ModelMesh> meshes = model.Meshes;
        List<int> chain = [];

        // Each chain from a joint up to the skeleton joins, parents first, when it reaches the
        // skeleton; one that does not (a second root under the file's node) stays as it is.
        for (int j = 0; j < outJoints.Count; j++)
        {
            int joint = outJoints[j];
            if (!Valid(bones, joint))
            {
                continue;
            }

            int parent = bones[joint].ParentIndex;
            if (!Valid(bones, parent) || outJoints.Contains(parent))
            {
                continue;
            }

            chain.Clear();
            int up = parent;
            for (int guard = 0;
                Valid(bones, up) && !outJoints.Contains(up) && (guard <= bones.Length); guard++)
            {
                chain.Add(up);
                up = bones[up].ParentIndex;
            }

            if (!Valid(bones, up) || !outJoints.Contains(up))
            {
                continue;
            }

            for (int i = chain.Count - 1; i >= 0; i--)
            {
                outJoints.Add(chain[i]);
            }
        }

        foreach (ModelBone node in bones)
        {
            // No mesh, or a skinned one: the palette moves it (a skin with no weights does not, so
            // a mesh is judged by its vertices, not by its node's skin index).
            if ((node == null) || (node.MeshIndex < 0) || (node.MeshIndex >= meshes.Length)
                || ModelCook.IsSkinned(meshes[node.MeshIndex]))
            {
                continue;
            }

            // The node it hangs under.
            int carrier = node.ParentIndex;
            if (!Valid(bones, carrier) || outJoints.Contains(carrier))
            {
                continue;
            }

            // The nodes from it up to the skeleton, joined parents first; none when it hangs apart.
            chain.Clear();
            int up = carrier;
            for (int guard = 0;
                Valid(bones, up) && !outJoints.Contains(up) && (guard <= bones.Length); guard++)
            {
                chain.Add(up);
                up = bones[up].ParentIndex;
            }

            if (!Valid(bones, up))
            {
                continue;
            }

            for (int i = chain.Count - 1; i >= 0; i--)
            {
                outJoints.Add(chain[i]);
            }
        }

        static bool Valid(ReadOnlySpan<ModelBone> bones, int bone) =>
            (bone >= 0) && (bone < bones.Length) && (bones[bone] != null);
    }

    /// The model's bone indices to the skeleton's joint indices (`joints`' order, SkeletonJoints). A
    /// bone not among them has no entry at all.
    public static void BuildBoneToJoint(ReadOnlySpan<int> joints, Dictionary<int, int> outMap)
    {
        ArgumentNullException.ThrowIfNull(outMap);

        outMap.Clear();
        for (int j = 0; j < joints.Length; j++)
        {
            outMap[joints[j]] = j;
        }
    }

    /// The model node the skeleton hangs from: the node above its joints (SkeletonJoints), minus one
    /// the scene root, minus two no joints. Its channels are the clip's model tracks.
    public static int SkeletonParentNode(Models.Model model, ReadOnlySpan<int> joints) =>
        JointsParentNode(model, joints);

    /// The model node the joints `joints` hang from: the parent of their first root (a joint whose
    /// parent is not among them), minus one when that root has no parent, minus two with no joints.
    /// Several roots under different nodes take the first root's: the skeleton has one model space.
    public static int JointsParentNode(Models.Model model, ReadOnlySpan<int> joints)
    {
        ArgumentNullException.ThrowIfNull(model);

        ReadOnlySpan<ModelBone> bones = model.Bones;
        foreach (int joint in joints)
        {
            if ((joint < 0) || (joint >= bones.Length) || (bones[joint] == null))
            {
                continue;
            }

            int parent = bones[joint].ParentIndex;
            if ((parent < 0) || (parent >= bones.Length))
            {
                return -1;
            }

            bool among = false;
            foreach (int other in joints)
            {
                among = among || (other == parent);
            }

            if (!among)
            {
                return parent;
            }
        }

        return -2;
    }

    /// A skeleton from a skin's skeleton joints (SkeletonJoints): one bone per joint, in their
    /// order, with each local bind pose taken from the model's bone, the inverse bind from the skin
    /// (identity for a bone the skin's joints hang from: no vertex is bound to it), and the parent
    /// remapped into joint space.
    public static void SkeletonFromModel(Models.Model model, ModelSkin skin, ReadOnlySpan<int> joints,
        Dictionary<int, int> boneToJoint, SkeletonSource outSource)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(skin);
        ArgumentNullException.ThrowIfNull(boneToJoint);
        ArgumentNullException.ThrowIfNull(outSource);

        outSource.Name = "skeleton";

        ReadOnlySpan<Float4x4> inverseBinds = skin.InverseBindMatrices;
        ReadOnlySpan<ModelBone> bones = model.Bones;

        for (int j = 0; j < joints.Length; j++)
        {
            int boneIndex = joints[j];
            ModelBone? bone = ((boneIndex >= 0) && (boneIndex < bones.Length))
                ? bones[boneIndex]
                : null;

            outSource.BoneName.Add((bone != null) ? bone.Name : string.Empty);

            int parentJoint = -1;
            if ((bone != null) && (bone.ParentIndex >= 0)
                && boneToJoint.TryGetValue(bone.ParentIndex, out int mapped))
            {
                parentJoint = mapped;
            }

            outSource.ParentIndex.Add(parentJoint);

            outSource.Translation.Add((bone != null) ? bone.Translation : new Float3(0, 0, 0));
            outSource.Rotation.Add((bone != null) ? bone.Rotation : Quaternion.Identity);
            outSource.Scale.Add((bone != null) ? bone.Scale : new Float3(1, 1, 1));
            outSource.InverseBindPose.Add((j < inverseBinds.Length)
                ? inverseBinds[j]
                : Float4x4.Identity());
        }
    }

    /// A clip from a model animation: each channel becomes a dense track keyed by JOINT index. A
    /// channel on `modelNode` (the node the skeleton hangs from: an armature object) becomes a MODEL
    /// track, bone minus one: the pose never plays it, and root motion may take the armature's
    /// travel from it. Other channels on bones outside the skin, and morph weight channels, are
    /// skipped.
    public static void ClipFromModel(ModelAnimation animation, Dictionary<int, int> boneToJoint,
        string name, AnimationClipSource outSource, int modelNode = -2)
    {
        ArgumentNullException.ThrowIfNull(animation);
        ArgumentNullException.ThrowIfNull(boneToJoint);
        ArgumentNullException.ThrowIfNull(outSource);

        outSource.Name = name;
        outSource.Duration = animation.Duration;
        // A model file does not say: a clip plays once unless its import or its page says it
        // loops, so a death or an attack does not repeat.
        outSource.IsLooping = false;

        foreach (AnimationChannel channel in animation.Channels)
        {
            if (channel == null)
            {
                continue;
            }

            if (!boneToJoint.TryGetValue(channel.TargetBone, out int joint))
            {
                // A bone not in this skin, unless it is the armature node: a model track.
                if ((modelNode < 0) || (channel.TargetBone != modelNode))
                {
                    continue;
                }

                joint = -1;
            }

            TrackKind kind;
            switch (channel.Path)
            {
                case AnimationPath.Translation:
                    kind = TrackKind.Position;
                    break;
                case AnimationPath.Rotation:
                    kind = TrackKind.Rotation;
                    break;
                case AnimationPath.Scale:
                    kind = TrackKind.Scale;
                    break;
                default:
                    // A morph weight channel, which nothing plays.
                    continue;
            }

            InterpolationMode interpolation = InterpolationMode.Linear;
            if (channel.Interpolation == AnimationInterpolation.Step)
            {
                interpolation = InterpolationMode.Step;
            }
            else if (channel.Interpolation == AnimationInterpolation.CubicSpline)
            {
                interpolation = InterpolationMode.CubicSpline;
            }

            ReadOnlySpan<AnimationKeyframe> keys = channel.Keyframes;
            outSource.TrackBone.Add(joint);
            outSource.TrackKindValue.Add((byte)kind);
            outSource.TrackInterp.Add((byte)interpolation);
            outSource.TrackStart.Add((uint)outSource.KeyTime.Count);
            outSource.TrackCount.Add((uint)keys.Length);

            for (int k = 0; k < keys.Length; k++)
            {
                outSource.KeyTime.Add(keys[k].Time);

                // The first three components for a position or a scale, all four for a rotation,
                // which is the layout the reader unpacks by kind.
                outSource.KeyValue.Add(keys[k].Value);
                outSource.KeyInTangent.Add(keys[k].InTangent);
                outSource.KeyOutTangent.Add(keys[k].OutTangent);
            }
        }

        // Tangents are kept only for a clip with a cubic track (the rest are zero, unread).
        bool cubic = false;
        foreach (byte interp in outSource.TrackInterp)
        {
            cubic |= interp == (byte)InterpolationMode.CubicSpline;
        }

        if (!cubic)
        {
            outSource.KeyInTangent.Clear();
            outSource.KeyOutTangent.Clear();
        }
    }
}
