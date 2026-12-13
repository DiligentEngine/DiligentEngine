using System;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Editor.Core;
using Diligent.Editor.ViewportTools;
using Diligent.Heightfield.Pipeline;
using Diligent.Heightfield.Resource;
using Diligent.Pipeline.Core;
using Diligent.Resource;
using Diligent.Scenes;
using Diligent.VFS;
using Xunit;
using static Diligent.Core.IO.FileSystem;

namespace Terrain.Tests;

/// The Cut Holes brush: a hard edged disc over the hole plane, one command per stroke, and a
/// save that writes BOTH sidecars so an imported heightfield keeps its image born heights.
public class HoleToolTests
{
    [Fact]
    public void AStrokeCutsAHardEdgedDiscAndOneCommandUndoesAndRedoesIt()
    {
        using TerrainFixture fx = new TerrainFixture();
        EditorCommandStack commands = new EditorCommandStack();
        FakeAssetEditSink sink = new FakeAssetEditSink();
        TerrainHoleTool tool = new TerrainHoleTool(fx.Scene, commands, sink);

        Assert.True(tool.IsAvailable);
        Assert.Equal("terrain.hole", tool.Id);
        tool.SetRadius(3.0f);

        ulong before = fx.Grid.Version;
        Assert.True(tool.Update(TerrainFixture.Press()), "the brush owns the click");

        // A HARD edge: inside is cut, the rim is not, with nothing in between.
        Assert.True(fx.Grid.IsHole(32, 32));
        Assert.True(fx.Grid.IsHole(34, 32), "two metres out is inside");
        Assert.False(fx.Grid.IsHole(35, 32), "three metres out is the rim, and not cut");
        Assert.True(fx.Grid.Version > before);

        _ = tool.Update(TerrainFixture.Release());
        Assert.True(commands.CanUndo);
        Assert.Equal(1, sink.Count);
        Assert.Equal(TerrainFixture.HeightfieldId, sink.LastId);
        Assert.Same(commands, sink.LastOwner);

        uint cut = fx.Grid.HoleCount;
        Assert.True(cut > 0);
        ulong stroked = fx.Grid.Version;

        commands.Undo();
        Assert.Equal(0u, fx.Grid.HoleCount);
        Assert.True(fx.Grid.Version > stroked, "the consumers re-read on the undo too");

        commands.Redo();
        Assert.Equal(cut, fx.Grid.HoleCount);
        Assert.Contains("CUT", tool.StatusText, StringComparison.Ordinal);
    }

    [Fact]
    public void FillRestoresACutFromInsideItAndAFillOverSolidGroundIsNoCommand()
    {
        using TerrainFixture fx = new TerrainFixture();
        EditorCommandStack commands = new EditorCommandStack();
        TerrainHoleTool tool = new TerrainHoleTool(fx.Scene, commands, null);
        tool.SetRadius(3.0f);
        Stroke(tool, 0.0f, 0.0f);
        Assert.True(fx.Grid.HasHoles);

        // The brush picks the hole PLANE, so the fill lands inside the cut at the same spot
        // and the same radius: no dance around the rim.
        tool.SetMode(HoleMode.Fill);
        Assert.Contains("FILL", tool.StatusText, StringComparison.Ordinal);
        Stroke(tool, 0.0f, 0.0f);
        Assert.False(fx.Grid.HasHoles);
        Assert.True(commands.CanUndo);

        // A fill over solid ground changes nothing and pushes nothing.
        EditorCommandStack quiet = new EditorCommandStack();
        TerrainHoleTool still = new TerrainHoleTool(fx.Scene, quiet, null);
        still.SetMode(HoleMode.Fill);
        Stroke(still, 10.0f, 10.0f);
        Assert.False(quiet.CanUndo);
    }

    [Fact]
    public void ARayStraightIntoACutFindsThePlaneAndACutOverACutIsNoCommand()
    {
        using TerrainFixture fx = new TerrainFixture();
        EditorCommandStack commands = new EditorCommandStack();

        TerrainHoleTool cutter = new TerrainHoleTool(fx.Scene, commands, null);
        cutter.SetRadius(3.0f);
        Stroke(cutter, 0.0f, 0.0f);
        Assert.True(fx.Grid.HasHoles);
        uint cutCount = fx.Grid.HoleCount;

        // The plane is under the cursor, so the brush is live over a hole and the stroke
        // begins; cutting what is already cut then changes nothing and pushes no command.
        EditorCommandStack again = new EditorCommandStack();
        TerrainHoleTool over = new TerrainHoleTool(fx.Scene, again, null);
        over.SetRadius(1.0f);
        Assert.True(over.Update(TerrainFixture.Press()));
        _ = over.Update(TerrainFixture.Release());
        Assert.Equal(cutCount, fx.Grid.HoleCount);
        Assert.False(again.CanUndo);
    }

    [Fact]
    public void UnavailableWithNoTerrainAndNoEditsWhileLocked()
    {
        using Scene empty = new Scene("empty");
        TerrainScene.AddTerrainSceneManagers(empty);
        empty.Start();

        EditorCommandStack bareCommands = new EditorCommandStack();
        TerrainHoleTool bare = new TerrainHoleTool(empty, bareCommands, null);
        Assert.False(bare.IsAvailable);
        Assert.NotEmpty(bare.UnavailableReason);

        using TerrainFixture fx = new TerrainFixture();
        EditorCommandStack commands = new EditorCommandStack();
        TerrainHoleTool tool = new TerrainHoleTool(fx.Scene, commands, null);

        // Simulate: the collider is shared with the running world, so nothing is edited.
        ViewportToolInput locked = TerrainFixture.Press();
        locked.EditingLocked = true;
        _ = tool.Update(locked);
        Assert.False(fx.Grid.HasHoles);
        Assert.False(commands.CanUndo);
    }

