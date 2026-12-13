using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace RecastNavigation;

/*
 * Recast - navigation mesh construction: heightfield rasterisation, region building, contours
 * and the polygon meshes Detour navigates.
 *
 * Source: https://github.com/recastnavigation/recastnavigation
 * License: zlib (recastnavigation/License.txt)
 *
 * BOUND THROUGH THE C WRAPPER, not through Recast itself. Recast is C++ with classes, virtual
 * methods and templates, none of which a P/Invoke can reach; `recastnavigation-c/` wraps it in
 * flat C functions, each prefixed C_, and that wrapper is what both trees bind. So the entry
 * points below are the wrapper's and the shapes are the wrapper's own structures, which is why
 * this file is not a translation of Recast's headers.
 *
 * ONE DECLARATION PER ENTRY POINT. The Beef binding declared each function twice, a `C_rcX`
 * extern and an `rcX` forwarder calling it, 90 of them. The forwarder earned its place there
 * because Beef's [CLink] takes the symbol from the declaration's own name; C# names the symbol
 * separately, so the declaration below is called `rcX` and says `EntryPoint = "C_rcX"`. Same
 * surface as the Beef's public one, half the lines, and nothing to keep in step.
 *
 * HANDLES ARE OPAQUE POINTERS, as the wrapper's header declares them (`struct rcContext_s*` and
 * so on) rather than the `void*` the Beef typealiased: a heightfield handed where a contour set
 * belongs is then a compile error rather than a crash.
 */

/// Three floats as the C structures hold them, inline rather than by reference.
///
/// An [InlineArray] because a Beef `float[3]` is inline storage and a C# array is not: a field
/// of three floats has to BE three floats here, or every offset after it moves. Same reasoning
/// as the matrices in Core/Math and meshoptimizer's coverage triple.
[InlineArray(3)]
public struct rcFloat3
{
    private float m_element;
}

/// What a log line is about, for a context with logging on.
public enum rcLogCategory
{
    RC_LOG_PROGRESS = 1,
    RC_LOG_WARNING,
    RC_LOG_ERROR,
}

/// Every step the build times, and RC_MAX_TIMERS as their count.
public enum rcTimerLabel
{
    RC_TIMER_TOTAL,
    RC_TIMER_TEMP,
    RC_TIMER_RASTERIZE_TRIANGLES,
    RC_TIMER_BUILD_COMPACTHEIGHTFIELD,
    RC_TIMER_BUILD_CONTOURS,
    RC_TIMER_BUILD_CONTOURS_TRACE,
    RC_TIMER_BUILD_CONTOURS_SIMPLIFY,
    RC_TIMER_FILTER_BORDER,
    RC_TIMER_FILTER_WALKABLE,
    RC_TIMER_MEDIAN_AREA,
    RC_TIMER_FILTER_LOW_OBSTACLES,
    RC_TIMER_BUILD_POLYMESH,
    RC_TIMER_MERGE_POLYMESH,
    RC_TIMER_ERODE_AREA,
    RC_TIMER_MARK_BOX_AREA,
    RC_TIMER_MARK_CYLINDER_AREA,
    RC_TIMER_MARK_CONVEXPOLY_AREA,
    RC_TIMER_BUILD_DISTANCEFIELD,
    RC_TIMER_BUILD_DISTANCEFIELD_DIST,
    RC_TIMER_BUILD_DISTANCEFIELD_BLUR,
    RC_TIMER_BUILD_REGIONS,
    RC_TIMER_BUILD_REGIONS_WATERSHED,
    RC_TIMER_BUILD_REGIONS_EXPAND,
    RC_TIMER_BUILD_REGIONS_FLOOD,
    RC_TIMER_BUILD_REGIONS_FILTER,
    RC_TIMER_BUILD_LAYERS,
    RC_TIMER_BUILD_POLYMESHDETAIL,
    RC_TIMER_MERGE_POLYMESHDETAIL,
    RC_MAX_TIMERS,
}

/// How a contour follows the shape it came from: a flag set, passed to rcBuildContours.
[Flags]
public enum rcBuildContoursFlags
{
    RC_CONTOUR_TESS_WALL_EDGES = 0x01,
    RC_CONTOUR_TESS_AREA_EDGES = 0x02,
}

/// How long an allocation is wanted for, which a custom allocator may act on.
public enum rcAllocHint
{
    RC_ALLOC_PERM,
    RC_ALLOC_TEMP,
}

/// Everything a build is told about the world it is voxelising: the cell size and height, the
/// bounds, the agent's reach, and the limits the simplification works to.
[StructLayout(LayoutKind.Sequential)]
public struct rcConfig
{
    public int width;
    public int height;
    public int tileSize;
    public int borderSize;
    public float cs;
    public float ch;
    public rcFloat3 bmin;
    public rcFloat3 bmax;
    public float walkableSlopeAngle;
    public int walkableHeight;
    public int walkableClimb;
    public int walkableRadius;
    public int maxEdgeLen;
    public float maxSimplificationError;
    public int minRegionArea;
    public int mergeRegionArea;
    public int maxVertsPerPoly;
    public float detailSampleDist;
    public float detailSampleMaxError;
}

