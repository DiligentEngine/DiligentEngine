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

/// The sculpt brush over a headless scene: a stroke raises the shared grid and registers
/// one persist, undo and redo replay the region, the lock refuses edits, and a persist
/// converts an imported heightfield to embedded and survives a re-cook.
public class SculptToolTests
{
    [Fact]
    public void APressDragReleaseStrokeRaisesTheSharedHeightfield()
    {
        using TerrainFixture fx = new TerrainFixture();
        EditorCommandStack commands = new EditorCommandStack();
        FakeAssetEditSink sink = new FakeAssetEditSink();
        TerrainSculptTool tool = new TerrainSculptTool(fx.Scene, commands, sink);
        Assert.Equal("terrain.sculpt", tool.Id);
        Assert.True(tool.IsAvailable);
        Assert.Equal(0, fx.Grid.GetSample(32, 32));

        // Consumed: the brush owns the click.
        Assert.True(tool.Update(TerrainFixture.Press(0, 0, 0.1f)));
        ushort afterDab = fx.Grid.GetSample(32, 32);
        Assert.True(afterDab > 0);

        // The sculpt bumped the version (GPU re-upload).
        Assert.True(fx.Grid.Version > 1);
        Assert.True(tool.IsStroking);

        Assert.True(tool.Update(TerrainFixture.Drag(0, 0, 0.1f)));
        Assert.True(fx.Grid.GetSample(32, 32) > afterDab);

        _ = tool.Update(TerrainFixture.Release(0, 0, 0.1f));
        Assert.False(tool.IsStroking);
        Assert.True(commands.CanUndo);
        Assert.Equal(1, sink.Count);
        Assert.Equal(TerrainFixture.HeightfieldId, sink.LastId);
        Assert.Same(commands, sink.LastOwner);
        Assert.True(sink.HasPersist);
    }

    [Fact]
    public void OneCommandPerStrokeUndoesAndRedoesTheWholeRegion()
    {
        using TerrainFixture fx = new TerrainFixture();
        EditorCommandStack commands = new EditorCommandStack();
        FakeAssetEditSink sink = new FakeAssetEditSink();
        TerrainSculptTool tool = new TerrainSculptTool(fx.Scene, commands, sink);
        _ = tool.Update(TerrainFixture.Press(0, 0, 0.2f));
        _ = tool.Update(TerrainFixture.Release(0, 0, 0.2f));
        ushort raised = fx.Grid.GetSample(32, 32);
        Assert.True(raised > 0);
        ulong versionAfterStroke = fx.Grid.Version;

        commands.Undo();

        // The region restored to the before state.
        Assert.Equal(0, fx.Grid.GetSample(32, 32));

        // Undo bumps the version too.
        Assert.True(fx.Grid.Version > versionAfterStroke);
        commands.Redo();

        // Redo replays the after state.
        Assert.Equal(raised, fx.Grid.GetSample(32, 32));
    }

    [Fact]
    public void ModesLowerSmoothAndFlattenEachTouchTheGrid()
    {
        using TerrainFixture fx = new TerrainFixture();
        EditorCommandStack commands = new EditorCommandStack();
        TerrainSculptTool tool = new TerrainSculptTool(fx.Scene, commands, null);
        tool.SetMode(SculptMode.Raise);
        _ = tool.Update(TerrainFixture.Press());
        _ = tool.Update(TerrainFixture.Drag(0, 0, 0.5f));
        _ = tool.Update(TerrainFixture.Release());
        ushort raised = fx.Grid.GetSample(32, 32);
        Assert.True(raised > 0);

        tool.SetMode(SculptMode.Lower);
        Assert.Equal(SculptMode.Lower, tool.Mode);
        _ = tool.Update(TerrainFixture.Press());
        _ = tool.Update(TerrainFixture.Release());
        Assert.True(fx.Grid.GetSample(32, 32) < raised);

        tool.SetMode(SculptMode.Smooth);
        ushort beforeSmooth = fx.Grid.GetSample(32, 32);
        _ = tool.Update(TerrainFixture.Press(0, 0, 0.5f));
        _ = tool.Update(TerrainFixture.Release());

        // The peak sinks toward its neighbours.
        Assert.True(fx.Grid.GetSample(32, 32) < beforeSmooth);

        // Ctrl+click picks the flatten target from the surface and switches the mode.
        ViewportToolInput pick = TerrainFixture.Press(8.0f, 0.0f);
        pick.Ctrl = true;
        Assert.True(tool.Update(pick));
        Assert.Equal(SculptMode.Flatten, tool.Mode);

        // A Ctrl click never opens a stroke.
        Assert.False(tool.IsStroking);
        _ = tool.Update(TerrainFixture.Press());
        _ = tool.Update(TerrainFixture.Drag(0, 0, 2.0f));
        _ = tool.Update(TerrainFixture.Release());

        // Pulled down to the flat target.
        Assert.True(fx.Grid.GetSample(32, 32) < 64);
        Assert.True(commands.CanUndo);
    }

