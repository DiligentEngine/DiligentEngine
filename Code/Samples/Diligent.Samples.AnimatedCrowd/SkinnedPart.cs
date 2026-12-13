using System.Collections.Generic;
using Diligent.Geometry;
using Diligent.Materials;

namespace Diligent.Samples.AnimatedCrowd;

/// One skinned mesh of the character, with the material it draws with.
///
/// A Quaternius character is SEVERAL skinned meshes over one skeleton, so the crowd draws one
/// instanced set per part unless they are merged.
public struct SkinnedPart
{
    /// BORROWED from the cooked model, which owns both.
    public StaticMesh? Mesh;
    public Material? Material;

    /// Its index into the model's material list, which a merged submesh has to keep.
    public int MaterialIndex = -1;

    /// The model's materials its submeshes index, in slot order (a cooked submesh's material
    /// index is a position in its mesh's slots). Owned by the app's part list.
    public List<int>? Slots;

    public SkinnedPart()
    {
    }

    public SkinnedPart(StaticMesh? mesh, Material? material, int materialIndex)
    {
        Mesh = mesh;
        Material = material;
        MaterialIndex = materialIndex;
    }
}
