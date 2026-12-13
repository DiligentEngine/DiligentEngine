using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace RecastNavigation;

/*
 * DetourTileCache - a navigation mesh that changes while the game runs: compressed layers per
 * tile, obstacles added and removed, and the tiles rebuilt from the layers around them.
 *
 * Source: https://github.com/recastnavigation/recastnavigation
 * License: zlib (recastnavigation/License.txt)
 *
 * Through the C wrapper (`recastnavigation-c/DetourTileCache-c`), as the rest is.
 *
 * ITS THREE COLLABORATORS ARE C++ INTERFACES, which is the shape to understand here. A tile
 * cache needs an allocator, a compressor and a mesh process, each an abstract class with virtual
 * methods. A P/Invoke cannot implement one, so the wrapper offers a factory per interface that
 * takes plain function pointers and returns a handle wrapping them (dtCreateTileCacheAlloc and
 * friends), plus a default of each. The caller owns what a factory returns and destroys it after
 * the cache that used it.
 */

/// What a compressed tile owns, which decides what removing it frees.
[Flags]
public enum dtCompressedTileFlags
{
    DT_COMPRESSEDTILE_FREE_DATA = 0x01,
}

/// How far an obstacle has got through the queue: adding and removing one is deferred work.
public enum dtObstacleState
{
    DT_OBSTACLE_EMPTY,
    DT_OBSTACLE_PROCESSING,
    DT_OBSTACLE_PROCESSED,
    DT_OBSTACLE_REMOVING,
}

/// Which of the three obstacle shapes an obstacle is.
public enum dtObstacleType
{
    DT_OBSTACLE_CYLINDER,
    DT_OBSTACLE_BOX,
    DT_OBSTACLE_ORIENTED_BOX,
}

/// Two floats, inline: an oriented box's rotation aux, cos and sin of its angle.
[InlineArray(2)]
public struct dtFloat2
{
    private float m_element;
}

/// What a compressed layer's data begins with: where the layer is, its bounds, and the grid size
/// its heights and areas are read against.
[StructLayout(LayoutKind.Sequential)]
public struct dtTileCacheLayerHeader
{
    public int magic;
    public int version;
    public int tx;
    public int ty;
    public int tlayer;
    public dtFloat3 bmin;
    public dtFloat3 bmax;
    public ushort hmin;
    public ushort hmax;
    public byte width;
    public byte height;
    public byte minx;
    public byte maxx;
    public byte miny;
    public byte maxy;
}

/// What a tile cache is initialised with: the grid, the agent, and how many tiles and obstacles
/// it will hold.
[StructLayout(LayoutKind.Sequential)]
public struct dtTileCacheParams
{
    public dtFloat3 orig;
    public float cs;
    public float ch;
    public int width;
    public int height;
    public float walkableHeight;
    public float walkableRadius;
    public float walkableClimb;
    public float maxSimplificationError;
    public int maxTiles;
    public int maxObstacles;
}

/// A cylinder obstacle, which is the common one: a barrel, a tree, a standing character.
[StructLayout(LayoutKind.Sequential)]
public struct dtObstacleCylinder
{
    public dtFloat3 pos;
    public float radius;
    public float height;
}

/// An axis aligned box obstacle.
[StructLayout(LayoutKind.Sequential)]
public struct dtObstacleBox
{
    public dtFloat3 bmin;
    public dtFloat3 bmax;
}

/// A box obstacle turned about Y: a door, a crate dropped at an angle.
[StructLayout(LayoutKind.Sequential)]
public struct dtObstacleOrientedBox
{
    public dtFloat3 center;
    public dtFloat3 halfExtents;

    /// Cos and sin of the Y rotation, which is what the cache stores rather than the angle.
    public dtFloat2 rotAux;
}

/// One compressed tile as the wrapper reports it. A FLATTENED VIEW rather than the tile itself:
/// dtCompressedTile holds pointers the caller has no business with.
[StructLayout(LayoutKind.Sequential)]
public struct dtCompressedTileInfo
{
    public uint salt;
    public int compressedSize;
    public int dataSize;
    public uint flags;
}

