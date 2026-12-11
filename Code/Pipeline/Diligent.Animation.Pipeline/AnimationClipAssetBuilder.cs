using System;
using Diligent.Animation.Resource;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.Core.Serialization;
using Diligent.Pipeline.Core;

namespace Diligent.Animation.Pipeline;

/// Cooks the authored clip into its product: written verbatim, or, when the clip extracts root
/// motion, a working copy with the root's travel baked into its curve and stripped from its pose.
/// The runtime factory rebuilds what it needs from the same wire.
public sealed class AnimationClipAssetBuilder : IAssetBuilder
{
    public Type AssetType => typeof(AnimationClipAsset);

    public Type ProductType => typeof(AnimationClipSource);

    /// Its scan reads only the asset, so the cook keeps it while the asset is unchanged.
    public bool ScanReadsOnlyTheAsset => true;

    /// Two: the root motion bake and strip, and the record's appended fields. Three: cubic tangents
    /// in the product. Every clip re-cooks.
    public int Version => 3;

    public void ScanDependencies(Asset asset, AssetBuildContext context,
        AssetDependencies outDeps)
    {
        ArgumentNullException.ThrowIfNull(outDeps);

        AnimationClipAsset authored = (AnimationClipAsset)asset;

        // A renamed or rebuilt skeleton re-cooks the clip.
        if (authored.Source.RootMotionAny && (authored.Skeleton != Guid.Empty))
        {
            outDeps.Reads.Add(authored.Skeleton);
        }
    }

    public Result Build(Asset asset, AssetBuildContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.Output == null)
        {
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        AnimationClipAsset authored = (AnimationClipAsset)asset;
        if (!authored.Source.RootMotionAny)
        {
            return context.Output.WriteObject(authored.Source);
        }

        AnimationClipSource cooked = new AnimationClipSource();
        cooked.CopyFrom(authored.Source);
        int root = RootMotionRoot(authored, context);
        if (root < -1)
        {
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        if (!RootMotionBake.Bake(cooked, root, authored.ModelRest))
        {
            string name = authored.Source.Name;
            GlobalLogger.Log(LogLevel.Error,
                $"Animation: clip '{name}': root motion has no track to take from its root");
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        return context.Output.WriteObject(cooked);
    }

    /// The root the clip's travel is taken from: the named bone, else the armature's own channels
    /// (model tracks) when the clip has them, else the skeleton's first root. Minus two, and a
    /// logged reason, when it cannot be found.
    private static int RootMotionRoot(AnimationClipAsset authored, AssetBuildContext context)
    {
        string name = authored.Source.RootBone;
        if (name.Length == 0)
        {
            foreach (int bone in authored.Source.TrackBone)
            {
                if (bone < 0)
                {
                    return -1;
                }
            }
        }

        Instance? instance = ((context.SourceDatabase != null) && (authored.Skeleton != Guid.Empty))
            ? context.SourceDatabase.GetInstance(authored.Skeleton)
            : null;
        ISerializable? read = instance?.ReadObject();
        if (read is not SkeletonAsset skeleton)
        {
            string clip = authored.Source.Name;
            GlobalLogger.Log(LogLevel.Error,
                $"Animation: clip '{clip}': root motion needs its skeleton, which it does not name");
            return -2;
        }

        SkeletonSource bones = skeleton.Source;
        for (int i = 0; i < bones.BoneName.Count; i++)
        {
            bool match = (name.Length == 0)
                ? ((i < bones.ParentIndex.Count) && (bones.ParentIndex[i] < 0))
                : (bones.BoneName[i] == name);
            if (match)
            {
                return i;
            }
        }

        string named = authored.Source.Name;
        GlobalLogger.Log(LogLevel.Error,
            $"Animation: clip '{named}': root motion's root bone '{name}' is not in its skeleton");
        return -2;
    }
}
