using System;
using System.Collections.Generic;
using Diligent.Animation;
using Diligent.Core;
using Diligent.Geometry;
using Diligent.Materials;
using Diligent.Resource;

namespace Diligent.Models.Resource;

/// The runtime model: the hierarchy, and everything it was assembled from, resolved.
///
/// Every leaf is held as a PROXY rather than a pointer, because the manager owns them and a
/// reload has to reach the model without it noticing: a proxy answers whatever is bound to
/// its id now. The dependency edges the bind recorded are what keep them all alive.
public sealed class ModelResource
{
    public List<ModelNode> Nodes { get; } = [];

    /// The meshes, in manifest order. Held as the base type: a skinned mesh sits here too,
    /// and the renderer asks whether it is skinned rather than being told twice.
    public List<Proxy<StaticMesh>> Meshes { get; } = [];

    public List<bool> MeshSkinned { get; } = [];

    /// The material index per mesh, minus one for none.
    public List<int> MeshMaterial { get; } = [];

    /// Every mesh's material slots, concatenated, and the run per mesh, as the manifest has
    /// them: a cooked submesh's material index is a POSITION in its mesh's run, not an index
    /// into Materials. Empty for a manifest from before the slots.
    public List<int> MeshMaterialSlot { get; } = [];
    public List<int> MeshSlotStart { get; } = [];
    public List<int> MeshSlotCount { get; } = [];

    public List<Proxy<Material>> Materials { get; } = [];

    /// Null when the model has no skin.
    public Proxy<Skeleton> Skeleton { get; set; } = new Proxy<Skeleton>(null);

    /// The manifest's skeleton parent node, for ModelPlacement.SkinnedMeshParent.
    public int SkeletonParentNode { get; set; } = -2;

    public List<Proxy<AnimationClip>> Animations { get; } = [];

    public Float3 BoundsMin { get; set; } = new Float3(0, 0, 0);

    public Float3 BoundsMax { get; set; } = new Float3(0, 0, 0);

    /// The mesh at an index, or null when the index names nothing or nothing is bound there.
    public StaticMesh? Mesh(int index) =>
        ((index >= 0) && (index < Meshes.Count)) ? Meshes[index].Get : null;

    /// The indices into Materials that a mesh's submeshes index, in slot order: the material
    /// list an entity drawing the mesh binds. Empty for a mesh whose parts name no material (the
    /// default material draws it), or one past the list. Only a manifest recording no slot lists
    /// at all (one from before them) gives every material, in order, its submeshes indexing the
    /// model wide list.
    public void MeshMaterialIndices(int meshIndex, List<int> outIndices)
    {
        ArgumentNullException.ThrowIfNull(outIndices);

        outIndices.Clear();
        if (MeshSlotStart.Count != 0)
        {
            if ((meshIndex < 0) || (meshIndex >= MeshSlotStart.Count)
                || (meshIndex >= MeshSlotCount.Count))
            {
                return;
            }

            int start = MeshSlotStart[meshIndex];
            int count = MeshSlotCount[meshIndex];
            if ((start >= 0) && (count > 0) && (start + count <= MeshMaterialSlot.Count))
            {
                for (int i = 0; i < count; i++)
                {
                    outIndices.Add(MeshMaterialSlot[start + i]);
                }
            }

            return;
        }

        for (int i = 0; i < Materials.Count; i++)
        {
            outIndices.Add(i);
        }
    }

    /// The material a mesh draws with, or null when it has none.
    public Material? MaterialForMesh(int meshIndex)
    {
        if ((meshIndex < 0) || (meshIndex >= MeshMaterial.Count))
        {
            return null;
        }

        int index = MeshMaterial[meshIndex];
        return ((index >= 0) && (index < Materials.Count)) ? Materials[index].Get : null;
    }
}