/// One obstacle as the wrapper reports it: its type and state, and all three shapes, of which
/// the type says which one to read.
[StructLayout(LayoutKind.Sequential)]
public struct dtTileCacheObstacleInfo
{
    /// A dtObstacleType.
    public byte type;

    /// A dtObstacleState.
    public byte state;

    public dtObstacleCylinder cylinder;

    /// `box` is a C# keyword in no position, but the Beef had to escape it, so the name is kept
    /// escaped here too for the reader comparing the two.
    public dtObstacleBox @box;

    public dtObstacleOrientedBox orientedBox;
}

/// A tile cache. Opaque: the wrapper owns it.
public struct dtTileCacheOpaque
{
}

/// An allocator a tile cache uses, wrapping the caller's two function pointers. Opaque, and the
/// CALLER'S to destroy.
public struct dtTileCacheAllocOpaque
{
}

/// A compressor a tile cache uses, wrapping the caller's three function pointers. Opaque, and
/// the caller's to destroy.
public struct dtTileCacheCompressorOpaque
{
}

/// The step that turns a rebuilt tile's polygons into flags and areas, wrapping the caller's
/// function pointer. Opaque, and the caller's to destroy.
public struct dtTileCacheMeshProcessOpaque
{
}

/// DetourTileCache's flat C surface, as `recastnavigation-c` exports it.
public static unsafe partial class DetourTileCache
{
    public const string LibraryName = Recast.LibraryName;

    /// 'DTLR', the four bytes a compressed layer starts with.
    public const int DT_TILECACHE_MAGIC = ('D' << 24) | ('T' << 16) | ('L' << 8) | 'R';

    public const int DT_TILECACHE_VERSION = 1;
    public const byte DT_TILECACHE_NULL_AREA = 0;
    public const byte DT_TILECACHE_WALKABLE_AREA = 63;
    public const ushort DT_TILECACHE_NULL_IDX = 0xffff;
    public const int DT_MAX_TOUCHED_TILES = 8;

    // ---- The cache -------------------------------------------------------------------------

    [LibraryImport(LibraryName, EntryPoint = "C_dtAllocTileCache")]
    public static partial dtTileCacheOpaque* dtAllocTileCache();

    [LibraryImport(LibraryName, EntryPoint = "C_dtFreeTileCache")]
    public static partial void dtFreeTileCache(dtTileCacheOpaque* tc);

    /// The three collaborators are BORROWED and must outlive the cache.
    [LibraryImport(LibraryName, EntryPoint = "C_dtTileCacheInit")]
    public static partial uint dtTileCacheInit(dtTileCacheOpaque* tc,
        dtTileCacheParams* parameters, dtTileCacheAllocOpaque* alloc,
        dtTileCacheCompressorOpaque* comp, dtTileCacheMeshProcessOpaque* proc);

    [LibraryImport(LibraryName, EntryPoint = "C_dtTileCacheGetParams")]
    public static partial dtTileCacheParams* dtTileCacheGetParams(dtTileCacheOpaque* tc);

    // ---- Tiles -----------------------------------------------------------------------------

    /// The tile CAPACITY; a slot below it may hold no tile, which GetTileInfo reports.
    [LibraryImport(LibraryName, EntryPoint = "C_dtTileCacheGetTileCount")]
    public static partial int dtTileCacheGetTileCount(dtTileCacheOpaque* tc);

    /// Nonzero when slot i holds a tile, with info filled.
    [LibraryImport(LibraryName, EntryPoint = "C_dtTileCacheGetTileInfo")]
    public static partial int dtTileCacheGetTileInfo(dtTileCacheOpaque* tc, int i,
        dtCompressedTileInfo* info);

    /// Every layer at that column, up to maxTiles; returns how many it wrote.
    [LibraryImport(LibraryName, EntryPoint = "C_dtTileCacheGetTilesAt")]
    public static partial int dtTileCacheGetTilesAt(dtTileCacheOpaque* tc, int tx, int ty,
        uint* tiles, int maxTiles);

    [LibraryImport(LibraryName, EntryPoint = "C_dtTileCacheGetTileRef")]
    public static partial uint dtTileCacheGetTileRef(dtTileCacheOpaque* tc, int i);

