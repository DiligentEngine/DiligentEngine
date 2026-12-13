using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using Xunit;
using static Navigation.Tests.NavigationFixture;

namespace Navigation.Tests;

/// The bake: what it produces, and that it produces the SAME thing every time.
public class NavigationBakeTests
{
    /// DETERMINISM is the whole contract of the bake: the same soup and parameters have to
    /// produce the same bytes, or a cooked navmesh is not cacheable and two machines disagree
    /// about where the walls are.
    [Fact]
    public void TheBakeIsDeterministicAndAnswersToItsParameters()
    {
        List<Float3> verts = [];
        List<uint> indices = [];
        AddGround(verts, indices, -10, 10, -10, 10);
        AddBox(verts, indices, -2, 2, -2, 2, 3.0f);

        NavigationBakeParams parameters = new NavigationBakeParams();
        List<byte> a = [];
        List<byte> b = [];
        Assert.True(NavigationMeshBuilder.Build(verts.ToArray(), indices.ToArray(), parameters,
            a).IsOk);
        Assert.True(NavigationMeshBuilder.Build(verts.ToArray(), indices.ToArray(), parameters,
            b).IsOk);
        Assert.NotEmpty(a);
        Assert.True(BytesEqual(a, b), "byte identical across runs");

        // A different voxel resolution has to change the output, or the parameter does
        // nothing.
        NavigationBakeParams coarser = parameters;
        coarser.CellSize = 0.5f;
        List<byte> c = [];
        Assert.True(NavigationMeshBuilder.Build(verts.ToArray(), indices.ToArray(), coarser,
            c).IsOk);
        Assert.False(BytesEqual(a, c));

        // Degenerate input is REFUSED rather than crashed on.
        List<byte> empty = [];
        Assert.True(NavigationMeshBuilder.Build(default, default, parameters, empty).IsError);

        List<uint> badIndices = [0, 1];
        Assert.True(NavigationMeshBuilder.Build(verts.ToArray(), badIndices.ToArray(),
            parameters, empty).IsError);
    }

    /// A climb that is a whole number of cells counts in full: 0.45 m over 0.15 m cells is
    /// three, though 0.45 / 0.15 is 2.9999998 in floats. A floor 0.5 m up, three cells above
    /// the ground's top as Recast quantizes them (two cells reach 0.45 m), is within it and
    /// joins the ground.
    [Fact]
    public void AClimbOfAWholeNumberOfCellsCountsEveryOne()
    {
        List<Float3> verts = [];
        List<uint> indices = [];
        AddGround(verts, indices, -10, 0, -5, 5);
        AddFloor(verts, indices, 0, 10, -5, 5, 0.5f);

        NavigationBakeParams parameters = new NavigationBakeParams
        {
            CellSize = 0.2f,
            CellHeight = 0.15f,
            AgentMaxClimb = 0.45f,
            AgentRadius = 0.3f,
        };

        List<byte> blob = [];
        Assert.True(NavigationMeshBuilder.Build(verts.ToArray(), indices.ToArray(), parameters,
            blob).IsOk);

        using NavigationMesh mesh = new NavigationMesh();
        Assert.True(mesh.Load(CollectionsMarshal.AsSpan(blob)).IsOk);
        using NavigationMeshQuery query = new NavigationMeshQuery(mesh);
        Assert.True(query.IsValid);
        NavigationPath path = new NavigationPath();
        Assert.True(query.FindPath(new Float3(-5, 0, 0), new Float3(5, 0.5f, 0), path).IsOk);
        Assert.True(path.Complete,
            "up the step: it was cut off when the climb came out at two cells");
    }

