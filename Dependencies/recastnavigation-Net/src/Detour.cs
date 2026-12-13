using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace RecastNavigation;

/*
 * Detour - the navigation mesh at run time: tiles, queries, pathfinding and raycasts over what
 * Recast built.
 *
 * Source: https://github.com/recastnavigation/recastnavigation
 * License: zlib (recastnavigation/License.txt)
 *
 * Through the C wrapper (`recastnavigation-c/Detour-c`), as Recast.cs is, and for the same
 * reason: dtNavMesh and dtNavMeshQuery are C++ classes. One declaration per entry point, named
 * as Detour names it with the wrapper's C_ symbol as the EntryPoint.
 *
 * A dtStatus IS A BIT FIELD, not an enum: one of DT_FAILURE, DT_SUCCESS or DT_IN_PROGRESS, with
 * detail bits under DT_STATUS_DETAIL_MASK. Test it with dtStatusSucceed and friends rather than
 * comparing it to anything.
 */

/// Three floats, inline. See rcFloat3 for why an [InlineArray] rather than an array.
[InlineArray(3)]
public struct dtFloat3
{
    private float m_element;
}

/// Six floats, inline: an off mesh connection's two endpoints.
[InlineArray(6)]
public struct dtFloat6
{
    private float m_element;
}

/// Three ushorts, inline: a BV node's quantised corner.
[InlineArray(3)]
public struct dtUShort3
{
    private ushort m_element;
}

/// DT_VERTS_PER_POLYGON ushorts, inline: a polygon's vertex or neighbour indices.
[InlineArray(6)]
public struct dtPolyIndices
{
    private ushort m_element;
}

/// What a tile owns, which decides what removing it frees.
[Flags]
public enum dtTileFlags
{
    /// The tile owns its data and freeing the mesh frees it.
    DT_TILE_FREE_DATA = 0x01,
}

/// What a straight path point IS, beside being a point.
[Flags]
public enum dtStraightPathFlags
{
    DT_STRAIGHTPATH_START = 0x01,
    DT_STRAIGHTPATH_END = 0x02,
    DT_STRAIGHTPATH_OFFMESH_CONNECTION = 0x04,
}

/// How much detail a straight path keeps.
[Flags]
public enum dtStraightPathOptions
{
    DT_STRAIGHTPATH_AREA_CROSSINGS = 0x01,
    DT_STRAIGHTPATH_ALL_CROSSINGS = 0x02,
}

/// How a sliced path search behaves.
[Flags]
public enum dtFindPathOptions
{
    /// Raycast shortcuts along the way, which gives any angle paths.
    DT_FINDPATH_ANY_ANGLE = 0x02,
}

/// What a raycast accumulates.
[Flags]
public enum dtRaycastOptions
{
    DT_RAYCAST_USE_COSTS = 0x01,
}

/// Ground, or one end of an off mesh connection.
public enum dtPolyTypes
{
    DT_POLYTYPE_GROUND = 0,
    DT_POLYTYPE_OFFMESH_CONNECTION = 1,
}

/// How long an allocation is wanted for, as Recast's own hint.
public enum dtAllocHint
{
    DT_ALLOC_PERM,
    DT_ALLOC_TEMP,
}

/// One polygon of a tile: its vertices, its neighbours, its flags, and its area and type packed
/// in one byte (read them with dtPolyGetArea and dtPolyGetType).
[StructLayout(LayoutKind.Sequential)]
public struct dtPoly
{
    public uint firstLink;
    public dtPolyIndices verts;
    public dtPolyIndices neis;
    public ushort flags;
    public byte vertCount;
    public byte areaAndtype;
}

/// Where one polygon's detail vertices and triangles sit in the tile's arrays.
[StructLayout(LayoutKind.Sequential)]
public struct dtPolyDetail
{
    public uint vertBase;
    public uint triBase;
    public byte vertCount;
    public byte triCount;
}

/// One link from a polygon to a neighbour, within the tile or across its edge.
[StructLayout(LayoutKind.Sequential)]
public struct dtLink
{
    /// The neighbour. `ref` is a C# keyword, so the field is spelled as the language allows and
    /// marshals at the same offset.
    public uint @ref;

    public uint next;
    public byte edge;
    public byte side;
    public byte bmin;
    public byte bmax;
}

