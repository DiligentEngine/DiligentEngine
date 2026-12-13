using System;
using Diligent.Editor.Core;
using Diligent.Editor.ViewportTools;
using Diligent.Scenes;
using Xunit;

namespace Terrain.Tests;

/// The vegetation brush over a headless scene: a stroke paints the chosen plane along the
/// drag, a stroke is one undo step that regrows both ways, the eraser and smooth modes, the
/// simulate lock, and the persist that converts an imported mask to embedded.
public class VegetationPaintToolTests
{
    [Fact]
    public void AStrokePaintsTheSelectedPlaneAlongTheDrag()
    {
        using VegetationFixture fx = new VegetationFixture();
        EditorCommandStack commands = new EditorCommandStack();
        FakeAssetEditSink sink = new FakeAssetEditSink();
        VegetationPaintTool tool = new VegetationPaintTool(fx.Scene, commands, sink);

        Assert.Equal("vegetation.paint", tool.Id);
        Assert.True(tool.IsAvailable);

        // Nothing grows before painting.
        Assert.Equal(0, fx.Mask.DensityAt(0, 16, 16));
        ulong v0 = fx.Mask.Version;

        // The brush owns the click.
        Assert.True(tool.Update(VegetationFixture.Press()));
        Assert.Equal(255, fx.Mask.DensityAt(0, 16, 16));

        // The paint bumped the version, so the scatter regrows.
        Assert.True(fx.Mask.Version > v0);

        // Eight world units right lands around texel twenty.
        Assert.True(tool.Update(VegetationFixture.Drag(8.0f, 0.0f)));
        Assert.True(fx.Mask.DensityAt(0, 18, 16) > 200);
        Assert.True(fx.Mask.DensityAt(0, 19, 16) > 200);

        // The OTHER plane is untouched: a brush paints one layer's mask.
        Assert.Equal(0, fx.Mask.DensityAt(1, 16, 16));

        _ = tool.Update(VegetationFixture.Release(8.0f, 0.0f));
        Assert.True(commands.CanUndo);
        Assert.Equal(1, sink.Count);
        Assert.Equal(VegetationFixture.MaskId, sink.LastId);
        Assert.Same(commands, sink.LastOwner);
        Assert.True(sink.HasPersist);
    }

    [Fact]
    public void AStrokeIsOneUndoStepAndTheScatterRegrowsBothWays()
    {
        using VegetationFixture fx = new VegetationFixture();
        EditorCommandStack commands = new EditorCommandStack();
        VegetationPaintTool tool = new VegetationPaintTool(fx.Scene, commands, null);
        TerrainVegetationComponentManager manager =
            fx.Scene.GetSystem<TerrainVegetationComponentManager>()!;

        _ = tool.Update(VegetationFixture.Press());
        _ = tool.Update(VegetationFixture.Drag(8.0f, 0.0f));
        _ = tool.Update(VegetationFixture.Release(8.0f, 0.0f));
        byte painted = fx.Mask.DensityAt(0, 16, 16);
        Assert.True(painted > 0);
        Assert.Equal(1, commands.Count);

        // Undo restores the plane AND tells the manager to regrow what changed.
        commands.Undo();
        Assert.Equal(0, fx.Mask.DensityAt(0, 16, 16));
        Assert.True(manager.PendingRegionCount > 0, "undo re-notified the region");

        commands.Redo();
        Assert.Equal(painted, fx.Mask.DensityAt(0, 16, 16));
    }

    [Fact]
    public void TheEraserAndSmoothModesWorkOnThePlane()
    {
        using VegetationFixture fx = new VegetationFixture();
        EditorCommandStack commands = new EditorCommandStack();
        VegetationPaintTool tool = new VegetationPaintTool(fx.Scene, commands, null);

        // Paint, then erase the same spot back to nothing.
        _ = tool.Update(VegetationFixture.Press());
        _ = tool.Update(VegetationFixture.Release());
        Assert.Equal(255, fx.Mask.DensityAt(0, 16, 16));

        tool.SetEraser(true);
        Assert.True(tool.IsEraser);
        _ = tool.Update(VegetationFixture.Press());
        _ = tool.Update(VegetationFixture.Release());
        Assert.Equal(0, fx.Mask.DensityAt(0, 16, 16));

        // Smooth feathers a hard edge rather than erasing it.
        for (int y = 0; y < 32; y++)
        {
            for (int x = 0; x < 16; x++)
            {
                fx.Mask.SetDensity(0, x, y, 255);
            }
        }

        tool.SetSmooth(true);
        Assert.True(tool.IsSmooth);
        Assert.False(tool.IsEraser);
        _ = tool.Update(VegetationFixture.Press());
        _ = tool.Update(VegetationFixture.Release());
        Assert.True(fx.Mask.DensityAt(0, 16, 16) > 0, "the empty side gained");

        // The plane and the mode are SEPARATE choices: picking a plane while erasing keeps
        // erasing, that plane, and the status names both.
        tool.SetSmooth(false);
        tool.SetEraser(true);
        tool.SetPlane(0);
        Assert.True(tool.IsEraser);
        Assert.Equal(0u, tool.Plane);

        // From 1, as its key and the panel.
        Assert.Contains("ERASE plane 1", tool.StatusText, StringComparison.Ordinal);
        tool.SetEraser(false);
        Assert.False(tool.IsEraser);
        tool.SetSmooth(true);
        Assert.True(tool.IsSmooth);
        Assert.False(tool.IsEraser);

        // Erase and smooth exclude each other.
        tool.SetEraser(true);
        Assert.False(tool.IsSmooth);
    }

