using Diligent.Editor.ViewportTools;
using Diligent.GUI;
using Xunit;

namespace Diligent.Editor.App.Tests;

/// The registry (keyed by tool id, idempotent, first wins) and ViewportToolPanelHost are pure
/// logic, so they exercise headlessly: fake tools drive a ViewportToolManager, fake providers
/// build throwaway panels, and mount and clear callbacks record what the host asked the page to
/// show. The panel appears and disappears with the tool (mount told the tool it is for), an
/// unknown or panel-less tool shows nothing, and switching between two panelled tools clears
/// before mounting. Under the editor's sheet, a row of pictures (a terrain's layers) holds its
/// pictures.
public class ToolPanelTests
{
    /// Under the editor's sheet a row of pictures is as tall as they are, and many wrap: eight
    /// 40-pixel layers do not fit one line of a 240-wide panel.
    [Fact]
    public void UnderTheEditorsSheetARowOfPicturesIsAsTallAsTheyAreAndManyWrap()
    {
        SceneRoot root = GuiFixtures.NewScene(800.0f, 600.0f);
        ToolPanelBody body = new ToolPanelBody();
        body.EditLayoutStyle(s => s.Width = LayoutLength.Px(240.0f));

        ToolPanelChoice baseChoice = new ToolPanelChoice
        {
            Icon = "Editor/Icons/texture.svg",

            // No picture yet: its icon stands in.
            Picture = () => null,
        };

        body.AddPicture("Base", baseChoice);

        ToolPanelChoice[] layers = new ToolPanelChoice[8];
        for (int i = 0; i < layers.Length; i++)
        {
            layers[i] = new ToolPanelChoice
            {
                Icon = "Editor/Icons/texture.svg",
                Picture = () => null,
            };
        }

        body.AddChoices("Layer", layers, () => 0, index => { });
        root.AddChild(body);

        EditorSheet sheet = new EditorSheet();
        sheet.Apply(root);

        // The rows in order: Base's heading and picture, then Layer's heading and pictures.
        Assert.Equal(4, body.ChildCount);
        Node row = body.GetChildAt(3)!;
        Rect layerRow = row.ScreenBounds;
        Assert.Equal(8, row.ChildCount);

        float firstTop = 0.0f;
        bool wrapped = false;
        for (int i = 0; i < row.ChildCount; i++)
        {
            Rect slot = row.GetChildAt(i)!.ScreenBounds;
            Assert.True(slot.Y >= layerRow.Y - 0.5f, "within its row, not over its edges");
            Assert.True(slot.Y + slot.Height <= layerRow.Y + layerRow.Height + 0.5f);
            Assert.True(slot.X + slot.Width <= layerRow.X + layerRow.Width + 0.5f,
                "and within the panel's width");
            Assert.True(slot.Height >= 40.0f,
                $"a picture big enough to tell apart ({slot.Height})");
            if (i == 0)
            {
                firstTop = slot.Y;
            }
            else if (slot.Y > firstTop + 1.0f)
            {
                wrapped = true;
            }
        }

        Assert.True(wrapped, "eight do not fit on one line of a 240 wide panel");

        Rect baseSlot = body.GetChildAt(1)!.GetChildAt(0)!.ScreenBounds;
        Assert.True(
            System.Math.Abs(baseSlot.Height - row.GetChildAt(0)!.ScreenBounds.Height) < 0.5f,
            "the base as big as a layer");
    }

    [Fact]
    public void RegistryIsIdempotentAndFirstWinsPerToolId()
    {
        ViewportToolPanelRegistry registry = new ViewportToolPanelRegistry();
        FakeProvider anim = new FakeProvider("anim");
        FakeProvider animAgain = new FakeProvider("anim");
        FakeProvider terrain = new FakeProvider("terrain");

        registry.Register(anim);

        // The same provider: ignored.
        registry.Register(anim);
        Assert.Equal(1, registry.Count);

        // A second provider for "anim": ignored, first wins.
        registry.Register(animAgain);
        Assert.Equal(1, registry.Count);
        Assert.Same(anim, registry.FindByToolId("anim"));

        registry.Register(terrain);
        Assert.Equal(2, registry.Count);
        Assert.Same(terrain, registry.FindByToolId("terrain"));
        Assert.Null(registry.FindByToolId("nope"));

        // Tolerated.
        registry.Register(null);
        Assert.Equal(2, registry.Count);

        // A plugin's panel goes as it unloads; another provider may then take the tool id.
        registry.Unregister(anim);
        Assert.Equal(1, registry.Count);
        Assert.Null(registry.FindByToolId("anim"));
        registry.Register(animAgain);
        Assert.Same(animAgain, registry.FindByToolId("anim"));
    }

