using System;
using Diligent.Core;
using Diligent.Pipeline.Core;

namespace Diligent.Pipeline.Cook.Tests;

/// Declares whichever dependencies its asset names and cooks a constant, since the VALUE is not what
/// a dependency case is about.
public sealed class ChainBuilder : IAssetBuilder
{
    /// What ScanReadsOnlyTheAsset answers; the fixture sets it false.
    public static bool ReadsOnlyTheAsset { get; set; }

    /// How many times ScanDependencies ran.
    public static int Scans { get; set; }

    public Type AssetType => typeof(ChainAsset);

    public Type ProductType => typeof(CookWidgetProduct);

    public bool ScanReadsOnlyTheAsset => ReadsOnlyTheAsset;

    public void ScanDependencies(Asset asset, AssetBuildContext context,
        AssetDependencies outDeps)
    {
        ArgumentNullException.ThrowIfNull(outDeps);

        Scans++;
        ChainAsset chain = (ChainAsset)asset;
        if (chain.ReadDep != Guid.Empty)
        {
            outDeps.Reads.Add(chain.ReadDep);
        }

        if (chain.RefDep != Guid.Empty)
        {
            outDeps.References.Add(chain.RefDep);
        }

        if (chain.Streamed)
        {
            outDeps.AddSourceStream("payload");
        }
    }

    public Result Build(Asset asset, AssetBuildContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        CookWidgetProduct product = new CookWidgetProduct
        {
            CookedValue = 42,
        };
        return context.Output!.WriteObject(product);
    }
}
