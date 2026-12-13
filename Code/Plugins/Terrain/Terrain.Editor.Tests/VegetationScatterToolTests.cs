using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Editor.ViewportTools;
using Diligent.Heightfield;
using Diligent.Render;
using Diligent.Resource;
using Xunit;
using static Diligent.Core.Math;

namespace Terrain.Tests;

/// The prop brush, headless: a scripted stroke places a deterministic set of props inside
/// its footprint, the layer's rules and the collision query reject, the eraser takes back
/// what is under the brush, one command per stroke, and what the brush refuses.
public class VegetationScatterToolTests
{
    [Fact]
    public void AScriptedStrokePlacesInsideItsFootprintAndOneCommandUndoesIt()
    {
        using ScatterFixture fx = new ScatterFixture();
        EditorCommandStack commands = new EditorCommandStack();
        VegetationScatterTool tool = new VegetationScatterTool(fx.Scene, commands);
        Assert.True(tool.IsAvailable);
        Assert.Equal("vegetation.scatter", tool.Id);
        tool.SetLayer(0);
        tool.SetRadius(6.0f);
        tool.SetDensity(0.5f);
        tool.SetSpacing(0.0f);

        ScatterFixture.Stroke(tool, -20.0f, 10.0f, 20.0f, 10.0f);
        List<Float4x4> placed = [.. fx.Rocks];
        Assert.True(placed.Count > 50);
        foreach (Float4x4 m in placed)
        {
            // Inside the swept footprint, which is the drag grown by the radius, and on the
            // surface.
            Assert.True(m[3, 0] >= -26.0f);
            Assert.True(m[3, 0] <= 26.0f);
            Assert.True(System.MathF.Abs(m[3, 2] - 10.0f) <= (6.0f + 0.001f));
            Assert.True(System.MathF.Abs(m[3, 1] - 2.0f) < 0.01f);
        }

        Assert.True(commands.CanUndo);
        Assert.NotEmpty(tool.StatusText);

        // They draw as per chunk sets on the next extraction.
        using ExtractedScene snapshot = new ExtractedScene();
        fx.Vegetation.ExtractRenderData(snapshot);
        Assert.False(snapshot.IsEmpty);

        // The same scripted stroke on a fresh scene places the same props.
        using ScatterFixture again = new ScatterFixture();
        EditorCommandStack commands2 = new EditorCommandStack();
        VegetationScatterTool tool2 = new VegetationScatterTool(again.Scene, commands2);
        tool2.SetLayer(0);
        tool2.SetRadius(6.0f);
        tool2.SetDensity(0.5f);
        tool2.SetSpacing(0.0f);
        ScatterFixture.Stroke(tool2, -20.0f, 10.0f, 20.0f, 10.0f);
        Assert.True(ScatterFixture.SameInstances(again.Rocks, placed));

        // One undo empties the layer and the redo puts every prop back.
        commands.Undo();
        Assert.Empty(fx.Rocks);
        commands.Redo();
        Assert.True(ScatterFixture.SameInstances(fx.Rocks, placed));

        // The eraser takes what is under the brush and nothing else. The layer stays
        // selected, erasing being per layer, and the status names both.
        tool.SetEraser(true);
        tool.SetLayer(0);
        Assert.True(tool.IsEraser);
        Assert.Contains("ERASE layer 1", tool.StatusText, StringComparison.Ordinal);
        ScatterFixture.Stroke(tool, -20.0f, 10.0f, -10.0f, 10.0f, 4);
        Assert.True(fx.Rocks.Count < placed.Count);
        foreach (Float4x4 m in fx.Rocks)
        {
            Assert.True(m[3, 0] > (-10.0f - 6.0f));
        }

        commands.Undo();
        Assert.True(ScatterFixture.SameInstances(fx.Rocks, placed));

        // A stroke that changes nothing pushes no command, so the next undo is the one before.
        ScatterFixture.Stroke(tool, 60.0f, -60.0f, 60.0f, -60.0f, 1);
        Assert.True(ScatterFixture.SameInstances(fx.Rocks, placed));
        commands.Undo();
        Assert.Empty(fx.Rocks);
    }