    [Fact]
    public void PanelAppearsAndDisappearsWithItsTool()
    {
        ViewportToolManager tools = new ViewportToolManager();

        // First added is the default, no panel.
        AddTool(tools, "select");
        AddTool(tools, "anim");

        ViewportToolPanelRegistry registry = new ViewportToolPanelRegistry();
        FakeProvider animPanel = new FakeProvider("anim");
        registry.Register(animPanel);

        int mounts = 0;
        int clears = 0;
        Node? lastMounted = null;
        string mountedFor = string.Empty;
        ViewportToolPanelHost host = new ViewportToolPanelHost(tools, registry, default,
            (v, tool) =>
            {
                mounts++;
                lastMounted = v;
                mountedFor = tool.Id;
            },
            () =>
            {
                clears++;
                lastMounted = null;
            });

        // The default tool is active and has no panel, so the first Sync docks nothing.
        host.Sync();
        Assert.Equal("select", host.CurrentToolId);
        Assert.Null(host.CurrentPanel);
        Assert.Equal(0, mounts);

        // Switching to the panelled tool mounts the panel.
        Assert.True(tools.ActivateById("anim"));
        host.Sync();
        Assert.Equal(1, mounts);

        // Nothing to clear: the tool left had no panel.
        Assert.Equal(0, clears);
        Assert.NotNull(host.CurrentPanel);
        Assert.Same(host.CurrentPanel, lastMounted);

        // The tool it is for, for its chrome.
        Assert.Equal("anim", mountedFor);
        Assert.Equal(1, animPanel.CreateCount);

        // A Sync with no active-tool change is a no-op; the view is not rebuilt every frame.
        host.Sync();
        Assert.Equal(1, mounts);
        Assert.Equal(1, animPanel.CreateCount);

        // Back to the panel-less default: the panel is torn down.
        tools.ActivateDefault();
        host.Sync();
        Assert.Equal(1, clears);
        Assert.Null(host.CurrentPanel);
        Assert.Equal(1, mounts);
    }

    [Fact]
    public void UnknownOrPanelLessToolShowsNothing()
    {
        ViewportToolManager tools = new ViewportToolManager();
        AddTool(tools, "select");
        AddTool(tools, "anim");

        // No providers at all.
        ViewportToolPanelRegistry registry = new ViewportToolPanelRegistry();

        int mounts = 0;
        int clears = 0;
        ViewportToolPanelHost host = new ViewportToolPanelHost(tools, registry, default,
            (v, tool) => mounts++, () => clears++);

        Assert.True(tools.ActivateById("anim"));

        // No provider for "anim": no panel, no fault.
        host.Sync();
        Assert.Equal(0, mounts);
        Assert.Equal(0, clears);
        Assert.Null(host.CurrentPanel);
        Assert.Equal("anim", host.CurrentToolId);
    }

    [Fact]
    public void ProviderYieldingNoPanelMountsNothing()
    {
        ViewportToolManager tools = new ViewportToolManager();
        AddTool(tools, "select");
        AddTool(tools, "anim");

        ViewportToolPanelRegistry registry = new ViewportToolPanelRegistry();
        FakeProvider emptyPanel = new FakeProvider("anim", true);
        registry.Register(emptyPanel);

        int mounts = 0;
        int clears = 0;
        ViewportToolPanelHost host = new ViewportToolPanelHost(tools, registry, default,
            (v, tool) => mounts++, () => clears++);

        Assert.True(tools.ActivateById("anim"));
        host.Sync();

        // Asked, but nothing to mount.
        Assert.Equal(1, emptyPanel.CreateCount);
        Assert.Equal(0, mounts);
        Assert.Null(host.CurrentPanel);

        tools.ActivateDefault();
        host.Sync();
        Assert.Equal(0, clears);
    }

    [Fact]
    public void SwitchingBetweenTwoPanelledToolsClearsThenMounts()
    {
        ViewportToolManager tools = new ViewportToolManager();
        AddTool(tools, "select");
        AddTool(tools, "a");
        AddTool(tools, "b");

        ViewportToolPanelRegistry registry = new ViewportToolPanelRegistry();
        FakeProvider panelA = new FakeProvider("a");
        FakeProvider panelB = new FakeProvider("b");
        registry.Register(panelA);
        registry.Register(panelB);

        int mounts = 0;
        int clears = 0;
        ViewportToolPanelHost host = new ViewportToolPanelHost(tools, registry, default,
            (v, tool) => mounts++, () => clears++);

        Assert.True(tools.ActivateById("a"));
        host.Sync();
        Assert.Equal(1, mounts);
        Assert.Equal(0, clears);

        Assert.True(tools.ActivateById("b"));
        host.Sync();

        // A's panel torn down first, then b's mounted.
        Assert.Equal(1, clears);
        Assert.Equal(2, mounts);
        Assert.Equal("b", host.CurrentToolId);
        Assert.Equal(1, panelA.CreateCount);
        Assert.Equal(1, panelB.CreateCount);
    }

    private static void AddTool(ViewportToolManager tools, string id) =>
        _ = tools.Add(new FakeTool(id));
}