    /// A large ground SPLITS into tiles, and the stitched mesh still carries a path corner to
    /// corner across every seam.
    [Fact]
    public void ALargeGroundSplitsIntoTilesAndStillPathsAcrossThem()
    {
        List<Float3> verts = [];
        List<uint> indices = [];
        AddGround(verts, indices, -30.0f, 30.0f, -30.0f, 30.0f);
        NavigationBakeParams parameters = new NavigationBakeParams();

        List<byte> blobA = [];
        List<byte> blobB = [];
        Assert.True(NavigationMeshBuilder.BuildTiled(verts.ToArray(), indices.ToArray(),
            parameters, blobA).IsOk);
        Assert.True(NavigationMeshBuilder.BuildTiled(verts.ToArray(), indices.ToArray(),
            parameters, blobB).IsOk);
        Assert.True(BytesEqual(blobA, blobB), "the tiled path is deterministic too");

        using NavigationMesh mesh = new NavigationMesh();
        Assert.True(mesh.Load(CollectionsMarshal.AsSpan(blobA)).IsOk);
        Assert.True(mesh.IsValid);
        Assert.True(MathF.Abs(mesh.BakedAgentRadius - parameters.AgentRadius) < 0.001f);

        using NavigationMeshQuery query = new NavigationMeshQuery(mesh);
        Assert.True(query.IsValid);

        NavigationPath path = new NavigationPath();
        Assert.True(query.FindPath(new Float3(-27, 0, -27), new Float3(27, 0, 27), path).IsOk);
        Assert.True(path.Complete);
        Assert.True(path.Corners.Count >= 2);
        Float3 last = path.Corners[^1];
        Assert.True(MathF.Abs(last.X - 27.0f) < 1.0f);
        Assert.True(MathF.Abs(last.Z - 27.0f) < 1.0f);

        // A crowd walks the span too: the runtime sees one seamless mesh.
        using NavigationCrowd crowd = new NavigationCrowd(mesh, 4, 0.6f);
        Assert.True(crowd.IsValid);
        NavigationAgentId agent = crowd.AddAgent(new Float3(-27, 0, -27),
            new NavigationAgentParams());
        Assert.True(agent.IsValid);
        Assert.True(crowd.SetTarget(agent, new Float3(27, 0, 27)));
        for (int step = 0; step < 150; step++)
        {
            crowd.Update(1.0f / 30.0f);
        }

        Float3 position = crowd.AgentPosition(agent);
        Assert.True(position.X > -20.0f, $"it reached x {position.X}");
        Assert.True(position.Z > -20.0f, $"it reached z {position.Z}");
    }

    /// One tile regenerated on its own is BYTE IDENTICAL to the one the full bake produced,
    /// which is what makes a partial rebake sound.
    [Fact]
    public void ATileRegeneratesByteIdenticalToTheFullBakes()
    {
        List<Float3> verts = [];
        List<uint> indices = [];
        AddGround(verts, indices, -30.0f, 30.0f, -30.0f, 30.0f);
        NavigationBakeParams parameters = new NavigationBakeParams();

        List<byte> blob = [];
        Assert.True(NavigationMeshBuilder.BuildTiled(verts.ToArray(), indices.ToArray(),
            parameters, blob).IsOk);

        ReadOnlySpan<byte> bytes = CollectionsMarshal.AsSpan(blob);
        Assert.True(NavigationBlob.Read(bytes, NavigationBlob.HeaderSize,
            out NavigationBlob.TiledInfo info));
        Assert.Equal(4, info.TileCountX);
        Assert.Equal(4, info.TileCountY);
        Assert.True(info.TileCount >= 12, "most of the grid holds ground");

        int cursor = NavigationBlob.HeaderSize + NavigationBlob.TiledInfoSize;
        bool found = false;
        for (uint i = 0; i < info.TileCount; i++)
        {
            Assert.True(NavigationBlob.Read(bytes, cursor,
                out NavigationBlob.TileRecord record));
            cursor += NavigationBlob.TileRecordSize;

            if ((record.TileX == 1) && (record.TileY == 2))
            {
                List<byte> regenerated = [];
                Assert.True(NavigationMeshBuilder.BuildTileAt(verts.ToArray(),
                    indices.ToArray(), parameters, 1, 2, regenerated).IsOk);
                Assert.Equal((int)record.DataSize, regenerated.Count);
                Assert.True(CollectionsMarshal.AsSpan(regenerated)
                    .SequenceEqual(bytes.Slice(cursor, (int)record.DataSize)));
                found = true;
                break;
            }

            cursor += (int)record.DataSize;
        }

        Assert.True(found);

        // A tile off the grid is refused rather than crashed on.
        List<byte> bogus = [];
        Assert.True(NavigationMeshBuilder.BuildTileAt(verts.ToArray(), indices.ToArray(),
            parameters, 99, 0, bogus).IsError);
    }

