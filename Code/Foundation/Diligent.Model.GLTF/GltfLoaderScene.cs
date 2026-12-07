using System;
using Cgltf;
using Diligent.Core;
using Diligent.Models;

using static Cgltf.CgltfNative;

namespace Diligent.Model.GLTF;

/// Nodes, skins and animations.
public sealed unsafe partial class GltfLoader
{
    // ------------------------------------------------------------------ nodes

    private void LoadNodes(Diligent.Models.Model model)
    {
        // Bones first, parents after, because a node's parent can appear later in the document
        // than the node itself.
        for (nuint i = 0; i < m_data->nodes_count; i++)
        {
            cgltf_node* node = &m_data->nodes[i];
            ModelBone bone = new ModelBone();

            if (node->name is not null)
            {
                bone.Name = FromCString(node->name);
            }

            if (node->has_translation != 0)
            {
                bone.Translation = new Float3(node->translation[0], node->translation[1],
                    node->translation[2]);
            }

            if (node->has_rotation != 0)
            {
                bone.Rotation = new Quaternion(node->rotation[0], node->rotation[1],
                    node->rotation[2], node->rotation[3]);
            }

            if (node->has_scale != 0)
            {
                bone.Scale = new Float3(node->scale[0], node->scale[1], node->scale[2]);
            }

            // glTF stores the matrix column major for column vectors. Copying the flat array
            // straight into row major storage IS the transpose, which lands it in the row vector
            // convention used throughout.
            //
            // The translation, rotation and scale FIELDS are what every consumer reads, so a node
            // given only a matrix has to have them filled in too. Leaving them at identity puts
            // such a node at the origin with no rotation or scale, which is a bug that only shows
            // up on models exported with baked matrices.
            if (node->has_matrix != 0)
            {
                Float4x4 nodeMatrix = Float4x4.Identity();
                new ReadOnlySpan<float>((float*)&node->matrix, 16)
                    .CopyTo(nodeMatrix.AsSpan());
                Transform trs = Transform.FromMatrix(nodeMatrix);
                bone.Translation = trs.Position;
                bone.Rotation = trs.Rotation;
                bone.Scale = trs.Scale;
            }

            bone.UpdateLocalTransform();

            if (node->mesh is not null)
            {
                bone.MeshIndex = (int)cgltf_mesh_index(m_data, node->mesh);
            }

            if (node->skin is not null)
            {
                bone.SkinIndex = (int)cgltf_skin_index(m_data, node->skin);
            }

            _ = model.AddBone(bone);
        }

        for (nuint i = 0; i < m_data->nodes_count; i++)
        {
            cgltf_node* node = &m_data->nodes[i];
            if (node->parent is not null)
            {
                model.Bones[(int)i].ParentIndex = (int)cgltf_node_index(m_data, node->parent);
            }
        }
    }

    // ------------------------------------------------------------------ skins

    private void LoadSkins(Diligent.Models.Model model)
    {
        // Hoisted clear of both loops: one scratch matrix for the whole pass.
        float* values = stackalloc float[16];

        for (nuint i = 0; i < m_data->skins_count; i++)
        {
            cgltf_skin* source = &m_data->skins[i];
            ModelSkin skin = new ModelSkin();

            if (source->name is not null)
            {
                skin.Name = FromCString(source->name);
            }

            if (source->skeleton is not null)
            {
                skin.SkeletonRootIndex = (int)cgltf_node_index(m_data, source->skeleton);
            }

            for (nuint j = 0; j < source->joints_count; j++)
            {
                int jointIndex = (int)cgltf_node_index(m_data, source->joints[j]);

                Float4x4 inverseBind = Float4x4.Identity();
                if (source->inverse_bind_matrices is not null)
                {
                    _ = cgltf_accessor_read_float(source->inverse_bind_matrices, j, values, 16);

                    // The same transpose by copy as a node's matrix.
                    new ReadOnlySpan<float>(values, 16).CopyTo(inverseBind.AsSpan());
                }

                skin.AddJoint(jointIndex, inverseBind);

                // Also onto the bone, so skinning code that walks bones rather than the skin has
                // it to hand.
                if ((jointIndex >= 0) && (jointIndex < model.Bones.Length))
                {
                    model.Bones[jointIndex].InverseBindMatrix = inverseBind;
                }
            }

            _ = model.AddSkin(skin);
        }
    }

    // ------------------------------------------------------------- animations

    private void LoadAnimations(Diligent.Models.Model model)
    {
        for (nuint i = 0; i < m_data->animations_count; i++)
        {
            cgltf_animation* source = &m_data->animations[i];
            ModelAnimation animation = new ModelAnimation();

            if (source->name is not null)
            {
                animation.Name = FromCString(source->name);
            }

            for (nuint c = 0; c < source->channels_count; c++)
            {
                cgltf_animation_channel* channelData = &source->channels[c];
                AnimationChannel channel = new AnimationChannel();

                if (channelData->target_node is not null)
                {
                    channel.TargetBone = (int)cgltf_node_index(m_data, channelData->target_node);
                }

                switch (channelData->target_path)
                {
                    case cgltf_animation_path_type.cgltf_animation_path_type_translation:
                        channel.Path = AnimationPath.Translation;
                        break;

                    case cgltf_animation_path_type.cgltf_animation_path_type_rotation:
                        channel.Path = AnimationPath.Rotation;
                        break;

                    case cgltf_animation_path_type.cgltf_animation_path_type_scale:
                        channel.Path = AnimationPath.Scale;
                        break;

                    case cgltf_animation_path_type.cgltf_animation_path_type_weights:
                        channel.Path = AnimationPath.Weights;
                        break;

                    default:
                        break;
                }

                if (channelData->sampler is not null)
                {
                    LoadChannelKeyframes(channelData->sampler, channel);
                }

                animation.AddChannel(channel);
            }

            animation.CalculateDuration();
            _ = model.AddAnimation(animation);
        }
    }

    private static void LoadChannelKeyframes(cgltf_animation_sampler* sampler,
        AnimationChannel channel)
    {
        channel.Interpolation = sampler->interpolation switch
        {
            cgltf_interpolation_type.cgltf_interpolation_type_step => AnimationInterpolation.Step,
            cgltf_interpolation_type.cgltf_interpolation_type_cubic_spline =>
                AnimationInterpolation.CubicSpline,
            _ => AnimationInterpolation.Linear,
        };

        if ((sampler->input is null) || (sampler->output is null))
        {
            return;
        }

        int keyframeCount = (int)sampler->input->count;
        for (int k = 0; k < keyframeCount; k++)
        {
            float time = 0;
            _ = cgltf_accessor_read_float(sampler->input, (nuint)k, &time, 1);

            // A cubic spline stores three elements a key, in-tangent, value, out-tangent: the
            // value is element 3k+1, not k.
            if (sampler->interpolation
                == cgltf_interpolation_type.cgltf_interpolation_type_cubic_spline)
            {
                nuint key = (nuint)k;
                channel.AddKeyframe(time,
                    ReadKeyElement(sampler->output, channel.Path, (3 * key) + 1),
                    ReadKeyElement(sampler->output, channel.Path, 3 * key),
                    ReadKeyElement(sampler->output, channel.Path, (3 * key) + 2));
                continue;
            }

            channel.AddKeyframe(time, ReadKeyElement(sampler->output, channel.Path, (nuint)k));
        }
    }
}
