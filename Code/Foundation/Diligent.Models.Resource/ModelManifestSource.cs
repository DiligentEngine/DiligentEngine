using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Core.Serialization;

namespace Diligent.Models.Resource;

/// The cooked manifest: the ids of every leaf a model is assembled from, and the hierarchy
/// that arranges them.
///
/// A model owns NOTHING here. Every mesh, material, texture, skeleton and clip is its own
/// cooked resource, referenced by id, so two models sharing a material share one copy of it
/// and reimporting one leaf does not recook the rest.
///
/// FLAT PARALLEL ARRAYS, so the serializer never nests: the node hierarchy is spread across
/// six arrays rather than an array of records holding strings.
///
/// Data version 2 records the per mesh material slots: a manifest written before it is refused
/// rather than guessed at, and the remedy is a re-import, which rewrites the manifest beside
/// freshly cooked meshes. Version 3 appends the skeleton's parent node; a version 2 manifest
/// still reads, knowing no parent, and its prefab keeps the file's placement.
[Serialized(3, false, 2)]
public sealed partial class ModelManifestSource
{
    // Per mesh.
    public List<Guid> MeshGuid = [];

    /// Whether the mesh at the same index is skinned, which decides what it binds as.
    public List<bool> MeshSkinned = [];

    /// The material index per mesh, minus one for none.
    public List<int> MeshMaterial = [];

    /// The cooked collision shape per mesh, nil for none.
    public List<Guid> CollisionGuid = [];

    /// The material slots every mesh uses, concatenated; MeshSlotStart and MeshSlotCount cut
    /// it up per mesh. Each entry is an index into MaterialGuid, and a cooked submesh's
    /// material index is a POSITION in its mesh's run rather than an index into MaterialGuid
    /// directly. A mesh with no parts, a held LOD slot among them, has a count of nought.
    public List<int> MeshMaterialSlot = [];

    /// Parallel to MeshGuid.
    public List<int> MeshSlotStart = [];
    public List<int> MeshSlotCount = [];

    // Per material.
    public List<Guid> MaterialGuid = [];

    /// The albedo texture per material, nil for none.
    public List<Guid> MaterialAlbedo = [];

    // Per node.
    public List<string> NodeName = [];
    public List<int> NodeParent = [];
    public List<Float3> NodeTranslation = [];
    public List<Quaternion> NodeRotation = [];
    public List<Float3> NodeScale = [];
    public List<int> NodeMesh = [];

    /// Nil when the model has no skin at all.
    public Guid SkeletonGuid;
    public List<Guid> AnimationGuid = [];

    /// The model space bounds, which is what a spawn fits or places against without having to
    /// load a single mesh.
    public Float3 BoundsMin = new Float3(0, 0, 0);
    public Float3 BoundsMax = new Float3(0, 0, 0);

    /// The node the skeleton hangs from (the skin's root joint's parent: Blender's armature
    /// object), minus one for the scene root, minus two unknown (no skin, or data before
    /// version 3). A skin draws in this node's space, so the prefab puts each skinned mesh here
    /// at identity (glTF ignores a skinned mesh node's own transform).
    [Appended(3)]
    public int SkeletonParentNode = -2;

    /// Appends one mesh's material slots, keeping the three arrays in step. Called once per
    /// mesh, in the same order the mesh ids are added.
    public void AddMeshMaterialSlots(ReadOnlySpan<int> slots)
    {
        MeshSlotStart.Add(MeshMaterialSlot.Count);
        MeshSlotCount.Add(slots.Length);
        MeshMaterialSlot.AddRange(slots);
    }

    /// One mesh's material slots, empty when it has none or the manifest records none.
    public ReadOnlySpan<int> MaterialSlotsOf(int meshIndex)
    {
        if ((meshIndex < 0) || (meshIndex >= MeshSlotStart.Count)
            || (meshIndex >= MeshSlotCount.Count))
        {
            return default;
        }

        int start = MeshSlotStart[meshIndex];
        int count = MeshSlotCount[meshIndex];
        if ((start < 0) || (count <= 0) || (start + count > MeshMaterialSlot.Count))
        {
            return default;
        }

        return CollectionsMarshal.AsSpan(MeshMaterialSlot).Slice(start, count);
    }

    /// Rebuilds the hierarchy into owned nodes.
    ///
    /// The PARENT array is what says how many nodes there are: it is the one field every node
    /// must have, and a name or a transform missing from a short array falls back rather than
    /// truncating the hierarchy.
    public void FillNodes(List<ModelNode> outNodes)
    {
        ArgumentNullException.ThrowIfNull(outNodes);

        outNodes.Clear();

        for (int i = 0; i < NodeParent.Count; i++)
        {
            ModelNode node = new ModelNode
            {
                ParentIndex = NodeParent[i],
                Name = (i < NodeName.Count) ? NodeName[i] : string.Empty,
                LocalTransform = new Transform(
                    (i < NodeTranslation.Count) ? NodeTranslation[i] : new Float3(0, 0, 0),
                    (i < NodeRotation.Count) ? NodeRotation[i] : Quaternion.Identity,
                    (i < NodeScale.Count) ? NodeScale[i] : new Float3(1, 1, 1)),
                MeshIndex = (i < NodeMesh.Count) ? NodeMesh[i] : -1,
            };
            outNodes.Add(node);
        }
    }
}
