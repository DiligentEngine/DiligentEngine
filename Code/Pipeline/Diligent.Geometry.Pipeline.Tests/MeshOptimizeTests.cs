using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.Geometry.Pipeline.Tests;

/// The cook time optimisation pass.
///
/// Everything it does is a REORDER, so the cases pin what cannot change (the triangles, the submesh
/// ranges, the vertex values, the order of a non triangle stream), the win it exists for (the cache
/// miss rate falls), and the guard (malformed input passes through untouched).
public sealed class MeshOptimizeTests
{
    [Fact]
    public void AReorderKeepsTheTrianglesAndImprovesTheCacheRate()
    {
        StaticMeshSource source = new StaticMeshSource();
        MeshSourceFixture.HostileGrid(24, source);

        List<Float3[]> before = MeshSourceFixture.SubmeshTriangles(source, 0);
        int vertexBytes = source.VertexBlob.Count;
        int indexCount = source.IndexData.Count;

        MeshOptimize.OptimizeStaticMeshSource(source, out MeshOptimizeStats stats);

        // Every vertex is referenced here, so nothing compacts and the shape is untouched.
        Assert.Equal(0, source.SubStart[0]);
        Assert.Equal(indexCount, source.SubCount[0]);
        Assert.Equal(indexCount, source.IndexData.Count);
        Assert.Equal(vertexBytes, source.VertexBlob.Count);
        Assert.Equal(1u, stats.TriangleSubmeshes);
        Assert.Equal(stats.VerticesBefore, stats.VerticesAfter);

        List<Float3[]> after = MeshSourceFixture.SubmeshTriangles(source, 0);
        Assert.True(MeshSourceFixture.SameTriangles(before, after));

        // The point of the pass.
        Assert.True(stats.AcmrAfter < stats.AcmrBefore);

        // And it is IDEMPOTENT: running it again neither changes the surface nor undoes the win,
        // which a pass with a bias in it would.
        MeshOptimize.OptimizeStaticMeshSource(source, out MeshOptimizeStats again);
        List<Float3[]> twice = MeshSourceFixture.SubmeshTriangles(source, 0);
        Assert.True(MeshSourceFixture.SameTriangles(before, twice));
        Assert.True(again.AcmrAfter <= (stats.AcmrAfter + 1.0e-6f));
    }

    /// A line range is ORDER SENSITIVE, so it is left alone while the triangles reorder around it,
    /// and a vertex nothing references compacts away from the buffer.
    [Fact]
    public void ANonTriangleRangeKeepsItsOrderAndDeadVerticesCompact()
    {
        StaticMeshSource source = new StaticMeshSource();
        List<StaticMeshVertex> vertices = [];
        for (uint i = 0; i < 6; i++)
        {
            vertices.Add(new StaticMeshVertex
            {
                Position = new Float3(i, i * 2, 0.0f),
            });
        }

        // Vertex five is referenced by nothing.
        MeshSourceFixture.SetVertices(source, vertices);

        source.IndexData.AddRange([0, 1, 2, 2, 1, 3]);
        source.IndexData.AddRange([4, 0, 3, 2]);
        MeshSourceFixture.ClearSubmeshes(source);
        MeshSourceFixture.AddSubmesh(source, 0, 6, 0, PrimitiveType.Triangles);
        MeshSourceFixture.AddSubmesh(source, 6, 4, 1, PrimitiveType.Lines);

        List<Float3[]> before = MeshSourceFixture.SubmeshTriangles(source, 0);
        List<Float3> linesBefore = [];
        for (int i = 0; i < 4; i++)
        {
            linesBefore.Add(MeshSourceFixture.PositionOf(source, source.IndexData[6 + i]));
        }

        MeshOptimize.OptimizeStaticMeshSource(source, out MeshOptimizeStats stats);

        // The lines were not reordered.
        Assert.Equal(1u, stats.TriangleSubmeshes);
        Assert.Equal(6u, stats.VerticesBefore);
        Assert.Equal(5u, stats.VerticesAfter);
        Assert.Equal(5 * Marshal.SizeOf<StaticMeshVertex>(), source.VertexBlob.Count);

        List<Float3[]> after = MeshSourceFixture.SubmeshTriangles(source, 0);
        Assert.True(MeshSourceFixture.SameTriangles(before, after));

        // The line indices were remapped, but the POSITIONS they name, in order, are the same
        // segments: a reordered line list would draw different lines.
        for (int i = 0; i < 4; i++)
        {
            Assert.Equal(linesBefore[i],
                MeshSourceFixture.PositionOf(source, source.IndexData[6 + i]));
        }

        foreach (uint index in source.IndexData)
        {
            Assert.True(index < 5);
        }
    }

    /// Malformed input is REFUSED rather than half fixed: a pass that reorders around a broken index
    /// would turn a visible fault into a silent one.
    [Fact]
    public void MalformedInputPassesThroughUntouched()
    {
        List<StaticMeshVertex> one = [new StaticMeshVertex()];

        StaticMeshSource outOfRange = new StaticMeshSource();
        MeshSourceFixture.SetVertices(outOfRange, one);
        outOfRange.IndexData.AddRange([0, 7, 0]);
        MeshSourceFixture.AddSubmesh(outOfRange, 0, 3, 0, PrimitiveType.Triangles);
        MeshOptimize.OptimizeStaticMeshSource(outOfRange, out MeshOptimizeStats stats);
        Assert.Equal(7u, outOfRange.IndexData[1]);
        Assert.Equal(0u, stats.TriangleSubmeshes);

        StaticMeshSource badRange = new StaticMeshSource();
        MeshSourceFixture.SetVertices(badRange, one);
        badRange.IndexData.Add(0);

        // Past the buffer.
        MeshSourceFixture.AddSubmesh(badRange, 0, 9, 0, PrimitiveType.Triangles);
        MeshOptimize.OptimizeStaticMeshSource(badRange, out stats);
        Assert.Single(badRange.IndexData);
        Assert.Equal(0u, stats.TriangleSubmeshes);

        StaticMeshSource empty = new StaticMeshSource();
        MeshOptimize.OptimizeStaticMeshSource(empty, out stats);
        Assert.Equal(0u, stats.VerticesBefore);
        Assert.Equal(0u, stats.TriangleSubmeshes);
    }

