using System;
using Diligent.Core;
using Diligent.Models.Resource;
using Diligent.Pipeline.Core;

namespace Diligent.ModelImporter;

/// Writes the manifest through: the authored manifest IS the cooked one.
public sealed class ModelManifestAssetBuilder : IAssetBuilder
{
    public Type AssetType => typeof(ModelManifestAsset);

    public Type ProductType => typeof(ModelManifestSource);

    /// Its scan reads only the asset, so the cook keeps it while the asset is unchanged.
    public bool ScanReadsOnlyTheAsset => true;

    /// Everything a manifest names is a runtime REFERENCE: the products have to exist, but none of
    /// their content ever re-cooks the manifest, which holds identities only.
    public void ScanDependencies(Asset asset, AssetBuildContext context,
        AssetDependencies outDeps)
    {
        ArgumentNullException.ThrowIfNull(asset);
        ArgumentNullException.ThrowIfNull(outDeps);

        ModelManifestSource manifest = ((ModelManifestAsset)asset).Manifest;
        AddAll(manifest.MeshGuid, outDeps);
        AddAll(manifest.MaterialGuid, outDeps);
        AddAll(manifest.MaterialAlbedo, outDeps);
        AddAll(manifest.AnimationGuid, outDeps);
        if (manifest.SkeletonGuid != Guid.Empty)
        {
            outDeps.References.Add(manifest.SkeletonGuid);
        }
    }

    public Result Build(Asset asset, AssetBuildContext context)
    {
        ArgumentNullException.ThrowIfNull(asset);
        ArgumentNullException.ThrowIfNull(context);

        if (context.Output == null)
        {
            return ErrorCode.InvalidArgument;
        }

        return context.Output.WriteObject(((ModelManifestAsset)asset).Manifest);
    }

    private static void AddAll(System.Collections.Generic.List<Guid> ids,
        AssetDependencies outDeps)
    {
        foreach (Guid id in ids)
        {
            if (id != Guid.Empty)
            {
                outDeps.References.Add(id);
            }
        }
    }
}
