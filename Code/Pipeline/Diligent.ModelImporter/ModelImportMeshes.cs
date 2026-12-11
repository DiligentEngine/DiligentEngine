using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Geometry.Pipeline;
using Diligent.Models;
using Diligent.Models.Resource;
using Diligent.Pipeline.Importer;

namespace Diligent.ModelImporter;

/// Fanning a model's meshes out as mesh assets, folding authored levels of detail into the mesh
/// they belong to.
internal static class ModelImportMeshes
{
    private const string StaticType = "Diligent.Geometry.Pipeline.StaticMeshAsset";
    private const string SkinnedType = "Diligent.Geometry.Pipeline.SkinnedMeshAsset";

    /// A mesh big enough that a generated chain is worth having, counted in indices.
    private const int AutoLodIndexThreshold = 3 * 10000;

    /// Creates one asset per mesh that is not a level of another, filling the manifest's parallel
    /// mesh arrays and recording each slot's plan name for the collision pass.
    public static Result Import(Models.Model model, Group group, ModelManifestSource manifest,
        List<string> claimed, List<DeferredImportWrite>? deferredWrites, bool generateLods,
        ImportOptions options, List<string> outMeshSourceNames, bool lazyGeometry = false)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(group);
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(outMeshSourceNames);

        bool hasSkin = !model.Skins.IsEmpty;
        ReadOnlySpan<ModelMesh> meshes = model.Meshes;

        List<int> foldsInto = [];
        List<List<int>> lodLevels = [];
        ModelLodFold.Compute(model, foldsInto, lodLevels);

        for (int i = 0; i < meshes.Length; i++)
        {
            ModelMesh mesh = meshes[i];
            bool skinned = ModelCook.IsSkinned(mesh) && hasSkin;
            string baseName = ImportedNames.ForAsset(mesh.Name, "mesh", i);
            outMeshSourceNames.Add(baseName);

            ReadOnlySpan<ModelMeshPart> parts = mesh.Parts;

            // A mesh that is a LEVEL of another, or one the dialog turned off, still HOLDS its
            // manifest slot. A node names its mesh by MODEL mesh index, so dropping an entry shifts
            // every later one and the hierarchy silently loses meshes or points at the wrong ones.
            if ((foldsInto[i] >= 0) || !options.SelectionEnabled(ImportResourceKind.Mesh, baseName))
            {
                manifest.MeshGuid.Add(Guid.Empty);
                manifest.MeshSkinned.Add(skinned);
                manifest.MeshMaterial.Add(parts.IsEmpty ? -1 : parts[0].MaterialIndex);

                // A held slot draws nothing.
                manifest.AddMeshMaterialSlots(default);
                continue;
            }

            string name = options.SelectionName(ImportResourceKind.Mesh, baseName);
            Instance? instance;
            if (skinned)
            {
                SkinnedMeshAsset asset = new SkinnedMeshAsset();

                MeshConvert.SkinnedFromModel(mesh, 0, asset.Source);

                // The skinned overload keeps the parallel skinning stream in lockstep, and a level
                // that cannot is refused rather than appended half attached.
                foreach (int levelIndex in lodLevels[i])
                {
                    _ = LodChain.AppendFromModel(meshes[levelIndex], asset.Source);
                }

                // An AUTHORED chain always wins. Generation is for the big chainless meshes, and it
                // only drops indices, so the skinning stream is untouched by it.
                if ((asset.Source.LodCount <= 1) && generateLods
                    && (asset.Source.IndexData.Count >= AutoLodIndexThreshold))
                {
                    _ = MeshOptimize.GenerateLodChain(asset.Source);
                }

                instance = ClaimedInstances.Claim(group, name, SkinnedType, claimed);
                if (instance == null)
                {
                    return ErrorCode.Unknown;
                }

                if (deferredWrites != null)
                {
                    List<byte> geometry = [];
                    MeshAssetStorage.SkinnedGeometryBytes(asset, geometry);
                    Defer(deferredWrites, instance, asset, geometry);
                }
                else
                {
                    Result written = MeshAssetStorage.WriteSkinned(instance, asset);
                    if (!written.IsOk)
                    {
                        return written;
                    }
                }
            }
            else
            {
                StaticMeshAsset asset = new StaticMeshAsset();

                // The conversion, the level chain and the serialization are the import's CPU bulk.
                // They run HERE only when this call owns the model; when the caller keeps a
                // prepared one alive through the flush they ride the deferred write and happen on
                // the worker instead.
                if (!lazyGeometry)
                {
                    BuildStaticSource(mesh, meshes, lodLevels[i], generateLods, asset);
                }

                instance = ClaimedInstances.Claim(group, name, StaticType, claimed);
                if (instance == null)
                {
                    return ErrorCode.Unknown;
                }

                if (deferredWrites != null)
                {
                    if (lazyGeometry)
                    {
                        DeferLazyStatic(deferredWrites, instance, asset, mesh, model,
                            lodLevels[i], generateLods);
                    }
                    else
                    {
                        List<byte> geometry = [];
                        MeshAssetStorage.StaticGeometryBytes(asset, geometry);
                        Defer(deferredWrites, instance, asset, geometry);
                    }
                }
                else
                {
                    Result written = MeshAssetStorage.WriteStatic(instance, asset);
                    if (!written.IsOk)
                    {
                        return written;
                    }
                }
            }

            manifest.MeshGuid.Add(instance.Id);
            manifest.MeshSkinned.Add(skinned);

            // ONE material per mesh, taken from the first submesh, which is what a manifest can
            // carry: a mesh with several keeps them in its own submesh table.
            manifest.MeshMaterial.Add(parts.IsEmpty ? -1 : parts[0].MaterialIndex);
            List<int> slots = [];
            MeshConvert.CollectMaterialSlots(mesh, slots);
            manifest.AddMeshMaterialSlots(CollectionsMarshal.AsSpan(slots));
        }