    [Fact]
    public void TheSlopeRuleTheCollisionQueryAndTheSpacingReject()
    {
        // A ramp climbing 64 metres over 128, which is 26.6 degrees, under a limit of ten:
        // nothing lands, and nothing changed means no command.
        using ScatterFixture steep = new ScatterFixture(true, 64.0f);
        steep.Vegetation.Get(steep.Terrain).PropLayers![0].MaxSlopeDegrees = 10.0f;
        EditorCommandStack commands = new EditorCommandStack();
        VegetationScatterTool tool = new VegetationScatterTool(steep.Scene, commands);
        tool.SetLayer(0);
        tool.SetRadius(6.0f);
        tool.SetDensity(1.0f);
        ScatterFixture.Stroke(tool, -10.0f, 0.0f, 10.0f, 0.0f);
        Assert.Empty(steep.Rocks);
        Assert.False(commands.CanUndo);

        // The collision query, which in the editor is the physics world's overlap: nothing to
        // the right of the origin.
        using ScatterFixture flat = new ScatterFixture();
        EditorCommandStack commands2 = new EditorCommandStack();
        VegetationScatterTool blocked = new VegetationScatterTool(flat.Scene, commands2);
        blocked.SetLayer(0);
        blocked.SetRadius(6.0f);
        blocked.SetDensity(1.0f);
        blocked.SetSpacing(0.0f);
        blocked.SetBlockedQuery((world, radius) => world.X > 0.0f);
        ScatterFixture.Stroke(blocked, -10.0f, 0.0f, 10.0f, 0.0f);
        Assert.NotEmpty(flat.Rocks);
        foreach (Float4x4 m in flat.Rocks)
        {
            Assert.True(m[3, 0] <= 0.0f);
        }

        // Spacing: a one metre cube has a radius near 0.87, so at a spacing of two no two
        // props sit within about 1.7 metres.
        using ScatterFixture spaced = new ScatterFixture();
        EditorCommandStack commands3 = new EditorCommandStack();
        VegetationScatterTool sparse = new VegetationScatterTool(spaced.Scene, commands3);
        sparse.SetLayer(0);
        sparse.SetRadius(8.0f);
        sparse.SetDensity(4.0f);
        sparse.SetSpacing(2.0f);
        ScatterFixture.Stroke(sparse, 0.0f, 0.0f, 0.0f, 0.0f, 1);
        List<Float4x4> props = spaced.Rocks;
        Assert.True(props.Count > 3);
        float reach = 2.0f * Length(spaced.Mesh.Bounds.Extents());
        for (int i = 0; i < props.Count; i++)
        {
            for (int j = i + 1; j < props.Count; j++)
            {
                float dx = props[i][3, 0] - props[j][3, 0];
                float dz = props[i][3, 2] - props[j][3, 2];
                Assert.True(((dx * dx) + (dz * dz)) >= ((reach * reach) - 0.001f));
            }
        }
    }

    [Fact]
    public void UnavailableWithoutAPropLayerAndNoEditsUnderSimulate()
    {
        using ScatterFixture bare = new ScatterFixture(false);
        EditorCommandStack commands = new EditorCommandStack();
        VegetationScatterTool none = new VegetationScatterTool(bare.Scene, commands);
        Assert.False(none.IsAvailable,
            "a procedural layer alone is nothing this brush places into");

        // The toolbar's refusal notice names what the scene lacks.
        Assert.NotEmpty(none.UnavailableReason);

        using ScatterFixture fx = new ScatterFixture();
        VegetationScatterTool tool = new VegetationScatterTool(fx.Scene, commands);

        // A slot past the end of the prop list writes nothing; the grass is in the other list
        // and this brush cannot reach it at all.
        tool.SetLayer(4);
        ScatterFixture.Stroke(tool, 0.0f, 0.0f, 5.0f, 0.0f, 2);
        Assert.False(commands.CanUndo);

        tool.SetLayer(0);
        ViewportToolInput locked = VegetationFixture.Press(0.0f, 0.0f);
        locked.EditingLocked = true;
        _ = tool.Update(locked);
        Assert.Empty(fx.Rocks);
        Assert.False(commands.CanUndo);

        // A deactivation mid stroke closes the gesture with its command rather than losing it.
        _ = tool.Update(VegetationFixture.Press(0.0f, 0.0f));
        tool.OnDeactivate();
        Assert.True(commands.CanUndo);
        Assert.NotEmpty(fx.Rocks);
    }