    [LibraryImport(LibraryName, EntryPoint = "C_dtTileCacheAddTile")]
    public static partial uint dtTileCacheAddTile(dtTileCacheOpaque* tc, byte* data,
        int dataSize, byte flags, uint* result);

    [LibraryImport(LibraryName, EntryPoint = "C_dtTileCacheRemoveTile")]
    public static partial uint dtTileCacheRemoveTile(dtTileCacheOpaque* tc, uint tileRef,
        byte** data, int* dataSize);

    // ---- Obstacles -------------------------------------------------------------------------

    /// The obstacle CAPACITY, as the tile count is a capacity.
    [LibraryImport(LibraryName, EntryPoint = "C_dtTileCacheGetObstacleCount")]
    public static partial int dtTileCacheGetObstacleCount(dtTileCacheOpaque* tc);

    /// Nonzero when slot i holds an obstacle, with info filled.
    [LibraryImport(LibraryName, EntryPoint = "C_dtTileCacheGetObstacleInfo")]
    public static partial int dtTileCacheGetObstacleInfo(dtTileCacheOpaque* tc, int i,
        dtTileCacheObstacleInfo* info);

    [LibraryImport(LibraryName, EntryPoint = "C_dtTileCacheGetObstacleRef")]
    public static partial uint dtTileCacheGetObstacleRef(dtTileCacheOpaque* tc, int i);

    /// QUEUED, not applied: the tiles it touches are rebuilt by dtTileCacheUpdate.
    [LibraryImport(LibraryName, EntryPoint = "C_dtTileCacheAddObstacle")]
    public static partial uint dtTileCacheAddObstacle(dtTileCacheOpaque* tc, float* pos,
        float radius, float height, uint* result);

    [LibraryImport(LibraryName, EntryPoint = "C_dtTileCacheAddBoxObstacle")]
    public static partial uint dtTileCacheAddBoxObstacle(dtTileCacheOpaque* tc, float* bmin,
        float* bmax, uint* result);

    [LibraryImport(LibraryName, EntryPoint = "C_dtTileCacheAddBoxObstacleOriented")]
    public static partial uint dtTileCacheAddBoxObstacleOriented(dtTileCacheOpaque* tc,
        float* center, float* halfExtents, float yRadians, uint* result);

    [LibraryImport(LibraryName, EntryPoint = "C_dtTileCacheRemoveObstacle")]
    public static partial uint dtTileCacheRemoveObstacle(dtTileCacheOpaque* tc,
        uint obstacleRef);

    // ---- Queries ---------------------------------------------------------------------------

    [LibraryImport(LibraryName, EntryPoint = "C_dtTileCacheQueryTiles")]
    public static partial uint dtTileCacheQueryTiles(dtTileCacheOpaque* tc, float* bmin,
        float* bmax, uint* results, int* resultCount, int maxResults);

    // ---- Running it ------------------------------------------------------------------------

    /// One step of the deferred work. `upToDate` comes back nonzero when the queue is empty, so
    /// a caller that wants the mesh settled calls this until it is.
    [LibraryImport(LibraryName, EntryPoint = "C_dtTileCacheUpdate")]
    public static partial uint dtTileCacheUpdate(dtTileCacheOpaque* tc, float dt,
        dtNavMeshOpaque* navmesh, int* upToDate);

    [LibraryImport(LibraryName, EntryPoint = "C_dtTileCacheBuildNavMeshTilesAt")]
    public static partial uint dtTileCacheBuildNavMeshTilesAt(dtTileCacheOpaque* tc, int tx,
        int ty, dtNavMeshOpaque* navmesh);

    [LibraryImport(LibraryName, EntryPoint = "C_dtTileCacheBuildNavMeshTile")]
    public static partial uint dtTileCacheBuildNavMeshTile(dtTileCacheOpaque* tc, uint tileRef,
        dtNavMeshOpaque* navmesh);

    // ---- Bounds ----------------------------------------------------------------------------

    /// The layer's bounds TIGHTENED to what it actually covers, which is what an obstacle is
    /// tested against.
    [LibraryImport(LibraryName, EntryPoint = "C_dtTileCacheCalcTightTileBounds")]
    public static partial void dtTileCacheCalcTightTileBounds(dtTileCacheOpaque* tc,
        dtTileCacheLayerHeader* header, float* bmin, float* bmax);