/// One node of a tile's bounding volume tree.
[StructLayout(LayoutKind.Sequential)]
public struct dtBVNode
{
    public dtUShort3 bmin;
    public dtUShort3 bmax;
    public int i;
}

/// A connection that leaves the mesh and comes back: a jump, a ladder, a teleport.
[StructLayout(LayoutKind.Sequential)]
public struct dtOffMeshConnection
{
    /// Both endpoints, start then end.
    public dtFloat6 pos;

    public float rad;
    public ushort poly;
    public byte flags;
    public byte side;
    public uint userId;
}

/// What a tile's data begins with: the counts and bounds every array in it is read against.
[StructLayout(LayoutKind.Sequential)]
public struct dtMeshHeader
{
    public int magic;
    public int version;
    public int x;
    public int y;
    public int layer;
    public uint userId;
    public int polyCount;
    public int vertCount;
    public int maxLinkCount;
    public int detailMeshCount;
    public int detailVertCount;
    public int detailTriCount;
    public int bvNodeCount;
    public int offMeshConCount;
    public int offMeshBase;
    public float walkableHeight;
    public float walkableRadius;
    public float walkableClimb;
    public dtFloat3 bmin;
    public dtFloat3 bmax;
    public float bvQuantFactor;
}

/// One tile of the mesh, pointing into the one block of data it was added with.
[StructLayout(LayoutKind.Sequential)]
public unsafe struct dtMeshTile
{
    public uint salt;
    public uint linksFreeList;
    public dtMeshHeader* header;
    public dtPoly* polys;
    public float* verts;
    public dtLink* links;
    public dtPolyDetail* detailMeshes;
    public float* detailVerts;
    public byte* detailTris;
    public dtBVNode* bvTree;
    public dtOffMeshConnection* offMeshCons;
    public byte* data;
    public int dataSize;
    public int flags;
    public dtMeshTile* next;
}

/// What a tiled mesh is initialised with: where it starts, how big a tile is, and how many
/// tiles and polygons it will hold.
[StructLayout(LayoutKind.Sequential)]
public struct dtNavMeshParams
{
    public dtFloat3 orig;
    public float tileWidth;
    public float tileHeight;
    public int maxTiles;
    public int maxPolys;
}

/// Everything dtCreateNavMeshData needs to turn a polygon mesh into one tile's data.
[StructLayout(LayoutKind.Sequential)]
public unsafe struct dtNavMeshCreateParams
{
    public ushort* verts;
    public int vertCount;
    public ushort* polys;
    public ushort* polyFlags;
    public byte* polyAreas;
    public int polyCount;
    public int nvp;
    public uint* detailMeshes;
    public float* detailVerts;
    public int detailVertsCount;
    public byte* detailTris;
    public int detailTriCount;
    public float* offMeshConVerts;
    public float* offMeshConRad;
    public ushort* offMeshConFlags;
    public byte* offMeshConAreas;
    public byte* offMeshConDir;
    public uint* offMeshConUserID;
    public int offMeshConCount;
    public uint userId;
    public int tileX;
    public int tileY;
    public int tileLayer;
    public dtFloat3 bmin;
    public dtFloat3 bmax;
    public float walkableHeight;
    public float walkableRadius;
    public float walkableClimb;
    public float cs;
    public float ch;
    public int buildBvTree;
}

/// What a raycast hit, filled by dtNavMeshQueryRaycastEx: the fraction along the ray, the wall
/// it met, and the polygons it crossed.
[StructLayout(LayoutKind.Sequential)]
public unsafe struct dtRaycastHit
{
    /// The hit's distance along the ray, 0 to 1, or FLT_MAX for no wall at all.
    public float t;

    public dtFloat3 hitNormal;
    public int hitEdgeIndex;

    /// The caller's buffer and its size; pathCount is what the cast wrote.
    public uint* path;
    public int pathCount;
    public int maxPath;

    public float pathCost;
}

/// A navigation mesh. Opaque: the wrapper owns it.
public struct dtNavMeshOpaque
{
}

/// A query over one navigation mesh, with its own node pool. Opaque.
public struct dtNavMeshQueryOpaque
{
}

/// Which polygons a query may use and what each area costs. Opaque.
public struct dtQueryFilterOpaque
{
}

/// Detour's flat C surface, as `recastnavigation-c` exports it.
public static unsafe partial class Detour
{
    public const string LibraryName = Recast.LibraryName;

