namespace Diligent.Physics.Pipeline;

using System;
using Diligent.Core;
using Diligent.Physics.Resource;
using Diligent.Pipeline.Core;

/// Cooks the authored surface properties into their product.
public sealed class PhysicalMaterialAssetBuilder : IAssetBuilder
{
    public Type AssetType => typeof(PhysicalMaterialAsset);

    public Type ProductType => typeof(PhysicalMaterialSource);

    /// Its scan reads only the asset, so the cook keeps it while the asset is unchanged.
    public bool ScanReadsOnlyTheAsset => true;

    public Result Build(Asset asset, AssetBuildContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.Output == null)
        {
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        PhysicalMaterialAsset authored = (PhysicalMaterialAsset)asset;
        PhysicalMaterialSource cooked = new PhysicalMaterialSource
        {
            Friction = authored.Friction,
            Restitution = authored.Restitution,
            Density = authored.Density,
        };
        return context.Output.WriteObject(cooked);
    }
}
