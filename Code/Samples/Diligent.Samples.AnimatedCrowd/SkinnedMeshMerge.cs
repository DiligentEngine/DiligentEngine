using System;
using System.Collections.Generic;
using Diligent.Geometry;

namespace Diligent.Samples.AnimatedCrowd;

/// Merges a character's skinned parts into ONE mesh, a submesh per original part.
///
/// A straight concatenation is enough because the parts share a skeleton and render in its root
/// space: there is no transform to reconcile, only index values to rebase. That is what lets the
/// crowd draw a whole character as one instanced set instead of several.
public static class SkinnedMeshMerge
{
    /// Null when there is nothing to merge.
    public static SkinnedMesh? Merge(List<SkinnedPart> parts)
    {
        if ((parts == null) || (parts.Count == 0))
        {
            return null;
        }

        SkinnedMesh merged = new SkinnedMesh();

        uint totalIndices = 0;
        foreach (SkinnedPart part in parts)
        {
            totalIndices += part.Mesh!.IndexCount;
        }

        // Resize sets the LOGICAL count up front, so Count reports the full size immediately
        // and the fill position has to be tracked separately: Add advances its own cursor.
        merged.Indices.Resize(totalIndices);

        uint written = 0;
        foreach (SkinnedPart part in parts)
        {
            StaticMesh source = part.Mesh!;
            uint vertexBase = merged.VertexCount;

            foreach (StaticMeshVertex vertex in source.Vertices)
            {
                merged.Vertices.Add(vertex);
            }

            ReadOnlySpan<VertexSkinning> skinning = source.SkinningStream;
            for (int i = 0; i < skinning.Length; ++i)
            {
                merged.Skinning.Add(skinning[i]);
            }

            // A part with no skinning stream still needs its vertices to have entries, or the
            // two streams desynchronise for everything after it.
            while (merged.Skinning.Count < merged.Vertices.Count)
            {
                merged.Skinning.Add(new VertexSkinning());
            }

            if (source.SubMeshes.Count == 0)
            {
                SubMesh submesh = new SubMesh
                {
                    StartIndex = (int)written,
                    IndexCount = (int)source.IndexCount,
                    MaterialIndex = (part.MaterialIndex >= 0) ? part.MaterialIndex : 0,
                };

                for (uint k = 0; k < source.IndexCount; ++k)
                {
                    merged.Indices.Add(source.Indices.Get(k) + vertexBase);
                    ++written;
                }

                merged.SubMeshes.Add(submesh);
            }
            else
            {
                foreach (SubMesh original in source.SubMeshes)
                {
                    SubMesh submesh = original;
                    submesh.StartIndex = (int)written;

                    // The part's submeshes index its own slots; the merged mesh indexes the
                    // model's whole list.
                    List<int>? slots = part.Slots;
                    submesh.MaterialIndex = ((original.MaterialIndex >= 0) && (slots != null)
                        && (original.MaterialIndex < slots.Count))
                        ? slots[original.MaterialIndex]
                        : ((part.MaterialIndex >= 0) ? part.MaterialIndex : 0);

                    for (int k = 0; k < original.IndexCount; ++k)
                    {
                        merged.Indices.Add(
                            source.Indices.Get((uint)(original.StartIndex + k)) + vertexBase);
                        ++written;
                    }

                    merged.SubMeshes.Add(submesh);
                }
            }
        }

        if (parts[0].Mesh is SkinnedMesh first)
        {
            merged.SkeletonIndex = first.SkeletonIndex;
        }

        merged.CalculateBounds();
        return merged;
    }
}
