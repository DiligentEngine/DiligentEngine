using System;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Editor.Core;
using Diligent.Editor.ViewportTools;
using Diligent.Pipeline.Core;
using Diligent.Resource;
using Diligent.VFS;
using Xunit;
using static Diligent.Core.IO.FileSystem;

namespace Terrain.Tests;

/// The splat brush over a headless scene: a stroke stamps the chosen layer along the
/// drag, stamps are distance spaced unless airbrushing, spacing sets the density, one
/// command restores both rasters, the eraser and smooth modes, the lock, and a persist
/// that converts an imported splatmap to embedded and survives a re-cook.
public class SplatToolTests
{
    [Fact]
    public void AStrokeStampsTheSelectedPaletteLayerAlongTheDrag()
    {
        using TerrainFixture fx = new TerrainFixture();
        EditorCommandStack commands = new EditorCommandStack();
        FakeAssetEditSink sink = new FakeAssetEditSink();
        TerrainSplatTool tool = new TerrainSplatTool(fx.Scene, commands, sink);
        Assert.Equal("terrain.splat", tool.Id);

        // Palette layer 1 over the implicit base.
        tool.SetPaletteIndex(1);
        Assert.True(tool.IsAvailable);

        // Pure base before painting.
        Assert.Equal(255, fx.Weights.BaseWeight(16, 16));
        Assert.Equal(0, fx.Weights.WeightOfLayer(16, 16, 1));
        ulong v0 = fx.Weights.Version;

        // Consumed: the brush owns the click.
        Assert.True(tool.Update(TerrainFixture.Press()));
        Assert.Equal(255, fx.Weights.WeightOfLayer(16, 16, 1));
        Assert.Equal(0, fx.Weights.BaseWeight(16, 16));

        // The paint bumped the version (GPU re-upload).
        Assert.True(fx.Weights.Version > v0);

        // Eight world units right is texel about 20.
        Assert.True(tool.Update(TerrainFixture.Drag(8.0f, 0.0f)));
        Assert.True(fx.Weights.WeightOfLayer(18, 16, 1) > 200);
        Assert.True(fx.Weights.WeightOfLayer(19, 16, 1) > 200);

        _ = tool.Update(TerrainFixture.Release(8.0f, 0.0f));
        Assert.True(commands.CanUndo);
        Assert.Equal(1, sink.Count);
        Assert.Equal(TerrainFixture.WeightsId, sink.LastId);
        Assert.Same(commands, sink.LastOwner);
        Assert.True(sink.HasPersist);
    }

    [Fact]
    public void StampsAreDistanceSpacedHoldingStillAddsNothingScrubbingBuilds()
    {
        using TerrainFixture fx = new TerrainFixture();
        EditorCommandStack commands = new EditorCommandStack();
        TerrainSplatTool tool = new TerrainSplatTool(fx.Scene, commands, null);
        tool.SetPaletteIndex(2);

        // One stamp is half coverage; build up needs MOVEMENT.
        tool.SetStrength(0.5f);
        _ = tool.Update(TerrainFixture.Press());
        byte afterPress = fx.Weights.WeightOfLayer(16, 16, 2);

        // About half coverage from the press stamp.
        Assert.True(afterPress >= 126);
        Assert.True(afterPress <= 129);

        for (int i = 0; i < 10; i++)
        {
            _ = tool.Update(TerrainFixture.Drag());
        }

        // Held still: nothing.
        Assert.Equal(afterPress, fx.Weights.WeightOfLayer(16, 16, 2));

        _ = tool.Update(TerrainFixture.Drag(2.0f, 0.0f));
        _ = tool.Update(TerrainFixture.Drag());

        // Scrubbed back over.
        Assert.True(fx.Weights.WeightOfLayer(16, 16, 2) > (afterPress + 40));
        _ = tool.Update(TerrainFixture.Release());
    }