    public const int DT_VERTS_PER_POLYGON = 6;

    /// 'DNAV', the four bytes a tile's data starts with.
    public const int DT_NAVMESH_MAGIC = ('D' << 24) | ('N' << 16) | ('A' << 8) | 'V';

    public const int DT_NAVMESH_VERSION = 7;

    /// 'DNMS', a stored tile STATE rather than a tile.
    public const int DT_NAVMESH_STATE_MAGIC = ('D' << 24) | ('N' << 16) | ('M' << 8) | 'S';

    public const int DT_NAVMESH_STATE_VERSION = 1;
    public const ushort DT_EXT_LINK = 0x8000;
    public const uint DT_NULL_LINK = 0xffffffff;
    public const byte DT_OFFMESH_CON_BIDIR = 1;
    public const int DT_MAX_AREAS = 64;

    // ---- Status bits -----------------------------------------------------------------------

    public const uint DT_FAILURE = 1u << 31;
    public const uint DT_SUCCESS = 1u << 30;
    public const uint DT_IN_PROGRESS = 1u << 29;
    public const uint DT_STATUS_DETAIL_MASK = 0x00ffffff;
    public const uint DT_WRONG_MAGIC = 1 << 0;
    public const uint DT_WRONG_VERSION = 1 << 1;
    public const uint DT_OUT_OF_MEMORY = 1 << 2;
    public const uint DT_INVALID_PARAM = 1 << 3;
    public const uint DT_BUFFER_TOO_SMALL = 1 << 4;
    public const uint DT_OUT_OF_NODES = 1 << 5;
    public const uint DT_PARTIAL_RESULT = 1 << 6;
    public const uint DT_ALREADY_OCCUPIED = 1 << 7;

    // ---- Memory ----------------------------------------------------------------------------

    [LibraryImport(LibraryName, EntryPoint = "C_dtAllocSetCustom")]
    public static partial void dtAllocSetCustom(
        delegate* unmanaged[Cdecl]<nuint, dtAllocHint, void*> allocFunc,
        delegate* unmanaged[Cdecl]<void*, void> freeFunc);

    [LibraryImport(LibraryName, EntryPoint = "C_dtAlloc")]
    public static partial void* dtAlloc(nuint size, dtAllocHint hint);

    [LibraryImport(LibraryName, EntryPoint = "C_dtFree")]
    public static partial void dtFree(void* ptr);

    // ---- Status ----------------------------------------------------------------------------

    /// Nonzero for a status carrying DT_SUCCESS. The wrapper answers in an int because C has no
    /// bool across an ABI boundary worth relying on.
    [LibraryImport(LibraryName, EntryPoint = "C_dtStatusSucceed")]
    public static partial int dtStatusSucceed(uint status);

    [LibraryImport(LibraryName, EntryPoint = "C_dtStatusFailed")]
    public static partial int dtStatusFailed(uint status);

    [LibraryImport(LibraryName, EntryPoint = "C_dtStatusInProgress")]
    public static partial int dtStatusInProgress(uint status);

    /// Nonzero when the status carries that detail bit.
    [LibraryImport(LibraryName, EntryPoint = "C_dtStatusDetail")]
    public static partial int dtStatusDetail(uint status, uint detail);

    // ---- Nav mesh --------------------------------------------------------------------------

    [LibraryImport(LibraryName, EntryPoint = "C_dtAllocNavMesh")]
    public static partial dtNavMeshOpaque* dtAllocNavMesh();

    [LibraryImport(LibraryName, EntryPoint = "C_dtFreeNavMesh")]
    public static partial void dtFreeNavMesh(dtNavMeshOpaque* navmesh);

    /// A TILED mesh: empty until tiles are added.
    [LibraryImport(LibraryName, EntryPoint = "C_dtNavMeshInit")]
    public static partial uint dtNavMeshInit(dtNavMeshOpaque* navmesh,
        dtNavMeshParams* parameters);

    /// A SINGLE TILE mesh from one block of data, which is the common case for a whole level.
    [LibraryImport(LibraryName, EntryPoint = "C_dtNavMeshInitSingle")]
    public static partial uint dtNavMeshInitSingle(dtNavMeshOpaque* navmesh, byte* data,
        int dataSize, int flags);

    [LibraryImport(LibraryName, EntryPoint = "C_dtNavMeshGetParams")]
    public static partial dtNavMeshParams* dtNavMeshGetParams(dtNavMeshOpaque* navmesh);

