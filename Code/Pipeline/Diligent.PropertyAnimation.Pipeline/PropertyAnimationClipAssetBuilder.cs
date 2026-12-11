using System;
using Diligent.Core;
using Diligent.Pipeline.Core;
using Diligent.PropertyAnimation.Resource;

namespace Diligent.PropertyAnimation.Pipeline;

/// Cooks the authored clip into its product, written verbatim: the runtime factory is what rebuilds
/// the evaluate ready clip from it.
public sealed class PropertyAnimationClipAssetBuilder : IAssetBuilder
{
    public Type AssetType => typeof(PropertyAnimationClipAsset);

    public Type ProductType => typeof(PropertyAnimationClipSource);

    /// Its scan reads only the asset, so the cook keeps it while the asset is unchanged.
    public bool ScanReadsOnlyTheAsset => true;

    /// Two, since the dead loop field went: looping is the animator component's business. Three,
    /// since each key keeps its tangent mode (KeyTangentMode). Four, since a track's target has a
    /// source (TrackSource and TrackTarget).
    public int Version => 4;

    public Result Build(Asset asset, AssetBuildContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.Output == null)
        {
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        PropertyAnimationClipAsset clip = (PropertyAnimationClipAsset)asset;
        return context.Output.WriteObject(clip.Source);
    }
}
