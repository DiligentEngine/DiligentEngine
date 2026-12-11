using System;
using System.Runtime.InteropServices;
using Diligent.Geometry;
using Diligent.Models;
using static Diligent.Core.Math;

namespace Diligent.ModelImporter;

/// Attaching an authored level of detail to the mesh it belongs to.
///
/// A level's vertices join the shared blob, its indices join the one index buffer offset past what
/// was already there, and one range lands per part.
internal static class LodChain
{
    /// Appends an ALREADY converted level to a base.
    ///
    /// The level's part count has to MATCH the base's submesh count: the material layout belongs to
    /// the chain as a whole and a level never re-sorts it. A mismatch is refused with the base
    /// untouched, because half an appended level is worse than none.
    public static bool AppendConverted(StaticMeshSource level, StaticMeshSource @base)
    {
        ArgumentNullException.ThrowIfNull(level);
        ArgumentNullException.ThrowIfNull(@base);

        if ((level.SubStart.Count != @base.SubStart.Count) || (@base.SubStart.Count == 0))
        {
            return false;
        }

        int stride = Marshal.SizeOf<StaticMeshVertex>();
        uint baseVertexCount = (uint)(@base.VertexBlob.Count / stride);
        int indexBase = @base.IndexData.Count;

        @base.VertexBlob.AddRange(level.VertexBlob);
        foreach (uint index in level.IndexData)
        {
            @base.IndexData.Add(index + baseVertexCount);
        }

        if (@base.LodCount <= 1)
        {
            @base.LodCount = 1;
            @base.LodCoverage.Clear();
            @base.LodCoverage.Add(1.0f);
        }

        for (int s = 0; s < level.SubStart.Count; s++)
        {
            @base.LodStart.Add(indexBase + level.SubStart[s]);
            @base.LodIndexCount.Add(level.SubCount[s]);
        }

        // A halving ladder, which is the same one a generated chain uses, so an authored and a
        // generated chain switch at the same coverage.
        @base.LodCoverage.Add(0.25f * Pow(0.5f, (float)(@base.LodCount - 1)));
        @base.LodCount++;
        return true;
    }

    public static bool AppendFromModel(ModelMesh lodMesh, StaticMeshSource @base)
    {
        StaticMeshSource level = new StaticMeshSource();
        MeshConvert.StaticFromModel(lodMesh, level);
        return AppendConverted(level, @base);
    }

    /// The SKINNED case: the level's parallel skinning stream appends in lockstep with its
    /// vertices, so the two cannot diverge. A level whose stream does not match its own vertex
    /// count is refused before anything is appended.
    public static bool AppendFromModel(ModelMesh lodMesh, SkinnedMeshSource @base)
    {
        ArgumentNullException.ThrowIfNull(@base);

        SkinnedMeshSource level = new SkinnedMeshSource();
        MeshConvert.SkinnedFromModel(lodMesh, @base.SkeletonIndex, level);

        int levelVertices = level.VertexBlob.Count / Marshal.SizeOf<StaticMeshVertex>();
        if (level.SkinningBlob.Count != (levelVertices * Marshal.SizeOf<VertexSkinning>()))
        {
            return false;
        }

        if (!AppendConverted(level, @base))
        {
            return false;
        }

        @base.SkinningBlob.AddRange(level.SkinningBlob);
        return true;
    }
}