    [LibraryImport(LibraryName, EntryPoint = "C_dtTileCacheGetObstacleBounds")]
    public static partial void dtTileCacheGetObstacleBounds(dtTileCacheOpaque* tc,
        int obstacleIdx, float* bmin, float* bmax);

    // ---- The three collaborators -----------------------------------------------------------

    /// An allocator from two function pointers. The caller destroys it AFTER the cache.
    [LibraryImport(LibraryName, EntryPoint = "C_dtCreateTileCacheAlloc")]
    public static partial dtTileCacheAllocOpaque* dtCreateTileCacheAlloc(
        delegate* unmanaged[Cdecl]<nuint, void*> allocFunc,
        delegate* unmanaged[Cdecl]<void*, void> freeFunc);

    [LibraryImport(LibraryName, EntryPoint = "C_dtDestroyTileCacheAlloc")]
    public static partial void dtDestroyTileCacheAlloc(dtTileCacheAllocOpaque* alloc);

    /// A compressor from three function pointers: the worst case size, the compress and the
    /// decompress.
    [LibraryImport(LibraryName, EntryPoint = "C_dtCreateTileCacheCompressor")]
    public static partial dtTileCacheCompressorOpaque* dtCreateTileCacheCompressor(
        delegate* unmanaged[Cdecl]<int, int> maxSizeFunc,
        delegate* unmanaged[Cdecl]<byte*, int, byte*, int, int*, uint> compressFunc,
        delegate* unmanaged[Cdecl]<byte*, int, byte*, int, int*, uint> decompressFunc);

    [LibraryImport(LibraryName, EntryPoint = "C_dtDestroyTileCacheCompressor")]
    public static partial void dtDestroyTileCacheCompressor(
        dtTileCacheCompressorOpaque* comp);

    /// The default allocator, Detour's own.
    [LibraryImport(LibraryName, EntryPoint = "C_dtCreateDefaultTileCacheAlloc")]
    public static partial dtTileCacheAllocOpaque* dtCreateDefaultTileCacheAlloc();

    /// A PASSTHROUGH compressor: it stores the layers as they are. Correct, and larger than a
    /// real one would be, which is the trade a caller makes until it supplies its own.
    [LibraryImport(LibraryName, EntryPoint = "C_dtCreateDefaultTileCacheCompressor")]
    public static partial dtTileCacheCompressorOpaque*
        dtCreateDefaultTileCacheCompressor();

    /// A mesh process from one function pointer, which is where a game marks the areas and
    /// flags a rebuilt tile's polygons carry.
    [LibraryImport(LibraryName, EntryPoint = "C_dtCreateTileCacheMeshProcess")]
    public static partial dtTileCacheMeshProcessOpaque* dtCreateTileCacheMeshProcess(
        delegate* unmanaged[Cdecl]<int, byte*, ushort*, void> processFunc);

    [LibraryImport(LibraryName, EntryPoint = "C_dtDestroyTileCacheMeshProcess")]
    public static partial void dtDestroyTileCacheMeshProcess(
        dtTileCacheMeshProcessOpaque* proc);

    /// The default mesh process: every walkable polygon gets flag 1 and keeps its area.
    [LibraryImport(LibraryName, EntryPoint = "C_dtCreateDefaultTileCacheMeshProcess")]
    public static partial dtTileCacheMeshProcessOpaque*
        dtCreateDefaultTileCacheMeshProcess();

    // ---- Layers ----------------------------------------------------------------------------

    /// Compresses one layer into the data a cache stores, through the compressor given.
    [LibraryImport(LibraryName, EntryPoint = "C_dtBuildTileCacheLayer")]
    public static partial uint dtBuildTileCacheLayer(dtTileCacheCompressorOpaque* comp,
        dtTileCacheLayerHeader* header, byte* heights, byte* areas, byte* cons, byte** outData,
        int* outDataSize);

    [LibraryImport(LibraryName, EntryPoint = "C_dtTileCacheHeaderSwapEndian")]
    public static partial int dtTileCacheHeaderSwapEndian(byte* data, int dataSize);
}
