using System;
using System.Collections.Generic;
using Diligent.Content;
using Diligent.Models.Resource;
using Diligent.Pipeline.Importer;

namespace Diligent.ModelImporter;

/// What each registered contributor makes for a model's meshes (physics' collision shapes),
/// recorded in the manifest's extras.
internal static class ModelImportContributions
{
    private const string ManifestType = "Diligent.ModelImporter.ModelManifestAsset";

    /// Asks each contributor to make its parts for the meshes the import made; the mesh slots held
    /// for a LOD chain or left out are not offered.
    public static void Import(Group group, ModelManifestSource manifest, List<string> claimed,
        ImportOptions options, List<string> meshSourceNames)
    {
        ArgumentNullException.ThrowIfNull(group);
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(meshSourceNames);

        manifest.ClearExtras();
        ModelImportContributor[] contributors = ModelImportContributors.All;
        if (contributors.Length == 0)
        {
            return;
        }

        List<ContributedMesh> meshes = [];
        for (int i = 0; i < manifest.MeshGuid.Count; i++)
        {
            if (manifest.MeshGuid[i] == Guid.Empty)
            {
                continue;
            }

            ContributedMesh mesh = new ContributedMesh
            {
                Index = i,
                Id = manifest.MeshGuid[i],
                Skinned = (i < manifest.MeshSkinned.Count) && manifest.MeshSkinned[i],
                SourceName = (i < meshSourceNames.Count) ? meshSourceNames[i] : "mesh",
            };
            mesh.AssetName = mesh.SourceName;
            foreach (Instance candidate in group.Instances)
            {
                if (candidate.Id == mesh.Id)
                {
                    mesh.AssetName = candidate.Name;
                    break;
                }
            }

            meshes.Add(mesh);
        }

        ModelContribution contribution = new ModelContribution
        {
            Group = group,
            Options = options,
            Meshes = meshes,
            Manifest = manifest,
            Claim = (name, typeName) => ClaimedInstances.Claim(group, name, typeName, claimed),
        };
        foreach (ModelImportContributor contributor in contributors)
        {
            contribution.Settings = options.Added(contributor.Id);
            contributor.Import(contribution);
        }
    }

    /// What an earlier import recorded for a contributor not registered now (a plugin the project
    /// has turned off) stays in the manifest, moved to its mesh's new place (a mesh no longer there
    /// drops its records), so the contributor finds it again when it is back.
    public static void KeepAbsent(Group group, string stem, ModelManifestSource manifest)
    {
        ArgumentNullException.ThrowIfNull(group);
        ArgumentNullException.ThrowIfNull(manifest);

        Instance? previous = group.GetInstanceIgnoringCase(stem);
        if ((previous == null)
            || !string.Equals(previous.TypeName, ManifestType, StringComparison.Ordinal))
        {
            return;
        }

        if (previous.ReadObject() is not ModelManifestAsset before)
        {
            return;
        }

        ModelManifestSource old = before.Manifest;
        for (int r = 0; r < old.ExtraCount; r++)
        {
            string contributor = old.ExtraContributor[r];
            int mesh = old.ExtraMesh[r];
            if ((ModelImportContributors.Find(contributor) != null) || (mesh < 0)
                || (mesh >= old.MeshGuid.Count))
            {
                continue;
            }

            Guid meshId = old.MeshGuid[mesh];
            if (meshId == Guid.Empty)
            {
                continue;
            }

            for (int i = 0; i < manifest.MeshGuid.Count; i++)
            {
                if (manifest.MeshGuid[i] == meshId)
                {
                    manifest.AddExtra(contributor, i, old.ExtraGuid[r]);
                    break;
                }
            }
        }
    }
}