/// One span of solid voxels in a column, and the next one above it.
///
/// smin, smax and area are C BITFIELDS sharing one 32 bit word, and C# has no bitfields at all.
/// The word is held as it is and the three are read and written through properties, so the
/// layout matches the wrapper's exactly: a field per member would put `next` at the wrong offset
/// and every walk of a column would read garbage. The Beef said the same thing with its own
/// [Bitfield] attribute, which packs from the low bit in declaration order as C does here.
[StructLayout(LayoutKind.Sequential)]
public unsafe struct rcSpan
{
    private uint m_packed;

    /// The next span up the column, or null at the top.
    public rcSpan* next;

    /// The span's lower limit, 13 bits.
    public uint smin
    {
        get => m_packed & 0x1fffu;
        set => m_packed = (m_packed & ~0x1fffu) | (value & 0x1fffu);
    }

    /// The span's upper limit, 13 bits above smin's.
    public uint smax
    {
        get => (m_packed >> 13) & 0x1fffu;
        set => m_packed = (m_packed & ~(0x1fffu << 13)) | ((value & 0x1fffu) << 13);
    }

    /// The area id it was marked with, 6 bits above those.
    public uint area
    {
        get => (m_packed >> 26) & 0x3fu;
        set => m_packed = (m_packed & ~(0x3fu << 26)) | ((value & 0x3fu) << 26);
    }
}

/// One column of a compact heightfield: where its spans start, and how many. One 32 bit word of
/// bitfields, read as rcSpan's are.
[StructLayout(LayoutKind.Sequential)]
public struct rcCompactCell
{
    private uint m_packed;

    /// Where the column's first span sits, 24 bits.
    public uint index
    {
        get => m_packed & 0xffffffu;
        set => m_packed = (m_packed & ~0xffffffu) | (value & 0xffffffu);
    }

    /// How many spans the column holds, 8 bits above it.
    public uint count
    {
        get => (m_packed >> 24) & 0xffu;
        set => m_packed = (m_packed & ~(0xffu << 24)) | ((value & 0xffu) << 24);
    }
}

/// One span of open space in a compact heightfield: its floor, its region, its neighbours and
/// its height. con and h are bitfields sharing the trailing word.
[StructLayout(LayoutKind.Sequential)]
public struct rcCompactSpan
{
    public ushort y;
    public ushort reg;

    private uint m_packed;

    /// The packed neighbour connections, 24 bits, six per direction. Read them with rcGetCon
    /// rather than by hand.
    public uint con
    {
        get => m_packed & 0xffffffu;
        set => m_packed = (m_packed & ~0xffffffu) | (value & 0xffffffu);
    }

    /// The span's height above y, 8 bits above it.
    public uint h
    {
        get => (m_packed >> 24) & 0xffu;
        set => m_packed = (m_packed & ~(0xffu << 24)) | ((value & 0xffu) << 24);
    }
}

/// One layer of a layer set: a heightfield's walkable surface flattened to a grid of heights,
/// areas and connections, which is what a tile cache builds from.
[StructLayout(LayoutKind.Sequential)]
public unsafe struct rcHeightfieldLayer
{
    public rcFloat3 bmin;
    public rcFloat3 bmax;
    public float cs;
    public float ch;
    public int width;
    public int height;
    public int minx;
    public int maxx;
    public int miny;
    public int maxy;
    public int hmin;
    public int hmax;
    public byte* heights;
    public byte* areas;
    public byte* cons;
}

/// One traced outline of a region: the simplified vertices and the raw ones it came from.
[StructLayout(LayoutKind.Sequential)]
public unsafe struct rcContour
{
    public int* verts;
    public int nverts;
    public int* rverts;
    public int nrverts;
    public ushort reg;
    public byte area;
}

/// A build context, Recast's logging and timing sink. Opaque: the wrapper owns it.
public struct rcContextOpaque
{
}

/// A voxelised heightfield. Opaque: the wrapper owns it.
public struct rcHeightfieldOpaque
{
}

/// A compact heightfield, the open space above the solid spans. Opaque.
public struct rcCompactHeightfieldOpaque
{
}

/// A set of heightfield layers. Opaque.
public struct rcHeightfieldLayerSetOpaque
{
}

/// A set of traced contours. Opaque.
public struct rcContourSetOpaque
{
}

/// A polygon mesh, the navigation mesh Detour is built from. Opaque.
public struct rcPolyMeshOpaque
{
}

/// A detail mesh, the height detail over a polygon mesh. Opaque.
public struct rcPolyMeshDetailOpaque
{
}

/// Recast's flat C surface, as `recastnavigation-c` exports it.
public static unsafe partial class Recast
{
    /// The one shared library the four Recast tiers are built into
    /// (BUILD_COMBINED, see Dependencies/build-shared.ps1).
    public const string LibraryName = "recastnavigation-c";