    [Fact]
    public void UnavailableWithNoTerrainAndRefusesEditsWhileLocked()
    {
        using Scene empty = new Scene();
        TerrainScene.AddTerrainSceneManagers(empty);
        empty.Start();
        EditorCommandStack commandsA = new EditorCommandStack();
        TerrainSculptTool bare = new TerrainSculptTool(empty, commandsA, null);
        Assert.False(bare.IsAvailable);
        Assert.False(bare.Update(TerrainFixture.Press()));

        using TerrainFixture fx = new TerrainFixture();
        EditorCommandStack commands = new EditorCommandStack();
        TerrainSculptTool tool = new TerrainSculptTool(fx.Scene, commands, null);
        ViewportToolInput locked = TerrainFixture.Press(0, 0, 0.1f);
        locked.EditingLocked = true;
        _ = tool.Update(locked);

        // No edit under the lock.
        Assert.Equal(0, fx.Grid.GetSample(32, 32));
        Assert.False(commands.CanUndo);

        // The cursor still reads the surface.
        Assert.True(tool.HasHover);
    }

    [Fact]
    public void RadiusAndStrengthClampAndTheWheelSizesTheBrush()
    {
        using TerrainFixture fx = new TerrainFixture();
        EditorCommandStack commands = new EditorCommandStack();
        TerrainSculptTool tool = new TerrainSculptTool(fx.Scene, commands, null);
        tool.SetRadius(1000.0f);
        Assert.Equal(TerrainSculptTool.MaxRadius, tool.Radius);
        tool.SetRadius(0.0f);
        Assert.Equal(TerrainSculptTool.MinRadius, tool.Radius);
        tool.SetStrength(-1.0f);
        Assert.Equal(0.0f, tool.Strength);
        tool.SetStrength(500.0f);
        Assert.Equal(TerrainSculptTool.MaxStrength, tool.Strength);

        tool.SetRadius(10.0f);
        ViewportToolInput wheel = TerrainFixture.RayAt(0, 0);
        wheel.WheelDelta = 1.0f;
        wheel.Shift = true;
        _ = tool.Update(wheel);

        // The panel asks it each frame, so it shows the wheel's size.
        Assert.True(tool.Radius > 10.0f);
        Assert.StartsWith("Sculpt [Raise]", tool.StatusText, StringComparison.Ordinal);
        tool.OnDeactivate();
    }

