using System;
using Diligent.Core;
using Diligent.Pipeline.Core;

namespace Diligent.Geometry.Pipeline;

/// Cooks a skinned mesh, in lockstep with the static one.
public sealed class SkinnedMeshAssetBuilder : IAssetBuilder
{
    public Type AssetType => typeof(SkinnedMeshAsset);

    public Type ProductType => typeof(SkinnedMeshSource);

    /// Its scan reads only the asset, so the cook keeps it while the asset is unchanged.
    public bool ScanReadsOnlyTheAsset => true;

    /// Two, moving with the static builder: the mesh source layout is shared.
    public int Version => 2;

    public void ScanDependencies(Asset asset, AssetBuildContext context,
        AssetDependencies outDeps)
    {
        ArgumentNullException.ThrowIfNull(outDeps);

        outDeps.AddSourceStream(MeshAssetStorage.GeometryStreamName);
    }

    public Result Build(Asset asset, AssetBuildContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.Output == null)
        {
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        SkinnedMeshAsset mesh = (SkinnedMeshAsset)asset;
        if (context.Source != null)
        {
            Result loaded = MeshAssetStorage.EnsureSkinnedLoaded(context.Source, mesh);
            if (!loaded.IsOk)
            {
                return loaded;
            }
        }

        // The parallel skinning stream is permuted with the IDENTICAL remap, so the two streams
        // cannot diverge.
        MeshOptimize.OptimizeStaticMeshSource(mesh.Source);
        return context.Output.WriteObject(mesh.Source);
    }
}