    [Fact]
    public void AirbrushModeBuildsUpWhileHoldingStill()
    {
        using TerrainFixture fx = new TerrainFixture();
        EditorCommandStack commands = new EditorCommandStack();
        TerrainSplatTool tool = new TerrainSplatTool(fx.Scene, commands, null);
        tool.SetPaletteIndex(4);
        tool.SetStrength(0.5f);
        tool.SetAirbrush(true);
        Assert.True(tool.IsAirbrush);
        _ = tool.Update(TerrainFixture.Press());
        byte afterPress = fx.Weights.WeightOfLayer(16, 16, 4);
        Assert.True(afterPress >= 126);

        // A fifth of a second at sixty hertz.
        for (int i = 0; i < 12; i++)
        {
            _ = tool.Update(TerrainFixture.Drag());
        }

        byte shortHold = fx.Weights.WeightOfLayer(16, 16, 4);

        // It DOES build while held, but gently, on the time cadence.
        Assert.True(shortHold > afterPress);
        Assert.True(shortHold <= (afterPress + 20));

        for (int i = 0; i < 108; i++)
        {
            _ = tool.Update(TerrainFixture.Drag());
        }

        Assert.True(fx.Weights.WeightOfLayer(16, 16, 4) > (afterPress + 40));
        _ = tool.Update(TerrainFixture.Release());
    }

    [Fact]
    public void SpacingControlsStampDensityAlongTheStroke()
    {
        byte tight = StrokeAndMeasure(0.05f);
        byte wide = StrokeAndMeasure(1.0f);

        // Denser stamps: visibly more build up on the same path.
        Assert.True(tight > (wide + 30));

        // But the wide stroke still covers the path, no gap.
        Assert.True(wide > 0);
    }

    [Fact]
    public void OneCommandPerStrokeUndoesAndRedoesBothRasters()
    {
        using TerrainFixture fx = new TerrainFixture();
        EditorCommandStack commands = new EditorCommandStack();
        FakeAssetEditSink sink = new FakeAssetEditSink();
        TerrainSplatTool tool = new TerrainSplatTool(fx.Scene, commands, sink);
        tool.SetPaletteIndex(2);
        Stroke(tool, 0, 0, 0, 0);
        byte painted = fx.Weights.WeightOfLayer(16, 16, 2);
        Assert.True(painted > 0);
        bool hasIndex2 = false;
        for (uint k = 0; k < SplatWeights.SlotCount; k++)
        {
            hasIndex2 = hasIndex2 || (fx.Weights.SlotIndex(16, 16, k) == 2);
        }

        Assert.True(hasIndex2);

        commands.Undo();

        // The weights restored, pure base again.
        Assert.Equal(0, fx.Weights.WeightOfLayer(16, 16, 2));
        Assert.Equal(255, fx.Weights.BaseWeight(16, 16));
        for (uint k = 0; k < SplatWeights.SlotCount; k++)
        {
            // The index raster restored too.
            Assert.Equal(0, fx.Weights.SlotIndex(16, 16, k));
        }

        commands.Redo();

        // Redo replays the after state.
        Assert.Equal(painted, fx.Weights.WeightOfLayer(16, 16, 2));
    }

    [Fact]
    public void TheEraserFadesPaintBackToTheBase()
    {
        using TerrainFixture fx = new TerrainFixture();
        EditorCommandStack commands = new EditorCommandStack();
        TerrainSplatTool tool = new TerrainSplatTool(fx.Scene, commands, null);
        tool.SetPaletteIndex(3);
        tool.SetStrength(1.0f);
        Stroke(tool, 0, 0, 0, 0);
        Assert.Equal(255, fx.Weights.WeightOfLayer(16, 16, 3));

        tool.SetEraser(true);
        Assert.True(tool.IsEraser);
        Stroke(tool, 0, 0, 0, 0);
        Assert.Equal(0, fx.Weights.WeightOfLayer(16, 16, 3));
        Assert.Equal(255, fx.Weights.BaseWeight(16, 16));

        tool.SetEraser(false);
        Stroke(tool, 0, 0, 0, 0);
        Assert.Equal(255, fx.Weights.WeightOfLayer(16, 16, 3));

        tool.SetEraser(true);
        tool.SetStrength(0.5f);
        Stroke(tool, 0, 0, 0, 0);
        byte faded = fx.Weights.WeightOfLayer(16, 16, 3);

        // Half remains.
        Assert.True(faded > 100);
        Assert.True(faded < 160);
        Assert.True(fx.Weights.BaseWeight(16, 16) > 90);
    }

