using System;
using Diligent.Animation.Resource;
using Diligent.Core;
using Diligent.Pipeline.Core;

namespace Diligent.Animation.Pipeline;

/// Cooks the authored animationGraph into its product, written verbatim: the runtime factory rebuilds
/// what it needs from the same wire.
public sealed class AnimationGraphAssetBuilder : IAssetBuilder
{
    public Type AssetType => typeof(AnimationGraphAsset);

    public Type ProductType => typeof(AnimationGraphSource);

    /// Its scan reads only the asset, so the cook keeps it while the asset is unchanged.
    public bool ScanReadsOnlyTheAsset => true;

    /// 2: transitions carry whether they may be interrupted.
    public int Version => 2;

    public Result Build(Asset asset, AssetBuildContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.Output == null)
        {
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        AnimationGraphAsset authored = (AnimationGraphAsset)asset;
        return context.Output.WriteObject(authored.Source);
    }
}
