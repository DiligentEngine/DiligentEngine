using System;
using Diligent.Models;
using Diligent.Models.Resource;

namespace Diligent.ModelImporter;

/// Recording the node hierarchy the file described.
///
/// Hierarchy PRESERVING, deliberately: a node becomes an entity rather than everything being
/// merged into one mesh, so what the author built is what arrives.
internal static class ModelImportNodes
{
    public static void Import(Models.Model model, ModelManifestSource manifest)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(manifest);

        ReadOnlySpan<ModelBone> bones = model.Bones;
        for (int i = 0; i < bones.Length; i++)
        {
            ModelBone bone = bones[i];
            manifest.NodeName.Add(bone.Name);
            manifest.NodeParent.Add(bone.ParentIndex);
            manifest.NodeTranslation.Add(bone.Translation);
            manifest.NodeRotation.Add(bone.Rotation);
            manifest.NodeScale.Add(bone.Scale);
            manifest.NodeMesh.Add(bone.MeshIndex);
        }
    }
}
