using System;
using System.Collections.Generic;

namespace Diligent.Models.Resource;

/// Where a model's nodes go when it is put into a scene: one rule for the project's model prefab
/// and a host spawning a cooked model at run time.
public static class ModelPlacement
{
    /// What SkinnedMeshParent answers when the mesh stays where the file put it.
    public const int SkinnedMeshKeepsPlace = -2;

    /// Where a skinned mesh's node goes when the model is put into a scene. A skin draws in its
    /// skeleton's parent's space (the joints' palette is relative to it), and glTF ignores a
    /// skinned mesh node's own transform: so the mesh's node goes under the skeleton's parent
    /// node at identity (minus one: the model's root, when the skeleton has no parent), and its
    /// world IS the skeleton's model space wherever the file put the mesh node.
    /// SkinnedMeshKeepsPlace when it stays: the parent is not known (data before version 3) or
    /// is the mesh node or below it. The walk up is bounded by the node count (a malformed
    /// cycle).
    ///
    /// Takes the nodes as a LIST rather than the Beef's span: the walk is one body shared with
    /// the overload below, through a delegate that reads a node's parent, and a lambda cannot
    /// capture a span. Every caller holds a list anyway.
    public static int SkinnedMeshParent(IReadOnlyList<ModelNode> nodes, int skeletonParentNode,
        int meshNode)
    {
        ArgumentNullException.ThrowIfNull(nodes);
        return Walk(nodes.Count, skeletonParentNode, meshNode, i => nodes[i].ParentIndex);
    }

    /// The same rule over a manifest's node parents (ModelManifestSource.NodeParent), which an
    /// editor thumbnail reads without building the nodes.
    public static int SkinnedMeshParent(IReadOnlyList<int> nodeParents, int skeletonParentNode,
        int meshNode)
    {
        ArgumentNullException.ThrowIfNull(nodeParents);
        return Walk(nodeParents.Count, skeletonParentNode, meshNode, i => nodeParents[i]);
    }

    /// The node an unskinned mesh node rides with in a rigged model: the nearest node at or
    /// above it that is one of the skeleton's bones (<paramref name="isBone"/>), which a bone
    /// attachment moves with the animation (a weapon hung under a hand). The bones animate only
    /// as a skinning palette, so without it the mesh stands where the file put it while the skin
    /// moves. Minus one when no bone is above it. The walk up is bounded by the node count (a
    /// malformed cycle).
    public static int RigidMeshBone(IReadOnlyList<ModelNode> nodes, int meshNode,
        Func<string, bool> isBone)
    {
        ArgumentNullException.ThrowIfNull(nodes);
        ArgumentNullException.ThrowIfNull(isBone);

        int node = meshNode;
        for (int steps = 0;
            (node >= 0) && (node < nodes.Count) && (steps <= nodes.Count);
            steps++)
        {
            if (isBone(nodes[node].Name))
            {
                return node;
            }

            node = nodes[node].ParentIndex;
        }

        return -1;
    }

    /// One body for both overloads, as the Beef had: the parent of a node, however the caller
    /// holds them.
    private static int Walk(int nodeCount, int skeletonParentNode, int meshNode,
        Func<int, int> parentOf)
    {
        if ((skeletonParentNode < -1) || (skeletonParentNode >= nodeCount))
        {
            return SkinnedMeshKeepsPlace;
        }

        int node = skeletonParentNode;
        for (int steps = 0; (node >= 0) && (node < nodeCount) && (steps <= nodeCount); steps++)
        {
            if (node == meshNode)
            {
                return SkinnedMeshKeepsPlace;
            }

            node = parentOf(node);
        }

        return skeletonParentNode;
    }
}