    [Fact]
    public void SmoothModeFeathersAHardSeamAndRidesTheStrokeUndo()
    {
        using TerrainFixture fx = new TerrainFixture();
        EditorCommandStack commands = new EditorCommandStack();
        TerrainSplatTool tool = new TerrainSplatTool(fx.Scene, commands, null);

        // A hard seam: the left half pure layer 1, the right half pure base.
        for (int y = 0; y < 32; y++)
        {
            for (int x = 0; x < 16; x++)
            {
                int at = fx.Weights.TexelOffset(x, y);
                fx.Weights.Indices[at] = 1;
                fx.Weights.Weights[at] = 255;
            }
        }

        tool.SetSmooth(true);
        Assert.True(tool.IsSmooth);
        Assert.False(tool.IsEraser);
        tool.SetEraser(true);

        // The modes exclude each other.
        Assert.False(tool.IsSmooth);
        tool.SetSmooth(true);
        tool.SetStrength(1.0f);
        Stroke(tool, 0, 0, 0, 0);
        byte edge = fx.Weights.WeightOfLayer(15, 16, 1);
        byte bled = fx.Weights.WeightOfLayer(16, 16, 1);
        Assert.True(edge < 255);
        Assert.True(edge > 0);
        Assert.True(bled > 0);
        Assert.True(bled < edge);

        commands.Undo();
        Assert.Equal(255, fx.Weights.WeightOfLayer(15, 16, 1));
        Assert.Equal(0, fx.Weights.WeightOfLayer(16, 16, 1));
        tool.SetPaletteIndex(2);

        // Picking a layer leaves smooth mode.
        Assert.False(tool.IsSmooth);
    }

    [Fact]
    public void UnavailableWithNoWeightsAndRefusesEditsWhileLocked()
    {
        // A heightfield but no weights.
        using TerrainFixture bare = new TerrainFixture(false);
        EditorCommandStack commandsA = new EditorCommandStack();
        TerrainSplatTool bareTool = new TerrainSplatTool(bare.Scene, commandsA, null);
        Assert.False(bareTool.IsAvailable);

        using TerrainFixture fx = new TerrainFixture();
        EditorCommandStack commands = new EditorCommandStack();
        TerrainSplatTool tool = new TerrainSplatTool(fx.Scene, commands, null);
        tool.SetPaletteIndex(1);
        ViewportToolInput locked = TerrainFixture.Press();
        locked.EditingLocked = true;
        _ = tool.Update(locked);

        // No edit under the lock.
        Assert.Equal(0, fx.Weights.WeightOfLayer(16, 16, 1));
        Assert.False(commands.CanUndo);
    }

    [Fact]
    public void RadiusStrengthAndSpacingClampAndTheStatusNamesTheMode()
    {
        using TerrainFixture fx = new TerrainFixture();
        EditorCommandStack commands = new EditorCommandStack();
        TerrainSplatTool tool = new TerrainSplatTool(fx.Scene, commands, null);
        tool.SetRadius(1000.0f);
        Assert.Equal(TerrainSplatTool.MaxRadius, tool.Radius);
        tool.SetStrength(2.0f);
        Assert.Equal(1.0f, tool.Strength);
        tool.SetSpacing(0.0f);
        Assert.Equal(0.05f, tool.Spacing);
        tool.SetPaletteIndex(1000);

        // What an eight bit index holds.
        Assert.Equal(255u, tool.PaletteIndex);
        tool.SetPaletteIndex(3);
        _ = tool.Update(TerrainFixture.RayAt(0, 0));

        // From 1, as its key and the panel.
        Assert.StartsWith("Paint Layers [layer 4]", tool.StatusText, StringComparison.Ordinal);
        tool.SetEraser(true);
        _ = tool.Update(TerrainFixture.RayAt(0, 0));
        Assert.StartsWith("Paint Layers [ERASER]", tool.StatusText, StringComparison.Ordinal);
        tool.SetSmooth(true);
        _ = tool.Update(TerrainFixture.RayAt(0, 0));
        Assert.StartsWith("Paint Layers [SMOOTH]", tool.StatusText, StringComparison.Ordinal);
        Assert.True(tool.HasHover);
    }