    /// There is ONE blob format. A blob claiming the retired version is refused rather than
    /// sniffed, because reading it into the wrong shape is worse than not reading it.
    [Fact]
    public void ARetiredBlobVersionIsRefused()
    {
        List<byte> blob = [];
        Assert.True(BakeGround(blob, 5.0f).IsOk);

        using NavigationMesh mesh = new NavigationMesh();
        Assert.True(mesh.Load(CollectionsMarshal.AsSpan(blob)).IsOk);
        Assert.True(mesh.IsValid);

        // The same bytes with the version rewritten.
        byte[] stale = blob.ToArray();
        BitConverter.TryWriteBytes(stale.AsSpan(sizeof(uint)), 1u);

        using NavigationMesh refused = new NavigationMesh();
        Assert.True(refused.Load(stale).IsError);
        Assert.False(refused.IsValid);
    }

    /// The tiles may bake ACROSS WORKERS, and the bytes must not know: each tile is its own
    /// pipeline over its own buffers, and the assembly is row major either way. The flag trades
    /// latency only, so a bake that changed with it would be a bug in the parallelism rather
    /// than a choice.
    [Fact]
    public void ParallelAndSerialBakesAreByteIdentical()
    {
        List<Float3> verts = [];
        List<uint> indices = [];

        // Big enough to be a real grid, with an obstacle so the tiles differ from each other.
        AddGround(verts, indices, -30.0f, 30.0f, -30.0f, 30.0f);
        AddBox(verts, indices, -2, 2, -2, 2, 3.0f);

        NavigationBakeParams serialParams = new NavigationBakeParams
        {
            ParallelBake = false,
        };

        NavigationBakeParams parallelParams = new NavigationBakeParams
        {
            ParallelBake = true,
        };

        List<byte> serial = [];
        List<byte> parallel = [];
        NavigationBakeStages serialStages = new NavigationBakeStages();
        NavigationBakeStages parallelStages = new NavigationBakeStages();

        Assert.True(NavigationMeshBuilder.BuildTiled(verts.ToArray(), indices.ToArray(),
            serialParams, serial, serialStages).IsOk);
        Assert.True(NavigationMeshBuilder.BuildTiled(verts.ToArray(), indices.ToArray(),
            parallelParams, parallel, parallelStages).IsOk);

        Assert.True(BytesEqual(serial, parallel), "the flag trades latency, never bytes");

        // The capture concatenates row major either way, so it matches point for point: a
        // shared buffer written as the tiles ran would interleave here instead.
        Assert.Equal(serialStages.ContourLines.Count, parallelStages.ContourLines.Count);
        Assert.Equal(serialStages.WalkableSamples.Count, parallelStages.WalkableSamples.Count);
        for (int i = 0; i < serialStages.ContourLines.Count; i++)
        {
            Assert.Equal(serialStages.ContourLines[i], parallelStages.ContourLines[i]);
        }

        for (int i = 0; i < serialStages.WalkableSamples.Count; i++)
        {
            Assert.Equal(serialStages.WalkableSamples[i], parallelStages.WalkableSamples[i]);
        }
    }

    /// The stage capture is an OBSERVER: everything it collects sits on the geometry, and the
    /// blob is the same with it and without it.
    [Fact]
    public void TheStageCaptureObservesWithoutChangingTheBake()
    {
        NavigationBakeStages stages = new NavigationBakeStages();
        List<byte> blob = [];
        Assert.True(BakeGround(blob, 10.0f, false, stages).IsOk);

        Assert.NotEmpty(stages.ContourLines);
        Assert.True((stages.ContourLines.Count % 2) == 0, "segment pairs");
        Assert.NotEmpty(stages.WalkableSamples);

        // The tile border expands the bake past the ground, so a small apron is allowed.
        const float Apron = 3.0f;
        foreach (Float3 p in stages.ContourLines)
        {
            Assert.True(p.X > -10.0f - Apron);
            Assert.True(p.X < 10.0f + Apron);
            Assert.True(p.Z > -10.0f - Apron);
            Assert.True(p.Z < 10.0f + Apron);
        }

        foreach (Float3 p in stages.WalkableSamples)
        {
            Assert.True(MathF.Abs(p.Y) < 1.0f, "the span tops hug the ground");
        }

        List<byte> plain = [];
        Assert.True(BakeGround(plain, 10.0f).IsOk);
        Assert.True(BytesEqual(plain, blob), "capturing changed nothing");
    }