    // ---- Tiles -----------------------------------------------------------------------------

    [LibraryImport(LibraryName, EntryPoint = "C_dtNavMeshAddTile")]
    public static partial uint dtNavMeshAddTile(dtNavMeshOpaque* navmesh, byte* data,
        int dataSize, int flags, uint lastRef, uint* result);

    /// Takes the tile out and hands its data back, so the caller can free what it owns.
    [LibraryImport(LibraryName, EntryPoint = "C_dtNavMeshRemoveTile")]
    public static partial uint dtNavMeshRemoveTile(dtNavMeshOpaque* navmesh, uint tileRef,
        byte** data, int* dataSize);

    [LibraryImport(LibraryName, EntryPoint = "C_dtNavMeshCalcTileLoc")]
    public static partial void dtNavMeshCalcTileLoc(dtNavMeshOpaque* navmesh, float* pos,
        int* tx, int* ty);

    [LibraryImport(LibraryName, EntryPoint = "C_dtNavMeshGetTileAt")]
    public static partial dtMeshTile* dtNavMeshGetTileAt(dtNavMeshOpaque* navmesh, int x, int y,
        int layer);

    /// Every layer at that column, up to maxTiles; returns how many it wrote.
    [LibraryImport(LibraryName, EntryPoint = "C_dtNavMeshGetTilesAt")]
    public static partial int dtNavMeshGetTilesAt(dtNavMeshOpaque* navmesh, int x, int y,
        dtMeshTile** tiles, int maxTiles);

    [LibraryImport(LibraryName, EntryPoint = "C_dtNavMeshGetTileRefAt")]
    public static partial uint dtNavMeshGetTileRefAt(dtNavMeshOpaque* navmesh, int x, int y,
        int layer);

    [LibraryImport(LibraryName, EntryPoint = "C_dtNavMeshGetTileRef")]
    public static partial uint dtNavMeshGetTileRef(dtNavMeshOpaque* navmesh, dtMeshTile* tile);

    [LibraryImport(LibraryName, EntryPoint = "C_dtNavMeshGetTileByRef")]
    public static partial dtMeshTile* dtNavMeshGetTileByRef(dtNavMeshOpaque* navmesh,
        uint tileRef);

    [LibraryImport(LibraryName, EntryPoint = "C_dtNavMeshGetMaxTiles")]
    public static partial int dtNavMeshGetMaxTiles(dtNavMeshOpaque* navmesh);

    /// The i'th tile SLOT, which may hold no tile: a slot's header is null when it is empty.
    [LibraryImport(LibraryName, EntryPoint = "C_dtNavMeshGetTile")]
    public static partial dtMeshTile* dtNavMeshGetTile(dtNavMeshOpaque* navmesh, int i);

    // ---- Polygons --------------------------------------------------------------------------

    [LibraryImport(LibraryName, EntryPoint = "C_dtNavMeshGetTileAndPolyByRef")]
    public static partial uint dtNavMeshGetTileAndPolyByRef(dtNavMeshOpaque* navmesh,
        uint polyRef, dtMeshTile** tile, dtPoly** poly);

    /// Unchecked: faster, and undefined for a reference the mesh does not hold.
    [LibraryImport(LibraryName, EntryPoint = "C_dtNavMeshGetTileAndPolyByRefUnsafe")]
    public static partial void dtNavMeshGetTileAndPolyByRefUnsafe(dtNavMeshOpaque* navmesh,
        uint polyRef, dtMeshTile** tile, dtPoly** poly);

    [LibraryImport(LibraryName, EntryPoint = "C_dtNavMeshIsValidPolyRef")]
    public static partial int dtNavMeshIsValidPolyRef(dtNavMeshOpaque* navmesh, uint polyRef);

    /// The first polygon reference of that tile; a tile's polygons are that plus their index.
    [LibraryImport(LibraryName, EntryPoint = "C_dtNavMeshGetPolyRefBase")]
    public static partial uint dtNavMeshGetPolyRefBase(dtNavMeshOpaque* navmesh,
        dtMeshTile* tile);

    [LibraryImport(LibraryName, EntryPoint = "C_dtNavMeshGetOffMeshConnectionPolyEndPoints")]
    public static partial uint dtNavMeshGetOffMeshConnectionPolyEndPoints(
        dtNavMeshOpaque* navmesh, uint prevRef, uint polyRef, float* startPos, float* endPos);