    public const float RC_PI = 3.14159265f;
    public const int RC_SPAN_HEIGHT_BITS = 13;
    public const int RC_SPAN_MAX_HEIGHT = (1 << RC_SPAN_HEIGHT_BITS) - 1;
    public const int RC_SPANS_PER_POOL = 2048;
    public const ushort RC_BORDER_REG = 0x8000;
    public const int RC_MULTIPLE_REGS = 0;
    public const int RC_BORDER_VERTEX = 0x10000;
    public const int RC_AREA_BORDER = 0x20000;
    public const ushort RC_CONTOUR_REG_MASK = 0xffff;
    public const ushort RC_MESH_NULL_IDX = 0xffff;
    public const byte RC_NULL_AREA = 0;
    public const byte RC_WALKABLE_AREA = 63;
    public const byte RC_NOT_CONNECTED = 0x3f;

    // ---- Memory ----------------------------------------------------------------------------

    /// Points Recast's allocator at functions of the caller's. Both or neither: a null pair puts
    /// the default back.
    [LibraryImport(LibraryName, EntryPoint = "C_rcAllocSetCustom")]
    public static partial void rcAllocSetCustom(
        delegate* unmanaged[Cdecl]<nuint, rcAllocHint, void*> allocFunc,
        delegate* unmanaged[Cdecl]<void*, void> freeFunc);

    [LibraryImport(LibraryName, EntryPoint = "C_rcAlloc")]
    public static partial void* rcAlloc(nuint size, rcAllocHint hint);

    [LibraryImport(LibraryName, EntryPoint = "C_rcFree")]
    public static partial void rcFree(void* ptr);

    // ---- Context ---------------------------------------------------------------------------

    [LibraryImport(LibraryName, EntryPoint = "C_rcCreateContext")]
    public static partial rcContextOpaque* rcCreateContext(int enableLog, int enableTimer);

    [LibraryImport(LibraryName, EntryPoint = "C_rcDestroyContext")]
    public static partial void rcDestroyContext(rcContextOpaque* ctx);

    [LibraryImport(LibraryName, EntryPoint = "C_rcContextEnableLog")]
    public static partial void rcContextEnableLog(rcContextOpaque* ctx, int state);

    [LibraryImport(LibraryName, EntryPoint = "C_rcContextResetLog")]
    public static partial void rcContextResetLog(rcContextOpaque* ctx);

    [LibraryImport(LibraryName, EntryPoint = "C_rcContextEnableTimer")]
    public static partial void rcContextEnableTimer(rcContextOpaque* ctx, int state);

    [LibraryImport(LibraryName, EntryPoint = "C_rcContextResetTimers")]
    public static partial void rcContextResetTimers(rcContextOpaque* ctx);

    [LibraryImport(LibraryName, EntryPoint = "C_rcContextStartTimer")]
    public static partial void rcContextStartTimer(rcContextOpaque* ctx, rcTimerLabel label);

    [LibraryImport(LibraryName, EntryPoint = "C_rcContextStopTimer")]
    public static partial void rcContextStopTimer(rcContextOpaque* ctx, rcTimerLabel label);

    /// Nanoseconds accumulated under that label, or -1 for a label never timed.
    [LibraryImport(LibraryName, EntryPoint = "C_rcContextGetAccumulatedTime")]
    public static partial int rcContextGetAccumulatedTime(rcContextOpaque* ctx,
        rcTimerLabel label);

    // ---- Heightfield -----------------------------------------------------------------------

    [LibraryImport(LibraryName, EntryPoint = "C_rcAllocHeightfield")]
    public static partial rcHeightfieldOpaque* rcAllocHeightfield();

    [LibraryImport(LibraryName, EntryPoint = "C_rcFreeHeightField")]
    public static partial void rcFreeHeightField(rcHeightfieldOpaque* hf);

    [LibraryImport(LibraryName, EntryPoint = "C_rcCreateHeightfield")]
    public static partial int rcCreateHeightfield(rcContextOpaque* ctx, rcHeightfieldOpaque* hf,
        int width, int height, float* bmin, float* bmax, float cs, float ch);

    [LibraryImport(LibraryName, EntryPoint = "C_rcHeightfieldGetWidth")]
    public static partial int rcHeightfieldGetWidth(rcHeightfieldOpaque* hf);

    [LibraryImport(LibraryName, EntryPoint = "C_rcHeightfieldGetHeight")]
    public static partial int rcHeightfieldGetHeight(rcHeightfieldOpaque* hf);

    [LibraryImport(LibraryName, EntryPoint = "C_rcHeightfieldGetBMin")]
    public static partial void rcHeightfieldGetBMin(rcHeightfieldOpaque* hf, float* bmin);

    [LibraryImport(LibraryName, EntryPoint = "C_rcHeightfieldGetBMax")]
    public static partial void rcHeightfieldGetBMax(rcHeightfieldOpaque* hf, float* bmax);

