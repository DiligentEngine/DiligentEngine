using System;
using System.Globalization;
using System.Text;
using Diligent.GUI;
using Diligent.Json;
using Diligent.Mcp;
using Xunit;
using Panel = Diligent.GUI.Panel;
using static Diligent.Editor.App.Tests.McpCalls;

namespace Diligent.Editor.App.Tests;

/// The layout tools over the editor's dock: layout_get's tree of splits (any number of children,
/// with their weights) and stacks, panel_dock putting one Game tab beside another (the networked
/// playtest's layout), a side's share, a tab back into a stack, a panel along the window's edge
/// or floating, a hidden panel docked again, and the refusals.
public class EditorLayoutToolsTests
{
    [Fact]
    public void TwoGameTabsGoSideBySideThenBackIntoOneStack()
    {
        using DockBed bed = new DockBed();
        McpServer server = new McpServer();
        Rig(bed, server);
        Assert.Equal(EditorLayoutTools.LayoutToolCount, server.ToolCount);

        // Both tabs in the documents' stack, with the Project panel, under its registered title.
        Answer got = Call(server, "layout_get", "{}");
        Assert.True(got.Ok, got.Error);

        JsonValue root = got.Payload!.Get("root")!;
        Assert.True(SameGroup(root, "game-page", "game-page-1"));
        Assert.True(SameGroup(root, "welcome", "game-page"));
        Assert.NotEqual(string.Empty, GroupOf(root, "console"));

        JsonValue documents = root.Get("children")!.At(0)!;
        Assert.Equal(EditorDock.PanelProject,
            documents.Get("tabs")!.At(0)!.Get("panel")!.AsString());
        Assert.Equal("Project", documents.Get("tabs")!.At(0)!.Get("title")!.AsString());

        // The client to the right of the host: across, the host's stack then the client alone,
        // half each.
        got = Call(server, "panel_dock",
            "{\"panel\":\"game-page-1\",\"position\":\"right\",\"relativeTo\":\"game-page\"}");
        Assert.True(got.Ok, got.Error);

        JsonValue tree = got.Payload!.Get("root")!;
        Assert.Equal("game-page-1", GroupOf(tree, "game-page-1"));
        Assert.True(SameGroup(tree, "welcome", "game-page"));
        Assert.True(PairOf(tree, "game-page", "game-page-1", out string axis, out double share));
        Assert.Equal("horizontal", axis);
        Assert.True(Near(share, 0.5));

        // The dock agrees: both are their stacks' active tabs, so both show.
        DockLayout layout = bed.Layout;
        DockNodeId host = layout.StackOf("game-page");
        DockNodeId client = layout.StackOf("game-page-1");
        Assert.NotEqual(host, client);

        DockNode clientStack = layout.FindNode(client)!;
        Assert.Equal("game-page-1", clientStack.Panels[(int)clientStack.Active]);

        // Back into the host's stack as a tab: the split goes.
        got = Call(server, "panel_dock",
            "{\"panel\":\"game-page-1\",\"position\":\"center\",\"relativeTo\":\"game-page\"}");
        Assert.True(got.Ok, got.Error);
        Assert.True(SameGroup(got.Payload!.Get("root")!, "game-page", "game-page-1"));
        Assert.Equal(bed.Layout.StackOf("game-page-1"), bed.Layout.StackOf("game-page"));
    }

    [Fact]
    public void ASidesShareIsTheMovedPanelsOnEitherSide()
    {
        using DockBed bed = new DockBed();
        McpServer server = new McpServer();
        Rig(bed, server);

        // Below the host, three tenths of the room it had.
        Answer got = Call(server, "panel_dock",
            "{\"panel\":\"game-page-1\",\"position\":\"bottom\",\"relativeTo\":\"game-page\",\"share\":0.3}");
        Assert.True(got.Ok, got.Error);
        Assert.True(PairOf(got.Payload!.Get("root")!, "game-page", "game-page-1",
            out string axis, out double share));
        Assert.Equal("vertical", axis);
        Assert.True(Near(share, 0.3));

        // Left of the host, a quarter: now the moved panel is first.
        got = Call(server, "panel_dock",
            "{\"panel\":\"game-page-1\",\"position\":\"left\",\"relativeTo\":\"game-page\",\"share\":0.25}");
        Assert.True(got.Ok, got.Error);
        Assert.True(PairOf(got.Payload!.Get("root")!, "game-page-1", "game-page", out axis,
            out share));
        Assert.Equal("horizontal", axis);
        Assert.True(Near(share, 0.75));
    }

