using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core.Logging;
using MeshOptimizer;
using static MeshOptimizer.MeshOptimizerNative;

namespace Diligent.Geometry.Pipeline;

/// The cook time mesh passes: a reorder that leaves the geometry identical, and a level of detail
/// chain generated from it.
///
/// EVERY pass is a pure reorder. The triangle set, the winding, the submesh ranges and the vertex
/// VALUES are unchanged, so what renders is identical and only the fetch and cache behaviour
/// improves.
public static unsafe class MeshOptimize
{
    /// The ladder is three halvings.
    private const uint MaxGeneratedLevels = 3;

    private static int Stride => sizeof(StaticMeshVertex);

    /// Generates a level of detail chain into the source, border locked per submesh so a seam
    /// between two of them cannot crack apart.
    ///
    /// Does nothing when the source already HAS a chain, since an authored one wins, when it has no
    /// triangle submeshes, or when it is malformed. Deterministic.
    public static uint GenerateLodChain(StaticMeshSource source)
        => GenerateLodChain(source, new LodGenerationSettings());

    /// <inheritdoc cref="GenerateLodChain(StaticMeshSource)"/>
    public static uint GenerateLodChain(StaticMeshSource source, LodGenerationSettings settings)
    {
        ArgumentNullException.ThrowIfNull(source);

        int vertexCount = source.VertexBlob.Count / Stride;
        if ((vertexCount == 0) || (source.IndexData.Count == 0) || (source.SubStart.Count == 0)
            || (source.LodCount > 1))
        {
            return 0;
        }

        if (!RangesAreValid(source, vertexCount, false))
        {
            return 0;
        }

        int submeshCount = source.SubStart.Count;
        uint levelsAdded = 0;

        // Each level simplifies from the PREVIOUS one, which is cheaper and more coherent than
        // always going back to the finest.
        List<List<uint>> previous = [];
        for (int s = 0; s < submeshCount; s++)
        {
            List<uint> list = [];
            previous.Add(list);
            byte primitive = (s < source.SubPrimitive.Count) ? source.SubPrimitive[s] : (byte)0;
            if ((PrimitiveType)primitive != PrimitiveType.Triangles)
            {
                // A non triangle submesh never simplifies; its range repeats level nought.
                continue;
            }

            for (int i = 0; i < source.SubCount[s]; i++)
            {
                list.Add(source.IndexData[source.SubStart[s] + i]);
            }
        }

        fixed (byte* blob = CollectionsMarshal.AsSpan(source.VertexBlob))
        {
            float* positions = (float*)blob;
            for (uint levelIndex = 0; levelIndex < MaxGeneratedLevels; levelIndex++)
            {
                // Simplify every triangle submesh first, and commit the level only if EVERY one got
                // acceptably close: a chain is per MESH, so a level either exists for all of them
                // or not at all.
                List<List<uint>> level = [];
                for (int s = 0; s < submeshCount; s++)
                {
                    level.Add([]);
                }

                bool acceptable = true;
                int levelTriangles = 0;
                for (int s = 0; s < submeshCount; s++)
                {
                    if (previous[s].Count == 0)
                    {
                        // A non triangle submesh: empty here, and repeats below.
                        continue;
                    }

                    int sourceCount = previous[s].Count;

                    // Half the triangles, aligned.
                    int target = ((sourceCount / 3) / 2) * 3;
                    if (target < 3)
                    {
                        acceptable = false;
                        break;
                    }

                    // Simplify writes at most this many.
                    uint[] destination = new uint[sourceCount];
                    uint[] from = [.. previous[s]];
                    int written;
                    float resultError = 0.0f;
                    fixed (uint* into = destination)
                    fixed (uint* indices = from)
                    {
                        written = (int)meshopt_simplify(into, indices, (nuint)sourceCount,
                            positions, (nuint)vertexCount, (nuint)Stride, (nuint)target,
                            settings.TargetError, meshopt_SimplifyOptions.LockBorder,
                            &resultError);
                    }

                    // Accepted when the simplifier got NEAR the halving target inside the error
                    // bound. Stalling just below the source count means quality is exhausted.
                    if ((written == 0) || (written > (sourceCount * 3) / 4))
                    {
                        acceptable = false;
                        break;
                    }

                    level[s].AddRange(destination.AsSpan(0, written));
                    levelTriangles += written / 3;
                }

                if (!acceptable || (levelTriangles < (int)settings.MinTriangles))
                {
                    // The chain is as long as quality allows, never padded.
                    break;
                }

                if (source.LodCount <= 1)
                {
                    source.LodCount = 1;
                    source.LodCoverage.Clear();
                    source.LodCoverage.Add(1.0f);
                }

                for (int s = 0; s < submeshCount; s++)
                {
                    if (level[s].Count == 0)
                    {
                        // A non triangle submesh repeats its finest range, so every level keeps the
                        // full submesh table.
                        source.LodStart.Add(source.SubStart[s]);
                        source.LodIndexCount.Add(source.SubCount[s]);
                        continue;
                    }

                    source.LodStart.Add(source.IndexData.Count);
                    source.LodIndexCount.Add(level[s].Count);
                    source.IndexData.AddRange(level[s]);
                }

                source.LodCoverage.Add(0.25f * MathF.Pow(0.5f, source.LodCount - 1));
                source.LodCount++;
                levelsAdded++;
                previous = level;
            }
        }

        if (levelsAdded > 0)
        {
            string name = source.Name;
            GlobalLogger.Log(LogLevel.Information,
                $"Cook: mesh '{name}' gained {levelsAdded} level(s) of detail");
        }

        return levelsAdded;
    }