    [LibraryImport(LibraryName, EntryPoint = "C_rcHeightfieldGetCs")]
    public static partial float rcHeightfieldGetCs(rcHeightfieldOpaque* hf);

    [LibraryImport(LibraryName, EntryPoint = "C_rcHeightfieldGetCh")]
    public static partial float rcHeightfieldGetCh(rcHeightfieldOpaque* hf);

    /// The column array, width * height pointers, each the bottom span of its column or null.
    [LibraryImport(LibraryName, EntryPoint = "C_rcHeightfieldGetSpans")]
    public static partial rcSpan** rcHeightfieldGetSpans(rcHeightfieldOpaque* hf);

    // ---- Compact heightfield ---------------------------------------------------------------

    [LibraryImport(LibraryName, EntryPoint = "C_rcAllocCompactHeightfield")]
    public static partial rcCompactHeightfieldOpaque* rcAllocCompactHeightfield();

    [LibraryImport(LibraryName, EntryPoint = "C_rcFreeCompactHeightfield")]
    public static partial void rcFreeCompactHeightfield(rcCompactHeightfieldOpaque* chf);

    [LibraryImport(LibraryName, EntryPoint = "C_rcCompactHeightfieldGetWidth")]
    public static partial int rcCompactHeightfieldGetWidth(rcCompactHeightfieldOpaque* chf);

    [LibraryImport(LibraryName, EntryPoint = "C_rcCompactHeightfieldGetHeight")]
    public static partial int rcCompactHeightfieldGetHeight(rcCompactHeightfieldOpaque* chf);

    [LibraryImport(LibraryName, EntryPoint = "C_rcCompactHeightfieldGetSpanCount")]
    public static partial int rcCompactHeightfieldGetSpanCount(rcCompactHeightfieldOpaque* chf);

    [LibraryImport(LibraryName, EntryPoint = "C_rcCompactHeightfieldGetWalkableHeight")]
    public static partial int rcCompactHeightfieldGetWalkableHeight(
        rcCompactHeightfieldOpaque* chf);

    [LibraryImport(LibraryName, EntryPoint = "C_rcCompactHeightfieldGetWalkableClimb")]
    public static partial int rcCompactHeightfieldGetWalkableClimb(
        rcCompactHeightfieldOpaque* chf);

    [LibraryImport(LibraryName, EntryPoint = "C_rcCompactHeightfieldGetBorderSize")]
    public static partial int rcCompactHeightfieldGetBorderSize(rcCompactHeightfieldOpaque* chf);

    [LibraryImport(LibraryName, EntryPoint = "C_rcCompactHeightfieldGetMaxDistance")]
    public static partial ushort rcCompactHeightfieldGetMaxDistance(
        rcCompactHeightfieldOpaque* chf);

    [LibraryImport(LibraryName, EntryPoint = "C_rcCompactHeightfieldGetMaxRegions")]
    public static partial ushort rcCompactHeightfieldGetMaxRegions(
        rcCompactHeightfieldOpaque* chf);

    [LibraryImport(LibraryName, EntryPoint = "C_rcCompactHeightfieldGetBMin")]
    public static partial void rcCompactHeightfieldGetBMin(rcCompactHeightfieldOpaque* chf,
        float* bmin);

    [LibraryImport(LibraryName, EntryPoint = "C_rcCompactHeightfieldGetBMax")]
    public static partial void rcCompactHeightfieldGetBMax(rcCompactHeightfieldOpaque* chf,
        float* bmax);

    [LibraryImport(LibraryName, EntryPoint = "C_rcCompactHeightfieldGetCs")]
    public static partial float rcCompactHeightfieldGetCs(rcCompactHeightfieldOpaque* chf);

    [LibraryImport(LibraryName, EntryPoint = "C_rcCompactHeightfieldGetCh")]
    public static partial float rcCompactHeightfieldGetCh(rcCompactHeightfieldOpaque* chf);

    [LibraryImport(LibraryName, EntryPoint = "C_rcCompactHeightfieldGetCells")]
    public static partial rcCompactCell* rcCompactHeightfieldGetCells(
        rcCompactHeightfieldOpaque* chf);

    [LibraryImport(LibraryName, EntryPoint = "C_rcCompactHeightfieldGetSpans")]
    public static partial rcCompactSpan* rcCompactHeightfieldGetSpans(
        rcCompactHeightfieldOpaque* chf);

    /// The distance field, one entry per span, after rcBuildDistanceField; null before it.
    [LibraryImport(LibraryName, EntryPoint = "C_rcCompactHeightfieldGetDist")]
    public static partial ushort* rcCompactHeightfieldGetDist(rcCompactHeightfieldOpaque* chf);

    [LibraryImport(LibraryName, EntryPoint = "C_rcCompactHeightfieldGetAreas")]
    public static partial byte* rcCompactHeightfieldGetAreas(rcCompactHeightfieldOpaque* chf);

    // ---- Heightfield layer set -------------------------------------------------------------

