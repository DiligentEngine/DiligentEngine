using System;
using System.Collections.Generic;
using Diligent.Core;
using CoreMath = Diligent.Core.Math;

namespace Diligent.GUI;

// DockSpace: the widget that shows one surface of a controller's layout.
//
// Its widgets are made from the layout, each kept by the id of the node it shows, so showing the
// layout again changes only what changed: a split is the core's Splitter, a stack a TabView whose
// strip's group is `dock`, each panel a page whose content the controller makes the first time its
// tab is shown. A panel the layout names that is not registered shows a placeholder, filled when
// it is. A maximized stack is shown alone. What the user does in the widgets goes back into the
// layout: a separator dragged, a tab chosen or dragged to another place, a tab's close (through
// the controller, which closes it as its description says).
//
// Docking's default sheet (DockingSheetCSS) styles them through the theme's tokens: a theme or an
// application restyles docking by setting `--dock-*`.
//
// TWO THINGS THE PORT CHANGED.
//
// A widget the space lets go is removed from its parent and dropped, not disposed. The Beef
// released a reference, and a panel's CONTENT, which the controller owns and lends to a page,
// survived because the controller held one too. Disposing the page here would cascade into that
// content and end what the controller still owns, so the space drops its reference and leaves the
// node to the collector, which is what "removal is not death" means in this GUI.
//
// The Beef took a reference to itself (AddRef/defer ReleaseRef) around every edit that could empty
// the floating surface this space shows and so end the space mid-call. A C# local reference
// already keeps it alive for the call, so those guards are gone.
[GuiReflect]
public partial class DockSpace : UIWidget, IDockView
{
    private readonly List<Shown> m_shown = [];

    // The layout it shows (borrowed: the controller outlives its views).
    private DockController? m_controller;
    private DockSurfaceId m_surface = Docking.NoDock;
    private float m_edgeBand = 64.0f;
    private float m_surfaceBand = 20.0f;
    private DockTornTab m_tornTab = DockTornTab.Dim;
    private System.Func<string, Rectangle>? m_floatPlacer;

    // Its DockArea's (not owned; the area holds this).
    private IDockSurroundings? m_surroundings;

    private Panel? m_preview;
    private Menu? m_moveMenu;
    private Rect m_previewBounds;
    private System.Action<DockDragged, DragResult>? m_onDraggedOutside;

    // What offered the drop shown (not owned; compared only).
    private Node? m_offerOwner;
    private readonly DockDragged m_offerDragged = new DockDragged();
    private DockDrop m_offerDrop = DockDrop.Create();
    private bool m_offerValid;

    public DockSpace()
    {
        Tag = "dockspace";
        using (new StyleWriteScope(this))
        {
            EditLayoutStyle(s =>
            {
                s.Direction = FlexDirection.Column;
                s.AlignItems = Align.Stretch;
            });
        }

        foreach (DockSpaceDetail.DirectionalCommand d in DockSpaceDetail.Directional)
        {
            DockDirection way = d.Way;
            if (d.Move)
            {
                _ = OnCommand(
                    d.Id,
                    (ref CommandEvent e) => e.Propagate = !MoveFocused(way).Ok);
            }
            else
            {
                _ = OnCommand(
                    d.Id, (ref CommandEvent e) => e.Propagate = !FocusToward(way));
            }
        }

        _ = OnCommand(
            "dock.maximize", (ref CommandEvent e) => e.Propagate = !ToggleMaximized().Ok);
        _ = OnCommand(
            "dock.close", (ref CommandEvent e) => e.Propagate = !CloseFocused().Ok);
        _ = OnCommand(
            "dock.move-to",
            (ref CommandEvent e) => e.Propagate = OpenMoveToFocused() == null);
        _ = OnCommand(
            "dock.float", (ref CommandEvent e) => e.Propagate = !FloatFocused().Ok);
    }

    public DockSurfaceId Surface => m_surface;

    /// The menu last opened (open or not); null before one is.
    public Menu? MoveMenu => m_moveMenu;

    /// What its keys and Move to menu reach past its own surface (a DockArea sets it; borrowed);
    /// none, they stay in it.
    public IDockSurroundings? Surroundings
    {
        get => m_surroundings;
        set => m_surroundings = value;
    }

    /// The stack the focus is in, among those this widget shows; NoDock when it is in none.
    public DockNodeId FocusedStack
    {
        get
        {
            EventDispatcher? d = EventDispatcher;
            for (Node? n = d?.FocusNode; n != null; n = n.Parent)
            {
                if ((n is DockStack stack) && (stack.Space == this))
                {
                    return stack.LayoutNode;
                }
            }

            return Docking.NoDock;
        }
    }

