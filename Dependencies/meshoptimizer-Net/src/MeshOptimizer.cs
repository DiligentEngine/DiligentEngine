using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace MeshOptimizer;

/*
 * meshoptimizer - mesh optimisation and simplification.
 *
 * Source: https://github.com/zeux/meshoptimizer
 * Version: MESHOPTIMIZER_VERSION 1020 (v1.2)
 * License: MIT (meshoptimizer/LICENSE.md)
 *
 * TRIMMED VENDORING: index and vertex optimisation (vcache/overdraw/vfetch plus the remap
 * generators), simplification, and the analyzers. No codecs, clusterizer, meshlets or
 * stripifier.
 *
 * This file declares ONLY what the vendored translation units define. The upstream header
 * declares a great deal more; binding any of it would compile happily and fail at link time on
 * the first call, which is a much worse place to find out. The set below was taken from `nm`
 * over the built archive, not from the header.
 *
 * Sizes are `nuint` (size_t) and indices are uint throughout, matching the C API.
 */

/// A vertex attribute stream, for the Multi variants: several separate arrays describing the
/// same vertices, rather than one interleaved buffer.
[StructLayout(LayoutKind.Sequential)]
public unsafe struct meshopt_Stream
{
    public void* data;

    /// Bytes of THIS attribute per vertex.
    public nuint size;

    /// Bytes from one vertex to the next, which is larger than size when the attribute lives
    /// inside an interleaved buffer.
    public nuint stride;
}

[StructLayout(LayoutKind.Sequential)]
public struct meshopt_VertexCacheStatistics
{
    public uint vertices_transformed;
    public uint warps_executed;

    /// Transformed vertices per triangle. Best 0.5, worst 3.0.
    public float acmr;

    /// Transformed vertices per vertex. Best 1.0, worst 6.0; 1.0 means each was transformed
    /// exactly once.
    public float atvr;
}

[StructLayout(LayoutKind.Sequential)]
public struct meshopt_VertexFetchStatistics
{
    public uint bytes_fetched;

    /// Fetched bytes over vertex buffer size. Best 1.0.
    public float overfetch;
}

[StructLayout(LayoutKind.Sequential)]
public struct meshopt_OverdrawStatistics
{
    public uint pixels_covered;
    public uint pixels_shaded;

    /// Shaded over covered. Best 1.0.
    public float overdraw;
}

/// Three floats of coverage, which the Beef held as a `float[3]` inline array.
[InlineArray(3)]
public struct CoverageTriple
{
    private float m_element0;
}

[StructLayout(LayoutKind.Sequential)]
public struct meshopt_CoverageStatistics
{
    public CoverageTriple coverage;

    /// Viewport size in mesh coordinates.
    public float extent;
}

/// Options for the simplify family, combined as flags.
[Flags]
public enum meshopt_SimplifyOptions : uint
{
    None = 0,

    /// Leave vertices on the topological border where they are. For simplifying part of a
    /// larger mesh, whose seams must still meet the rest of it.
    LockBorder = 1 << 0,

    /// The indices are a sparse subset of the mesh. Faster, but the error becomes relative to
    /// the SUBSET's extents rather than the whole mesh's.
    Sparse = 1 << 1,

    /// Treat the error limit, and the reported error, as absolute rather than relative to the
    /// mesh extents.
    ErrorAbsolute = 1 << 2,

    /// Drop disconnected parts as it goes.
    Prune = 1 << 3,

    /// Prefer regular triangle sizes and shapes, at some cost to geometric and attribute
    /// quality.
    Regularize = 1 << 4,

    /// Experimental. Allow collapses across attribute discontinuities, except at vertices
    /// tagged Protect.
    Permissive = 1 << 5,

    /// Regularize, more gently.
    RegularizeLight = 1 << 6,
}

/// Per vertex flags for the `vertex_lock` arrays.
[Flags]
public enum meshopt_SimplifyVertexFlags : byte
{
    None = 0,

    /// Do not move this vertex.
    Lock = 1 << 0,
}

public static unsafe partial class MeshOptimizerNative
{
    public const int MESHOPTIMIZER_VERSION = 1020;

    private const string LibraryName = "meshoptimizer";

    // ---- remapping -------------------------------------------------------------------

    /// Builds a remap table and returns the unique vertex count. `indices` may be null for an
    /// unindexed mesh, in which case the vertices are taken in order.
    [LibraryImport(LibraryName)]
    public static partial nuint meshopt_generateVertexRemap(uint* destination, uint* indices,
        nuint index_count, void* vertices, nuint vertex_count, nuint vertex_size);

    [LibraryImport(LibraryName)]
    public static partial nuint meshopt_generateVertexRemapMulti(uint* destination,
        uint* indices, nuint index_count, nuint vertex_count, meshopt_Stream* streams,
        nuint stream_count);