    [LibraryImport(LibraryName, EntryPoint = "C_rcAllocHeightfieldLayerSet")]
    public static partial rcHeightfieldLayerSetOpaque* rcAllocHeightfieldLayerSet();

    [LibraryImport(LibraryName, EntryPoint = "C_rcFreeHeightfieldLayerSet")]
    public static partial void rcFreeHeightfieldLayerSet(rcHeightfieldLayerSetOpaque* lset);

    [LibraryImport(LibraryName, EntryPoint = "C_rcHeightfieldLayerSetGetNLayers")]
    public static partial int rcHeightfieldLayerSetGetNLayers(
        rcHeightfieldLayerSetOpaque* lset);

    [LibraryImport(LibraryName, EntryPoint = "C_rcHeightfieldLayerSetGetLayers")]
    public static partial rcHeightfieldLayer* rcHeightfieldLayerSetGetLayers(
        rcHeightfieldLayerSetOpaque* lset);

    // ---- Contour set -----------------------------------------------------------------------

    [LibraryImport(LibraryName, EntryPoint = "C_rcAllocContourSet")]
    public static partial rcContourSetOpaque* rcAllocContourSet();

    [LibraryImport(LibraryName, EntryPoint = "C_rcFreeContourSet")]
    public static partial void rcFreeContourSet(rcContourSetOpaque* cset);

    [LibraryImport(LibraryName, EntryPoint = "C_rcContourSetGetNConts")]
    public static partial int rcContourSetGetNConts(rcContourSetOpaque* cset);

    [LibraryImport(LibraryName, EntryPoint = "C_rcContourSetGetConts")]
    public static partial rcContour* rcContourSetGetConts(rcContourSetOpaque* cset);

    [LibraryImport(LibraryName, EntryPoint = "C_rcContourSetGetBMin")]
    public static partial void rcContourSetGetBMin(rcContourSetOpaque* cset, float* bmin);

    [LibraryImport(LibraryName, EntryPoint = "C_rcContourSetGetBMax")]
    public static partial void rcContourSetGetBMax(rcContourSetOpaque* cset, float* bmax);

    [LibraryImport(LibraryName, EntryPoint = "C_rcContourSetGetCs")]
    public static partial float rcContourSetGetCs(rcContourSetOpaque* cset);

    [LibraryImport(LibraryName, EntryPoint = "C_rcContourSetGetCh")]
    public static partial float rcContourSetGetCh(rcContourSetOpaque* cset);

    [LibraryImport(LibraryName, EntryPoint = "C_rcContourSetGetWidth")]
    public static partial int rcContourSetGetWidth(rcContourSetOpaque* cset);

    [LibraryImport(LibraryName, EntryPoint = "C_rcContourSetGetHeight")]
    public static partial int rcContourSetGetHeight(rcContourSetOpaque* cset);

    [LibraryImport(LibraryName, EntryPoint = "C_rcContourSetGetBorderSize")]
    public static partial int rcContourSetGetBorderSize(rcContourSetOpaque* cset);

    [LibraryImport(LibraryName, EntryPoint = "C_rcContourSetGetMaxError")]
    public static partial float rcContourSetGetMaxError(rcContourSetOpaque* cset);

    // ---- Poly mesh -------------------------------------------------------------------------

    [LibraryImport(LibraryName, EntryPoint = "C_rcAllocPolyMesh")]
    public static partial rcPolyMeshOpaque* rcAllocPolyMesh();

    [LibraryImport(LibraryName, EntryPoint = "C_rcFreePolyMesh")]
    public static partial void rcFreePolyMesh(rcPolyMeshOpaque* pmesh);

    /// The vertices, three ushorts each, in cell units from bmin.
    [LibraryImport(LibraryName, EntryPoint = "C_rcPolyMeshGetVerts")]
    public static partial ushort* rcPolyMeshGetVerts(rcPolyMeshOpaque* pmesh);

    /// The polygons, 2 * nvp ushorts each: the vertex indices, then the neighbours.
    [LibraryImport(LibraryName, EntryPoint = "C_rcPolyMeshGetPolys")]
    public static partial ushort* rcPolyMeshGetPolys(rcPolyMeshOpaque* pmesh);

    [LibraryImport(LibraryName, EntryPoint = "C_rcPolyMeshGetRegs")]
    public static partial ushort* rcPolyMeshGetRegs(rcPolyMeshOpaque* pmesh);

    [LibraryImport(LibraryName, EntryPoint = "C_rcPolyMeshGetFlags")]
    public static partial ushort* rcPolyMeshGetFlags(rcPolyMeshOpaque* pmesh);

    [LibraryImport(LibraryName, EntryPoint = "C_rcPolyMeshGetAreas")]
    public static partial byte* rcPolyMeshGetAreas(rcPolyMeshOpaque* pmesh);

    [LibraryImport(LibraryName, EntryPoint = "C_rcPolyMeshGetNVerts")]
    public static partial int rcPolyMeshGetNVerts(rcPolyMeshOpaque* pmesh);