    /// Shows `surface` of `controller`'s layout, now and whenever it changes. The controller is
    /// borrowed and outlives this widget.
    public void Show(DockController controller, DockSurfaceId surface)
    {
        ArgumentNullException.ThrowIfNull(controller);

        m_controller?.RemoveView(this);
        m_controller = controller;
        m_surface = surface;
        controller.AddView(this);
        ShowLayout();
    }

    /// The widget showing a node (a Splitter or a TabView); null when it shows none.
    public UIWidget? WidgetOf(DockNodeId node)
    {
        foreach (Shown shown in m_shown)
        {
            if (shown.Id == node)
            {
                return shown.Widget;
            }
        }

        return null;
    }

    /// The page showing a panel; null when none does.
    public TabPage? PageOf(ReadOnlySpan<char> panel)
    {
        foreach (Shown shown in m_shown)
        {
            foreach (Page page in shown.Pages)
            {
                if (panel.Equals(page.Panel, StringComparison.Ordinal))
                {
                    return page.Widget;
                }
            }
        }

        return null;
    }

    public string? PanelOf(Node page)
    {
        foreach (Shown shown in m_shown)
        {
            foreach (Page p in shown.Pages)
            {
                if (ReferenceEquals(p.Widget, page))
                {
                    return p.Panel;
                }
            }
        }

        return null;
    }

    // === The keyboard's moves ===

    /// The stack shown nearest `stack` the way `way` goes (overlapping it across); NoDock when
    /// none is.
    public DockNodeId StackToward(DockNodeId stack, DockDirection way)
    {
        UIWidget? from = WidgetOf(stack);
        if (from == null)
        {
            return Docking.NoDock;
        }

        Rect a = from.ScreenBounds;
        DockNodeId best = Docking.NoDock;
        float bestGap = 0.0f;
        float bestOverlap = 0.0f;
        foreach (Shown shown in m_shown)
        {
            if ((shown.Kind != DockNodeKind.Stack) || (shown.Id == stack)
                || (shown.Widget == null) || !Holds(shown.Widget))
            {
                continue;
            }

            Rect b = shown.Widget.ScreenBounds;
            bool across = (way == DockDirection.Left) || (way == DockDirection.Right);
            float gap = way switch
            {
                DockDirection.Left => a.X - (b.X + b.Width),
                DockDirection.Right => b.X - (a.X + a.Width),
                DockDirection.Up => a.Y - (b.Y + b.Height),
                _ => b.Y - (a.Y + a.Height),
            };

            float overlap = across
                ? CoreMath.Min(a.Y + a.Height, b.Y + b.Height) - CoreMath.Max(a.Y, b.Y)
                : CoreMath.Min(a.X + a.Width, b.X + b.Width) - CoreMath.Max(a.X, b.X);
            if ((gap < -1.0f) || (overlap <= 0.0f))
            {
                // Not that way, or not beside it.
                continue;
            }

            if ((best == Docking.NoDock) || (gap < bestGap - 0.5f)
                || ((gap <= bestGap + 0.5f) && (overlap > bestOverlap)))
            {
                best = shown.Id;
                bestGap = gap;
                bestOverlap = overlap;
            }
        }

        return best;
    }

    /// The stack this widget shows at `screenPoint`, or the one nearest it; NoDock when it shows
    /// none.
    public DockNodeId StackAt(Float2 screenPoint)
    {
        DockNodeId best = Docking.NoDock;
        float bestDistance = 0.0f;
        foreach (Shown shown in m_shown)
        {
            if ((shown.Kind != DockNodeKind.Stack) || (shown.Widget == null)
                || !Holds(shown.Widget))
            {
                continue;
            }

            Rect b = shown.Widget.ScreenBounds;
            float dx = CoreMath.Max(
                0.0f, CoreMath.Max(b.X - screenPoint.X, screenPoint.X - (b.X + b.Width)));
            float dy = CoreMath.Max(
                0.0f, CoreMath.Max(b.Y - screenPoint.Y, screenPoint.Y - (b.Y + b.Height)));
            float distance = (dx * dx) + (dy * dy);
            if ((best == Docking.NoDock) || (distance < bestDistance))
            {
                best = shown.Id;
                bestDistance = distance;
            }
        }

        return best;
    }

