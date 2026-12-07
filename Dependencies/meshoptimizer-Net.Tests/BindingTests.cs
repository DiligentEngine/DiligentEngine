using System;
using System.Collections.Generic;
using Xunit;

using static MeshOptimizer.MeshOptimizerNative;

namespace MeshOptimizer.Tests;

/// Drives the binding against the real meshoptimizer, on a generated grid mesh.
///
/// A grid is the right fixture: it has a known vertex and triangle count, duplicate positions
/// to weld, a topological border for the lock options, and enough triangles that the optimisers
/// and the simplifier have something to do. Everything here is a property of the result rather
/// than an exact ordering, because the orderings are the library's business and upstream is free
/// to change them; what a binding can get wrong is a size, a stride or an argument's position,
/// and all three show up as a count that does not add up.
public unsafe class BindingTests
{
    /// Interleaved position and a second attribute, which is what a real vertex buffer looks
    /// like and what makes `vertex_size` different from `vertex_positions_stride`.
    private struct Vertex
    {
        public float X;
        public float Y;
        public float Z;
        public float U;
        public float V;
    }

    [Fact]
    public void TheVersionIsTheOneTheHeaderNames()
    {
        // Restated from the Beef, and the point of the case is that the vendoring has not moved
        // under the binding without anyone noticing.
        Assert.Equal(1020, MESHOPTIMIZER_VERSION);
    }

    /// A grid built with every triangle holding its own three vertices welds down to the shared
    /// grid, which is both the remap generator and the two remap appliers in one case.
    [Fact]
    public void AnUnweldedGridWeldsDownToItsSharedVertices()
    {
        BuildUnweldedGrid(4, out Vertex[] vertices, out uint[] indices);

        // 4x4 quads, two triangles each, three vertices each, none shared.
        Assert.Equal(4 * 4 * 2 * 3, vertices.Length);
        Assert.Equal(vertices.Length, indices.Length);

        uint[] remap = new uint[vertices.Length];
        nuint unique;
        fixed (uint* remapPtr = remap)
        fixed (uint* indicesPtr = indices)
        fixed (Vertex* verticesPtr = vertices)
        {
            unique = meshopt_generateVertexRemap(remapPtr, indicesPtr, (nuint)indices.Length,
                verticesPtr, (nuint)vertices.Length, (nuint)sizeof(Vertex));
        }

        // A 5x5 lattice of corners, which is what a 4x4 grid of quads shares down to.
        Assert.Equal((nuint)25, unique);

        uint[] newIndices = new uint[indices.Length];
        Vertex[] newVertices = new Vertex[unique];
        fixed (uint* remapPtr = remap)
        fixed (uint* indicesPtr = indices)
        fixed (uint* newIndicesPtr = newIndices)
        fixed (Vertex* verticesPtr = vertices)
        fixed (Vertex* newVerticesPtr = newVertices)
        {
            meshopt_remapIndexBuffer(newIndicesPtr, indicesPtr, (nuint)indices.Length, remapPtr);
            meshopt_remapVertexBuffer(newVerticesPtr, verticesPtr, (nuint)vertices.Length,
                (nuint)sizeof(Vertex), remapPtr);
        }

        // Every index now points inside the welded buffer, and the triangles still cover the
        // same positions: the remap moved the data, it did not invent any.
        foreach (uint index in newIndices)
        {
            Assert.InRange(index, 0u, (uint)unique - 1);
        }

        for (int i = 0; i < indices.Length; i++)
        {
            Vertex before = vertices[indices[i]];
            Vertex after = newVertices[newIndices[i]];
            Assert.Equal(before.X, after.X);
            Assert.Equal(before.Y, after.Y);
            Assert.Equal(before.U, after.U);
        }
    }