    /// A save converts an imported splatmap to embedded: the file name is cleared, the
    /// dimensions sync to the painted raster, and the builder cooks the paint back out of
    /// the sidecars.
    [Fact]
    public void ASaveConvertsAnImportedSplatmapToEmbeddedAndSurvivesAReCook()
    {
        const string DbDir = "scratch_splat_persist_db";
        const string CookedDir = "scratch_splat_persist_cooked";
        foreach (string dir in new[] { DbDir, CookedDir })
        {
            _ = RemoveDirectoryRecursive(dir);
            _ = CreateDirectory(dir);
        }

        try
        {
            TerrainPipeline.RegisterAll();
            TerrainResources.RegisterAll();

            NativeFileSystem mount = new NativeFileSystem(DbDir);
            NativeFileSystem cookedMount = new NativeFileSystem(CookedDir);
            SerializerFactory serializers =
                (stream, mode) => new BinarySerializerContext(stream, mode);

            Guid id;
            {
                ContentDatabase db = new ContentDatabase(mount, serializers, "rasset");
                Instance? inst = db.RootGroup!.CreateInstance("splat",
                    typeof(SplatmapAsset).FullName!);
                Assert.NotNull(inst);
                id = inst.Id;
                SplatmapAsset src = new SplatmapAsset
                {
                    // Stale: the import decoded at native size, the envelope never knew.
                    Width = 8,
                    Height = 8,
                };

                // Imported style.
                src.FileName.Set("weights.png");
                Assert.True(inst.WriteObject(src).IsOk);
            }

            using TerrainFixture fx = new TerrainFixture();
            fx.Resource.Weights.SetId(id);
            FakeAssetEditSink sink = new FakeAssetEditSink();
            EditorCommandStack commands = new EditorCommandStack();
            TerrainSplatTool tool = new TerrainSplatTool(fx.Scene, commands, sink);
            tool.SetPaletteIndex(1);
            Stroke(tool, 0, 0, 0, 0);
            Assert.True(sink.HasPersist);
            Assert.Equal(id, sink.LastId);
            byte painted = fx.Weights.WeightOfLayer(16, 16, 1);
            Assert.True(painted > 0);

            {
                ContentDatabase db = new ContentDatabase(mount, serializers, "rasset");
                Assert.True(sink.LastPersist!(db).IsOk);
                Instance? inst = db.GetInstance(id);
                Assert.NotNull(inst);

                // The envelope is STILL a SplatmapAsset.
                SplatmapAsset? asset = inst.ReadObject() as SplatmapAsset;
                Assert.NotNull(asset);

                // Converted to embedded: the sidecars are the truth.
                Assert.True(asset.FileName.IsEmpty);

                // The dimensions synced to the painted raster.
                Assert.Equal(32, asset.Width);
                Assert.Equal(32, asset.Height);

                ContentDatabase cookedDb = new ContentDatabase(cookedMount, serializers,
                    "rasset");
                Instance? cookedInst = cookedDb.RootGroup!.CreateInstanceWithId(id, "splat",
                    "Terrain.SplatWeightsSource");
                Assert.NotNull(cookedInst);
                AssetBuildContext context = new AssetBuildContext
                {
                    Sources = mount,
                    Source = inst,
                    Output = cookedInst,
                };

                Assert.True(new SplatmapAssetBuilder().Build(asset, context).IsOk);
            }

            {
                ContentDatabase cookedDb = new ContentDatabase(cookedMount, serializers,
                    "rasset");
                ResourceManager manager = new ResourceManager(cookedDb, null);
                manager.AddFactory(new SplatWeightsFactory());
                Proxy<SplatWeights> cooked = manager.Bind<SplatWeights>(id);
                Assert.NotNull(cooked.Get);
                Assert.Equal(painted, cooked.Get!.WeightOfLayer(16, 16, 1));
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
        TerrainSplatTool tool = new TerrainSplatTool(fx.Scene, commands, null);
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

    private static void Stroke(TerrainSplatTool tool, float x0, float z0, float x1, float z1)
    {
        _ = tool.Update(TerrainFixture.Press(x0, z0));
        if ((x1 != x0) || (z1 != z0))
        {
            _ = tool.Update(TerrainFixture.Drag(x1, z1));
        }

        _ = tool.Update(TerrainFixture.Release(x1, z1));
    }

    private static byte StrokeAndMeasure(float spacing)
    {
        using TerrainFixture fx = new TerrainFixture();
        EditorCommandStack commands = new EditorCommandStack();
        TerrainSplatTool tool = new TerrainSplatTool(fx.Scene, commands, null);
        tool.SetPaletteIndex(6);
        tool.SetStrength(0.3f);
        tool.SetSpacing(spacing);
        Assert.True(System.MathF.Abs(tool.Spacing - spacing) < 1e-6f);
        Stroke(tool, 0.0f, 0.0f, 8.0f, 0.0f);

        // The mid path texel, world x = +4.
        return fx.Weights.WeightOfLayer(18, 16, 6);
    }
}
