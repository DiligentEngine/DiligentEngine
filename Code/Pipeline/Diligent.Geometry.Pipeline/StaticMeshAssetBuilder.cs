using System;
using Diligent.Core;
using Diligent.Pipeline.Core;

namespace Diligent.Geometry.Pipeline;

/// Cooks a static mesh: pulls the geometry sidecar, reorders it, and writes the product.
public sealed class StaticMeshAssetBuilder : IAssetBuilder
{
    public Type AssetType => typeof(StaticMeshAsset);

    public Type ProductType => typeof(StaticMeshSource);

    /// Its scan reads only the asset, so the cook keeps it while the asset is unchanged.
    public bool ScanReadsOnlyTheAsset => true;

    /// Two: the source layout changed to a four component tangent plus a level of detail chain,
    /// with geometry never inline. The reader REFUSES a product cooked under the older record
    /// version, so the recipe hash has to change to re-cook it.
    public int Version => 2;

    public void ScanDependencies(Asset asset, AssetBuildContext context,
        AssetDependencies outDeps)
    {
        ArgumentNullException.ThrowIfNull(outDeps);

        // The geometry sidecar IS a build input, so the recipe hash has to cover it: the envelope
        // does not carry geometry, and without this a geometry only change would not dirty the
        // cook.
        outDeps.AddSourceStream(MeshAssetStorage.GeometryStreamName);
    }

    public Result Build(Asset asset, AssetBuildContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.Output == null)
        {
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        StaticMeshAsset mesh = (StaticMeshAsset)asset;
        if (context.Source != null)
        {
            Result loaded = MeshAssetStorage.EnsureStaticLoaded(context.Source, mesh);
            if (!loaded.IsOk)
            {
                return loaded;
            }
        }

        // The same triangles in a better order, plus dead vertex compaction. In place on this cook's
        // own copy, and idempotent on a re-cook.
        MeshOptimize.OptimizeStaticMeshSource(mesh.Source);
        return context.Output.WriteObject(mesh.Source);
    }
}