    /// The cache optimiser is a permutation of the triangles, which is the property to hold it
    /// to: the same triangles, reordered. The analyzer then says it got better.
    [Fact]
    public void TheCacheOptimiserPermutesTrianglesAndImprovesTheAnalyzer()
    {
        BuildWeldedGrid(16, out Vertex[] vertices, out uint[] indices);

        // Deliberately cache hostile: every other triangle, then the rest.
        uint[] scrambled = Scramble(indices);

        uint[] optimised = new uint[indices.Length];
        meshopt_VertexCacheStatistics before;
        meshopt_VertexCacheStatistics after;

        fixed (uint* scrambledPtr = scrambled)
        fixed (uint* optimisedPtr = optimised)
        {
            meshopt_optimizeVertexCache(optimisedPtr, scrambledPtr, (nuint)scrambled.Length,
                (nuint)vertices.Length);

            before = meshopt_analyzeVertexCache(scrambledPtr, (nuint)scrambled.Length,
                (nuint)vertices.Length, 32, 32, 32);
            after = meshopt_analyzeVertexCache(optimisedPtr, (nuint)optimised.Length,
                (nuint)vertices.Length, 32, 32, 32);
        }

        // The same set of triangles, as sorted corner triples.
        Assert.Equal(SortedTriangles(scrambled), SortedTriangles(optimised));

        // ACMR is transformed vertices per triangle: lower is better, and the whole point of
        // the call is that it goes down.
        Assert.True(after.acmr < before.acmr, $"acmr {before.acmr} to {after.acmr}");
        Assert.True(after.atvr < before.atvr, $"atvr {before.atvr} to {after.atvr}");
        Assert.True(after.vertices_transformed > 0);
    }

    /// The fetch optimiser rewrites the index buffer IN PLACE and reorders the vertices, and
    /// returns the vertex count it kept. A mesh that uses every vertex keeps them all.
    [Fact]
    public void TheFetchOptimiserReordersVerticesAndKeepsTheMesh()
    {
        BuildWeldedGrid(8, out Vertex[] vertices, out uint[] indices);

        uint[] working = (uint[])indices.Clone();
        Vertex[] reordered = new Vertex[vertices.Length];

        nuint kept;
        fixed (uint* workingPtr = working)
        fixed (Vertex* verticesPtr = vertices)
        fixed (Vertex* reorderedPtr = reordered)
        {
            kept = meshopt_optimizeVertexFetch(reorderedPtr, workingPtr, (nuint)working.Length,
                verticesPtr, (nuint)vertices.Length, (nuint)sizeof(Vertex));
        }

        Assert.Equal((nuint)vertices.Length, kept);

        // The triangles still describe the same geometry through the new buffer.
        for (int i = 0; i < indices.Length; i++)
        {
            Vertex before = vertices[indices[i]];
            Vertex after = reordered[working[i]];
            Assert.Equal(before.X, after.X);
            Assert.Equal(before.Y, after.Y);
        }
    }

    /// The simplifier, with the two outputs that matter: the index count it reached and the
    /// error it cost. Asking for half gives at most half.
    [Fact]
    public void TheSimplifierReachesItsTargetAndReportsItsError()
    {
        BuildWeldedGrid(16, out Vertex[] vertices, out uint[] indices);

        nuint target = (nuint)(indices.Length / 2);
        uint[] simplified = new uint[indices.Length];
        float error = -1.0f;
        nuint count;
        float scale;

        fixed (uint* simplifiedPtr = simplified)
        fixed (uint* indicesPtr = indices)
        fixed (Vertex* verticesPtr = vertices)
        {
            float* positions = (float*)verticesPtr;
            count = meshopt_simplify(simplifiedPtr, indicesPtr, (nuint)indices.Length, positions,
                (nuint)vertices.Length, (nuint)sizeof(Vertex), target, 0.05f,
                meshopt_SimplifyOptions.None, &error);

            scale = meshopt_simplifyScale(positions, (nuint)vertices.Length,
                (nuint)sizeof(Vertex));
        }

        Assert.True(count <= target, $"asked for {target}, got {count}");
        Assert.True(count > 0, "the simplifier removed everything");
        Assert.True(count % 3 == 0, $"{count} indices is not whole triangles");

        // The error was written, and it is a relative one: multiplied by the scale it becomes
        // world units, which is the only reason the scale call exists.
        Assert.True(error >= 0.0f, $"error {error} was not written");
        Assert.True(scale > 0.0f, $"scale {scale}");

        foreach (uint index in simplified.AsSpan(0, (int)count))
        {
            Assert.InRange(index, 0u, (uint)vertices.Length - 1);
        }
    }