    /// The caller decides which vertices count as equal, through the callback. For welding on
    /// a tolerance rather than on exact bytes.
    [LibraryImport(LibraryName)]
    public static partial nuint meshopt_generateVertexRemapCustom(uint* destination,
        uint* indices, nuint index_count, float* vertex_positions, nuint vertex_count,
        nuint vertex_positions_stride,
        delegate* unmanaged[Cdecl]<void*, uint, uint, int> callback, void* context);

    [LibraryImport(LibraryName)]
    public static partial void meshopt_remapIndexBuffer(uint* destination, uint* indices,
        nuint index_count, uint* remap);

    [LibraryImport(LibraryName)]
    public static partial void meshopt_remapVertexBuffer(void* destination, void* vertices,
        nuint vertex_count, nuint vertex_size, uint* remap);

    // ---- derived index buffers -------------------------------------------------------

    /// Indices that treat vertices with equal POSITION as one, whatever else differs. What a
    /// shadow pass wants: it only needs the silhouette.
    [LibraryImport(LibraryName)]
    public static partial void meshopt_generateShadowIndexBuffer(uint* destination,
        uint* indices, nuint index_count, void* vertices, nuint vertex_count, nuint vertex_size,
        nuint vertex_stride);

    [LibraryImport(LibraryName)]
    public static partial void meshopt_generateShadowIndexBufferMulti(uint* destination,
        uint* indices, nuint index_count, nuint vertex_count, meshopt_Stream* streams,
        nuint stream_count);

    /// Six indices per triangle: the three corners plus the three opposite ones, for a
    /// geometry shader that needs the neighbours.
    [LibraryImport(LibraryName)]
    public static partial void meshopt_generateAdjacencyIndexBuffer(uint* destination,
        uint* indices, nuint index_count, float* vertex_positions, nuint vertex_count,
        nuint vertex_positions_stride);

    /// Twelve indices per triangle, for hardware tessellation with crack free edges.
    [LibraryImport(LibraryName)]
    public static partial void meshopt_generateTessellationIndexBuffer(uint* destination,
        uint* indices, nuint index_count, float* vertex_positions, nuint vertex_count,
        nuint vertex_positions_stride);

    /// Gives every triangle its own provoking vertex, which is how flat shading gets a per
    /// triangle value without duplicating whole vertices.
    [LibraryImport(LibraryName)]
    public static partial nuint meshopt_generateProvokingIndexBuffer(uint* destination,
        uint* reorder, uint* indices, nuint index_count, nuint vertex_count);

    /// A remap that maps vertices with equal positions together.
    [LibraryImport(LibraryName)]
    public static partial void meshopt_generatePositionRemap(uint* destination,
        float* vertex_positions, nuint vertex_count, nuint vertex_positions_stride);

    /// Keeps only the triangles whose vertices pass, returning the new index count.
    [LibraryImport(LibraryName)]
    public static partial nuint meshopt_filterIndexBuffer(uint* destination, uint* indices,
        nuint index_count, void* vertices, nuint vertex_count, nuint vertex_size,
        nuint vertex_stride);

    [LibraryImport(LibraryName)]
    public static partial nuint meshopt_filterIndexBufferMulti(uint* destination, uint* indices,
        nuint index_count, nuint vertex_count, meshopt_Stream* streams, nuint stream_count);

    // ---- optimisation ----------------------------------------------------------------

    /// Reorders triangles for the post transform vertex cache. The first thing to run, and the
    /// one that matters most.
    [LibraryImport(LibraryName)]
    public static partial void meshopt_optimizeVertexCache(uint* destination, uint* indices,
        nuint index_count, nuint vertex_count);

    /// For hardware with a fixed size FIFO cache rather than a modern one.
    [LibraryImport(LibraryName)]
    public static partial void meshopt_optimizeVertexCacheFifo(uint* destination, uint* indices,
        nuint index_count, nuint vertex_count, uint cache_size);

    /// Optimises for the cache while keeping the mesh strip friendly.
    [LibraryImport(LibraryName)]
    public static partial void meshopt_optimizeVertexCacheStrip(uint* destination,
        uint* indices, nuint index_count, nuint vertex_count);

    /// Reorders triangles to reduce overdraw, WITHOUT undoing the cache ordering beyond the
    /// threshold: 1.05 allows a five percent ACMR regression to buy overdraw.
    [LibraryImport(LibraryName)]
    public static partial void meshopt_optimizeOverdraw(uint* destination, uint* indices,
        nuint index_count, float* vertex_positions, nuint vertex_count,
        nuint vertex_positions_stride, float threshold);

    /// Reorders the VERTEX buffer so it is read front to back, and rewrites the indices in
    /// place. Run last, after the index order is settled.
    [LibraryImport(LibraryName)]
    public static partial nuint meshopt_optimizeVertexFetch(void* destination, uint* indices,
        nuint index_count, void* vertices, nuint vertex_count, nuint vertex_size);