    [Fact]
    public void ThePropPanelRegistersAndBuilds()
    {
        VegetationEditor.RegisterToolPanels();
        IViewportToolPanelProvider? provider =
            ViewportToolPanelRegistry.Global.FindByToolId("vegetation.scatter");
        Assert.NotNull(provider);

        using ScatterFixture fx = new ScatterFixture();
        EditorCommandStack commands = new EditorCommandStack();
        VegetationScatterTool tool = new VegetationScatterTool(fx.Scene, commands);
        tool.SetLayer(0);
        ViewportToolHostContext context = new ViewportToolHostContext
        {
            Scene = fx.Scene,
            Commands = commands,
        };

        ToolPanelBody? panel = provider.CreatePanel(tool, context) as ToolPanelBody;
        Assert.NotNull(panel);

        // The layers by name, the chosen one checked; a wheel resize shows after a Sync.
        Assert.True(panel.ChoiceCount(0) >= 1);
        Assert.True(panel.ChoiceAt(0, 0)!.Checked);
        tool.SetRadius(9.0f);
        panel.Sync();
        Assert.Equal(9.0, panel.NumberAt(0)!.Value);

        // Erase.
        _ = panel.ChoiceAt(1, 1)!.HandleActivate();
        Assert.True(tool.IsEraser);
    }

    /// A layer whose mesh does not resolve is NAMED in the status: props would place and
    /// nothing would draw, which is otherwise indistinguishable from a brush that does not
    /// work.
    [Fact]
    public void ALayerWithoutAMeshIsNamedInTheStatus()
    {
        using ScatterFixture fx = new ScatterFixture();
        EditorCommandStack commands = new EditorCommandStack();
        VegetationScatterTool tool = new VegetationScatterTool(fx.Scene, commands);
        tool.SetLayer(0);

        // The reference resolves to nothing.
        fx.Vegetation.Get(fx.Terrain).PropLayers![0].Mesh =
            new Ref<Diligent.Geometry.StaticMesh>(Guid.Empty);

        // A hover resolves the layer's state.
        _ = tool.Update(VegetationFixture.RayAt(0.0f, 0.0f));
        Assert.Contains("no mesh", tool.StatusText, StringComparison.Ordinal);

        fx.Vegetation.Get(fx.Terrain).PropLayers![0].Mesh.SetDirect(fx.Mesh);
        _ = tool.Update(VegetationFixture.RayAt(0.0f, 0.0f));
        Assert.DoesNotContain("no mesh", tool.StatusText, StringComparison.Ordinal);
    }

    /// The eraser reaches the props left standing over a cut.
    ///
    /// A hole hides them rather than deleting them, so the eraser is what takes them away,
    /// and for that the brush has to pick the plane INSIDE the cut: the surface rule alone
    /// passes straight through and the brush would never activate over a hole at all.
    [Fact]
    public void TheEraserReachesThePropsLeftStandingOverACut()
    {
        using ScatterFixture fx = new ScatterFixture();
        EditorCommandStack commands = new EditorCommandStack();
        VegetationScatterTool tool = new VegetationScatterTool(fx.Scene, commands);
        tool.SetLayer(0);
        tool.SetRadius(6.0f);
        tool.SetDensity(0.5f);
        tool.SetSpacing(0.0f);

        ScatterFixture.Stroke(tool, -20.0f, 10.0f, 20.0f, 10.0f);
        List<Float4x4> placed = [.. fx.Rocks];
        Assert.True(placed.Count > 4);

        // How many sit inside the disc the eraser will sweep.
        int underCut = 0;
        foreach (Float4x4 m in placed)
        {
            float dx = m[3, 0];
            float dz = m[3, 2] - 10.0f;
            if (((dx * dx) + (dz * dz)) < (6.0f * 6.0f))
            {
                underCut++;
            }
        }

        Assert.True(underCut > 0);

        // 24 across the stroke's middle.
        HeightfieldHoles.Cut(fx.Heightfield, 0.0f, 10.0f, 12.0f);
        Assert.True(fx.Heightfield.HasHoles);
        Assert.Equal(placed.Count, fx.Rocks.Count);

        tool.SetEraser(true);

        // A press inside the hole.
        ScatterFixture.Stroke(tool, 0.0f, 10.0f, 0.0f, 10.0f, 1);
        Assert.Equal(placed.Count, fx.Rocks.Count + underCut);
        foreach (Float4x4 m in fx.Rocks)
        {
            float dx = m[3, 0];
            float dz = m[3, 2] - 10.0f;
            Assert.True(((dx * dx) + (dz * dz)) >= (6.0f * 6.0f),
                "nothing left under the eraser's disc");
        }

        commands.Undo();
        Assert.True(ScatterFixture.SameInstances(fx.Rocks, placed));
    }

    /// SHIFT and the wheel resizes the brush; the bare wheel belongs to the camera, so it can
    /// dolly while a brush is active.
    [Fact]
    public void TheWheelResizesTheBrushOnlyWithShift()
    {
        using ScatterFixture fx = new ScatterFixture();
        EditorCommandStack commands = new EditorCommandStack();
        VegetationScatterTool tool = new VegetationScatterTool(fx.Scene, commands);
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