    /// The options flag reaches the library, which is the thing a C# enum over a uint can get
    /// wrong. Locking the border leaves the grid's outer ring in place, so the simplifier
    /// cannot go as far as it does unlocked.
    [Fact]
    public void LockingTheBorderConstrainsTheSimplifier()
    {
        BuildWeldedGrid(16, out Vertex[] vertices, out uint[] indices);

        nuint target = (nuint)(indices.Length / 8);
        uint[] free = new uint[indices.Length];
        uint[] locked = new uint[indices.Length];
        float freeError = 0.0f;
        float lockedError = 0.0f;
        nuint freeCount;
        nuint lockedCount;

        fixed (uint* freePtr = free)
        fixed (uint* lockedPtr = locked)
        fixed (uint* indicesPtr = indices)
        fixed (Vertex* verticesPtr = vertices)
        {
            float* positions = (float*)verticesPtr;
            freeCount = meshopt_simplify(freePtr, indicesPtr, (nuint)indices.Length, positions,
                (nuint)vertices.Length, (nuint)sizeof(Vertex), target, 1.0f,
                meshopt_SimplifyOptions.None, &freeError);
            lockedCount = meshopt_simplify(lockedPtr, indicesPtr, (nuint)indices.Length,
                positions, (nuint)vertices.Length, (nuint)sizeof(Vertex), target, 1.0f,
                meshopt_SimplifyOptions.LockBorder, &lockedError);
        }

        // A locked border is strictly more constrained, so it cannot end up with fewer
        // triangles than the unconstrained run.
        Assert.True(lockedCount >= freeCount,
            $"locked {lockedCount} against free {freeCount}");
        Assert.True(lockedCount > 0);
    }

    /// The shadow index buffer treats equal POSITIONS as one vertex whatever else differs,
    /// which is the case where `vertex_size` and `vertex_stride` are different arguments and a
    /// binding that swapped them would quietly weld the wrong thing.
    [Fact]
    public void TheShadowIndexBufferWeldsByPositionAlone()
    {
        // Two vertices at the same place with different UVs: a UV seam.
        Vertex[] vertices =
        [
            new Vertex { X = 0, Y = 0, Z = 0, U = 0, V = 0 },
            new Vertex { X = 1, Y = 0, Z = 0, U = 0, V = 0 },
            new Vertex { X = 0, Y = 1, Z = 0, U = 0, V = 0 },
            new Vertex { X = 0, Y = 0, Z = 0, U = 1, V = 1 },
        ];
        uint[] indices = [0, 1, 2, 3, 1, 2];

        uint[] shadow = new uint[indices.Length];
        fixed (uint* shadowPtr = shadow)
        fixed (uint* indicesPtr = indices)
        fixed (Vertex* verticesPtr = vertices)
        {
            meshopt_generateShadowIndexBuffer(shadowPtr, indicesPtr, (nuint)indices.Length,
                verticesPtr, (nuint)vertices.Length, sizeof(float) * 3, (nuint)sizeof(Vertex));
        }

        // Vertex 3 is vertex 0's position, so the shadow buffer points both at the same one.
        Assert.Equal(shadow[0], shadow[3]);

        // And the two triangles now share all three corners, being the same triangle.
        Assert.Equal(shadow[1], shadow[4]);
        Assert.Equal(shadow[2], shadow[5]);
    }

    /// The analyzers that return a struct BY VALUE, which is the calling convention detail
    /// worth its own case: a wrong return shape gives numbers that are not merely wrong but
    /// impossible.
    [Fact]
    public void TheAnalyzersReturnStructsByValue()
    {
        BuildWeldedGrid(8, out Vertex[] vertices, out uint[] indices);

        fixed (uint* indicesPtr = indices)
        fixed (Vertex* verticesPtr = vertices)
        {
            float* positions = (float*)verticesPtr;

            meshopt_VertexFetchStatistics fetch = meshopt_analyzeVertexFetch(indicesPtr,
                (nuint)indices.Length, (nuint)vertices.Length, (nuint)sizeof(Vertex));
            Assert.True(fetch.bytes_fetched > 0);

            // Overfetch is fetched over buffer size, so it cannot be below one.
            Assert.True(fetch.overfetch >= 1.0f, $"overfetch {fetch.overfetch}");

            meshopt_OverdrawStatistics overdraw = meshopt_analyzeOverdraw(indicesPtr,
                (nuint)indices.Length, positions, (nuint)vertices.Length,
                (nuint)sizeof(Vertex));
            Assert.True(overdraw.pixels_covered > 0);
            Assert.True(overdraw.pixels_shaded >= overdraw.pixels_covered);
            Assert.True(overdraw.overdraw >= 1.0f, $"overdraw {overdraw.overdraw}");

            meshopt_CoverageStatistics coverage = meshopt_analyzeCoverage(indicesPtr,
                (nuint)indices.Length, positions, (nuint)vertices.Length,
                (nuint)sizeof(Vertex));

            // A flat grid in XY covers along Z and nothing along X or Y, which is also the
            // proof the inline array of three floats reads in order.
            Assert.True(coverage.extent > 0.0f, $"extent {coverage.extent}");
            Assert.True(coverage.coverage[2] > 0.0f, $"z coverage {coverage.coverage[2]}");
            Assert.Equal(0.0f, coverage.coverage[0]);
            Assert.Equal(0.0f, coverage.coverage[1]);
        }
    }