    [LibraryImport(LibraryName, EntryPoint = "C_rcPolyMeshGetNPolys")]
    public static partial int rcPolyMeshGetNPolys(rcPolyMeshOpaque* pmesh);

    [LibraryImport(LibraryName, EntryPoint = "C_rcPolyMeshGetMaxPolys")]
    public static partial int rcPolyMeshGetMaxPolys(rcPolyMeshOpaque* pmesh);

    /// Vertices per polygon, the nvp rcBuildPolyMesh was given.
    [LibraryImport(LibraryName, EntryPoint = "C_rcPolyMeshGetNvp")]
    public static partial int rcPolyMeshGetNvp(rcPolyMeshOpaque* pmesh);

    [LibraryImport(LibraryName, EntryPoint = "C_rcPolyMeshGetBMin")]
    public static partial void rcPolyMeshGetBMin(rcPolyMeshOpaque* pmesh, float* bmin);

    [LibraryImport(LibraryName, EntryPoint = "C_rcPolyMeshGetBMax")]
    public static partial void rcPolyMeshGetBMax(rcPolyMeshOpaque* pmesh, float* bmax);

    [LibraryImport(LibraryName, EntryPoint = "C_rcPolyMeshGetCs")]
    public static partial float rcPolyMeshGetCs(rcPolyMeshOpaque* pmesh);

    [LibraryImport(LibraryName, EntryPoint = "C_rcPolyMeshGetCh")]
    public static partial float rcPolyMeshGetCh(rcPolyMeshOpaque* pmesh);

    [LibraryImport(LibraryName, EntryPoint = "C_rcPolyMeshGetBorderSize")]
    public static partial int rcPolyMeshGetBorderSize(rcPolyMeshOpaque* pmesh);

    [LibraryImport(LibraryName, EntryPoint = "C_rcPolyMeshGetMaxEdgeError")]
    public static partial float rcPolyMeshGetMaxEdgeError(rcPolyMeshOpaque* pmesh);

    // ---- Poly mesh detail ------------------------------------------------------------------

    [LibraryImport(LibraryName, EntryPoint = "C_rcAllocPolyMeshDetail")]
    public static partial rcPolyMeshDetailOpaque* rcAllocPolyMeshDetail();

    [LibraryImport(LibraryName, EntryPoint = "C_rcFreePolyMeshDetail")]
    public static partial void rcFreePolyMeshDetail(rcPolyMeshDetailOpaque* dmesh);

    /// Four uints per polygon: the vertex base and count, then the triangle base and count.
    [LibraryImport(LibraryName, EntryPoint = "C_rcPolyMeshDetailGetMeshes")]
    public static partial uint* rcPolyMeshDetailGetMeshes(rcPolyMeshDetailOpaque* dmesh);

    [LibraryImport(LibraryName, EntryPoint = "C_rcPolyMeshDetailGetVerts")]
    public static partial float* rcPolyMeshDetailGetVerts(rcPolyMeshDetailOpaque* dmesh);

    /// Four bytes per triangle: three vertex indices and the edge flags.
    [LibraryImport(LibraryName, EntryPoint = "C_rcPolyMeshDetailGetTris")]
    public static partial byte* rcPolyMeshDetailGetTris(rcPolyMeshDetailOpaque* dmesh);

    [LibraryImport(LibraryName, EntryPoint = "C_rcPolyMeshDetailGetNMeshes")]
    public static partial int rcPolyMeshDetailGetNMeshes(rcPolyMeshDetailOpaque* dmesh);

    [LibraryImport(LibraryName, EntryPoint = "C_rcPolyMeshDetailGetNVerts")]
    public static partial int rcPolyMeshDetailGetNVerts(rcPolyMeshDetailOpaque* dmesh);

    [LibraryImport(LibraryName, EntryPoint = "C_rcPolyMeshDetailGetNTris")]
    public static partial int rcPolyMeshDetailGetNTris(rcPolyMeshDetailOpaque* dmesh);

    // ---- Utilities -------------------------------------------------------------------------

    [LibraryImport(LibraryName, EntryPoint = "C_rcCalcBounds")]
    public static partial void rcCalcBounds(float* verts, int numVerts, float* minBounds,
        float* maxBounds);

    [LibraryImport(LibraryName, EntryPoint = "C_rcCalcGridSize")]
    public static partial void rcCalcGridSize(float* minBounds, float* maxBounds, float cellSize,
        int* sizeX, int* sizeZ);

    [LibraryImport(LibraryName, EntryPoint = "C_rcSqrt")]
    public static partial float rcSqrt(float x);

    // ---- Triangle marking ------------------------------------------------------------------

    /// Marks every triangle flat enough to walk on as RC_WALKABLE_AREA, leaving the rest alone.
    [LibraryImport(LibraryName, EntryPoint = "C_rcMarkWalkableTriangles")]
    public static partial void rcMarkWalkableTriangles(rcContextOpaque* ctx,
        float walkableSlopeAngle, float* verts, int numVerts, int* tris, int numTris,
        byte* triAreaIDs);