    /// The same reordering as a remap table, for a caller that has several parallel vertex
    /// streams to move.
    [LibraryImport(LibraryName)]
    public static partial nuint meshopt_optimizeVertexFetchRemap(uint* destination,
        uint* indices, nuint index_count, nuint vertex_count);

    // ---- simplification --------------------------------------------------------------

    /// Collapses edges down towards the target index count, stopping early if the error would
    /// exceed target_error. Returns the resulting index count and, through result_error, what
    /// it actually cost.
    [LibraryImport(LibraryName)]
    public static partial nuint meshopt_simplify(uint* destination, uint* indices,
        nuint index_count, float* vertex_positions, nuint vertex_count,
        nuint vertex_positions_stride, nuint target_index_count, float target_error,
        meshopt_SimplifyOptions options, float* result_error);

    /// Simplification that also considers vertex attributes, each weighted: a UV seam or a
    /// colour boundary survives that plain geometric simplification would collapse.
    [LibraryImport(LibraryName)]
    public static partial nuint meshopt_simplifyWithAttributes(uint* destination, uint* indices,
        nuint index_count, float* vertex_positions, nuint vertex_count,
        nuint vertex_positions_stride, float* vertex_attributes, nuint vertex_attributes_stride,
        float* attribute_weights, nuint attribute_count, byte* vertex_lock,
        nuint target_index_count, float target_error, meshopt_SimplifyOptions options,
        float* result_error);

    /// Simplifies IN PLACE, updating the positions and attributes as it goes rather than only
    /// reindexing.
    [LibraryImport(LibraryName)]
    public static partial nuint meshopt_simplifyWithUpdate(uint* indices, nuint index_count,
        float* vertex_positions, nuint vertex_count, nuint vertex_positions_stride,
        float* vertex_attributes, nuint vertex_attributes_stride, float* attribute_weights,
        nuint attribute_count, byte* vertex_lock, nuint target_index_count, float target_error,
        meshopt_SimplifyOptions options, float* result_error);

    /// Much faster and much less careful: it does not preserve topology, so it is for a
    /// distant LOD rather than the next one down.
    [LibraryImport(LibraryName)]
    public static partial nuint meshopt_simplifySloppy(uint* destination, uint* indices,
        nuint index_count, float* vertex_positions, nuint vertex_count,
        nuint vertex_positions_stride, byte* vertex_lock, nuint target_index_count,
        float target_error, float* result_error);

    /// Simplifies a POINT cloud rather than a mesh, optionally weighting by colour.
    [LibraryImport(LibraryName)]
    public static partial nuint meshopt_simplifyPoints(uint* destination,
        float* vertex_positions, nuint vertex_count, nuint vertex_positions_stride,
        float* vertex_colors, nuint vertex_colors_stride, float color_weight,
        nuint target_vertex_count);

    /// Removes the disconnected parts small enough to be under the error, and nothing else.
    [LibraryImport(LibraryName)]
    public static partial nuint meshopt_simplifyPrune(uint* destination, uint* indices,
        nuint index_count, float* vertex_positions, nuint vertex_count,
        nuint vertex_positions_stride, float target_error);

    /// The scaling factor between the RELATIVE error the simplifier reports and world units:
    /// absolute error is result_error times this.
    [LibraryImport(LibraryName)]
    public static partial float meshopt_simplifyScale(float* vertex_positions,
        nuint vertex_count, nuint vertex_positions_stride);

    // ---- analysis --------------------------------------------------------------------

    [LibraryImport(LibraryName)]
    public static partial meshopt_VertexCacheStatistics meshopt_analyzeVertexCache(uint* indices,
        nuint index_count, nuint vertex_count, uint cache_size, uint warp_size,
        uint primgroup_size);

    [LibraryImport(LibraryName)]
    public static partial meshopt_VertexFetchStatistics meshopt_analyzeVertexFetch(uint* indices,
        nuint index_count, nuint vertex_count, nuint vertex_size);

    [LibraryImport(LibraryName)]
    public static partial meshopt_OverdrawStatistics meshopt_analyzeOverdraw(uint* indices,
        nuint index_count, float* vertex_positions, nuint vertex_count,
        nuint vertex_positions_stride);

    [LibraryImport(LibraryName)]
    public static partial meshopt_CoverageStatistics meshopt_analyzeCoverage(uint* indices,
        nuint index_count, float* vertex_positions, nuint vertex_count,
        nuint vertex_positions_stride);

    // ---- allocator -------------------------------------------------------------------

    /// Replaces the allocator the library uses for its scratch buffers. Set it once at
    /// startup, before anything else here is called.
    [LibraryImport(LibraryName)]
    public static partial void meshopt_setAllocator(
        delegate* unmanaged[Cdecl]<nuint, void*> allocate,
        delegate* unmanaged[Cdecl]<void*, void> deallocate);
}
