using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Animation.Pipeline;
using Diligent.Content;
using Diligent.Models;
using Diligent.Models.Resource;
using Diligent.Pipeline.Importer;
using static Diligent.Core.Math;

namespace Diligent.ModelImporter;

/// Fanning a model's skin out as a skeleton asset and its animations as clip assets.
///
/// The FIRST skin only: a model carrying several is rare, and a manifest that could name more than
/// one skeleton would have to say which mesh belongs to which.
internal static class ModelImportSkeleton
{
    private const string SkeletonType = "Diligent.Animation.Pipeline.SkeletonAsset";
    private const string ClipType = "Diligent.Animation.Pipeline.AnimationClipAsset";

    public static void Import(Models.Model model, Group group, ModelManifestSource manifest,
        List<string> claimed, ImportOptions options)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(group);
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentNullException.ThrowIfNull(options);

        if (model.Skins.IsEmpty)
        {
            return;
        }

        ModelSkin skin = model.Skins[0];

        // The skin's, then the bones it hangs from.
        List<int> joints = [];
        AnimConvert.SkeletonJoints(model, skin, joints);
        Dictionary<int, int> boneToJoint = [];
        AnimConvert.BuildBoneToJoint(CollectionsMarshal.AsSpan(joints), boneToJoint);
        manifest.SkeletonParentNode = AnimConvert.SkeletonParentNode(model, CollectionsMarshal.AsSpan(joints));

        string skeletonName = ImportedNames.ForSkeleton(skin);
        if (options.SelectionEnabled(ImportResourceKind.Skeleton, skeletonName))
        {
            SkeletonAsset asset = new SkeletonAsset();
            AnimConvert.SkeletonFromModel(model, skin, CollectionsMarshal.AsSpan(joints), boneToJoint, asset.Source);

            Instance? instance = ClaimedInstances.Claim(group,
                options.SelectionName(ImportResourceKind.Skeleton, skeletonName), SkeletonType,
                claimed);
            if ((instance != null) && instance.WriteObject(asset).IsOk)
            {
                manifest.SkeletonGuid = instance.Id;
            }
        }

        ReadOnlySpan<ModelAnimation> animations = model.Animations;
        for (int a = 0; a < animations.Length; a++)
        {
            string clipName = ImportedNames.ForAsset(animations[a].Name, "anim", a);

            // A plain list with no slot to hold, so a deselected clip simply is not there.
            if (!options.SelectionEnabled(ImportResourceKind.AnimationClip, clipName))
            {
                continue;
            }

            Instance? instance = ClaimedInstances.Claim(group,
                options.SelectionName(ImportResourceKind.AnimationClip, clipName), ClipType,
                claimed);

            AnimationClipAsset asset = new AnimationClipAsset();
            AnimConvert.ClipFromModel(animations[a], boneToJoint,
                (instance != null) ? instance.Name : "anim", asset.Source,
                manifest.SkeletonParentNode);

            // For the root motion cook: the skeleton, and the armature's rest (its own channels are
            // the clip's model tracks).
            asset.Skeleton = manifest.SkeletonGuid;
            int parent = manifest.SkeletonParentNode;
            if ((parent >= 0) && (parent < model.Bones.Length) && (model.Bones[parent] != null))
            {
                ModelBone armature = model.Bones[parent];
                asset.RestPosition = armature.Translation;
                asset.RestRotation = armature.Rotation;
                asset.RestScale = armature.Scale;
            }

            // A re-import keeps what was authored on the clip (its page): its root motion, whether
            // it loops (a model file does not say; a Die plays once) and its events, each held
            // inside the clip's new length. A clip new to the import takes the import's option.
            object? previous = instance?.ReadObject();
            if (previous is AnimationClipAsset before)
            {
                asset.Source.RootBone = before.Source.RootBone;
                asset.Source.RootHorizontal = before.Source.RootHorizontal;
                asset.Source.RootVertical = before.Source.RootVertical;
                asset.Source.RootYaw = before.Source.RootYaw;
                asset.Source.IsLooping = before.Source.IsLooping;
                asset.Source.EventTime.Clear();
                asset.Source.EventName.Clear();
                for (int e = 0;
                    e < int.Min(before.Source.EventTime.Count, before.Source.EventName.Count);
                    e++)
                {
                    asset.Source.EventTime.Add(Clamp(before.Source.EventTime[e], 0.0f,
                        asset.Source.Duration));
                    asset.Source.EventName.Add(before.Source.EventName[e]);
                }
            }
            else if (options is ModelImportOptions modelOptions)
            {
                asset.Source.RootHorizontal = modelOptions.RootMotion;
                asset.Source.RootYaw = modelOptions.RootMotion;
            }

            // Set for this clip in the review (the import window's clip details): that, over both.
            if (options.SelectionSettings(ImportResourceKind.AnimationClip, clipName)
                is ClipImportSettings own)
            {
                asset.Source.IsLooping = own.Loop;
                asset.Source.RootHorizontal = own.Travel;
                asset.Source.RootVertical = own.Vertical;
                asset.Source.RootYaw = own.Turn;
            }

            if ((instance != null) && instance.WriteObject(asset).IsOk)
            {
                manifest.AnimationGuid.Add(instance.Id);
            }
        }
    }
}
