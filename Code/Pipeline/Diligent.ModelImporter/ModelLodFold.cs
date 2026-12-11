using System;
using System.Collections.Generic;
using Diligent.Models;

namespace Diligent.ModelImporter;

/// Collapsing authored level of detail meshes into the mesh they are levels of.
///
/// A model shipping "Foo", "Foo_LOD1" and "Foo_LOD2" is describing ONE mesh with a chain, and
/// importing the three as separate assets throws the author's own levels away. The fold is shared
/// by the fan out and by the review plan so the dialog lists exactly the mesh assets the import
/// will create.
internal static class ModelLodFold
{
    /// Works out, per model mesh, which mesh it folds into and which levels it absorbs.
    ///
    /// `outFoldsInto` holds the base mesh index a suffixed mesh belongs to, or MINUS ONE for a mesh
    /// of its own. `outLevels` holds, per base, the mesh indices it absorbs in suffix order.
    public static void Compute(Models.Model model, List<int> outFoldsInto, List<List<int>> outLevels)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(outFoldsInto);
        ArgumentNullException.ThrowIfNull(outLevels);

        bool hasSkin = !model.Skins.IsEmpty;
        ReadOnlySpan<ModelMesh> meshes = model.Meshes;

        outFoldsInto.Clear();
        outLevels.Clear();
        for (int i = 0; i < meshes.Length; i++)
        {
            outFoldsInto.Add(-1);
            outLevels.Add([]);
        }

        for (int i = 0; i < meshes.Length; i++)
        {
            uint level = LodSuffix.Parse(meshes[i].Name, out string lodBase);
            if (level == 0)
            {
                continue;
            }

            int baseIndex = -1;
            for (int j = 0; j < meshes.Length; j++)
            {
                if ((j != i) && string.Equals(meshes[j].Name, lodBase, StringComparison.Ordinal))
                {
                    baseIndex = j;
                    break;
                }
            }

            // No mesh of that name, so this is a plain mesh that happens to end in a suffix.
            if (baseIndex < 0)
            {
                continue;
            }

            // A MIXED pair cannot hold: the skinning stream runs parallel to the geometry, and a
            // level that disagrees with its base about having one has nothing to run beside.
            if ((ModelCook.IsSkinned(meshes[baseIndex]) && hasSkin)
                != (ModelCook.IsSkinned(meshes[i]) && hasSkin))
            {
                continue;
            }

            outFoldsInto[i] = baseIndex;

            // Sorted by the suffix NUMBER, so level two lands after level one whatever order the
            // file listed its nodes in.
            List<int> levels = outLevels[baseIndex];
            int at = levels.Count;
            for (int k = 0; k < levels.Count; k++)
            {
                if (level < LodSuffix.Parse(meshes[levels[k]].Name, out _))
                {
                    at = k;
                    break;
                }
            }

            levels.Insert(at, i);
        }
    }
}