        return Result.Ok;
    }

    /// The conversion, the authored level chain and the auto-generated ladder: a mesh's whole
    /// source, built from the model.
    private static void BuildStaticSource(ModelMesh mesh, ReadOnlySpan<ModelMesh> meshes,
        List<int> levelIndices, bool generateLods, StaticMeshAsset asset)
    {
        MeshConvert.StaticFromModel(mesh, asset.Source);
        foreach (int levelIndex in levelIndices)
        {
            _ = LodChain.AppendFromModel(meshes[levelIndex], asset.Source);
        }

        if ((asset.Source.LodCount <= 1) && generateLods
            && (asset.Source.IndexData.Count >= AutoLodIndexThreshold))
        {
            _ = MeshOptimize.GenerateLodChain(asset.Source);
        }
    }

    /// Parks a static mesh's two writes with the GEOMETRY still unbuilt: the produce runs the
    /// conversion, the chain and the serialization on the worker.
    ///
    /// Safe only because the caller keeps the model alive through the flush; the level indices are
    /// copied, the list they came from dying with the import call. The MODEL is captured where the
    /// Beef captured the mesh span, since a span cannot be captured at all.
    private static void DeferLazyStatic(List<DeferredImportWrite> deferredWrites,
        Instance instance, StaticMeshAsset asset, ModelMesh mesh, Models.Model model,
        List<int> levelIndices, bool generateLods)
    {
        DeferredImportWrite sidecar = new DeferredImportWrite
        {
            Instance = instance,
            StreamName = MeshAssetStorage.GeometryStreamName,
        };

        List<int> levels = [.. levelIndices];
        sidecar.ProduceOwned.Add(levels);

        sidecar.Produce = bytes =>
        {
            BuildStaticSource(mesh, model.Meshes, levels, generateLods, asset);
            MeshAssetStorage.StaticGeometryBytes(asset, bytes);
            return Result.Ok;
        };

        // The ENVELOPE last, so its stored source sees the built chain.
        DeferredImportWrite envelope = new DeferredImportWrite
        {
            Instance = instance,
            Object = asset,
        };
        deferredWrites.Add(sidecar);
        deferredWrites.Add(envelope);
    }

    /// Parks both halves of a mesh write, the envelope and its geometry sidecar.
    ///
    /// Rendering a mesh envelope is the single most expensive serialisation an import does, so it
    /// goes to the worker with the bytes.
    private static void Defer(List<DeferredImportWrite> deferredWrites, Instance instance,
        ISerializable asset, List<byte> geometry)
    {
        DeferredImportWrite envelope = new DeferredImportWrite
        {
            Instance = instance,
            Object = asset,
        };
        deferredWrites.Add(envelope);

        DeferredImportWrite sidecar = new DeferredImportWrite
        {
            Instance = instance,
            StreamName = MeshAssetStorage.GeometryStreamName,
        };
        sidecar.Owned.AddRange(geometry);
        deferredWrites.Add(sidecar);
    }
}