    /// A vertex cache and overdraw reorder per triangle submesh, then ONE whole mesh vertex fetch
    /// remap that reorders the blob, rewrites every index and compacts away vertices no index
    /// references.
    ///
    /// A non triangle submesh keeps its index ORDER, though the remap still rewrites its index
    /// values. Deterministic. A skinned source's parallel skinning stream receives the identical
    /// permutation, and a stream whose size does not match refuses the whole pass rather than
    /// letting the two diverge.
    public static void OptimizeStaticMeshSource(StaticMeshSource source) =>
        OptimizeStaticMeshSource(source, out _);

    /// <inheritdoc cref="OptimizeStaticMeshSource(StaticMeshSource)"/>
    public static void OptimizeStaticMeshSource(StaticMeshSource source,
        out MeshOptimizeStats stats)
    {
        ArgumentNullException.ThrowIfNull(source);

        int vertexCount = source.VertexBlob.Count / Stride;
        stats = new MeshOptimizeStats
        {
            VerticesBefore = (uint)vertexCount,
            VerticesAfter = (uint)vertexCount,
        };

        if ((vertexCount == 0) || (source.IndexData.Count == 0) || (source.SubStart.Count == 0))
        {
            return;
        }

        if (!RangesAreValid(source, vertexCount, true))
        {
            return;
        }

        SkinnedMeshSource? skinned = source as SkinnedMeshSource;
        if ((skinned != null)
            && (skinned.SkinningBlob.Count != vertexCount * sizeof(VertexSkinning)))
        {
            string name = source.Name;
            GlobalLogger.Log(LogLevel.Warning,
                $"Cook: mesh '{name}' has a skinning stream of the wrong size, so it is not optimised");
            return;
        }

        stats.AcmrBefore = TriangleAcmr(source, vertexCount);

        int uniqueCount;
        uint[] remap = new uint[vertexCount];
        byte[] remappedBlob;
        fixed (byte* blob = CollectionsMarshal.AsSpan(source.VertexBlob))
        fixed (uint* indexData = CollectionsMarshal.AsSpan(source.IndexData))
        {
            // The reorder. Positions sit at offset nought of the vertex, and 1.05 is the library's
            // recommended balance between overdraw and cache.
            float* positions = (float*)blob;
            for (int i = 0; i < source.SubStart.Count; i++)
            {
                byte primitive =
                    (i < source.SubPrimitive.Count) ? source.SubPrimitive[i] : (byte)0;
                int count = source.SubCount[i];
                if (((PrimitiveType)primitive != PrimitiveType.Triangles) || (count < 3)
                    || ((count % 3) != 0))
                {
                    continue;
                }

                uint* range = indexData + source.SubStart[i];
                meshopt_optimizeVertexCache(range, range, (nuint)count, (nuint)vertexCount);
                meshopt_optimizeOverdraw(range, range, (nuint)count, positions,
                    (nuint)vertexCount, (nuint)Stride, 1.05f);
                stats.TriangleSubmeshes++;
            }

            // A chain's levels get the same reorder: each is its own triangle range, whose
            // primitive type mirrors the submesh it came from.
            int submeshCount = source.SubStart.Count;
            for (int i = 0; i < source.LodStart.Count; i++)
            {
                int submesh = (submeshCount > 0) ? (i % submeshCount) : 0;
                byte primitive = (submesh < source.SubPrimitive.Count)
                    ? source.SubPrimitive[submesh]
                    : (byte)0;
                int count = source.LodIndexCount[i];
                if (((PrimitiveType)primitive != PrimitiveType.Triangles) || (count < 3)
                    || ((count % 3) != 0))
                {
                    continue;
                }

                uint* range = indexData + source.LodStart[i];
                meshopt_optimizeVertexCache(range, range, (nuint)count, (nuint)vertexCount);
                meshopt_optimizeOverdraw(range, range, (nuint)count, positions,
                    (nuint)vertexCount, (nuint)Stride, 1.05f);
            }

            // The whole mesh remap.
            fixed (uint* into = remap)
            {
                uniqueCount = (int)meshopt_optimizeVertexFetchRemap(into, indexData,
                    (nuint)source.IndexData.Count, (nuint)vertexCount);

                remappedBlob = new byte[uniqueCount * Stride];
                fixed (byte* destination = remappedBlob)
                {
                    meshopt_remapVertexBuffer(destination, blob, (nuint)vertexCount,
                        (nuint)Stride, into);
                }

                if (skinned != null)
                {
                    int skinStride = sizeof(VertexSkinning);
                    byte[] remappedSkin = new byte[uniqueCount * skinStride];
                    fixed (byte* skin = CollectionsMarshal.AsSpan(skinned.SkinningBlob))
                    fixed (byte* destination = remappedSkin)
                    {
                        meshopt_remapVertexBuffer(destination, skin, (nuint)vertexCount,
                            (nuint)skinStride, into);
                    }

                    skinned.SkinningBlob.Clear();
                    skinned.SkinningBlob.AddRange(remappedSkin);
                }

                meshopt_remapIndexBuffer(indexData, indexData, (nuint)source.IndexData.Count,
                    into);
            }
        }

        source.VertexBlob.Clear();
        source.VertexBlob.AddRange(remappedBlob);
        stats.VerticesAfter = (uint)uniqueCount;

        stats.AcmrAfter = TriangleAcmr(source, uniqueCount);
        string meshName = source.Name;
        uint submeshes = stats.TriangleSubmeshes;
        float before = stats.AcmrBefore;
        float after = stats.AcmrAfter;
        uint verticesBefore = stats.VerticesBefore;
        uint verticesAfter = stats.VerticesAfter;
        GlobalLogger.Log(LogLevel.Information,
            $"Cook: mesh '{meshName}' optimised {submeshes} triangle submesh(es), cache miss ratio {before} to {after}, vertices {verticesBefore} to {verticesAfter}");
    }