    /// A flat grid of `side` by `side` quads, every triangle holding its own three vertices.
    private static void BuildUnweldedGrid(int side, out Vertex[] vertices, out uint[] indices)
    {
        List<Vertex> v = [];
        for (int y = 0; y < side; y++)
        {
            for (int x = 0; x < side; x++)
            {
                Vertex a = At(x, y);
                Vertex b = At(x + 1, y);
                Vertex c = At(x + 1, y + 1);
                Vertex d = At(x, y + 1);
                v.Add(a);
                v.Add(b);
                v.Add(c);
                v.Add(a);
                v.Add(c);
                v.Add(d);
            }
        }

        vertices = [.. v];
        indices = new uint[vertices.Length];
        for (uint i = 0; i < indices.Length; i++)
        {
            indices[i] = i;
        }

        static Vertex At(int x, int y) => new Vertex
        {
            X = x,
            Y = y,
            Z = 0,
            U = x,
            V = y,
        };
    }

    /// The same grid with its corners shared, as a loader would hand it over.
    private static void BuildWeldedGrid(int side, out Vertex[] vertices, out uint[] indices)
    {
        int lattice = side + 1;
        vertices = new Vertex[lattice * lattice];
        for (int y = 0; y < lattice; y++)
        {
            for (int x = 0; x < lattice; x++)
            {
                vertices[(y * lattice) + x] = new Vertex
                {
                    X = x,
                    Y = y,
                    Z = 0,
                    U = x,
                    V = y,
                };
            }
        }

        List<uint> list = [];
        for (int y = 0; y < side; y++)
        {
            for (int x = 0; x < side; x++)
            {
                uint a = (uint)((y * lattice) + x);
                uint b = a + 1;
                uint c = b + (uint)lattice;
                uint d = a + (uint)lattice;
                list.Add(a);
                list.Add(b);
                list.Add(c);
                list.Add(a);
                list.Add(c);
                list.Add(d);
            }
        }

        indices = [.. list];
    }

    /// Every other triangle, then the rest: the same mesh in an order no cache likes.
    private static uint[] Scramble(uint[] indices)
    {
        int triangles = indices.Length / 3;
        List<uint> order = [];
        for (int i = 0; i < triangles; i += 2)
        {
            Append(order, indices, i);
        }

        for (int i = 1; i < triangles; i += 2)
        {
            Append(order, indices, i);
        }

        return [.. order];

        static void Append(List<uint> into, uint[] from, int triangle)
        {
            into.Add(from[triangle * 3]);
            into.Add(from[(triangle * 3) + 1]);
            into.Add(from[(triangle * 3) + 2]);
        }
    }

    /// Each triangle as its sorted corner triple, the whole list sorted: two index buffers that
    /// describe the same triangles in any order compare equal.
    private static List<(uint, uint, uint)> SortedTriangles(uint[] indices)
    {
        List<(uint, uint, uint)> triangles = [];
        for (int i = 0; i < indices.Length; i += 3)
        {
            uint[] corners = [indices[i], indices[i + 1], indices[i + 2]];
            Array.Sort(corners);
            triangles.Add((corners[0], corners[1], corners[2]));
        }

        triangles.Sort();
        return triangles;
    }
}
