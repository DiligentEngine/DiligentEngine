using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using Xunit;
using static Navigation.Tests.NavigationFixture;

namespace Navigation.Tests;

/// The partial rebake: one tile regenerated against the recorded grid, patched into the blob,
/// and swapped into a live mesh.
public class NavigationPartialRebakeTests
{
    /// THE guarantee: a patched blob is byte for byte what a full rebake of the same edited
    /// geometry would have produced, and a live mesh takes the same tiles and repaths at once.
    [Fact]
    public void APatchedBlobEqualsAFullRebakeAndTheLiveMeshSwapsIt()
    {
        // The original already has a box in a far corner, so the VERTICAL envelope is what it
        // will be after the edit: byte parity needs an unchanged envelope, and a patch that
        // grows one is still correct but differs in far tiles' headers.
        List<Float3> baseVerts = [];
        List<uint> baseIndices = [];
        AddGround(baseVerts, baseIndices, -30.0f, 30.0f, -30.0f, 30.0f);
        AddBox(baseVerts, baseIndices, -26.0f, -22.0f, -26.0f, -22.0f, 3.0f);

        List<Float3> editedVerts = [.. baseVerts];
        List<uint> editedIndices = [.. baseIndices];
        AddBox(editedVerts, editedIndices, 2.0f, 6.0f, 2.0f, 6.0f, 3.0f);

        // Determinism is pinned elsewhere; this case is about the patch.
        NavigationBakeParams parameters = new NavigationBakeParams { ParallelBake = false };

        List<byte> original = [];
        Assert.True(NavigationMeshBuilder.BuildTiled(baseVerts.ToArray(),
            baseIndices.ToArray(), parameters, original).IsOk);

        // The RECORDED grid is what anchors the patch, not the edited geometry's own bounds.
        Assert.True(NavigationBlob.ReadGrid(CollectionsMarshal.AsSpan(original),
            out NavigationTileGridDesc grid));
        Assert.Equal(4, grid.CountX);
        Assert.Equal(4, grid.CountY);

        // Every tile the edit plus the bake's own apron touches has to be rebuilt.
        float apron = (MathF.Ceiling(parameters.AgentRadius / parameters.CellSize) + 3.0f)
            * parameters.CellSize;
        int tx0 = System.Math.Max(0, TileOf(2.0f - apron, grid.Origin.X, grid.TileWorldSize));
        int tx1 = System.Math.Min(grid.CountX - 1,
            TileOf(6.0f + apron, grid.Origin.X, grid.TileWorldSize));
        int ty0 = System.Math.Max(0, TileOf(2.0f - apron, grid.Origin.Z, grid.TileWorldSize));
        int ty1 = System.Math.Min(grid.CountY - 1,
            TileOf(6.0f + apron, grid.Origin.Z, grid.TileWorldSize));

        List<byte> patched = [.. original];

        int rebuilt = 0;
        for (int ty = ty0; ty <= ty1; ty++)
        {
            for (int tx = tx0; tx <= tx1; tx++)
            {
                List<byte> tile = [];
                Result status = NavigationMeshBuilder.BuildTileInGrid(editedVerts.ToArray(),
                    editedIndices.ToArray(), parameters, grid, tx, ty, tile);

                // An empty tile is a normal answer, and patches as a removal.
                Assert.True(status.IsOk || (status.Error == ErrorCode.NotFound));
                Assert.True(NavigationBlob.Patch(patched, tx, ty,
                    CollectionsMarshal.AsSpan(tile)));
                rebuilt++;
            }
        }

        Assert.True(rebuilt >= 1);

        List<byte> full = [];
        Assert.True(NavigationMeshBuilder.BuildTiled(editedVerts.ToArray(),
            editedIndices.ToArray(), parameters, full).IsOk);
        Assert.True(BytesEqual(patched, full), "the patch equals the full rebake");

        // And the live swap: a mesh loaded from the ORIGINAL takes the rebuilt tiles and its
        // paths change immediately.
        using NavigationMesh mesh = new NavigationMesh();
        Assert.True(mesh.Load(CollectionsMarshal.AsSpan(original)).IsOk);

        using (NavigationMeshQuery query = new NavigationMeshQuery(mesh))
        {
            NavigationPath before = new NavigationPath();
            Assert.True(query.FindPath(new Float3(0, 0, 4), new Float3(8, 0, 4), before).IsOk);
            Assert.True(before.Complete);
            float deviation = 0.0f;
            foreach (Float3 corner in before.Corners)
            {
                deviation = MathF.Max(deviation, MathF.Abs(corner.Z - 4.0f));
            }

            Assert.True(deviation < 1.0f, "straight through where the box will be");
        }

        for (int ty = ty0; ty <= ty1; ty++)
        {
            for (int tx = tx0; tx <= tx1; tx++)
            {
                List<byte> tile = [];
                Result status = NavigationMeshBuilder.BuildTileInGrid(editedVerts.ToArray(),
                    editedIndices.ToArray(), parameters, grid, tx, ty, tile);
                Assert.True(status.IsOk || (status.Error == ErrorCode.NotFound));
                Assert.True(mesh.ReplaceTile(tx, ty, CollectionsMarshal.AsSpan(tile)).IsOk);
            }
        }

        using (NavigationMeshQuery query = new NavigationMeshQuery(mesh))
        {
            NavigationPath after = new NavigationPath();
            Assert.True(query.FindPath(new Float3(0, 0, 4), new Float3(8, 0, 4), after).IsOk);
            Assert.True(after.Complete);
            float detour = 0.0f;
            foreach (Float3 corner in after.Corners)
            {
                detour = MathF.Max(detour, MathF.Abs(corner.Z - 4.0f));
            }

            Assert.True(detour > 1.5f, "routed around the tile that was just patched in");
        }

        // A mesh holding nothing has no tile to replace.
        using NavigationMesh unloaded = new NavigationMesh();
        Assert.True(unloaded.ReplaceTile(0, 0, default).IsError);
    }