    /// The cache miss ratio over every triangle range, which the cook log prints and the tests
    /// watch. Sixteen entries is the modern GPU model the library recommends.
    private static float TriangleAcmr(StaticMeshSource source, int vertexCount)
    {
        float weighted = 0.0f;
        int triangles = 0;
        fixed (uint* indexData = CollectionsMarshal.AsSpan(source.IndexData))
        {
            for (int i = 0; i < source.SubStart.Count; i++)
            {
                byte primitive =
                    (i < source.SubPrimitive.Count) ? source.SubPrimitive[i] : (byte)0;
                int count = source.SubCount[i];
                if (((PrimitiveType)primitive != PrimitiveType.Triangles) || (count < 3))
                {
                    continue;
                }

                meshopt_VertexCacheStatistics statistics = meshopt_analyzeVertexCache(
                    indexData + source.SubStart[i], (nuint)count, (nuint)vertexCount, 16, 0, 0);
                weighted += statistics.acmr * (count / 3);
                triangles += count / 3;
            }
        }

        return (triangles > 0) ? weighted / triangles : 0.0f;
    }

    /// Every submesh window and every index, checked BEFORE anything is touched: a malformed asset
    /// cooks as it stands, loudly, rather than being reordered into something worse.
    private static bool RangesAreValid(StaticMeshSource source, int vertexCount, bool warn)
    {
        for (int i = 0; i < source.SubStart.Count; i++)
        {
            long start = source.SubStart[i];
            long count = (i < source.SubCount.Count) ? source.SubCount[i] : -1;
            if ((start < 0) || (count < 0) || ((start + count) > source.IndexData.Count))
            {
                if (warn)
                {
                    string name = source.Name;
                    GlobalLogger.Log(LogLevel.Warning,
                        $"Cook: mesh '{name}' submesh {i} has an invalid range, so it is not optimised");
                }

                return false;
            }
        }

        for (int i = 0; i < source.LodStart.Count; i++)
        {
            long start = source.LodStart[i];
            long count = (i < source.LodIndexCount.Count) ? source.LodIndexCount[i] : -1;
            if ((start < 0) || (count < 0) || ((start + count) > source.IndexData.Count))
            {
                if (warn)
                {
                    string name = source.Name;
                    GlobalLogger.Log(LogLevel.Warning,
                        $"Cook: mesh '{name}' level of detail range {i} is invalid, so it is not optimised");
                }

                return false;
            }
        }

        foreach (uint index in source.IndexData)
        {
            if (index >= (uint)vertexCount)
            {
                if (warn)
                {
                    string name = source.Name;
                    GlobalLogger.Log(LogLevel.Warning,
                        $"Cook: mesh '{name}' index {index} is past its {vertexCount} vertices, so it is not optimised");
                }

                return false;
            }
        }

        return true;
    }
}
