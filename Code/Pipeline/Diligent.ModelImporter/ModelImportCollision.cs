using System;
using System.Collections.Generic;
using Diligent.Content;
using Diligent.Models.Resource;
using Diligent.Physics.Pipeline;
using Diligent.Pipeline.Importer;

namespace Diligent.ModelImporter;

/// One collision shape per STATIC mesh, which the generated prefab wires colliders from.
///
/// Skinned meshes get none: what they collide as follows the pose, and a shape cooked from the bind
/// pose would be wrong the moment anything animated.
internal static class ModelImportCollision
{
    private const string AssetTypeName = "Diligent.Physics.Pipeline.CollisionShapeAsset";

    /// Fills the manifest's collision array, parallel to its meshes, with an empty identity where a
    /// mesh gets no shape.
    public static void Import(Group group, ModelManifestSource manifest, bool convex,
        List<string> claimed, ImportOptions options, List<string> meshSourceNames)
    {
        ArgumentNullException.ThrowIfNull(group);
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(meshSourceNames);

        for (int i = 0; i < manifest.MeshGuid.Count; i++)
        {
            if (manifest.MeshSkinned[i] || (manifest.MeshGuid[i] == Guid.Empty))
            {
                manifest.CollisionGuid.Add(Guid.Empty);
                continue;
            }

            // The plan key is the MESH's source name, which is stable under a rename: the created
            // name below still derives from the live mesh instance, so renaming a mesh cascades to
            // its shape without the decision about it being lost.
            string key = (i < meshSourceNames.Count) ? meshSourceNames[i] : "mesh";
            key += ".collision";
            if (!options.SelectionEnabled(ImportResourceKind.Collision, key))
            {
                manifest.CollisionGuid.Add(Guid.Empty);
                continue;
            }

            Instance? meshInstance = null;
            foreach (Instance candidate in group.Instances)
            {
                if (candidate.Id == manifest.MeshGuid[i])
                {
                    meshInstance = candidate;
                    break;
                }
            }

            string name = ((meshInstance != null) ? meshInstance.Name : "mesh") + ".collision";
            string renamed = options.SelectionName(ImportResourceKind.Collision, key);
            if (!string.Equals(renamed, key, StringComparison.Ordinal))
            {
                // An explicit rename beats the derived name.
                name = renamed;
            }

            Instance? instance = ClaimedInstances.Claim(group, name, AssetTypeName, claimed);
            if (instance == null)
            {
                manifest.CollisionGuid.Add(Guid.Empty);
                continue;
            }

            CollisionShapeAsset asset = new CollisionShapeAsset
            {
                SourceMesh = manifest.MeshGuid[i],
                Cook = convex ? CollisionCookKind.ConvexHull : CollisionCookKind.TriangleMesh,
            };

            manifest.CollisionGuid.Add(instance.WriteObject(asset).IsOk
                ? instance.Id
                : Guid.Empty);
        }
    }
}