    [Fact]
    public void ASplitHoldsAnyNumberOfChildrenWithTheirWeights()
    {
        using DockBed bed = new DockBed();
        McpServer server = new McpServer();
        Rig(bed, server);

        // The default: the documents over the pane, 70 to 30, the pane Assets then Console.
        Answer got = Call(server, "layout_get", "{}");
        Assert.True(got.Ok, got.Error);

        JsonValue root = got.Payload!.Get("root")!;
        Assert.Equal("vertical", root.Get("split")!.AsString());
        Assert.Equal(2, root.Get("children")!.Count);
        Assert.True(Near(root.Get("weights")!.At(0)!.AsNumber(), 0.7));
        Assert.True(Near(root.Get("weights")!.At(1)!.AsNumber(), 0.3));

        JsonValue pane = root.Get("children")!.At(1)!;
        Assert.Equal("horizontal", pane.Get("split")!.AsString());
        Assert.True(Near(pane.Get("weights")!.At(0)!.AsNumber(), 0.65));

        // Along the window's bottom edge (no relativeTo), half by default: a third child of the
        // root's split, the others keeping their proportion.
        got = Call(server, "panel_dock", "{\"panel\":\"game-page-1\",\"position\":\"bottom\"}");
        Assert.True(got.Ok, got.Error);

        root = got.Payload!.Get("root")!;
        Assert.Equal("vertical", root.Get("split")!.AsString());

        JsonValue children = root.Get("children")!;
        JsonValue weights = root.Get("weights")!;
        Assert.Equal(3, children.Count);
        Assert.Equal(3, weights.Count);
        Assert.Equal("game-page-1", GroupOf(children.At(2)!, "game-page-1"));
        Assert.True(Near(weights.At(0)!.AsNumber(), 0.35));
        Assert.True(Near(weights.At(1)!.AsNumber(), 0.15));
        Assert.True(Near(weights.At(2)!.AsNumber(), 0.5));

        // Along the left edge, a fifth: across the whole window, the old tree beside it.
        got = Call(server, "panel_dock",
            "{\"panel\":\"game-page\",\"position\":\"left\",\"share\":0.2}");
        Assert.True(got.Ok, got.Error);

        root = got.Payload!.Get("root")!;
        Assert.Equal("horizontal", root.Get("split")!.AsString());
        Assert.Equal(2, root.Get("children")!.Count);
        Assert.Equal("game-page", GroupOf(root.Get("children")!.At(0)!, "game-page"));
        Assert.True(Near(root.Get("weights")!.At(0)!.AsNumber(), 0.2));
    }

    [Fact]
    public void AStacksActiveIsItsChosenTab()
    {
        using DockBed bed = new DockBed();
        McpServer server = new McpServer();
        Rig(bed, server);

        // The middle of the documents' three tabs chosen: neither the first nor the last.
        Assert.True(bed.Dock.Controller.Edit(l => l.Activate("game-page")).Ok);

        Answer got = Call(server, "layout_get", "{}");
        Assert.True(got.Ok, got.Error);

        JsonValue documents = got.Payload!.Get("root")!.Get("children")!.At(0)!;
        Assert.Equal("welcome,game-page,game-page-1", GroupOf(documents, "game-page"));
        Assert.Equal("game-page", documents.Get("active")!.AsString());
    }

    [Fact]
    public void AHiddenPanelIsListedAndDocksAgainOneFloats()
    {
        using DockBed bed = new DockBed();
        McpServer server = new McpServer();
        Rig(bed, server);

        // A shared panel keeps its place, hidden.
        Assert.True(bed.Dock.Controller.Close(EditorDock.PanelConsole).Ok);

        Answer got = Call(server, "layout_get", "{}");
        Assert.True(got.Ok, got.Error);
        Assert.True(Lists(got.Payload!.Get("hidden")!, "console"));
        Assert.Equal(string.Empty, GroupOf(got.Payload.Get("root")!, "console"));

        // Into Assets' stack as a tab.
        got = Call(server, "panel_dock",
            "{\"panel\":\"console\",\"position\":\"center\",\"relativeTo\":\"assets\"}");
        Assert.True(got.Ok, got.Error);
        Assert.False(Lists(got.Payload!.Get("hidden")!, "console"));
        Assert.True(SameGroup(got.Payload.Get("root")!, "console", "assets"));

        // Closed again, then along the window's top edge.
        Assert.True(bed.Dock.Controller.Close(EditorDock.PanelConsole).Ok);
        got = Call(server, "panel_dock", "{\"panel\":\"console\",\"position\":\"top\"}");
        Assert.True(got.Ok, got.Error);
        Assert.False(Lists(got.Payload!.Get("hidden")!, "console"));

        JsonValue root = got.Payload.Get("root")!;
        Assert.Equal("vertical", root.Get("split")!.AsString());
        Assert.Equal("console", GroupOf(root.Get("children")!.At(0)!, "console"));

        // A Game tab into a window of its own: listed as floating, out of the main tree.
        got = Call(server, "panel_dock", "{\"panel\":\"game-page-1\",\"position\":\"float\"}");
        Assert.True(got.Ok, got.Error);
        Assert.True(Lists(got.Payload!.Get("floating")!, "game-page-1"));
        Assert.False(Lists(got.Payload.Get("hidden")!, "game-page-1"));
        Assert.Equal(string.Empty, GroupOf(got.Payload.Get("root")!, "game-page-1"));

        // Back as a tab with no relativeTo: the documents' stack.
        got = Call(server, "panel_dock", "{\"panel\":\"game-page-1\",\"position\":\"center\"}");
        Assert.True(got.Ok, got.Error);
        Assert.Equal(0, got.Payload!.Get("floating")!.Count);
        Assert.True(SameGroup(got.Payload.Get("root")!, "game-page-1", "welcome"));
    }

