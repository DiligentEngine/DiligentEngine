using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.Logging;
using RecastNavigation;
using static RecastNavigation.Detour;

namespace Navigation;

/// A LOADED navmesh: the blob turned into something queries and crowds run against.
///
/// It OWNS the backend's mesh, and a query or a crowd built on it only borrows it, so this
/// must outlive both.
public sealed unsafe class NavigationMesh : IDisposable
{
    /// The most poly bits a 32-bit ref gives a tile, whatever the grid. A tile is bounded by its
    /// own cell count long before this, so it is a ceiling rather than a budget.
    private const int MaxPolyBits = 14;

    /// The fewest salt bits Detour gives a 32-bit ref.
    private const int SaltBits = 10;

    private dtNavMeshOpaque* m_navMesh;
    private float m_agentRadius;
    private float m_agentHeight;

    public bool IsValid => m_navMesh != null;

    /// The profile the mesh was BAKED for, recovered from the blob's header. Nought when it
    /// holds nothing. A crowd sizes its local avoidance off the radius.
    public float BakedAgentRadius => m_agentRadius;

    public float BakedAgentHeight => m_agentHeight;

    /// INTERNAL: the backend's mesh, for building a query or a crowd on. Null when the mesh
    /// holds nothing.
    internal dtNavMeshOpaque* NativeHandle => m_navMesh;

    /// Loads a blob, REPLACING whatever was there.
    public Result Load(ReadOnlySpan<byte> data)
    {
        Free();

        if (!NavigationBlob.Read(data, 0, out NavigationBlob.Header header))
        {
            return ErrorCode.InvalidArgument;
        }

        // One format, the tiled one. A blob that loads into the wrong shape is worse than one
        // that does not load.
        if ((header.Magic != NavigationBlob.Magic)
            || (header.Version != NavigationBlob.VersionTiled))
        {
            return ErrorCode.InvalidArgument;
        }

        if (data.Length != (NavigationBlob.HeaderSize + (int)header.NavDataSize))
        {
            return ErrorCode.InvalidArgument;
        }

        if (!NavigationBlob.Read(data, NavigationBlob.HeaderSize,
            out NavigationBlob.TiledInfo info))
        {
            return ErrorCode.InvalidArgument;
        }

        if ((info.TileCount == 0) || (info.TileCountX <= 0) || (info.TileCountY <= 0)
            || (info.TileWorldSize <= 0.0f))
        {
            return ErrorCode.InvalidArgument;
        }

        dtNavMeshOpaque* mesh = dtAllocNavMesh();
        if (mesh == null)
        {
            return ErrorCode.OutOfMemory;
        }

        dtNavMeshParams meshParams = default;
        meshParams.orig[0] = info.Origin[0];
        meshParams.orig[1] = info.Origin[1];
        meshParams.orig[2] = info.Origin[2];
        meshParams.tileWidth = info.TileWorldSize;
        meshParams.tileHeight = info.TileWorldSize;
        meshParams.maxTiles = info.TileCountX * info.TileCountY;

        // A 32-bit poly ref holds a salt, the tile and the poly. A fixed 14 poly bits left 8 for
        // the tile, so a grid of more than 256 tiles never loaded: the polys take what the grid
        // leaves (up to 14), and each tile is checked against it.
        int polyBits = PolyBitsFor(meshParams.maxTiles);
        if (polyBits < 1)
        {
            GlobalLogger.Log(LogLevel.Error,
                $"Navigation: a navmesh of {meshParams.maxTiles} tiles is more than one 32-bit poly ref can address");
            dtFreeNavMesh(mesh);
            return ErrorCode.NotSupported;
        }

        meshParams.maxPolys = 1 << polyBits;

        if (dtStatusFailed(dtNavMeshInit(mesh, &meshParams)) != 0)
        {
            dtFreeNavMesh(mesh);
            return ErrorCode.Internal;
        }

        int cursor = NavigationBlob.HeaderSize + NavigationBlob.TiledInfoSize;
        for (uint i = 0; i < info.TileCount; i++)
        {
            if (!NavigationBlob.Read(data, cursor, out NavigationBlob.TileRecord record))
            {
                dtFreeNavMesh(mesh);
                return ErrorCode.InvalidArgument;
            }

            cursor += NavigationBlob.TileRecordSize;

            if ((record.DataSize == 0) || ((cursor + (int)record.DataSize) > data.Length))
            {
                dtFreeNavMesh(mesh);
                return ErrorCode.InvalidArgument;
            }

            // The tile's bytes are copied into the BACKEND'S allocator, because Detour keeps
            // and eventually frees them; the blob is the caller's and may go at any time.
            byte* tileBytes = (byte*)dtAlloc(record.DataSize, dtAllocHint.DT_ALLOC_PERM);
            if (tileBytes == null)
            {
                dtFreeNavMesh(mesh);
                return ErrorCode.OutOfMemory;
            }

            data.Slice(cursor, (int)record.DataSize)
                .CopyTo(new Span<byte>(tileBytes, (int)record.DataSize));
            cursor += (int)record.DataSize;
            if (!TileFits(tileBytes, (int)record.DataSize, meshParams.maxPolys))
            {
                dtFree(tileBytes);
                dtFreeNavMesh(mesh);
                return ErrorCode.NotSupported;
            }

            // Detour places the tile by the coordinates baked into its own header.
            uint added = dtNavMeshAddTile(mesh, tileBytes, (int)record.DataSize,
                (int)dtTileFlags.DT_TILE_FREE_DATA, 0, null);
            if (dtStatusFailed(added) != 0)
            {
                dtFree(tileBytes);
                dtFreeNavMesh(mesh);
                return ErrorCode.Internal;
            }
        }

        m_navMesh = mesh;
        m_agentRadius = header.AgentRadius;
        m_agentHeight = header.AgentHeight;
        return Result.Ok;
    }