    [LibraryImport(LibraryName, EntryPoint = "C_dtNavMeshGetOffMeshConnectionByRef")]
    public static partial dtOffMeshConnection* dtNavMeshGetOffMeshConnectionByRef(
        dtNavMeshOpaque* navmesh, uint polyRef);

    [LibraryImport(LibraryName, EntryPoint = "C_dtNavMeshSetPolyFlags")]
    public static partial uint dtNavMeshSetPolyFlags(dtNavMeshOpaque* navmesh, uint polyRef,
        ushort flags);

    [LibraryImport(LibraryName, EntryPoint = "C_dtNavMeshGetPolyFlags")]
    public static partial uint dtNavMeshGetPolyFlags(dtNavMeshOpaque* navmesh, uint polyRef,
        ushort* resultFlags);

    [LibraryImport(LibraryName, EntryPoint = "C_dtNavMeshSetPolyArea")]
    public static partial uint dtNavMeshSetPolyArea(dtNavMeshOpaque* navmesh, uint polyRef,
        byte area);

    [LibraryImport(LibraryName, EntryPoint = "C_dtNavMeshGetPolyArea")]
    public static partial uint dtNavMeshGetPolyArea(dtNavMeshOpaque* navmesh, uint polyRef,
        byte* resultArea);

    // ---- Tile state ------------------------------------------------------------------------

    [LibraryImport(LibraryName, EntryPoint = "C_dtNavMeshGetTileStateSize")]
    public static partial int dtNavMeshGetTileStateSize(dtNavMeshOpaque* navmesh,
        dtMeshTile* tile);

    /// The per tile state a save needs: the polygon flags and areas as they stand now, rather
    /// than as the tile's data has them.
    [LibraryImport(LibraryName, EntryPoint = "C_dtNavMeshStoreTileState")]
    public static partial uint dtNavMeshStoreTileState(dtNavMeshOpaque* navmesh,
        dtMeshTile* tile, byte* data, int maxDataSize);

    [LibraryImport(LibraryName, EntryPoint = "C_dtNavMeshRestoreTileState")]
    public static partial uint dtNavMeshRestoreTileState(dtNavMeshOpaque* navmesh,
        dtMeshTile* tile, byte* data, int maxDataSize);

    // ---- Building tile data ----------------------------------------------------------------

    /// Builds one tile's data from a polygon mesh. The data is Detour's to free unless the tile
    /// it is added to owns it (DT_TILE_FREE_DATA).
    [LibraryImport(LibraryName, EntryPoint = "C_dtCreateNavMeshData")]
    public static partial int dtCreateNavMeshData(dtNavMeshCreateParams* parameters,
        byte** outData, int* outDataSize);

    [LibraryImport(LibraryName, EntryPoint = "C_dtNavMeshHeaderSwapEndian")]
    public static partial int dtNavMeshHeaderSwapEndian(byte* data, int dataSize);

    [LibraryImport(LibraryName, EntryPoint = "C_dtNavMeshDataSwapEndian")]
    public static partial int dtNavMeshDataSwapEndian(byte* data, int dataSize);

    // ---- Query filter ----------------------------------------------------------------------

    [LibraryImport(LibraryName, EntryPoint = "C_dtAllocQueryFilter")]
    public static partial dtQueryFilterOpaque* dtAllocQueryFilter();

    [LibraryImport(LibraryName, EntryPoint = "C_dtFreeQueryFilter")]
    public static partial void dtFreeQueryFilter(dtQueryFilterOpaque* filter);

    [LibraryImport(LibraryName, EntryPoint = "C_dtQueryFilterGetAreaCost")]
    public static partial float dtQueryFilterGetAreaCost(dtQueryFilterOpaque* filter, int i);

    [LibraryImport(LibraryName, EntryPoint = "C_dtQueryFilterSetAreaCost")]
    public static partial void dtQueryFilterSetAreaCost(dtQueryFilterOpaque* filter, int i,
        float cost);

    [LibraryImport(LibraryName, EntryPoint = "C_dtQueryFilterGetIncludeFlags")]
    public static partial ushort dtQueryFilterGetIncludeFlags(dtQueryFilterOpaque* filter);