    [Fact]
    public void ARegisteredPanelNeverPlacedIsHiddenAndDocksBeside()
    {
        using DockBed bed = new DockBed();
        McpServer server = new McpServer();
        Rig(bed, server);

        // The dock's Profiler: registered, closed in the default layout until shown.
        Answer got = Call(server, "layout_get", "{}");
        Assert.True(got.Ok, got.Error);

        JsonValue hidden = got.Payload!.Get("hidden")!;
        Assert.Equal(1, hidden.Count);
        Assert.Equal("profiler", hidden.At(0)!.Get("panel")!.AsString());
        Assert.Equal("Profiler", hidden.At(0)!.Get("title")!.AsString());

        // Beside the Console, a third of its room.
        got = Call(server, "panel_dock",
            "{\"panel\":\"profiler\",\"position\":\"right\",\"relativeTo\":\"console\",\"share\":0.3}");
        Assert.True(got.Ok, got.Error);
        Assert.Equal(0, got.Payload!.Get("hidden")!.Count);
        Assert.True(PairOf(got.Payload.Get("root")!, "console", "profiler", out string axis,
            out double share));
        Assert.Equal("horizontal", axis);
        Assert.True(Near(share, 0.3));
    }

    [Fact]
    public void RefusalsNameWhatIsWrong()
    {
        using DockBed bed = new DockBed();
        McpServer server = new McpServer();
        Rig(bed, server);

        Answer got = Call(server, "panel_dock",
            "{\"panel\":\"game-page-9\",\"position\":\"right\"}");
        Assert.False(got.Ok);
        Assert.Contains("layout_get", got.Error, StringComparison.Ordinal);

        // The schema's list of positions refuses it before the tool sees it.
        got = Call(server, "panel_dock",
            "{\"panel\":\"game-page-1\",\"position\":\"middle\"}");
        Assert.False(got.Ok);
        Assert.Contains("'position' is not one of the allowed values", got.Error,
            StringComparison.Ordinal);

        got = Call(server, "panel_dock",
            "{\"panel\":\"game-page-1\",\"position\":\"right\",\"relativeTo\":\"game-page-9\"}");
        Assert.False(got.Ok);
        Assert.Contains("no panel 'game-page-9'", got.Error, StringComparison.Ordinal);

        got = Call(server, "panel_dock",
            "{\"panel\":\"game-page\",\"position\":\"right\",\"relativeTo\":\"game-page\"}");
        Assert.False(got.Ok);
        Assert.Contains("itself", got.Error, StringComparison.Ordinal);

        got = Call(server, "panel_dock",
            "{\"panel\":\"game-page-1\",\"position\":\"center\",\"relativeTo\":\"game-page\",\"share\":0.3}");
        Assert.False(got.Ok);
        Assert.Contains("share", got.Error, StringComparison.Ordinal);

        got = Call(server, "panel_dock",
            "{\"panel\":\"game-page-1\",\"position\":\"right\",\"relativeTo\":\"game-page\",\"share\":0.99}");
        Assert.False(got.Ok);
        Assert.Contains("share", got.Error, StringComparison.Ordinal);

        Assert.True(bed.Dock.Controller.Close(EditorDock.PanelConsole).Ok);
        got = Call(server, "panel_dock",
            "{\"panel\":\"game-page-1\",\"position\":\"right\",\"relativeTo\":\"console\"}");
        Assert.False(got.Ok);
        Assert.Contains("not docked", got.Error, StringComparison.Ordinal);

        // What the layout refuses comes back with its reason: the documents' stack locked.
        DockNode documents = bed.Layout.FindNode(bed.Layout.StackOf("game-page"))!;
        documents.Flags |= Docking.DockStackLocked;
        got = Call(server, "panel_dock",
            "{\"panel\":\"game-page-1\",\"position\":\"right\",\"relativeTo\":\"game-page\"}");
        Assert.False(got.Ok);
        Assert.Contains("'game-page-1' cannot go there: its stack is locked", got.Error,
            StringComparison.Ordinal);
        documents.Flags &= ~Docking.DockStackLocked;

        // Nothing moved.
        got = Call(server, "layout_get", "{}");
        Assert.True(got.Ok, got.Error);
        Assert.True(SameGroup(got.Payload!.Get("root")!, "game-page", "game-page-1"));
    }