    /// The save writes BOTH sidecars, so a cut survives a re-cook and so do the heights an
    /// imported heightfield was born with, which clearing the file name would otherwise lose.
    [Fact]
    public void ASaveWritesBothSidecarsAndTheCutAndHeightsSurviveARecook()
    {
        const string DbRoot = "scratch_hole_persist_db";
        const string CookedRoot = "scratch_hole_persist_cooked";
        foreach (string dir in new[] { DbRoot, CookedRoot })
        {
            _ = RemoveDirectoryRecursive(dir);
            _ = CreateDirectory(dir);
        }

        try
        {
            HeightfieldPipeline.RegisterAll();
            HeightfieldResources.RegisterAll();

            NativeFileSystem mount = new NativeFileSystem(DbRoot);
            NativeFileSystem cookedMount = new NativeFileSystem(CookedRoot);
            SerializerFactory serializers =
                (stream, mode) => new BinarySerializerContext(stream, mode);

            ContentDatabase database = new ContentDatabase(mount, serializers, "rasset");
            Instance? instance = database.RootGroup!.CreateInstance("hf",
                "Diligent.Heightfield.Pipeline.HeightfieldAsset");
            Assert.NotNull(instance);
            Guid id = instance.Id;
            {
                HeightfieldAsset authored = new HeightfieldAsset
                {
                    Size = 65,
                    WorldSize = new Float2(64.0f, 64.0f),
                    MinY = 0.0f,
                    MaxY = 10.0f,
                };

                // An IMPORTED heightfield: its heights came from an image.
                authored.FileName.Set("legacy.png");
                Assert.True(instance.WriteObject(authored).IsOk);
            }

            // The runtime grid carries heights the save has to keep.
            using TerrainFixture fx = new TerrainFixture();
            for (int z = 0; z < 65; z++)
            {
                for (int x = 0; x < 65; x++)
                {
                    fx.Grid.SetSample(x, z, 32768);
                }
            }

            fx.Resource.Heightfield.SetId(id);

            FakeAssetEditSink sink = new FakeAssetEditSink();
            EditorCommandStack commands = new EditorCommandStack();
            TerrainHoleTool tool = new TerrainHoleTool(fx.Scene, commands, sink);
            tool.SetRadius(3.0f);
            Stroke(tool, 0.0f, 0.0f);

            Assert.True(sink.HasPersist);
            Assert.Equal(id, sink.LastId);
            uint cut = fx.Grid.HoleCount;
            Assert.True(cut > 0);

            // Drain the save, then cook what it wrote.
            Assert.True(sink.LastPersist!(database).IsOk);
            HeightfieldAsset? asset = instance.ReadObject() as HeightfieldAsset;
            Assert.NotNull(asset);
            Assert.True(asset.FileName.IsEmpty, "the sidecars are the truth now");

            ContentDatabase cookedDb = new ContentDatabase(cookedMount, serializers, "rasset");
            Instance? cookedInstance = cookedDb.RootGroup!.CreateInstanceWithId(id, "hf",
                "Diligent.Heightfield.Resource.HeightfieldSource");
            Assert.NotNull(cookedInstance);

            NativeFileSystem sourceMount = new NativeFileSystem(DbRoot);
            AssetBuildContext context = new AssetBuildContext
            {
                Sources = sourceMount,
                Source = instance,
                Output = cookedInstance,
            };

            Assert.True(new HeightfieldAssetBuilder().Build(asset, context).IsOk);

            ResourceManager manager = new ResourceManager(cookedDb, null);
            manager.AddFactory(new HeightfieldFactory());
            Diligent.Heightfield.Heightfield? cooked =
                manager.Bind<Diligent.Heightfield.Heightfield>(id).Get;
            Assert.NotNull(cooked);
            Assert.Equal(cut, cooked.HoleCount);
            Assert.True(cooked.IsHole(32, 32));
            Assert.Equal(32768, cooked.GetSample(10, 10));
        }
        finally
        {
            _ = RemoveDirectoryRecursive(DbRoot);
            _ = RemoveDirectoryRecursive(CookedRoot);
        }
    }

    /// SHIFT and the wheel resizes the brush; the bare wheel belongs to the camera, so it can
    /// dolly while a brush is active.
    [Fact]
    public void TheWheelResizesTheBrushOnlyWithShift()
    {
        using TerrainFixture fx = new TerrainFixture();
        EditorCommandStack commands = new EditorCommandStack();
        TerrainHoleTool tool = new TerrainHoleTool(fx.Scene, commands, null);
        float before = tool.Radius;

        ViewportToolInput wheel = TerrainFixture.RayAt(0.0f, 0.0f);
        wheel.WheelDelta = 1.0f;
        _ = tool.Update(wheel);
        Assert.Equal(before, tool.Radius);

        wheel.Shift = true;
        _ = tool.Update(wheel);
        Assert.True(tool.Radius > before);

        wheel.WheelDelta = -1.0f;
        _ = tool.Update(wheel);
        Assert.True(tool.Radius < (before * 1.13f));
    }

    /// A press and a release over one spot, which is one whole stroke.
    private static void Stroke(TerrainHoleTool tool, float x, float z)
    {
        _ = tool.Update(TerrainFixture.Press(x, z));
        _ = tool.Update(TerrainFixture.Release(x, z));
    }
}