    [LibraryImport(LibraryName, EntryPoint = "C_dtQueryFilterSetIncludeFlags")]
    public static partial void dtQueryFilterSetIncludeFlags(dtQueryFilterOpaque* filter,
        ushort flags);

    [LibraryImport(LibraryName, EntryPoint = "C_dtQueryFilterGetExcludeFlags")]
    public static partial ushort dtQueryFilterGetExcludeFlags(dtQueryFilterOpaque* filter);

    [LibraryImport(LibraryName, EntryPoint = "C_dtQueryFilterSetExcludeFlags")]
    public static partial void dtQueryFilterSetExcludeFlags(dtQueryFilterOpaque* filter,
        ushort flags);

    // ---- Query -----------------------------------------------------------------------------

    [LibraryImport(LibraryName, EntryPoint = "C_dtAllocNavMeshQuery")]
    public static partial dtNavMeshQueryOpaque* dtAllocNavMeshQuery();

    [LibraryImport(LibraryName, EntryPoint = "C_dtFreeNavMeshQuery")]
    public static partial void dtFreeNavMeshQuery(dtNavMeshQueryOpaque* query);

    /// Attaches the query to a mesh and sizes its node pool. The mesh must outlive the query.
    [LibraryImport(LibraryName, EntryPoint = "C_dtNavMeshQueryInit")]
    public static partial uint dtNavMeshQueryInit(dtNavMeshQueryOpaque* query,
        dtNavMeshOpaque* nav, int maxNodes);

    // ---- Pathfinding -----------------------------------------------------------------------

    /// The polygon corridor from one polygon to another. DT_PARTIAL_RESULT when it could not
    /// reach the end, in which case the path leads as close as it got.
    [LibraryImport(LibraryName, EntryPoint = "C_dtNavMeshQueryFindPath")]
    public static partial uint dtNavMeshQueryFindPath(dtNavMeshQueryOpaque* query, uint startRef,
        uint endRef, float* startPos, float* endPos, dtQueryFilterOpaque* filter, uint* path,
        int* pathCount, int maxPath);

    /// The corridor turned into points to walk: three floats per point, with a flag and the
    /// polygon each came from.
    [LibraryImport(LibraryName, EntryPoint = "C_dtNavMeshQueryFindStraightPath")]
    public static partial uint dtNavMeshQueryFindStraightPath(dtNavMeshQueryOpaque* query,
        float* startPos, float* endPos, uint* path, int pathSize, float* straightPath,
        byte* straightPathFlags, uint* straightPathRefs, int* straightPathCount,
        int maxStraightPath, int options);

    [LibraryImport(LibraryName, EntryPoint = "C_dtNavMeshQueryInitSlicedFindPath")]
    public static partial uint dtNavMeshQueryInitSlicedFindPath(dtNavMeshQueryOpaque* query,
        uint startRef, uint endRef, float* startPos, float* endPos,
        dtQueryFilterOpaque* filter, uint options);

    /// One slice of work; DT_IN_PROGRESS until it is done.
    [LibraryImport(LibraryName, EntryPoint = "C_dtNavMeshQueryUpdateSlicedFindPath")]
    public static partial uint dtNavMeshQueryUpdateSlicedFindPath(dtNavMeshQueryOpaque* query,
        int maxIter, int* doneIters);

    [LibraryImport(LibraryName, EntryPoint = "C_dtNavMeshQueryFinalizeSlicedFindPath")]
    public static partial uint dtNavMeshQueryFinalizeSlicedFindPath(dtNavMeshQueryOpaque* query,
        uint* path, int* pathCount, int maxPath);

    /// Finalises against an existing corridor, which is how an agent keeps walking while its
    /// new path is still being searched.
    [LibraryImport(LibraryName, EntryPoint = "C_dtNavMeshQueryFinalizeSlicedFindPathPartial")]
    public static partial uint dtNavMeshQueryFinalizeSlicedFindPathPartial(
        dtNavMeshQueryOpaque* query, uint* existing, int existingSize, uint* path,
        int* pathCount, int maxPath);

    // ---- Dijkstra --------------------------------------------------------------------------

    [LibraryImport(LibraryName, EntryPoint = "C_dtNavMeshQueryFindPolysAroundCircle")]
    public static partial uint dtNavMeshQueryFindPolysAroundCircle(dtNavMeshQueryOpaque* query,
        uint startRef, float* centerPos, float radius, dtQueryFilterOpaque* filter,
        uint* resultRef, uint* resultParent, float* resultCost, int* resultCount,
        int maxResult);

