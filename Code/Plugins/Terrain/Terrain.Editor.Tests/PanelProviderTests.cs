using System;
using Diligent.Core;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Editor.ViewportTools;
using Diligent.GUI;
using Diligent.Scenes;
using Xunit;

namespace Terrain.Tests;

/// The brush panels: each provider registers, each builds its panel of the kit for its concrete
/// tool, which shows what the tool has and sets it, the keys' changes too (a Sync after them);
/// the Paint Layers panel's layers follow the scene's palette rather than a fixed cap, numbered
/// from 1.
public class PanelProviderTests
{
    [Fact]
    public void APanelOfTheKitForEachBrushItShowsTheToolAndSetsItTheKeysChangesToo()
    {
        TerrainEditor.RegisterToolPanels();

        // Idempotent, first wins per tool id.
        TerrainEditor.RegisterToolPanels();
        ViewportToolPanelRegistry registry = ViewportToolPanelRegistry.Global;
        IViewportToolPanelProvider? sculptProvider = registry.FindByToolId("terrain.sculpt");
        IViewportToolPanelProvider? splatProvider = registry.FindByToolId("terrain.splat");
        IViewportToolPanelProvider? holeProvider = registry.FindByToolId("terrain.hole");
        Assert.NotNull(sculptProvider);
        Assert.NotNull(splatProvider);
        Assert.NotNull(holeProvider);

        // The default tool has no panel.
        Assert.Null(registry.FindByToolId("select"));

        using Scene scene = new Scene();
        TerrainScene.AddTerrainSceneManagers(scene);
        Diligent.Heightfield.Heightfield grid = new Diligent.Heightfield.Heightfield(65,
            new Float2(64.0f, 64.0f), 0.0f, 10.0f);
        SplatWeights weights = new SplatWeights(16, 16);
        TerrainResource res = new TerrainResource();
        res.Heightfield.SetDirect(grid);
        res.Weights.SetDirect(weights);
        for (int i = 0; i < 6; i++)
        {
            res.Palette.Add(new TerrainLayer());
        }

        scene.GetSystem<TerrainComponentManager>()!.Add(scene.CreateEntity("terrain"))
            .Terrain.SetDirect(res);
        scene.Start();

        EditorCommandStack commands = new EditorCommandStack();
        TerrainSculptTool sculpt = new TerrainSculptTool(scene, commands, null);
        TerrainSplatTool splat = new TerrainSplatTool(scene, commands, null);
        TerrainHoleTool hole = new TerrainHoleTool(scene, commands, null);

        // A slot past the retired four layer cap.
        splat.SetPaletteIndex(5);
        ViewportToolHostContext context = new ViewportToolHostContext
        {
            Scene = scene,
            Commands = commands,
        };

        ToolPanelBody? sculptPanel = sculptProvider.CreatePanel(sculpt, context) as ToolPanelBody;
        ToolPanelBody? splatPanel = splatProvider.CreatePanel(splat, context) as ToolPanelBody;
        ToolPanelBody? holePanel = holeProvider.CreatePanel(hole, context) as ToolPanelBody;
        Assert.NotNull(sculptPanel);
        Assert.NotNull(splatPanel);
        Assert.NotNull(holePanel);

        // Sculpt: its four modes by word, the chosen one checked; a key's change shows after a
        // Sync.
        Assert.Equal(4, sculptPanel.ChoiceCount(0));
        Assert.Equal("Raise", sculptPanel.ChoiceAt(0, 0)!.Text);
        Assert.True(sculptPanel.ChoiceAt(0, 0)!.Checked);

        // As the 4 key does, and as Shift + wheel does.
        sculpt.SetMode(SculptMode.Flatten);
        sculpt.SetRadius(20.0f);
        sculptPanel.Sync();
        Assert.True(sculptPanel.ChoiceAt(0, 3)!.Checked);
        Assert.False(sculptPanel.ChoiceAt(0, 0)!.Checked);
        Assert.Equal(20.0, sculptPanel.NumberAt(0)!.Value);

        // Lower, as a click.
        _ = sculptPanel.ChoiceAt(0, 1)!.HandleActivate();
        Assert.Equal(SculptMode.Lower, sculpt.Mode);
        sculpt.SetStrength(12.0f);
        sculptPanel.Sync();

        // Strength's slider follows the tool.
        Assert.Equal(12.0, sculptPanel.SliderAt(1)!.Value);

        // Paint Layers: the six layers numbered from 1 (as their keys), each named in its
        // tooltip, the sixth checked; its mode a row of words (they were letters on the layer
        // row).
        Assert.Equal(6, splatPanel.ChoiceCount(0));
        Assert.Equal("1", splatPanel.ChoiceAt(0, 0)!.Text);
        Assert.True(splatPanel.ChoiceAt(0, 5)!.Checked);
        for (int i = 0; i < 6; i++)
        {
            Assert.NotEmpty(splatPanel.ChoiceAt(0, i)!.Tooltip);
        }

        // The base above them, shown and not chosen (erasing reveals it); its tooltip names it.
        Diligent.GUI.Image? baseShown = splatPanel.PictureAt(0);
        Assert.NotNull(baseShown);
        Assert.NotNull(baseShown.Parent);
        Assert.StartsWith("The base layer", ((UIWidget)baseShown.Parent).Tooltip,
            StringComparison.Ordinal);
        Assert.Null(splatPanel.PictureAt(1));
        Assert.Equal(3, splatPanel.ChoiceCount(1));

        // Painting.
        Assert.True(splatPanel.ChoiceAt(1, 0)!.Checked);
        _ = splatPanel.ChoiceAt(1, 1)!.HandleActivate();
        Assert.True(splat.IsEraser);
        _ = splatPanel.ChoiceAt(1, 2)!.HandleActivate();
        Assert.True(splat.IsSmooth);
        Assert.False(splat.IsEraser);

        // Back to painting, the layer kept.
        _ = splatPanel.ChoiceAt(1, 0)!.HandleActivate();
        Assert.False(splat.IsSmooth);
        Assert.Equal(5u, splat.PaletteIndex);

        // Layer 3.
        _ = splatPanel.ChoiceAt(0, 2)!.HandleActivate();
        Assert.Equal(2u, splat.PaletteIndex);
        _ = splatPanel.CheckAt(0)!.HandleActivate();
        Assert.True(splat.IsAirbrush);

        // Cut Holes: Cut or Fill.
        Assert.Equal(2, holePanel.ChoiceCount(0));
        _ = holePanel.ChoiceAt(0, 1)!.HandleActivate();
        Assert.Equal(HoleMode.Fill, hole.Mode);

        // A tool of the wrong type for a matched id builds nothing.
        Assert.Null(sculptProvider.CreatePanel(splat, context));
        sculpt.OnDeactivate();
        splat.OnDeactivate();
        hole.OnDeactivate();
    }

    [Fact]
    public void TheProviderAddsBothBrushesToAToolSetWithASceneAndCommands()
    {
        using TerrainFixture fx = new TerrainFixture();
        EditorCommandStack commands = new EditorCommandStack();
        ViewportToolHostContext context = new ViewportToolHostContext
        {
            Scene = fx.Scene,
            Commands = commands,
        };

        TerrainViewportToolProvider provider = new TerrainViewportToolProvider();
        ViewportToolManager manager = new ViewportToolManager();
        provider.CreateTools(manager, context);
        Assert.NotNull(manager.FindById("terrain.sculpt"));
        Assert.NotNull(manager.FindById("terrain.splat"));
        Assert.NotNull(manager.FindById("terrain.hole"));

        // No scene: nothing to brush.
        ViewportToolManager bare = new ViewportToolManager();
        provider.CreateTools(bare, new ViewportToolHostContext());
        Assert.Null(bare.FindById("terrain.sculpt"));
    }
}
