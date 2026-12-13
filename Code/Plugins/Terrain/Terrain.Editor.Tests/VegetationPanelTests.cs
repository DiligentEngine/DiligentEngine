using System;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Editor.ViewportTools;
using Xunit;

namespace Terrain.Tests;

/// The brush's panel, of the kit: it registers, it builds, and its rows drive the tool. The
/// planes from 1, the chosen one checked; the mode a row of its own, so the erase target stays
/// lit; a wheel resize shows after a Sync.
public class VegetationPanelTests
{
    [Fact]
    public void TheProviderRegistersAndBuildsAPanelOfTheKitForTheBrush()
    {
        VegetationEditor.RegisterToolPanels();

        // Idempotent, first wins per tool id.
        VegetationEditor.RegisterToolPanels();
        IViewportToolPanelProvider? provider =
            ViewportToolPanelRegistry.Global.FindByToolId("vegetation.paint");
        Assert.NotNull(provider);

        using VegetationFixture fx = new VegetationFixture();
        EditorCommandStack commands = new EditorCommandStack();
        VegetationPaintTool tool = new VegetationPaintTool(fx.Scene, commands, null);
        tool.SetPlane(1);
        ViewportToolHostContext context = new ViewportToolHostContext
        {
            Scene = fx.Scene,
            Commands = commands,
        };

        ToolPanelBody? panel = provider.CreatePanel(tool, context) as ToolPanelBody;
        Assert.NotNull(panel);

        // The planes from 1, the chosen one checked; a wheel resize shows after a Sync.
        Assert.True(panel.ChoiceCount(0) >= 2);
        Assert.Equal("1", panel.ChoiceAt(0, 0)!.Text);
        Assert.True(panel.ChoiceAt(0, 1)!.Checked);
        Assert.NotEmpty(panel.ChoiceAt(0, 1)!.Tooltip);
        tool.SetRadius(12.0f);
        panel.Sync();
        Assert.Equal(12.0, panel.NumberAt(0)!.Value);

        // The mode: Erase, then Smooth, each one at a time.
        Assert.Equal(3, panel.ChoiceCount(1));
        _ = panel.ChoiceAt(1, 1)!.HandleActivate();
        Assert.True(tool.IsEraser);
        _ = panel.ChoiceAt(1, 2)!.HandleActivate();
        Assert.True(tool.IsSmooth);
        Assert.False(tool.IsEraser);

        // The plane kept through the modes.
        Assert.Equal(1u, tool.Plane);
        _ = panel.ChoiceAt(0, 0)!.HandleActivate();
        Assert.Equal(0u, tool.Plane);
        _ = panel.CheckAt(0)!.HandleActivate();
        Assert.True(tool.IsAirbrush);
        tool.OnDeactivate();
    }
}