    [LibraryImport(LibraryName, EntryPoint = "C_dtNavMeshQueryFindPolysAroundShape")]
    public static partial uint dtNavMeshQueryFindPolysAroundShape(dtNavMeshQueryOpaque* query,
        uint startRef, float* verts, int nverts, dtQueryFilterOpaque* filter, uint* resultRef,
        uint* resultParent, float* resultCost, int* resultCount, int maxResult);

    [LibraryImport(LibraryName, EntryPoint = "C_dtNavMeshQueryGetPathFromDijkstraSearch")]
    public static partial uint dtNavMeshQueryGetPathFromDijkstraSearch(
        dtNavMeshQueryOpaque* query, uint endRef, uint* path, int* pathCount, int maxPath);

    // ---- Local queries ---------------------------------------------------------------------

    /// The polygon nearest a point, searched within halfExtents of it. A nearestRef of 0 means
    /// nothing was in range, which is a SUCCESS with no polygon rather than a failure.
    [LibraryImport(LibraryName, EntryPoint = "C_dtNavMeshQueryFindNearestPoly")]
    public static partial uint dtNavMeshQueryFindNearestPoly(dtNavMeshQueryOpaque* query,
        float* center, float* halfExtents, dtQueryFilterOpaque* filter, uint* nearestRef,
        float* nearestPt);

    /// As above, and says whether the point was over the polygon rather than beside it.
    [LibraryImport(LibraryName, EntryPoint = "C_dtNavMeshQueryFindNearestPolyEx")]
    public static partial uint dtNavMeshQueryFindNearestPolyEx(dtNavMeshQueryOpaque* query,
        float* center, float* halfExtents, dtQueryFilterOpaque* filter, uint* nearestRef,
        float* nearestPt, int* isOverPoly);

    [LibraryImport(LibraryName, EntryPoint = "C_dtNavMeshQueryQueryPolygons")]
    public static partial uint dtNavMeshQueryQueryPolygons(dtNavMeshQueryOpaque* query,
        float* center, float* halfExtents, dtQueryFilterOpaque* filter, uint* polys,
        int* polyCount, int maxPolys);

    [LibraryImport(LibraryName, EntryPoint = "C_dtNavMeshQueryFindLocalNeighbourhood")]
    public static partial uint dtNavMeshQueryFindLocalNeighbourhood(dtNavMeshQueryOpaque* query,
        uint startRef, float* centerPos, float radius, dtQueryFilterOpaque* filter,
        uint* resultRef, uint* resultParent, int* resultCount, int maxResult);

    /// Slides along the surface towards a point, which is what a character controller wants:
    /// it ends on the mesh whatever the walls do.
    [LibraryImport(LibraryName, EntryPoint = "C_dtNavMeshQueryMoveAlongSurface")]
    public static partial uint dtNavMeshQueryMoveAlongSurface(dtNavMeshQueryOpaque* query,
        uint startRef, float* startPos, float* endPos, dtQueryFilterOpaque* filter,
        float* resultPos, uint* visited, int* visitedCount, int maxVisitedSize);

    // ---- Raycast ---------------------------------------------------------------------------

    [LibraryImport(LibraryName, EntryPoint = "C_dtNavMeshQueryRaycast")]
    public static partial uint dtNavMeshQueryRaycast(dtNavMeshQueryOpaque* query, uint startRef,
        float* startPos, float* endPos, dtQueryFilterOpaque* filter, float* t,
        float* hitNormal, uint* path, int* pathCount, int maxPath);

    [LibraryImport(LibraryName, EntryPoint = "C_dtNavMeshQueryRaycastEx")]
    public static partial uint dtNavMeshQueryRaycastEx(dtNavMeshQueryOpaque* query,
        uint startRef, float* startPos, float* endPos, dtQueryFilterOpaque* filter,
        uint options, dtRaycastHit* hit, uint prevRef);

    // ---- Distance --------------------------------------------------------------------------

    [LibraryImport(LibraryName, EntryPoint = "C_dtNavMeshQueryFindDistanceToWall")]
    public static partial uint dtNavMeshQueryFindDistanceToWall(dtNavMeshQueryOpaque* query,
        uint startRef, float* centerPos, float maxRadius, dtQueryFilterOpaque* filter,
        float* hitDist, float* hitPos, float* hitNormal);

