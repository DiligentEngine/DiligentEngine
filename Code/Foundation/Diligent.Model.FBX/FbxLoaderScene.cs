using Diligent.Core;
using Diligent.Models;
using Ufbx;

using static Ufbx.UfbxNative;

namespace Diligent.Model.FBX;

/// Nodes, skins and baked animations.
public sealed unsafe partial class FbxLoader
{
    // ------------------------------------------------------------------ nodes

    private void LoadNodes(Diligent.Models.Model model)
    {
        // Bones first, parents after: a node's parent can appear later in the file.
        for (int i = 0; i < (int)m_scene->nodes.count; i++)
        {
            ufbx_node* node = m_scene->nodes.data[i];
            ModelBone bone = new ModelBone { Name = FromUfbx(node->element.name) };

            // ufbx has already decomposed the local transform, including the Euler order and the
            // pre and post rotations FBX carries separately.
            ufbx_transform t = node->local_transform;
            bone.Translation = new Float3((float)t.translation.x, (float)t.translation.y,
                (float)t.translation.z);
            bone.Rotation = new Quaternion((float)t.rotation.x, (float)t.rotation.y,
                (float)t.rotation.z, (float)t.rotation.w);
            bone.Scale = new Float3((float)t.scale.x, (float)t.scale.y, (float)t.scale.z);
            bone.UpdateLocalTransform();

            if (node->mesh is not null)
            {
                if (m_meshToIndex.TryGetValue(node->mesh->element.typed_id, out int meshIndex))
                {
                    bone.MeshIndex = meshIndex;
                }
            }

            // A limb or root node of the file's skeleton (ufbx's bone attribute), not an empty.
            bone.IsSkeletonBone = node->bone is not null;

            m_nodeToBone[node->element.typed_id] = model.AddBone(bone);
        }

        for (int i = 0; i < (int)m_scene->nodes.count; i++)
        {
            ufbx_node* node = m_scene->nodes.data[i];
            if (node->parent is null)
            {
                continue;
            }

            if (m_nodeToBone.TryGetValue(node->parent->element.typed_id, out int parentIndex)
                && m_nodeToBone.TryGetValue(node->element.typed_id, out int selfIndex))
            {
                model.Bones[selfIndex].ParentIndex = parentIndex;
            }
        }
    }

    // ------------------------------------------------------------------ skins

    private void LoadSkins(Diligent.Models.Model model)
    {
        for (int i = 0; i < (int)m_scene->skin_deformers.count; i++)
        {
            ufbx_skin_deformer* source = m_scene->skin_deformers.data[i];
            ModelSkin skin = new ModelSkin { Name = FromUfbx(source->element.name) };

            for (int j = 0; j < (int)source->clusters.count; j++)
            {
                ufbx_skin_cluster* cluster = source->clusters.data[j];
                if ((cluster is null) || (cluster->bone_node is null))
                {
                    continue;
                }

                if (!m_nodeToBone.TryGetValue(cluster->bone_node->element.typed_id,
                    out int jointIndex))
                {
                    continue;
                }

                // geometry_to_bone IS the inverse bind matrix: it takes a vertex from the mesh's
                // space into the bone's, which is what skinning multiplies by.
                Float4x4 inverseBind = ConvertMatrix(cluster->geometry_to_bone);
                skin.AddJoint(jointIndex, inverseBind);

                // Also onto the bone, so skinning code that walks bones rather than the skin has
                // it to hand.
                if (jointIndex < model.Bones.Length)
                {
                    model.Bones[jointIndex].InverseBindMatrix = inverseBind;
                }
            }

            m_skinToIndex[source->element.typed_id] = model.AddSkin(skin);
        }

        // The bones were built before the skins existed, so their skin indices are filled in now.
        for (int i = 0; i < (int)m_scene->nodes.count; i++)
        {
            ufbx_node* node = m_scene->nodes.data[i];
            if ((node->mesh is null) || (node->mesh->skin_deformers.count == 0))
            {
                continue;
            }

            ufbx_skin_deformer* deformer = node->mesh->skin_deformers.data[0];
            if (m_skinToIndex.TryGetValue(deformer->element.typed_id, out int skinIndex)
                && m_nodeToBone.TryGetValue(node->element.typed_id, out int boneIndex))
            {
                model.Bones[boneIndex].SkinIndex = skinIndex;
            }
        }
    }

    // ------------------------------------------------------------- animations

    private void LoadAnimations(Diligent.Models.Model model)
    {
        for (int i = 0; i < (int)m_scene->anim_stacks.count; i++)
        {
            ufbx_anim_stack* stack = m_scene->anim_stacks.data[i];
            ModelAnimation animation = new ModelAnimation
            {
                Name = FromUfbx(stack->element.name),
            };

            // BAKED rather than read as curves. FBX animation is layers of Euler curves with their
            // own pre and post rotations and their own interpolation; baking hands back plain TRS
            // keys in the target space, with the layer blending and the Euler to quaternion
            // conversion already done. Doing that here would be reimplementing ufbx badly.
            ufbx_bake_opts bakeOptions = default;
            bakeOptions.resample_rate = AnimationSampleRate;
            bakeOptions.minimum_sample_rate = AnimationSampleRate;
            bakeOptions.max_keyframe_segments = 1024;

            ufbx_error bakeError = default;
            ufbx_baked_anim* baked = ufbx_bake_anim(m_scene, stack->anim, &bakeOptions,
                &bakeError);
            if (baked is null)
            {
                // A stack that will not bake is skipped rather than failing the load: the rest of
                // the model is still worth having.
                continue;
            }

            try
            {
                for (int n = 0; n < (int)baked->nodes.count; n++)
                {
                    ufbx_baked_node* node = &baked->nodes.data[n];
                    if (!m_nodeToBone.TryGetValue(node->typed_id, out int boneIndex))
                    {
                        continue;
                    }

                    AddBakedChannels(node, boneIndex, animation);
                }
            }
            finally
            {
                ufbx_free_baked_anim(baked);
            }

            animation.CalculateDuration();
            _ = model.AddAnimation(animation);
        }
    }