    /// The editor's dock (the bed's: Project in the documents' stack, Assets and Console under
    /// it) with two Game tabs among the documents, as Play and Play New Instance leave them, and
    /// the tools over its controller.
    private static void Rig(DockBed bed, McpServer server)
    {
        foreach (string id in new[] { "game-page", "game-page-1" })
        {
            DockPanelDescription description = new DockPanelDescription
            {
                Id = id,
                Title = "Game",
                Default = new DockDefault(id, true, DockSide.Start, 0.0f),
                Factory = () => new Panel(),
            };

            Assert.True(bed.Dock.Controller.Register(description));
            Assert.True(bed.Dock.Controller.Show(id).Ok);
        }

        EditorLayoutTools.Register(server, bed.Dock.Controller);
    }

    private static bool HoldsTab(JsonValue stack, string panel)
    {
        JsonValue tabs = stack.Get("tabs")!;
        for (int i = 0; i < tabs.Count; i++)
        {
            if (tabs.At(i)!.Get("panel")!.AsString() == panel)
            {
                return true;
            }
        }

        return false;
    }

    /// The stack of a layout_get tree that holds `panel`, named by its tabs' ids ("a,b"); empty
    /// when no stack holds it. Two panels share a stack when their names match.
    private static string GroupOf(JsonValue node, string panel)
    {
        StringBuilder name = new StringBuilder();
        Walk(node, panel, name);
        return name.ToString();

        static void Walk(JsonValue node, string panel, StringBuilder outName)
        {
            if (node.Has("tabs"))
            {
                if (!HoldsTab(node, panel))
                {
                    return;
                }

                JsonValue tabs = node.Get("tabs")!;
                for (int i = 0; i < tabs.Count; i++)
                {
                    if (i != 0)
                    {
                        _ = outName.Append(',');
                    }

                    _ = outName.Append(tabs.At(i)!.Get("panel")!.AsString());
                }

                return;
            }

            if (node.Has("split"))
            {
                JsonValue children = node.Get("children")!;
                for (int i = 0; i < children.Count; i++)
                {
                    Walk(children.At(i)!, panel, outName);
                    if (outName.Length != 0)
                    {
                        return;
                    }
                }
            }
        }
    }

    private static bool SameGroup(JsonValue root, string a, string b)
    {
        string first = GroupOf(root, a);
        return (first.Length != 0) && (first == GroupOf(root, b));
    }

    /// Two neighbours in a split: the stack holding `first` right before the stack holding
    /// `second`; their split's axis and `second`'s share of the two. False when there are none.
    private static bool PairOf(JsonValue node, string first, string second, out string outAxis,
        out double outSecondShare)
    {
        outAxis = string.Empty;
        outSecondShare = 0.0;
        if (!node.Has("split"))
        {
            return false;
        }

        JsonValue children = node.Get("children")!;
        JsonValue weights = node.Get("weights")!;
        for (int i = 0; (i + 1) < children.Count; i++)
        {
            JsonValue a = children.At(i)!;
            JsonValue b = children.At(i + 1)!;
            if (a.Has("tabs") && b.Has("tabs") && HoldsTab(a, first) && HoldsTab(b, second))
            {
                double wa = weights.At(i)!.AsNumber();
                double wb = weights.At(i + 1)!.AsNumber();
                outAxis = node.Get("split")!.AsString();
                outSecondShare = wb / (wa + wb);
                return true;
            }
        }

        for (int i = 0; i < children.Count; i++)
        {
            if (PairOf(children.At(i)!, first, second, out outAxis, out outSecondShare))
            {
                return true;
            }
        }

        return false;
    }

    private static bool Lists(JsonValue panels, string id)
    {
        for (int i = 0; i < panels.Count; i++)
        {
            if (panels.At(i)!.Get("panel")!.AsString() == id)
            {
                return true;
            }
        }

        return false;
    }

    private static bool Near(double value, double expected) =>
        System.Math.Abs(value - expected) < 1e-4;
}
