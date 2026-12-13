using System;
using Diligent.Core;
using Diligent.Pipeline.Core;

namespace Navigation;

/// Cooks a zone's baked navmesh into its product.
public sealed class NavigationZoneAssetBuilder : IAssetBuilder
{
    public Type AssetType => typeof(NavigationZoneAsset);

    public Type ProductType => typeof(NavigationZoneSource);

    /// Its scan reads only the asset, so the cook keeps it while the asset is unchanged.
    public bool ScanReadsOnlyTheAsset => true;

    /// Three: the product lost the frame convention stamp, every bake being rigid frame.
    public int Version => 3;

    public void ScanDependencies(Asset asset, AssetBuildContext context,
        AssetDependencies outDeps)
    {
        ArgumentNullException.ThrowIfNull(outDeps);

        // The baked sidecar IS the build's input, so the recipe hash has to cover it: the
        // envelope carries nothing, and without this a re-bake would not dirty the cook.
        outDeps.AddSourceStream(NavigationZoneStorage.NavMeshStreamName);
    }

    public Result Build(Asset asset, AssetBuildContext context)
    {
        ArgumentNullException.ThrowIfNull(asset);
        ArgumentNullException.ThrowIfNull(context);

        if (context.Output == null)
        {
            return ErrorCode.InvalidArgument;
        }

        NavigationZoneAsset zone = (NavigationZoneAsset)asset;
        if (context.Source != null)
        {
            Result loaded = NavigationZoneStorage.EnsureNavMeshLoaded(context.Source, zone);
            if (loaded.IsError)
            {
                return loaded;
            }
        }

        NavigationZoneSource product = new NavigationZoneSource();
        product.NavMeshBlob.AddRange(zone.NavMeshBlob);
        return context.Output.WriteObject(product);
    }
}