    /// The stacks this widget shows (a maximized one alone), in the layout's order, appended to
    /// `outStacks`.
    public void StacksShown(List<DockNodeId> outStacks)
    {
        ArgumentNullException.ThrowIfNull(outStacks);

        foreach (Shown shown in m_shown)
        {
            if ((shown.Kind == DockNodeKind.Stack) && (shown.Widget != null)
                && Holds(shown.Widget))
            {
                outStacks.Add(shown.Id);
            }
        }
    }

    /// A stack's chosen tab focused; false when this widget shows none of it.
    public bool FocusStack(DockNodeId stack)
    {
        if ((WidgetOf(stack) is not TabView view) || !Holds(view))
        {
            return false;
        }

        Tab? tab = view.Bar.SelectedTab;
        if (tab == null)
        {
            return false;
        }

        tab.RequestFocus();
        return true;
    }

    /// Focuses the stack the way `way` goes from the focused one (its chosen tab), past the
    /// surface's edge into the surroundings when none of its own is; false when there is none.
    public bool FocusToward(DockDirection way)
    {
        DockNodeId from = FocusedStack;
        DockNodeId to = StackToward(from, way);
        if (to != Docking.NoDock)
        {
            return FocusStack(to);
        }

        DockNodeId beyond = ((from != Docking.NoDock) && (m_surroundings != null))
            ? m_surroundings.StackBeyond(this, from, way)
            : Docking.NoDock;
        return (beyond != Docking.NoDock) && m_surroundings!.FocusStackAnywhere(beyond);
    }

    /// The focused stack's chosen panel moved the way `way` goes: into the stack there, else into
    /// the stack beyond the surface's edge (the surroundings'), else along that edge. The focus
    /// goes with it.
    public DockOutcome MoveFocused(DockDirection way)
    {
        DockNodeId stack = FocusedStack;
        DockNode? node = ((stack != Docking.NoDock) && (m_controller != null))
            ? m_controller.Layout.FindNode(stack)
            : null;
        if ((node == null) || (node.Panels.Count == 0))
        {
            return DockOutcome.Refuse("no stack is focused");
        }

        DockController controller = m_controller!;
        string panel = node.Panels[CoreMath.Min((int)node.Active, node.Panels.Count - 1)];
        DockNodeId to = StackToward(stack, way);
        if ((to == Docking.NoDock) && (m_surroundings != null))
        {
            to = m_surroundings.StackBeyond(this, stack, way);
        }

        DockDrop drop = (to != Docking.NoDock)
            ? new DockDrop(DockDropKind.Middle, to, Docking.NoDock, -1, DockSide.Start)
            : new DockDrop(DockDropKind.Edge, Docking.NoDock, m_surface, -1, SideOf(way));
        DockOutcome outcome = controller.Edit(layout => Docking.ApplyDrop(layout, panel, drop));
        if (outcome.Ok)
        {
            _ = FocusLanded(controller.Layout.StackOf(panel));
        }

        return outcome;
    }

    /// The focused stack shown alone, or every stack again when one is.
    public DockOutcome ToggleMaximized()
    {
        DockSurface? surface = m_controller?.Layout.FindSurface(m_surface);
        if (surface == null)
        {
            return DockOutcome.Refuse("no surface is shown");
        }

        DockController controller = m_controller!;
        if (surface.Maximized != Docking.NoDock)
        {
            DockNodeId was = surface.Maximized;
            DockOutcome restored = controller.Edit(layout => layout.Restore(m_surface));
            _ = FocusStack(was);
            return restored;
        }

        DockNodeId stack = FocusedStack;
        if (stack == Docking.NoDock)
        {
            return DockOutcome.Refuse("no stack is focused");
        }

        DockOutcome outcome = controller.Edit(layout => layout.Maximize(stack));
        _ = FocusStack(stack);
        return outcome;
    }

    /// Closes the focused stack's chosen panel (as its description says).
    public DockOutcome CloseFocused()
    {
        DockNodeId stack = FocusedStack;
        DockNode? node = ((stack != Docking.NoDock) && (m_controller != null))
            ? m_controller.Layout.FindNode(stack)
            : null;
        if ((node == null) || (node.Panels.Count == 0))
        {
            return DockOutcome.Refuse("no stack is focused");
        }

        string panel = node.Panels[CoreMath.Min((int)node.Active, node.Panels.Count - 1)];
        return m_controller!.Close(panel);
    }

    // === Floating ===

