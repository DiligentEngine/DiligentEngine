using System;
using System.Globalization;
using Diligent.Core;
using Diligent.GUI;
using Diligent.Json;
using Diligent.Mcp;

namespace Diligent.Editor.App;

/// The MCP tools over the editor's dock layout (GUI.Docking's), what only the editor host can serve:
/// layout_get (the tree of splits, each with any number of children and their weights, and stacks of
/// tabs, every panel by its id and title, the floating and hidden ones) and panel_dock (a panel moved
/// beside another, into its tabs, along the window's edge, or floating), so an agent can put two Game
/// tabs side by side for a networked playtest as a drag would. A panel is named by its id: a page's
/// asset guid, a Game tab's PIE id (`game-page`, `game-page-1`, ...), or a shared panel's (`welcome`
/// for Project, `assets`, `console`, `profiler`).
public static class EditorLayoutTools
{
    /// How many tools Register registers; a tripwire like EditorPageTools.PageToolCount.
    public const int LayoutToolCount = 2;

    private static readonly string[] Positions =
        ["left", "right", "top", "bottom", "center", "float"];

    /// A float's bounds when the tool makes one: where a drag out of the window would put it.
    private static readonly Rectangle FloatBounds =
        new Rectangle(120.0f, 120.0f, 640.0f, 420.0f);

    /// What a position names: beside a stack (or along the window's edge) on a side, into a stack as
    /// a tab, or a window of its own.
    private enum Placement : byte
    {
        Side,
        Center,
        Float,
    }

    /// `dock` is the editor's dock controller, BORROWED: it outlives the server. Its edits go through
    /// it, so every view of the layout shows them.
    public static void Register(McpServer server, DockController dock)
    {
        ArgumentNullException.ThrowIfNull(server);
        ArgumentNullException.ThrowIfNull(dock);
        server.RegisterTool("layout_get",
            "The editor's dock layout: `root`, a tree whose nodes are splits ({split: horizontal (children left to right) or vertical (top to bottom), children: [nodes], weights: [each child's share, summing to one]}) or stacks of tabs ({tabs: [{panel, title}], active}), and the `floating` and `hidden` (closed) panels. A panel is named by its id: a page's asset guid, a Game tab's PIE id (game-page, game-page-1, ...), or a shared panel's (welcome is Project; assets, console, profiler). panel_dock moves them.",
            new SchemaBuilder().Build(), ToolAnnotations.ReadOnly,
            (JsonValue arguments, JsonValue outResult, out string outError) =>
            {
                outError = string.Empty;
                WriteLayout(dock, outResult);
                return ToolOutcome.Answered;
            });

        SchemaBuilder dockSchema = new SchemaBuilder();
        _ = dockSchema.Str("panel", "the panel to move, by its id", true);
        _ = dockSchema.Enum("position", Positions, "where it goes", true);
        _ = dockSchema.Str("relativeTo",
            "the panel whose stack it goes beside or into (default: the window)");
        _ = dockSchema.Number("share",
            "the moved panel's fraction of the room (side positions; default 0.5)");
        server.RegisterTool("panel_dock",
            "Move a panel, as dragging its tab does: to the `left`, `right`, `top` or `bottom` of another panel's stack (`relativeTo`; default: along the whole window's edge), into that stack as a tab (`center`; default: the documents' stack), or into a window of its own (`float`). A hidden panel docks again the same way. `share` (0.05 to 0.95, default 0.5) is the moved panel's fraction of the room a side position splits. Two Game tabs side by side for a networked playtest: {panel: game-page-1, position: right, relativeTo: game-page}. Returns the layout as layout_get gives it. Ids come from layout_get.",
            dockSchema.Build(), ToolAnnotations.Adjusts,
            (JsonValue arguments, JsonValue outResult, out string outError) =>
                ToolOutcomes.From(Dock(dock, arguments, outResult, out outError)));
    }

    private static bool Dock(DockController dock, JsonValue arguments, JsonValue outResult,
        out string outError)
    {
        outError = string.Empty;
        string id = arguments.Get("panel")?.AsString() ?? string.Empty;
        if (!Known(dock, id))
        {
            outError = string.Create(CultureInfo.InvariantCulture,
                $"no panel '{id}' (layout_get lists them)");
            return false;
        }

        if (!ParsePosition(arguments.Get("position")?.AsString() ?? string.Empty,
            out Placement placement, out DockSide side, out outError))
        {
            return false;
        }

        JsonValue? shareArg = arguments.Get("share");
        bool hasShare = (shareArg != null) && shareArg.IsNumber;
        float share = hasShare ? (float)shareArg!.AsNumber() : 0.5f;
        if (hasShare && ((placement != Placement.Side) || (share < 0.05f) || (share > 0.95f)))
        {
            outError = "share is a side position's fraction, 0.05 to 0.95";
            return false;
        }

        DockLayout layout = dock.Layout;
        string relativeId = arguments.Get("relativeTo")?.AsString() ?? string.Empty;
        DockNodeId target = Docking.NoDock;
        if (relativeId.Length > 0)
        {
            if (!Known(dock, relativeId))
            {
                outError = string.Create(CultureInfo.InvariantCulture,
                    $"no panel '{relativeId}' (layout_get lists them)");
                return false;
            }

            if (relativeId == id)
            {
                outError = "a panel cannot go beside or into itself";
                return false;
            }

            target = layout.StackOf(relativeId);
            if (target == Docking.NoDock)
            {
                outError = string.Create(CultureInfo.InvariantCulture,
                    $"panel '{relativeId}' is not docked (it is hidden); dock it first");
                return false;
            }
        }

        // A docked panel (floating included) moves; a hidden or never-placed one is inserted.
        bool docked = layout.StackOf(id) != Docking.NoDock;
        DockOutcome done = dock.Edit(edit =>
        {
            if (placement == Placement.Float)
            {
                return edit.Float(id, FloatBounds);
            }

            if (placement == Placement.Center)
            {
                DockNodeId stack = (target != Docking.NoDock) ? target : edit.CentralStack;
                return docked ? edit.MoveToTab(id, stack) : edit.InsertTab(id, stack);
            }

            if (target != Docking.NoDock)
            {
                return docked
                    ? edit.MoveBeside(id, target, side, share)
                    : edit.InsertBeside(id, target, side, share);
            }

            return docked
                ? edit.MoveToEdge(id, edit.MainSurface, side, share)
                : edit.InsertAtEdge(id, edit.MainSurface, side, share);
        });

        if (!done.Ok)
        {
            outError = string.Create(CultureInfo.InvariantCulture,
                $"'{id}' cannot go there: {done.Refused}");
            return false;
        }

        _ = dock.Edit(edit => edit.Activate(id));
        WriteLayout(dock, outResult);
        return true;
    }