    /// The grid is read back only from a blob that HAS one.
    [Fact]
    public void TheGridIsReadOnlyFromARealBlob()
    {
        List<byte> blob = [];
        Assert.True(BakeGround(blob, 10.0f).IsOk);
        Assert.True(NavigationBlob.ReadGrid(CollectionsMarshal.AsSpan(blob),
            out NavigationTileGridDesc grid));
        Assert.True(grid.TileWorldSize > 0.0f);
        Assert.True(grid.CountX >= 1);

        byte[] garbage = [0xDE, 0xAD, 0xBE, 0xEF, 0, 0, 0, 0];
        Assert.False(NavigationBlob.ReadGrid(garbage, out _));
        Assert.False(NavigationBlob.ReadGrid(default, out _));
    }

    /// Patching a blob that is not one FAILS rather than writing over it, and a patch that
    /// would empty a blob is refused: a blob with no tiles would not load.
    [Fact]
    public void PatchingRefusesWhatItCannotPatch()
    {
        List<byte> garbage = [];
        for (byte i = 0; i < 32; i++)
        {
            garbage.Add(i);
        }

        Assert.False(NavigationBlob.Patch(garbage, 0, 0, default));

        // A one tile blob whose only tile is removed.
        List<byte> small = [];
        Assert.True(BakeGround(small, 5.0f).IsOk);
        Assert.True(NavigationBlob.ReadGrid(CollectionsMarshal.AsSpan(small),
            out NavigationTileGridDesc grid));
        Assert.True((grid.CountX == 1) && (grid.CountY == 1), "a small ground is one tile");

        int before = small.Count;
        Assert.False(NavigationBlob.Patch(small, 0, 0, default));
        Assert.Equal(before, small.Count);
    }

    private static int TileOf(float value, float origin, float tileWorldSize) =>
        (int)MathF.Floor((value - origin) / tileWorldSize);
}