    /// A drag asks for a float rather than a dock: Shift held (the pointer's; the keyboard drops
    /// where the focus is).
    public static bool AsksToFloat(DropQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);

        return !query.FromKeyboard && ((query.Modifiers & Events.KeyModShift) != 0);
    }

    /// Told of a panel or a stack dragged from here and let go outside every window (a DockArea
    /// floats it there, in OS windows).
    public void SetOnDraggedOutside(System.Action<DockDragged, DragResult>? handler) =>
        m_onDraggedOutside = handler;

    /// Where a panel floated from here (the menu, `dock.float`) stands: what the area it is in
    /// says (a DockArea sets it); none, a float placed where the area cascades them.
    public void SetFloatPlacer(System.Func<string, Rectangle>? placer) => m_floatPlacer = placer;

    /// A panel docked here floated into a surface of its own.
    public DockOutcome FloatPanel(string panel)
    {
        if (m_controller == null)
        {
            return DockOutcome.Refuse("it shows no layout");
        }

        Rectangle bounds = (m_floatPlacer != null)
            ? m_floatPlacer(panel)
            : new Rectangle(0.0f, 0.0f, 0.0f, 0.0f);
        return m_controller.Edit(layout => layout.Float(panel, bounds));
    }

    /// The focused stack's chosen panel floated.
    public DockOutcome FloatFocused()
    {
        DockNodeId stack = FocusedStack;
        DockNode? node = ((stack != Docking.NoDock) && (m_controller != null))
            ? m_controller.Layout.FindNode(stack)
            : null;
        if ((node == null) || (node.Panels.Count == 0))
        {
            return DockOutcome.Refuse("no stack is focused");
        }

        return FloatPanel(node.Panels[CoreMath.Min((int)node.Active, node.Panels.Count - 1)]);
    }

    // === The "Move to" menu ===

    /// Opens the menu of the places `panel` may go, at `at` (root space) for `owner`: into each
    /// other stack, beside one (on each side), its own and then the surroundings', along the
    /// surface's edges, floated; a place the layout refuses is shown disabled. Then Close
    /// (disabled for a panel that cannot be closed). Null when the panel is not docked here; the
    /// menu is this widget's.
    public Menu? OpenMoveTo(string panel, Node owner, Float2 at)
    {
        if ((m_controller == null)
            || (m_controller.Layout.SurfaceOf(m_controller.Layout.StackOf(panel)) != m_surface))
        {
            return null;
        }

        DockController controller = m_controller;
        DockLayout layout = controller.Layout;
        DockNodeId from = layout.StackOf(panel);
        m_moveMenu = new Menu();
        Menu menu = m_moveMenu;

        DockDirection[] ways =
            [DockDirection.Left, DockDirection.Right, DockDirection.Up, DockDirection.Down];
        string[] besideNames = ["Left", "Right", "Above", "Below"];
        string[] edgeNames = ["Left", "Right", "Top", "Bottom"];
        Menu into = menu.AddSubMenu("Into");
        Menu beside = menu.AddSubMenu("Beside");

        // Its own stacks, then the other surfaces' (named for where they are).
        List<DockNodeId> stacks = [];
        StacksShown(stacks);
        int own = stacks.Count;
        m_surroundings?.OtherStacks(this, stacks);
        for (int s = 0; s < stacks.Count; s++)
        {
            DockNodeId stack = stacks[s];
            DockSurface? surface = (s < own)
                ? null
                : layout.FindSurface(layout.SurfaceOf(stack));
            bool floating = (surface != null) && (surface.Kind == DockSurfaceKind.Floating);
            string name = StackName(stack);
            if (s >= own)
            {
                name += floating ? " (floating)" : " (main)";
            }

            if (stack != from)
            {
                AddPlace(
                    into,
                    name,
                    panel,
                    new DockDrop(
                        DockDropKind.Middle, stack, Docking.NoDock, -1, DockSide.Start));
            }

            Menu sides = beside.AddSubMenu(name);
            for (int i = 0; i < 4; i++)
            {
                AddPlace(
                    sides,
                    besideNames[i],
                    panel,
                    new DockDrop(
                        DockDropKind.Beside, stack, Docking.NoDock, -1, SideOf(ways[i])));
            }
        }

        Menu edge = menu.AddSubMenu("Along the Edge");
        for (int i = 0; i < 4; i++)
        {
            AddPlace(
                edge,
                edgeNames[i],
                panel,
                new DockDrop(
                    DockDropKind.Edge, Docking.NoDock, m_surface, -1, SideOf(ways[i])));
        }

        {
            DockLayout after = new DockLayout();
            after.Set(layout);
            bool can = after.Float(panel, new Rectangle(0.0f, 0.0f, 0.0f, 0.0f)).Ok;
            MenuItem item = menu.AddItem("Float", () => FloatPanel(panel));
            item.Enabled = can;
        }

        menu.AddSeparator();
        {
            DockPanelDescription? description = controller.Describe(panel);
            MenuItem item = menu.AddItem("Close", () => controller.Close(panel));
            item.Enabled = (description == null) || description.Closable;
        }

        menu.Open(owner, at);
        return m_moveMenu;
    }

    /// The "Move to" menu for the focused stack's chosen panel, below its tab.
    public Menu? OpenMoveToFocused()
    {
        DockNodeId stack = FocusedStack;
        DockNode? node = ((stack != Docking.NoDock) && (m_controller != null))
            ? m_controller.Layout.FindNode(stack)
            : null;
        TabView? view = WidgetOf(stack) as TabView;
        Tab? tab = view?.Bar.SelectedTab;
        if ((node == null) || (node.Panels.Count == 0) || (tab == null))
        {
            return null;
        }

        string panel = node.Panels[CoreMath.Min((int)node.Active, node.Panels.Count - 1)];
        return OpenMoveTo(panel, tab, tab.ConvertToRootSpace(new Float2(0.0f, tab.Size.Y)));
    }

    // One place: shown disabled when the layout refuses it (tried on a copy).
    private void AddPlace(Menu target, string text, string moving, DockDrop drop)
    {
        DockLayout after = new DockLayout();
        after.Set(m_controller!.Layout);
        bool can = Docking.ApplyDrop(after, moving, drop).Ok;
        DockController controller = m_controller;
        MenuItem item = target.AddItem(text, () =>
        {
            if (controller.Edit(edited => Docking.ApplyDrop(edited, moving, drop)).Ok)
            {
                _ = FocusLanded(controller.Layout.StackOf(moving));
            }
        });

        item.Enabled = can;
    }

    // The side a way goes to, as the surface runs (right to left: left is its end).
    private DockSide SideOf(DockDirection way)
    {
        bool rtl = IsRightToLeft;
        return way switch
        {
            DockDirection.Left => rtl ? DockSide.End : DockSide.Start,
            DockDirection.Right => rtl ? DockSide.Start : DockSide.End,
            DockDirection.Up => DockSide.Top,
            _ => DockSide.Bottom,
        };
    }

    // A stack as the menu names it: its panels' titles.
    private string StackName(DockNodeId stack)
    {
        string name = string.Empty;
        DockNode? node = m_controller?.Layout.FindNode(stack);
        if (node != null)
        {
            foreach (string panel in node.Panels)
            {
                DockPanelDescription? description = m_controller!.Describe(panel);
                string title = ((description != null) && (description.Title.Length != 0))
                    ? description.Title
                    : panel;
                if (name.Length != 0)
                {
                    name += ", ";
                }

                name += title;
            }
        }

        return (name.Length != 0) ? name : "(empty)";
    }

    private bool Holds(Node node)
    {
        for (Node? n = node; n != null; n = n.Parent)
        {
            if (n == this)
            {
                return true;
            }
        }

        return false;
    }

    // The stack a panel moved to focused, here or in the surroundings. A float the move emptied
    // has left the tree still holding its old widgets: only the surface it shows is asked of it.
    private bool FocusLanded(DockNodeId stack)
    {
        if ((m_controller!.Layout.SurfaceOf(stack) == m_surface) && FocusStack(stack))
        {
            return true;
        }

        return (m_surroundings != null) && m_surroundings.FocusStackAnywhere(stack);
    }

    // A panel's page, as a stack shows it.
    private sealed class Page
    {
        public Page(string panel, TabPage widget, bool registered)
        {
            Panel = panel;
            Widget = widget;
            Registered = registered;
        }

        public string Panel { get; }

        public TabPage Widget { get; }

        /// Made for a registered panel, not a placeholder.
        public bool Registered { get; }
    }

    // The widget of a node of the layout, kept by its id.
    private sealed class Shown
    {
        public DockNodeId Id { get; set; } = Docking.NoDock;

        public DockNodeKind Kind { get; set; } = DockNodeKind.Stack;

        public UIWidget? Widget { get; set; }

        /// A stack's, by panel.
        public List<Page> Pages { get; set; } = [];

        public bool Used { get; set; }
    }
}