    /// A save persists to the SOURCE asset: the imported file name is cleared, the sidecar
    /// becomes the truth, and the builder cooks the sculpted grid back out of it.
    [Fact]
    public void ASavePersistsToTheSourceAssetAndSurvivesAReCook()
    {
        const string DbDir = "scratch_sculpt_persist_db";
        const string CookedDir = "scratch_sculpt_persist_cooked";
        foreach (string dir in new[] { DbDir, CookedDir })
        {
            _ = RemoveDirectoryRecursive(dir);
            _ = CreateDirectory(dir);
        }

        try
        {
            HeightfieldPipeline.RegisterAll();
            HeightfieldResources.RegisterAll();

            NativeFileSystem mount = new NativeFileSystem(DbDir);
            NativeFileSystem cookedMount = new NativeFileSystem(CookedDir);
            SerializerFactory serializers =
                (stream, mode) => new BinarySerializerContext(stream, mode);

            Guid id;
            {
                ContentDatabase db = new ContentDatabase(mount, serializers, "rasset");
                Instance? inst = db.RootGroup!.CreateInstance("hf",
                    typeof(HeightfieldAsset).FullName!);
                Assert.NotNull(inst);
                id = inst.Id;
                HeightfieldAsset src = new HeightfieldAsset
                {
                    Size = 65,
                    WorldSize = new Float2(64.0f, 64.0f),
                    MinY = 0.0f,
                    MaxY = 10.0f,
                };

                // Imported style.
                src.FileName.Set("legacy.png");
                Assert.True(inst.WriteObject(src).IsOk);
            }

            using TerrainFixture fx = new TerrainFixture();
            fx.Resource.Heightfield.SetId(id);
            FakeAssetEditSink sink = new FakeAssetEditSink();
            EditorCommandStack commands = new EditorCommandStack();
            TerrainSculptTool tool = new TerrainSculptTool(fx.Scene, commands, sink);
            _ = tool.Update(TerrainFixture.Press(0, 0, 0.1f));
            _ = tool.Update(TerrainFixture.Release(0, 0, 0.0f));
            Assert.True(sink.HasPersist);
            Assert.Equal(id, sink.LastId);
            ushort sculpted = fx.Grid.GetSample(32, 32);
            Assert.True(sculpted > 0);

            {
                ContentDatabase db = new ContentDatabase(mount, serializers, "rasset");
                Assert.True(sink.LastPersist!(db).IsOk);
                Instance? inst = db.GetInstance(id);
                Assert.NotNull(inst);

                // The envelope is STILL a HeightfieldAsset.
                HeightfieldAsset? asset = inst.ReadObject() as HeightfieldAsset;
                Assert.NotNull(asset);

                // Converted to embedded: the sidecar is the truth.
                Assert.True(asset.FileName.IsEmpty);
                Assert.Equal(65, asset.Size);

                ContentDatabase cookedDb = new ContentDatabase(cookedMount, serializers,
                    "rasset");
                Instance? cookedInst = cookedDb.RootGroup!.CreateInstanceWithId(id, "hf",
                    "Diligent.Heightfield.Resource.HeightfieldSource");
                Assert.NotNull(cookedInst);
                AssetBuildContext context = new AssetBuildContext
                {
                    Sources = mount,
                    Source = inst,
                    Output = cookedInst,
                };

                Assert.True(new HeightfieldAssetBuilder().Build(asset, context).IsOk);
            }

            {
                ContentDatabase cookedDb = new ContentDatabase(cookedMount, serializers,
                    "rasset");
                ResourceManager manager = new ResourceManager(cookedDb, null);
                manager.AddFactory(new HeightfieldFactory());
                Proxy<Diligent.Heightfield.Heightfield> cooked =
                    manager.Bind<Diligent.Heightfield.Heightfield>(id);
                Assert.NotNull(cooked.Get);
                Assert.Equal(sculpted, cooked.Get!.GetSample(32, 32));
            }
        }
        finally
        {
            _ = RemoveDirectoryRecursive(DbDir);
            _ = RemoveDirectoryRecursive(CookedDir);
        }
    }

    /// SHIFT and the wheel resizes the brush; the bare wheel belongs to the camera, so it can
    /// dolly while a brush is active.
    [Fact]
    public void TheWheelResizesTheBrushOnlyWithShift()
    {
        using TerrainFixture fx = new TerrainFixture();
        EditorCommandStack commands = new EditorCommandStack();
        TerrainSculptTool tool = new TerrainSculptTool(fx.Scene, commands, null);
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
}
