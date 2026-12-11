using System;
using Diligent.Animation.Resource;
using Diligent.Core;
using Diligent.Pipeline.Core;

namespace Diligent.Animation.Pipeline;

/// Cooks the authored skeleton into its product, written verbatim: the runtime factory rebuilds what
/// it needs from the same wire.
public sealed class SkeletonAssetBuilder : IAssetBuilder
{
    public Type AssetType => typeof(SkeletonAsset);

    public Type ProductType => typeof(SkeletonSource);

    /// Its scan reads only the asset, so the cook keeps it while the asset is unchanged.
    public bool ScanReadsOnlyTheAsset => true;

    public Result Build(Asset asset, AssetBuildContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.Output == null)
        {
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        SkeletonAsset authored = (SkeletonAsset)asset;
        return context.Output.WriteObject(authored.Source);
    }
}