    /// A level's ground plane reaches far past the region baked (a physics plane 2000 units
    /// across): with bounds, the grid is the region's, not the plane's, and the navmesh loads
    /// and paths. The whole plane made a grid of over a hundred tiles a side.
    [Fact]
    public void BoundsClipTheGridToTheRegionAndGeometryPastItDoesNotWidenIt()
    {
        List<Float3> verts = [];
        List<uint> indices = [];
        AddGround(verts, indices, -1000.0f, 1000.0f, -1000.0f, 1000.0f);
        NavigationBakeParams parameters = new NavigationBakeParams
        {
            Bounds = new AABB(new Float3(-20.0f, -5.0f, -20.0f), new Float3(20.0f, 5.0f, 20.0f)),
        };

        List<byte> blob = [];
        Assert.True(NavigationMeshBuilder.BuildTiled(verts.ToArray(), indices.ToArray(),
            parameters, blob).IsOk);
        Assert.True(NavigationBlob.ReadGrid(CollectionsMarshal.AsSpan(blob),
            out NavigationTileGridDesc grid));

        // 40 units over tiles of 19.2: three a side, not a hundred and five.
        Assert.True((grid.CountX == 3) && (grid.CountY == 3),
            $"{grid.CountX} x {grid.CountY}");

        using NavigationMesh mesh = new NavigationMesh();
        Assert.True(mesh.Load(CollectionsMarshal.AsSpan(blob)).IsOk);
        using NavigationMeshQuery query = new NavigationMeshQuery(mesh);
        NavigationPath path = new NavigationPath();
        Assert.True(query.FindPath(new Float3(-15, 0, -15), new Float3(15, 0, 15), path).IsOk);
        Assert.True(path.Complete);

        // Geometry entirely outside the region is nothing to bake.
        parameters.Bounds = new AABB(new Float3(5000.0f, -5.0f, 5000.0f),
            new Float3(5040.0f, 5.0f, 5040.0f));
        List<byte> none = [];
        Assert.True(NavigationMeshBuilder.BuildTiled(verts.ToArray(), indices.ToArray(),
            parameters, none).IsError);
        Assert.Empty(none);
    }

    /// The tile grid divided by the cell size with nothing checking it: zero gave an unbounded
    /// tile count, and a NaN one a grid of nonsense.
    [Fact]
    public void ABakeWithAZeroOrNonNumberCellSizeIsRefusedNotDividedBy()
    {
        List<Float3> verts = [];
        List<uint> indices = [];
        AddGround(verts, indices, -10, 10, -10, 10);
        List<byte> output = [];

        NavigationBakeParams zero = new NavigationBakeParams { CellSize = 0.0f };
        Result refusedZero = NavigationMeshBuilder.Build(verts.ToArray(), indices.ToArray(),
            zero, output);
        Assert.True(refusedZero.IsError);
        Assert.Equal(ErrorCode.InvalidArgument, refusedZero.Error);

        NavigationBakeParams flat = new NavigationBakeParams { CellHeight = 0.0f };
        Result refusedFlat = NavigationMeshBuilder.Build(verts.ToArray(), indices.ToArray(),
            flat, output);
        Assert.True(refusedFlat.IsError);
        Assert.Equal(ErrorCode.InvalidArgument, refusedFlat.Error);

        NavigationBakeParams notANumber = new NavigationBakeParams { CellSize = float.NaN };
        Assert.False(notANumber.AreUsable);
        Result refusedNaN = NavigationMeshBuilder.Build(verts.ToArray(), indices.ToArray(),
            notANumber, output);
        Assert.True(refusedNaN.IsError);
        Assert.Equal(ErrorCode.InvalidArgument, refusedNaN.Error);

        Assert.True(new NavigationBakeParams().AreUsable, "the defaults bake");
    }
}