    [LibraryImport(LibraryName, EntryPoint = "C_dtNavMeshQueryGetPolyWallSegments")]
    public static partial uint dtNavMeshQueryGetPolyWallSegments(dtNavMeshQueryOpaque* query,
        uint polyRef, dtQueryFilterOpaque* filter, float* segmentVerts, uint* segmentRefs,
        int* segmentCount, int maxSegments);

    // ---- Random points ---------------------------------------------------------------------

    /// A random point anywhere the filter allows. `frand` returns 0 to 1 and is called several
    /// times; it must not throw back into native code.
    [LibraryImport(LibraryName, EntryPoint = "C_dtNavMeshQueryFindRandomPoint")]
    public static partial uint dtNavMeshQueryFindRandomPoint(dtNavMeshQueryOpaque* query,
        dtQueryFilterOpaque* filter, delegate* unmanaged[Cdecl]<float> frand, uint* randomRef,
        float* randomPt);

    [LibraryImport(LibraryName, EntryPoint = "C_dtNavMeshQueryFindRandomPointAroundCircle")]
    public static partial uint dtNavMeshQueryFindRandomPointAroundCircle(
        dtNavMeshQueryOpaque* query, uint startRef, float* centerPos, float maxRadius,
        dtQueryFilterOpaque* filter, delegate* unmanaged[Cdecl]<float> frand, uint* randomRef,
        float* randomPt);

    // ---- Points ----------------------------------------------------------------------------

    [LibraryImport(LibraryName, EntryPoint = "C_dtNavMeshQueryClosestPointOnPoly")]
    public static partial uint dtNavMeshQueryClosestPointOnPoly(dtNavMeshQueryOpaque* query,
        uint polyRef, float* pos, float* closest, int* posOverPoly);

    [LibraryImport(LibraryName, EntryPoint = "C_dtNavMeshQueryClosestPointOnPolyBoundary")]
    public static partial uint dtNavMeshQueryClosestPointOnPolyBoundary(
        dtNavMeshQueryOpaque* query, uint polyRef, float* pos, float* closest);

    [LibraryImport(LibraryName, EntryPoint = "C_dtNavMeshQueryGetPolyHeight")]
    public static partial uint dtNavMeshQueryGetPolyHeight(dtNavMeshQueryOpaque* query,
        uint polyRef, float* pos, float* height);

    // ---- Validation ------------------------------------------------------------------------

    [LibraryImport(LibraryName, EntryPoint = "C_dtNavMeshQueryIsValidPolyRef")]
    public static partial int dtNavMeshQueryIsValidPolyRef(dtNavMeshQueryOpaque* query,
        uint polyRef, dtQueryFilterOpaque* filter);

    [LibraryImport(LibraryName, EntryPoint = "C_dtNavMeshQueryIsInClosedList")]
    public static partial int dtNavMeshQueryIsInClosedList(dtNavMeshQueryOpaque* query,
        uint polyRef);

    [LibraryImport(LibraryName, EntryPoint = "C_dtNavMeshQueryGetAttachedNavMesh")]
    public static partial dtNavMeshOpaque* dtNavMeshQueryGetAttachedNavMesh(
        dtNavMeshQueryOpaque* query);

    // ---- Polygon helpers -------------------------------------------------------------------

    /// The area and the type share one byte, so these four are the only honest way to touch it.
    [LibraryImport(LibraryName, EntryPoint = "C_dtPolySetArea")]
    public static partial void dtPolySetArea(dtPoly* poly, byte area);

    [LibraryImport(LibraryName, EntryPoint = "C_dtPolySetType")]
    public static partial void dtPolySetType(dtPoly* poly, byte type);

    [LibraryImport(LibraryName, EntryPoint = "C_dtPolyGetArea")]
    public static partial byte dtPolyGetArea(dtPoly* poly);

    [LibraryImport(LibraryName, EntryPoint = "C_dtPolyGetType")]
    public static partial byte dtPolyGetType(dtPoly* poly);

    /// Whether a detail triangle's edge is on the polygon's boundary, which a debug draw needs
    /// to know which edges to draw.
    [LibraryImport(LibraryName, EntryPoint = "C_dtGetDetailTriEdgeFlags")]
    public static partial int dtGetDetailTriEdgeFlags(byte triFlags, int edgeIndex);
}
