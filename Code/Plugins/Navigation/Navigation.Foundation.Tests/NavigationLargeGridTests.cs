using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using RecastNavigation;
using Xunit;
using static Navigation.Tests.NavigationFixture;

namespace Navigation.Tests;

/// A navmesh of more than 256 tiles.
public unsafe class NavigationLargeGridTests
{
    /// 32-bit poly refs left 8 bits for the tile at 16384 polys a tile: a 17x17 grid (289
    /// tiles) failed to load. Small tiles keep the bake quick: 16 cells at 0.3 is 4.8 units, so
    /// 82 units of ground make a 17x17 grid.
    [Fact]
    public void AGridOfMoreThan256TilesLoadsAndAPathCrossesIt()
    {
        List<Float3> verts = [];
        List<uint> indices = [];
        AddGround(verts, indices, -40.8f, 40.8f, -40.8f, 40.8f);
        NavigationBakeParams parameters = new NavigationBakeParams { TileCells = 16 };

        List<byte> blob = [];
        Assert.True(NavigationMeshBuilder.BuildTiled(verts.ToArray(), indices.ToArray(),
            parameters, blob).IsOk);
        Assert.True(NavigationBlob.ReadGrid(CollectionsMarshal.AsSpan(blob),
            out NavigationTileGridDesc grid));
        Assert.True(grid.CountX * grid.CountY > 256,
            $"{grid.CountX} x {grid.CountY} tiles");

        using NavigationMesh mesh = new NavigationMesh();
        Assert.True(mesh.Load(CollectionsMarshal.AsSpan(blob)).IsOk, "the grid loads");
        using NavigationMeshQuery query = new NavigationMeshQuery(mesh);
        NavigationPath path = new NavigationPath();
        Assert.True(query.FindPath(new Float3(-38, 0, -38), new Float3(38, 0, 38), path).IsOk);
        Assert.True(path.Complete, "a path crosses it");
    }

    /// A 17x17 grid leaves 13 poly bits (32 less 10 salt and 9 tile bits): a tile claiming 8193
    /// polys, past those but within the 14 bits a tile once had, would name another tile's
    /// polys and is refused, by a load and by a partial rebake.
    [Fact]
    public void ATileWithMorePolysThanItsGridsRefsAddressIsRefused()
    {
        List<Float3> verts = [];
        List<uint> indices = [];
        AddGround(verts, indices, -40.8f, 40.8f, -40.8f, 40.8f);
        NavigationBakeParams parameters = new NavigationBakeParams { TileCells = 16 };

        List<byte> blob = [];
        Assert.True(NavigationMeshBuilder.BuildTiled(verts.ToArray(), indices.ToArray(),
            parameters, blob).IsOk);
        Assert.True(NavigationBlob.ReadGrid(CollectionsMarshal.AsSpan(blob),
            out NavigationTileGridDesc grid));
        Assert.True((grid.CountX == 17) && (grid.CountY == 17),
            $"{grid.CountX} x {grid.CountY} tiles");

        // The first record's tile, its header's poly count raised.
        int first = NavigationBlob.HeaderSize + NavigationBlob.TiledInfoSize;
        Assert.True(NavigationBlob.Read(CollectionsMarshal.AsSpan(blob), first,
            out NavigationBlob.TileRecord record));
        int tileStart = first + NavigationBlob.TileRecordSize;
        byte[] tile = CollectionsMarshal.AsSpan(blob)
            .Slice(tileStart, (int)record.DataSize).ToArray();
        fixed (byte* tileBytes = tile)
        {
            ((dtMeshHeader*)tileBytes)->polyCount = 8193;
        }

        using NavigationMesh mesh = new NavigationMesh();
        Assert.True(mesh.Load(CollectionsMarshal.AsSpan(blob)).IsOk,
            "the grid as baked loads");
        Result replaced = mesh.ReplaceTile(record.TileX, record.TileY, tile);
        Assert.True(replaced.IsError);
        Assert.Equal(ErrorCode.NotSupported, replaced.Error);

        byte[] patched = blob.ToArray();
        tile.CopyTo(patched.AsSpan(tileStart));
        using NavigationMesh refused = new NavigationMesh();
        Result loaded = refused.Load(patched);
        Assert.True(loaded.IsError);
        Assert.Equal(ErrorCode.NotSupported, loaded.Error);
        Assert.False(refused.IsValid);
    }
}
