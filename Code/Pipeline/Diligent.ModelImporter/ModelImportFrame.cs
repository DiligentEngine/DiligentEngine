using System;
using Diligent.Core;
using Diligent.Models;
using static Diligent.Core.Math;

namespace Diligent.ModelImporter;

/// Scale and up axis applied to a loaded model before its import fans out: each root node's
/// transform, and the keys of the clips that move a root node, so its meshes, skeleton and clips
/// all come in scaled and turned. A skinned mesh follows its skeleton's root.
public static class ModelImportFrame
{
    /// The turn that brings `up` to the engine's Y.
    public static Quaternion TurnFor(ModelUpAxis up) => (up == ModelUpAxis.Z)
        ? Quaternion.FromAxisAngle(new Float3(1.0f, 0.0f, 0.0f), -HalfPi)
        : Quaternion.Identity;

    /// Applies `scale` and `up` to `model`; nothing when they are 1 and Y. A scale of zero or less
    /// (a field typed over) is taken as 1: a model scaled to nothing imports nothing useful.
    public static void Apply(Models.Model model, float scale, ModelUpAxis up)
    {
        ArgumentNullException.ThrowIfNull(model);

        float factor = (scale > 0.0f) ? scale : 1.0f;
        if ((factor == 1.0f) && (up == ModelUpAxis.Y))
        {
            return;
        }

        Quaternion turn = TurnFor(up);
        ReadOnlySpan<ModelBone> bones = model.Bones;
        foreach (ModelBone bone in bones)
        {
            if ((bone == null) || (bone.ParentIndex >= 0))
            {
                continue;
            }

            bone.Translation = RotateVector(turn, bone.Translation) * factor;
            bone.Rotation = turn * bone.Rotation;
            bone.Scale *= factor;
            bone.UpdateLocalTransform();
        }

        foreach (ModelAnimation clip in model.Animations)
        {
            if (clip == null)
            {
                continue;
            }

            foreach (AnimationChannel channel in clip.Channels)
            {
                if ((channel == null) || (channel.TargetBone < 0)
                    || (channel.TargetBone >= bones.Length)
                    || (bones[channel.TargetBone].ParentIndex >= 0))
                {
                    continue;
                }

                Span<AnimationKeyframe> keys = channel.Keyframes;
                for (int k = 0; k < keys.Length; k++)
                {
                    Float4 value = keys[k].Value;
                    switch (channel.Path)
                    {
                        case AnimationPath.Translation:
                            Float3 moved =
                                RotateVector(turn, new Float3(value.X, value.Y, value.Z)) * factor;
                            keys[k].Value = new Float4(moved.X, moved.Y, moved.Z, value.W);
                            break;
                        case AnimationPath.Rotation:
                            Quaternion turned =
                                turn * new Quaternion(value.X, value.Y, value.Z, value.W);
                            keys[k].Value =
                                new Float4(turned.X, turned.Y, turned.Z, turned.W);
                            break;
                        case AnimationPath.Scale:
                            keys[k].Value = new Float4(value.X * factor, value.Y * factor,
                                value.Z * factor, value.W);
                            break;
                        default:
                            break;
                    }
                }
            }
        }

        model.CalculateBounds();
    }
}