    /// A dense mesh grows a halving chain; one that already has a chain, or one too small to be
    /// worth it, does not.
    [Fact]
    public void ADenseMeshGrowsAHalvingChain()
    {
        StaticMeshSource source = new StaticMeshSource();
        MeshSourceFixture.HostileGrid(48, source);
        int lod0Indices = source.IndexData.Count;

        uint added = MeshOptimize.GenerateLodChain(source);
        Assert.True(added >= 1);
        Assert.Equal(1 + added, source.LodCount);
        Assert.Equal((int)added, source.LodStart.Count);
        Assert.Equal((int)source.LodCount, source.LodCoverage.Count);
        Assert.True(Abs(source.LodCoverage[1] - 0.25f) < 0.001f);

        // The base is untouched, each level lands well under its predecessor, and every index still
        // points into the shared buffer.
        Assert.Equal(lod0Indices, source.SubCount[0]);
        int previous = lod0Indices;
        for (uint level = 0; level < added; level++)
        {
            int count = source.LodIndexCount[(int)level];
            Assert.True(count > 0);
            Assert.True(count <= ((previous * 3) / 4));
            previous = count;
        }

        int vertexCount = source.VertexBlob.Count / Marshal.SizeOf<StaticMeshVertex>();
        foreach (uint index in source.IndexData)
        {
            Assert.True(index < (uint)vertexCount);
        }

        // The chain survives the optimiser and the runtime fill.
        MeshOptimize.OptimizeStaticMeshSource(source);
        StaticMesh mesh = new StaticMesh();
        source.FillStatic(mesh);
        Assert.Equal(source.LodCount, mesh.LodCount);

        // An AUTHORED chain always wins: generation never runs over one.
        Assert.Equal(0u, MeshOptimize.GenerateLodChain(source));

        StaticMeshSource tiny = new StaticMeshSource();
        MeshSourceFixture.HostileGrid(1, tiny);
        Assert.Equal(0u, MeshOptimize.GenerateLodChain(tiny));
        Assert.Equal(1u, tiny.LodCount);
    }

    /// The skinning stream runs PARALLEL to the vertices, so it takes the same permutation and the
    /// same compaction, or every vertex ends up skinned by another's bone.
    [Fact]
    public void ASkinnedSourcesParallelStreamFollowsThePermutation()
    {
        SkinnedMeshSource source = new SkinnedMeshSource();
        List<StaticMeshVertex> vertices = [];
        List<VertexSkinning> skinning = [];
        for (uint i = 0; i < 6; i++)
        {
            vertices.Add(new StaticMeshVertex
            {
                Position = new Float3(i, 0.0f, 0.0f),
            });

            VertexSkinning bind = new VertexSkinning();

            // The pairing the case checks after the shuffle.
            bind.Joints[0] = (ushort)i;
            skinning.Add(bind);
        }

        MeshSourceFixture.SetVertices(source, vertices);
        MeshSourceFixture.SetSkinning(source, skinning);

        // Five is dead.
        source.IndexData.AddRange([0, 1, 2, 2, 1, 3, 0, 3, 4]);
        MeshSourceFixture.AddSubmesh(source, 0, 9, 0, PrimitiveType.Triangles);

        MeshOptimize.OptimizeStaticMeshSource(source, out MeshOptimizeStats stats);
        Assert.Equal(5u, stats.VerticesAfter);
        Assert.Equal(5 * Marshal.SizeOf<VertexSkinning>(), source.SkinningBlob.Count);

        Span<StaticMeshVertex> outVertices = MemoryMarshal.Cast<byte, StaticMeshVertex>(
            CollectionsMarshal.AsSpan(source.VertexBlob));
        Span<VertexSkinning> outSkinning = MemoryMarshal.Cast<byte, VertexSkinning>(
            CollectionsMarshal.AsSpan(source.SkinningBlob));
        for (int i = 0; i < 5; i++)
        {
            Assert.Equal((ushort)outVertices[i].Position.X, outSkinning[i].Joints[0]);
        }

        // A stream that does not match REFUSES the whole pass rather than letting the two diverge.
        SkinnedMeshSource mismatched = new SkinnedMeshSource();
        MeshSourceFixture.SetVertices(mismatched, vertices);
        mismatched.IndexData.AddRange(source.IndexData);
        MeshSourceFixture.AddSubmesh(mismatched, 0, 9, 0, PrimitiveType.Triangles);
        MeshSourceFixture.SetSkinning(mismatched, skinning.GetRange(0, 3));

        uint firstBefore = mismatched.IndexData[0];
        MeshOptimize.OptimizeStaticMeshSource(mismatched, out stats);
        Assert.Equal(firstBefore, mismatched.IndexData[0]);
        Assert.Equal(0u, stats.TriangleSubmeshes);
    }
}