    /// One baked node's translation, rotation and scale channels.
    ///
    /// A channel the take holds constant is kept when it holds the node somewhere other than its
    /// default pose (the skeleton's bind pose, which a clip with no track for it plays): a 3ds Max
    /// take often poses a bone and leaves it there, a head turned for the whole idle. One key says
    /// it; one at the default says nothing and is left out.
    private void AddBakedChannels(ufbx_baked_node* node, int boneIndex, ModelAnimation animation)
    {
        ufbx_node* sourceNode = (node->typed_id < m_scene->nodes.count)
            ? m_scene->nodes.data[node->typed_id]
            : null;
        ufbx_transform rest = default;
        rest.rotation.w = 1.0;
        rest.scale = new ufbx_vec3 { x = 1.0, y = 1.0, z = 1.0 };
        if (sourceNode is not null)
        {
            rest = sourceNode->local_transform;
        }

        bool keepTranslation = (node->translation_keys.count > 0)
            && ((node->constant_translation == 0)
                || HeldAway(node->translation_keys.data[0].value, rest.translation));
        bool keepRotation = (node->rotation_keys.count > 0)
            && ((node->constant_rotation == 0)
                || TurnedAway(node->rotation_keys.data[0].value, rest.rotation));
        bool keepScale = (node->scale_keys.count > 0)
            && ((node->constant_scale == 0)
                || HeldAway(node->scale_keys.data[0].value, rest.scale));

        if (keepTranslation)
        {
            AnimationChannel channel = new AnimationChannel
            {
                TargetBone = boneIndex,
                Path = AnimationPath.Translation,
                Interpolation = InterpolationOfVec3(node->translation_keys),
            };
            for (int k = 0; k < (int)node->translation_keys.count; k++)
            {
                ufbx_baked_vec3* key = &node->translation_keys.data[k];
                channel.AddKeyframe((float)key->time, new Float4((float)key->value.x,
                    (float)key->value.y, (float)key->value.z, 0));
            }

            animation.AddChannel(channel);
        }

        if (keepRotation)
        {
            AnimationChannel channel = new AnimationChannel
            {
                TargetBone = boneIndex,
                Path = AnimationPath.Rotation,
                Interpolation = InterpolationOfQuat(node->rotation_keys),
            };
            for (int k = 0; k < (int)node->rotation_keys.count; k++)
            {
                ufbx_baked_quat* key = &node->rotation_keys.data[k];
                channel.AddKeyframe((float)key->time, new Float4((float)key->value.x,
                    (float)key->value.y, (float)key->value.z, (float)key->value.w));
            }

            animation.AddChannel(channel);
        }

        if (keepScale)
        {
            AnimationChannel channel = new AnimationChannel
            {
                TargetBone = boneIndex,
                Path = AnimationPath.Scale,
                Interpolation = InterpolationOfVec3(node->scale_keys),
            };
            for (int k = 0; k < (int)node->scale_keys.count; k++)
            {
                ufbx_baked_vec3* key = &node->scale_keys.data[k];
                channel.AddKeyframe((float)key->time, new Float4((float)key->value.x,
                    (float)key->value.y, (float)key->value.z, 0));
            }

            animation.AddChannel(channel);
        }
    }

    /// Stepped if ANY key says so.
    ///
    /// The channel carries one interpolation for all of its keys, so a take that steps anywhere
    /// has to step throughout: interpolating a step produces motion the animator did not author,
    /// which is worse than stepping one that was smooth.
    private static AnimationInterpolation InterpolationOfVec3(ufbx_baked_vec3_list keys)
    {
        for (int i = 0; i < (int)keys.count; i++)
        {
            if ((keys.data[i].flags & (ufbx_baked_key_flags.UFBX_BAKED_KEY_STEP_LEFT
                | ufbx_baked_key_flags.UFBX_BAKED_KEY_STEP_RIGHT)) != 0)
            {
                return AnimationInterpolation.Step;
            }
        }

        return AnimationInterpolation.Linear;
    }

    private static AnimationInterpolation InterpolationOfQuat(ufbx_baked_quat_list keys)
    {
        for (int i = 0; i < (int)keys.count; i++)
        {
            if ((keys.data[i].flags & (ufbx_baked_key_flags.UFBX_BAKED_KEY_STEP_LEFT
                | ufbx_baked_key_flags.UFBX_BAKED_KEY_STEP_RIGHT)) != 0)
            {
                return AnimationInterpolation.Step;
            }
        }

        return AnimationInterpolation.Linear;
    }
}