    /// A PARTIAL REBAKE: swaps one tile of a loaded mesh for fresh data. Empty data removes
    /// the tile.
    ///
    /// Every query and crowd over this mesh sees the change at once, which is the point.
    /// A single tile grid is refused: it cannot place a tile anywhere but where it already is.
    public Result ReplaceTile(int tileX, int tileY,
        ReadOnlySpan<byte> tileData)
    {
        if (m_navMesh == null)
        {
            return ErrorCode.InvalidArgument;
        }

        dtNavMeshParams* meshParams = dtNavMeshGetParams(m_navMesh);
        if ((meshParams == null) || (meshParams->maxTiles <= 1))
        {
            return ErrorCode.NotSupported;
        }

        uint existing = dtNavMeshGetTileRefAt(m_navMesh, tileX, tileY, 0);
        if (existing != 0)
        {
            if (dtStatusFailed(dtNavMeshRemoveTile(m_navMesh, existing, null, null)) != 0)
            {
                return ErrorCode.Internal;
            }
        }

        if (tileData.IsEmpty)
        {
            return Result.Ok;
        }

        byte* bytes = (byte*)dtAlloc((nuint)tileData.Length, dtAllocHint.DT_ALLOC_PERM);
        if (bytes == null)
        {
            return ErrorCode.OutOfMemory;
        }

        tileData.CopyTo(new Span<byte>(bytes, tileData.Length));
        if (!TileFits(bytes, tileData.Length, meshParams->maxPolys))
        {
            dtFree(bytes);
            return ErrorCode.NotSupported;
        }

        uint added = dtNavMeshAddTile(m_navMesh, bytes, tileData.Length,
            (int)dtTileFlags.DT_TILE_FREE_DATA, 0, null);
        if (dtStatusFailed(added) != 0)
        {
            dtFree(bytes);
            return ErrorCode.Internal;
        }

        return Result.Ok;
    }

    /// Appends the walkable triangles, three vertices each, for a debug draw. APPENDS rather
    /// than filling, so several meshes may draw into one buffer.
    ///
    /// Drawn from the LIVE mesh, so it is exactly what queries path on: an outline captured at
    /// bake time would hide a load, version or transform drift rather than show it.
    public void DebugTriangles(List<Float3> outTriangles)
    {
        ArgumentNullException.ThrowIfNull(outTriangles);

        if (m_navMesh == null)
        {
            return;
        }

        int maxTiles = dtNavMeshGetMaxTiles(m_navMesh);
        for (int t = 0; t < maxTiles; t++)
        {
            dtMeshTile* tile = dtNavMeshGetTile(m_navMesh, t);
            if ((tile == null) || (tile->header == null))
            {
                continue;
            }

            for (int i = 0; i < tile->header->polyCount; i++)
            {
                dtPoly* poly = &tile->polys[i];

                // An off mesh connection is a LINE between two points, not a surface.
                if (dtPolyGetType(poly) == (byte)dtPolyTypes.DT_POLYTYPE_OFFMESH_CONNECTION)
                {
                    continue;
                }

                dtPolyDetail* detail = &tile->detailMeshes[i];
                for (int j = 0; j < detail->triCount; j++)
                {
                    byte* tri = &tile->detailTris[(detail->triBase + (uint)j) * 4];
                    for (int k = 0; k < 3; k++)
                    {
                        // A detail triangle indexes the POLYGON'S corners first and its own
                        // extra vertices after them.
                        float* v;
                        if (tri[k] < poly->vertCount)
                        {
                            v = &tile->verts[poly->verts[tri[k]] * 3];
                        }
                        else
                        {
                            v = &tile->detailVerts[(detail->vertBase + tri[k]
                                - poly->vertCount) * 3];
                        }

                        outTriangles.Add(new Float3(v[0], v[1], v[2]));
                    }
                }
            }
        }
    }

    public void Dispose() => Free();

    /// The poly bits a 32-bit ref has for a grid of `maxTiles`: what the tile bits and the salt
    /// bits leave, at most 14. Below 1, the grid is too big for 32-bit refs.
    private static int PolyBitsFor(int maxTiles)
    {
        int tileBits = 0;
        while ((1L << tileBits) < maxTiles)
        {
            tileBits++;
        }

        return System.Math.Min(MaxPolyBits, 32 - SaltBits - tileBits);
    }

    /// Whether a tile's polys fit the mesh's poly bits (a ref past them would name another
    /// tile's poly). Logged when one does not.
    private static bool TileFits(byte* data, int size, int maxPolys)
    {
        if (size < sizeof(dtMeshHeader))
        {
            return false;
        }

        dtMeshHeader* header = (dtMeshHeader*)data;
        if (header->polyCount <= maxPolys)
        {
            return true;
        }

        GlobalLogger.Log(LogLevel.Error,
            $"Navigation: a navmesh tile of {header->polyCount} polys is more than its grid's refs address ({maxPolys}): bake with smaller tiles");
        return false;
    }

    private void Free()
    {
        if (m_navMesh != null)
        {
            // Frees the tiles with it: they were added asking Detour to own them.
            dtFreeNavMesh(m_navMesh);
            m_navMesh = null;
        }

        m_agentRadius = 0.0f;
        m_agentHeight = 0.0f;
    }
}