    /// The other way about: clears the area of every triangle too steep to walk on.
    [LibraryImport(LibraryName, EntryPoint = "C_rcClearUnwalkableTriangles")]
    public static partial void rcClearUnwalkableTriangles(rcContextOpaque* ctx,
        float walkableSlopeAngle, float* verts, int numVerts, int* tris, int numTris,
        byte* triAreaIDs);

    // ---- Rasterisation --------------------------------------------------------------------

    [LibraryImport(LibraryName, EntryPoint = "C_rcAddSpan")]
    public static partial int rcAddSpan(rcContextOpaque* ctx, rcHeightfieldOpaque* hf, int x,
        int z, ushort spanMin, ushort spanMax, byte areaID, int flagMergeThreshold);

    [LibraryImport(LibraryName, EntryPoint = "C_rcRasterizeTriangle")]
    public static partial int rcRasterizeTriangle(rcContextOpaque* ctx, float* v0, float* v1,
        float* v2, byte areaID, rcHeightfieldOpaque* hf, int flagMergeThreshold);

    [LibraryImport(LibraryName, EntryPoint = "C_rcRasterizeTriangles")]
    public static partial int rcRasterizeTriangles(rcContextOpaque* ctx, float* verts,
        int numVerts, int* tris, byte* triAreaIDs, int numTris, rcHeightfieldOpaque* hf,
        int flagMergeThreshold);

    [LibraryImport(LibraryName, EntryPoint = "C_rcRasterizeTrianglesUShort")]
    public static partial int rcRasterizeTrianglesUShort(rcContextOpaque* ctx, float* verts,
        int numVerts, ushort* tris, byte* triAreaIDs, int numTris, rcHeightfieldOpaque* hf,
        int flagMergeThreshold);

    /// A triangle soup: nine floats per triangle and no index buffer at all.
    [LibraryImport(LibraryName, EntryPoint = "C_rcRasterizeTrianglesSoup")]
    public static partial int rcRasterizeTrianglesSoup(rcContextOpaque* ctx, float* verts,
        byte* triAreaIDs, int numTris, rcHeightfieldOpaque* hf, int flagMergeThreshold);

    // ---- Filtering -------------------------------------------------------------------------

    [LibraryImport(LibraryName, EntryPoint = "C_rcFilterLowHangingWalkableObstacles")]
    public static partial void rcFilterLowHangingWalkableObstacles(rcContextOpaque* ctx,
        int walkableClimb, rcHeightfieldOpaque* hf);

    [LibraryImport(LibraryName, EntryPoint = "C_rcFilterLedgeSpans")]
    public static partial void rcFilterLedgeSpans(rcContextOpaque* ctx, int walkableHeight,
        int walkableClimb, rcHeightfieldOpaque* hf);

    [LibraryImport(LibraryName, EntryPoint = "C_rcFilterWalkableLowHeightSpans")]
    public static partial void rcFilterWalkableLowHeightSpans(rcContextOpaque* ctx,
        int walkableHeight, rcHeightfieldOpaque* hf);

    [LibraryImport(LibraryName, EntryPoint = "C_rcGetHeightFieldSpanCount")]
    public static partial int rcGetHeightFieldSpanCount(rcContextOpaque* ctx,
        rcHeightfieldOpaque* hf);

    // ---- Compact heightfield building ------------------------------------------------------

    [LibraryImport(LibraryName, EntryPoint = "C_rcBuildCompactHeightfield")]
    public static partial int rcBuildCompactHeightfield(rcContextOpaque* ctx, int walkableHeight,
        int walkableClimb, rcHeightfieldOpaque* hf, rcCompactHeightfieldOpaque* chf);

    // ---- Areas -----------------------------------------------------------------------------

    /// Shrinks the walkable area by the agent's radius, so a path's centre line clears the walls.
    [LibraryImport(LibraryName, EntryPoint = "C_rcErodeWalkableArea")]
    public static partial int rcErodeWalkableArea(rcContextOpaque* ctx, int erosionRadius,
        rcCompactHeightfieldOpaque* chf);

    [LibraryImport(LibraryName, EntryPoint = "C_rcMedianFilterWalkableArea")]
    public static partial int rcMedianFilterWalkableArea(rcContextOpaque* ctx,
        rcCompactHeightfieldOpaque* chf);

    [LibraryImport(LibraryName, EntryPoint = "C_rcMarkBoxArea")]
    public static partial void rcMarkBoxArea(rcContextOpaque* ctx, float* boxMinBounds,
        float* boxMaxBounds, byte areaId, rcCompactHeightfieldOpaque* chf);

    [LibraryImport(LibraryName, EntryPoint = "C_rcMarkConvexPolyArea")]
    public static partial void rcMarkConvexPolyArea(rcContextOpaque* ctx, float* verts,
        int numVerts, float minY, float maxY, byte areaId, rcCompactHeightfieldOpaque* chf);