    [Fact]
    public void SimulateRefusesEditsAndNoMaskMakesTheToolUnavailable()
    {
        using VegetationFixture fx = new VegetationFixture();
        EditorCommandStack commands = new EditorCommandStack();
        VegetationPaintTool tool = new VegetationPaintTool(fx.Scene, commands, null);

        ViewportToolInput locked = VegetationFixture.Press();
        locked.EditingLocked = true;
        _ = tool.Update(locked);
        Assert.Equal(0, fx.Mask.DensityAt(0, 16, 16));
        Assert.False(commands.CanUndo);

        // A component with no mask has nothing to paint.
        using VegetationFixture bare = new VegetationFixture(false);
        VegetationPaintTool bareTool = new VegetationPaintTool(bare.Scene, commands, null);
        Assert.False(bareTool.IsAvailable);

        // The toolbar's refusal notice names what the scene lacks.
        Assert.NotEmpty(bareTool.UnavailableReason);
        _ = bareTool.Update(VegetationFixture.Press());
        Assert.False(commands.CanUndo);
    }

    [Fact]
    public void TheBrushSizesAndSpacesItsStamps()
    {
        using VegetationFixture fx = new VegetationFixture();
        EditorCommandStack commands = new EditorCommandStack();
        VegetationPaintTool tool = new VegetationPaintTool(fx.Scene, commands, null);

        // Shift and the wheel size the brush, clamped at both ends.
        float before = tool.Radius;
        ViewportToolInput wheel = VegetationFixture.RayAt(0.0f, 0.0f);
        wheel.WheelDelta = 1.0f;
        wheel.Shift = true;
        _ = tool.Update(wheel);
        Assert.True(tool.Radius > before);
        tool.SetRadius(1000.0f);
        Assert.Equal(VegetationPaintTool.MaxRadius, tool.Radius);
        tool.SetRadius(0.0f);
        Assert.Equal(VegetationPaintTool.MinRadius, tool.Radius);

        tool.SetStrength(5.0f);
        Assert.Equal(1.0f, tool.Strength);
        tool.SetSpacing(0.0f);
        Assert.True(tool.Spacing >= 0.05f);

        // Holding still adds nothing: stamps are distance spaced.
        tool.SetRadius(6.0f);
        tool.SetStrength(0.25f);
        _ = tool.Update(VegetationFixture.Press());
        byte once = fx.Mask.DensityAt(0, 16, 16);
        for (int i = 0; i < 5; i++)
        {
            _ = tool.Update(VegetationFixture.Drag());
        }

        Assert.Equal(once, fx.Mask.DensityAt(0, 16, 16));

        // Airbrush stamps on a time cadence instead.
        tool.SetAirbrush(true);
        Assert.True(tool.IsAirbrush);
        for (int i = 0; i < 5; i++)
        {
            _ = tool.Update(VegetationFixture.Drag(0.0f, 0.0f, 0.1f));
        }

        Assert.True(fx.Mask.DensityAt(0, 16, 16) > once, "airbrush builds while held");
        _ = tool.Update(VegetationFixture.Release());
    }

    /// SHIFT and the wheel resizes the brush; the bare wheel belongs to the camera, so it can
    /// dolly while a brush is active.
    [Fact]
    public void TheWheelResizesTheBrushOnlyWithShift()
    {
        using VegetationFixture fx = new VegetationFixture();
        EditorCommandStack commands = new EditorCommandStack();
        VegetationPaintTool tool = new VegetationPaintTool(fx.Scene, commands, null);
        float before = tool.Radius;

        ViewportToolInput wheel = VegetationFixture.RayAt(0.0f, 0.0f);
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