    private static bool ParsePosition(string text, out Placement outPlacement,
        out DockSide outSide, out string outError)
    {
        outPlacement = Placement.Side;
        outSide = DockSide.End;
        outError = string.Empty;
        switch (text)
        {
            case "left":
                outSide = DockSide.Start;
                break;
            case "right":
                outSide = DockSide.End;
                break;
            case "top":
                outSide = DockSide.Top;
                break;
            case "bottom":
                outSide = DockSide.Bottom;
                break;
            case "center":
                outPlacement = Placement.Center;
                break;
            case "float":
                outPlacement = Placement.Float;
                break;
            default:
                outError = string.Create(CultureInfo.InvariantCulture,
                    $"unknown position '{text}' (left, right, top, bottom, center or float)");
                return false;
        }

        return true;
    }

    /// A panel the tools may name: registered, or placed by the layout.
    private static bool Known(DockController dock, string id) =>
        (id.Length > 0) && ((dock.Describe(id) != null)
            || (dock.Layout.StackOf(id) != Docking.NoDock));

    private static void WriteLayout(DockController dock, JsonValue outResult)
    {
        DockLayout layout = dock.Layout;
        JsonValue floating = JsonValue.MakeArray();
        foreach (DockSurface surface in layout.Surfaces)
        {
            if (surface.Kind == DockSurfaceKind.Floating)
            {
                CollectPanels(dock, surface.Root, floating);
            }
        }

        // Hidden: closed with their place kept, and registered panels the layout never placed.
        JsonValue hidden = JsonValue.MakeArray();
        foreach (DockHidden closed in layout.Hidden)
        {
            hidden.Add(PanelJson(dock, closed.Panel));
        }

        foreach (DockPanelDescription description in dock.Panels)
        {
            if ((layout.StackOf(description.Id) == Docking.NoDock)
                && (layout.FindHidden(description.Id) == null))
            {
                hidden.Add(PanelJson(dock, description.Id));
            }
        }

        DockSurface? main = layout.FindSurface(layout.MainSurface);
        outResult.Set("root", (main != null)
            ? NodeJson(dock, main.Root)
            : JsonValue.MakeNull());
        outResult.Set("floating", floating);
        outResult.Set("hidden", hidden);
    }

    /// {panel, title}: the registered title, else the id (a panel the layout places unregistered).
    private static JsonValue PanelJson(DockController dock, string panel)
    {
        DockPanelDescription? description = dock.Describe(panel);
        string title = ((description != null) && (description.Title.Length > 0))
            ? description.Title
            : panel;
        JsonValue json = JsonValue.MakeObject();
        json.Set("panel", JsonValue.MakeString(panel));
        json.Set("title", JsonValue.MakeString(title));
        return json;
    }

    /// A node of the dock tree: a split with its children and their weights, or a stack of tabs.
    private static JsonValue NodeJson(DockController dock, DockNodeId id)
    {
        DockNode? node = dock.Layout.FindNode(id);
        if (node == null)
        {
            return JsonValue.MakeNull();
        }

        JsonValue json = JsonValue.MakeObject();
        if (node.IsStack)
        {
            JsonValue tabs = JsonValue.MakeArray();
            foreach (string panel in node.Panels)
            {
                tabs.Add(PanelJson(dock, panel));
            }

            json.Set("tabs", tabs);
            if (node.Panels.Count > 0)
            {
                json.Set("active", JsonValue.MakeString(
                    node.Panels[System.Math.Min((int)node.Active, node.Panels.Count - 1)]));
            }

            return json;
        }

        json.Set("split", JsonValue.MakeString((node.Axis == DockAxis.Horizontal)
            ? "horizontal"
            : "vertical"));
        JsonValue children = JsonValue.MakeArray();
        JsonValue weights = JsonValue.MakeArray();
        for (int i = 0; i < node.Children.Count; i++)
        {
            children.Add(NodeJson(dock, node.Children[i]));
            weights.Add(JsonValue.MakeNumber((i < node.Weights.Count)
                ? node.Weights[i]
                : 0.0f));
        }

        json.Set("children", children);
        json.Set("weights", weights);
        return json;
    }

    /// Every panel under `id`, in the tree's order, into `into`.
    private static void CollectPanels(DockController dock, DockNodeId id, JsonValue into)
    {
        DockNode? node = dock.Layout.FindNode(id);
        if (node == null)
        {
            return;
        }

        if (node.IsStack)
        {
            foreach (string panel in node.Panels)
            {
                into.Add(PanelJson(dock, panel));
            }

            return;
        }

        foreach (DockNodeId child in node.Children)
        {
            CollectPanels(dock, child, into);
        }
    }
}