    /// Grows or shrinks a convex polygon, returning the vertex count written.
    [LibraryImport(LibraryName, EntryPoint = "C_rcOffsetPoly")]
    public static partial int rcOffsetPoly(float* verts, int numVerts, float offset,
        float* outVerts, int maxOutVerts);

    [LibraryImport(LibraryName, EntryPoint = "C_rcMarkCylinderArea")]
    public static partial void rcMarkCylinderArea(rcContextOpaque* ctx, float* position,
        float radius, float height, byte areaId, rcCompactHeightfieldOpaque* chf);

    // ---- Distance field and regions --------------------------------------------------------

    [LibraryImport(LibraryName, EntryPoint = "C_rcBuildDistanceField")]
    public static partial int rcBuildDistanceField(rcContextOpaque* ctx,
        rcCompactHeightfieldOpaque* chf);

    /// The watershed partitioning, which wants the distance field built first.
    [LibraryImport(LibraryName, EntryPoint = "C_rcBuildRegions")]
    public static partial int rcBuildRegions(rcContextOpaque* ctx,
        rcCompactHeightfieldOpaque* chf, int borderSize, int minRegionArea,
        int mergeRegionArea);

    [LibraryImport(LibraryName, EntryPoint = "C_rcBuildLayerRegions")]
    public static partial int rcBuildLayerRegions(rcContextOpaque* ctx,
        rcCompactHeightfieldOpaque* chf, int borderSize, int minRegionArea);

    /// The monotone partitioning: no distance field needed, and faster, at the cost of long
    /// thin regions.
    [LibraryImport(LibraryName, EntryPoint = "C_rcBuildRegionsMonotone")]
    public static partial int rcBuildRegionsMonotone(rcContextOpaque* ctx,
        rcCompactHeightfieldOpaque* chf, int borderSize, int minRegionArea,
        int mergeRegionArea);

    // ---- Connections -----------------------------------------------------------------------

    [LibraryImport(LibraryName, EntryPoint = "C_rcSetCon")]
    public static partial void rcSetCon(rcCompactSpan* span, int direction, int neighborIndex);

    /// The neighbour index in that direction, or RC_NOT_CONNECTED.
    [LibraryImport(LibraryName, EntryPoint = "C_rcGetCon")]
    public static partial int rcGetCon(rcCompactSpan* span, int direction);

    [LibraryImport(LibraryName, EntryPoint = "C_rcGetDirOffsetX")]
    public static partial int rcGetDirOffsetX(int direction);

    [LibraryImport(LibraryName, EntryPoint = "C_rcGetDirOffsetY")]
    public static partial int rcGetDirOffsetY(int direction);

    [LibraryImport(LibraryName, EntryPoint = "C_rcGetDirForOffset")]
    public static partial int rcGetDirForOffset(int offsetX, int offsetZ);

    // ---- Layers, contours and meshes -------------------------------------------------------

    [LibraryImport(LibraryName, EntryPoint = "C_rcBuildHeightfieldLayers")]
    public static partial int rcBuildHeightfieldLayers(rcContextOpaque* ctx,
        rcCompactHeightfieldOpaque* chf, int borderSize, int walkableHeight,
        rcHeightfieldLayerSetOpaque* lset);

    [LibraryImport(LibraryName, EntryPoint = "C_rcBuildContours")]
    public static partial int rcBuildContours(rcContextOpaque* ctx,
        rcCompactHeightfieldOpaque* chf, float maxError, int maxEdgeLen,
        rcContourSetOpaque* cset, int buildFlags);

    [LibraryImport(LibraryName, EntryPoint = "C_rcBuildPolyMesh")]
    public static partial int rcBuildPolyMesh(rcContextOpaque* ctx, rcContourSetOpaque* cset,
        int nvp, rcPolyMeshOpaque* mesh);

    [LibraryImport(LibraryName, EntryPoint = "C_rcMergePolyMeshes")]
    public static partial int rcMergePolyMeshes(rcContextOpaque* ctx, rcPolyMeshOpaque** meshes,
        int nmeshes, rcPolyMeshOpaque* mesh);

    [LibraryImport(LibraryName, EntryPoint = "C_rcBuildPolyMeshDetail")]
    public static partial int rcBuildPolyMeshDetail(rcContextOpaque* ctx,
        rcPolyMeshOpaque* mesh, rcCompactHeightfieldOpaque* chf, float sampleDist,
        float sampleMaxError, rcPolyMeshDetailOpaque* dmesh);

    [LibraryImport(LibraryName, EntryPoint = "C_rcCopyPolyMesh")]
    public static partial int rcCopyPolyMesh(rcContextOpaque* ctx, rcPolyMeshOpaque* src,
        rcPolyMeshOpaque* dst);

    [LibraryImport(LibraryName, EntryPoint = "C_rcMergePolyMeshDetails")]
    public static partial int rcMergePolyMeshDetails(rcContextOpaque* ctx,
        rcPolyMeshDetailOpaque** meshes, int nmeshes, rcPolyMeshDetailOpaque* mesh);
}
