using System;
using System.Collections.Generic;
using System.Globalization;
using CoreMath = Diligent.Core.Math;

namespace Diligent.GUI;

// How a DockSpace makes its widgets from the layout: the nodes still there kept and brought in
// step, those gone let go, a stack's pages one per panel, and what the user does in them noted
// back into the layout.
public partial class DockSpace
{
    /// The layout shown again: the widgets of nodes still there kept and brought in step, those of
    /// nodes gone let go.
    public void ShowLayout()
    {
        if (m_controller == null)
        {
            return;
        }

        DockLayout layout = m_controller.Layout;
        DockSurface? surface = layout.FindSurface(m_surface);
        foreach (Shown shown in m_shown)
        {
            shown.Used = false;
        }

        UIWidget? top = null;
        if (surface != null)
        {
            top = Build((surface.Maximized != Docking.NoDock)
                ? surface.Maximized
                : surface.Root);

            // A stack maximized: the rest kept for its restore.
            Keep(surface.Root);
        }

        Node? shownNow = ((ChildCount > 0) && (GetChildAt(0) != m_preview))
            ? GetChildAt(0)
            : null;
        if (shownNow != top)
        {
            if (shownNow != null)
            {
                RemoveChild(shownNow);
            }

            if (top != null)
            {
                // The space's size, never its content's: a stack holding a long tree or a tall
                // page clips it rather than growing the split past the space.
                top.EditLayoutStyle(s =>
                {
                    s.Grow = 1.0f;
                    s.MinWidth = LayoutLength.Px(0.0f);
                    s.MinHeight = LayoutLength.Px(0.0f);
                });

                if (top.Parent != null)
                {
                    top.RemoveFromParent();
                }

                // Under the preview.
                AddChildAt(top, 0);
            }
        }

        for (int i = m_shown.Count; i > 0; i--)
        {
            Shown shown = m_shown[i - 1];
            if (shown.Used)
            {
                continue;
            }

            shown.Widget?.RemoveFromParent();
            m_shown.RemoveAt(i - 1);
        }
    }

    // The focus went into a stack this space shows.
    internal void NoteFocusedInternal(DockNodeId stack) => m_controller?.NoteFocused(stack);

    /// Shows no layout any more: out of the controller's views, its widgets left as they are.
    ///
    /// The Beef had no such call. A space it let go was destroyed there and then, and its
    /// destructor took it out of the views; here the area says so, since disposing the space would
    /// cascade into the pages and end the CONTENT the controller owns. It keeps its controller: a
    /// move that empties a float asks the space it just took out of the views where the panel
    /// landed, which the Beef's space, alive until the edit returned, could still answer.
    public void StopShowing() => m_controller?.RemoveView(this);

    /// Taken out of the controller's views as it goes (what the Beef's destructor did).
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            m_controller?.RemoveView(this);
            m_controller = null;
        }

        base.Dispose(disposing);
    }

    // A tab of `stack` torn out (`torn`) or its drag over: closed up or dimmed meanwhile, then
    // shown again and the stack's panel as the layout has it (where the drop left it).
    private void NoteTorn(DockNodeId stack, Tab tab, bool torn)
    {
        Shown? shown = Find(stack);
        TabView? view = shown?.Widget as TabView;
        if (!torn)
        {
            tab.Displayed = true;
            tab.RemoveClass("dock-torn");
            if (view == null)
            {
                return;
            }

            view.RemoveClass("dock-torn");
            DockNode? node = m_controller?.Layout.FindNode(stack);
            if ((node != null) && (node.Kind == DockNodeKind.Stack) && (node.Panels.Count != 0))
            {
                view.SelectedIndex = CoreMath.Min((int)node.Active, node.Panels.Count - 1);
            }

            return;
        }

        if (view == null)
        {
            return;
        }

        TabBar bar = view.Bar;
        EventDispatcher? d = EventDispatcher;
        bool keyboard = (d != null) && d.IsKeyboardDrag;
        if (bar.TabCount <= 1)
        {
            // Its stack goes with it: dimmed whole.
            view.AddClass("dock-torn");
            return;
        }

        if ((m_tornTab == DockTornTab.Dim) || keyboard)
        {
            tab.AddClass("dock-torn");
            return;
        }

        // Closed up: a neighbour's panel shown in its place (the view's selection, not the
        // layout's).
        int at = bar.IndexOf(tab);
        if (bar.SelectedIndex == at)
        {
            view.SelectedIndex = (at + 1 < bar.TabCount) ? (at + 1) : (at - 1);
        }

        tab.Displayed = false;
    }

    // A drag of the whole stack from its grip: the pointer's (the keyboard moves a stack's panels
    // by its tab menu), of a stack that has panels.
    private bool StartStackDrag(DockNodeId stack, DragRequest request)
    {
        DockNode? node = m_controller?.Layout.FindNode(stack);
        if (request.FromKeyboard || (node == null) || !node.IsStack || (node.Panels.Count == 0))
        {
            return false;
        }

        request.Payload.Type = Docking.DockStackDragType;
        request.Payload.Value = (ulong)stack;
        request.Payload.Label = StackName(stack);
        request.Payload.Allowed = Events.DropEffectsMove;
        return true;
    }

    // The stack holding `grip` dimmed while it is carried (the grip's ancestors asked: a drop may
    // have moved it into another widget, or let it go).
    private static void DimStackOf(Node grip, bool dim)
    {
        for (Node? n = grip; n != null; n = n.Parent)
        {
            if (n is not DockStack stack)
            {
                continue;
            }

            if (dim)
            {
                stack.AddClass("dock-torn");
            }
            else
            {
                stack.RemoveClass("dock-torn");
            }

            return;
        }
    }

    private Shown? Find(DockNodeId node)
    {
        foreach (Shown shown in m_shown)
        {
            if (shown.Id == node)
            {
                return shown;
            }
        }

        return null;
    }

    // The widgets of `id` and its descendants that are made stay, shown or not.
    private void Keep(DockNodeId id)
    {
        DockNode? node = m_controller!.Layout.FindNode(id);
        if (node == null)
        {
            return;
        }

        Shown? shown = Find(id);
        if (shown != null)
        {
            shown.Used = true;
        }

        foreach (DockNodeId child in node.Children)
        {
            Keep(child);
        }
    }

    // The widget for `id`, made or kept, brought in step with the layout (its Shown's).
    private UIWidget? Build(DockNodeId id)
    {
        DockNode? node = m_controller!.Layout.FindNode(id);
        if (node == null)
        {
            return null;
        }

        Shown? shown = Find(id);
        if ((shown != null) && (shown.Kind != node.Kind))
        {
            // The id is another kind now (a layout read afresh numbers its nodes again): its
            // widget and a stack's pages go, and the entry takes the new kind, or every later show
            // would find the kinds differ and build it again.
            shown.Widget?.RemoveFromParent();
            shown.Widget = null;
            shown.Pages = [];
            shown.Kind = node.Kind;
        }

        if (shown == null)
        {
            shown = new Shown
            {
                Id = id,
                Kind = node.Kind,
            };

            m_shown.Add(shown);
        }

        shown.Used = true;
        return node.IsStack ? BuildStack(id) : BuildSplit(id);
    }

    private UIWidget BuildSplit(DockNodeId id)
    {
        Shown entry = Find(id)!;
        if (entry.Widget == null)
        {
            Splitter made = new Splitter();
            made.SetOnResized(() =>
            {
                List<float> shares = [];
                made.GetWeights(shares);
                m_controller!.NoteWeights(id, System.Runtime.InteropServices.CollectionsMarshal
                    .AsSpan(shares));
            });

            entry.Widget = made;
        }

        // The node's parts copied: its children are built first.
        DockNode node = m_controller!.Layout.FindNode(id)!;
        DockAxis axis = node.Axis;
        List<DockNodeId> childIds = [..node.Children];
        List<float> weights = [..node.Weights];
        List<UIWidget> children = [];
        foreach (DockNodeId child in childIds)
        {
            UIWidget? built = Build(child);
            if (built != null)
            {
                children.Add(built);
            }
        }

        Splitter splitter = (Splitter)Find(id)!.Widget!;
        splitter.Axis = (axis == DockAxis.Vertical)
            ? SplitterAxis.Vertical
            : SplitterAxis.Horizontal;

        // Its panes, in order (the handles between them are the splitter's own).
        bool inOrder = splitter.PaneCount == children.Count;
        for (int i = 0; inOrder && (i < children.Count); i++)
        {
            inOrder = splitter.GetPane(i) == children[i];
        }

        if (!inOrder)
        {
            while (splitter.PaneCount > 0)
            {
                splitter.RemoveChild(splitter.GetPane(splitter.PaneCount - 1)!);
            }

            foreach (UIWidget child in children)
            {
                if (child.Parent != null)
                {
                    child.RemoveFromParent();
                }

                splitter.AddChild(child);
            }
        }

        // Its shares, unless they are what it shows already (a drag just noted them).
        List<float> now = [];
        splitter.GetWeights(now);
        bool same = now.Count == weights.Count;
        for (int i = 0; same && (i < now.Count); i++)
        {
            same = CoreMath.Abs(now[i] - weights[i]) < 1.0e-4f;
        }

        if (!same)
        {
            splitter.SetWeights(
                System.Runtime.InteropServices.CollectionsMarshal.AsSpan(weights));
        }

        return Find(id)!.Widget!;
    }

    private UIWidget BuildStack(DockNodeId id)
    {
        Shown entry = Find(id)!;
        if (entry.Widget == null)
        {
            DockStack made = new DockStack(this, id);
            made.AddClass("dock-stack");

            // Its strip: a tab dropped there is the layout's move too.
            TabBar bar = made.Bar;
            bar.SetOnTabOffered((query, tab, index) =>
            {
                if (AsksToFloat(query))
                {
                    // Passed on: a float, the area's.
                    query.Effect = DropEffect.None;
                    return;
                }

                DockDragged dragged = new DockDragged();
                if (!Dragged(query.Payload, dragged))
                {
                    query.Refuse("it is not a docked panel");
                    return;
                }

                // The outer third of the surface's band wins over a strip along the surface's
                // edge; the rest of the strip is the strip's (a tab moved along it reorders).
                DockDrop drop = new DockDrop(
                    DockDropKind.Tab, id, Docking.NoDock, index, DockSide.Start);
                if (!query.FromKeyboard
                    && DropAt(
                        FromNodeInternal(bar, query.Local),
                        Docking.NoDock,
                        out DockDrop edge,
                        1.0f / 3.0f))
                {
                    drop = edge;
                }

                OfferInternal(bar, query, dragged, drop);
            });

            bar.SetTabTaker((tab, index) => TakeOfferInternal(bar));

            // A whole stack over the strip goes in as tabs (the bar asks only of tabs); the outer
            // third of the surface's band wins, as for a tab.
            bar.SetOnDragQuery(query =>
            {
                DockDragged dragged = new DockDragged();
                if (AsksToFloat(query) || !Dragged(query.Payload, dragged) || !dragged.IsStack)
                {
                    return;
                }

                DockDrop drop = new DockDrop(
                    DockDropKind.Middle, id, Docking.NoDock, -1, DockSide.Start);
                if (DropAt(
                    FromNodeInternal(bar, query.Local),
                    Docking.NoDock,
                    out DockDrop edge,
                    1.0f / 3.0f))
                {
                    drop = edge;
                }

                OfferInternal(bar, query, dragged, drop);
            });

            _ = bar.AddEventListener(EventType.Drop, e =>
            {
                if (DraggedStack(((DragEvent)e).Payload) != Docking.NoDock)
                {
                    TakeOfferInternal(bar);
                }
            });

            // Its grip: the list button, dragged, carries the whole stack (dimmed meanwhile).
            Node grip = bar.ListButton;
            grip.SetDragSource(request => StartStackDrag(id, request));
            _ = grip.AddEventListener(EventType.DragStart, e => DimStackOf(grip, true));
            grip.SetOnDragEnd(result =>
            {
                DimStackOf(grip, false);
                if (result.Outside && (m_onDraggedOutside != null))
                {
                    m_onDraggedOutside(
                        new DockDragged(string.Empty, Docking.NoDock, id), result);
                }
            });

            bar.SetOnTabTorn((tab, torn) => NoteTorn(id, tab, torn));

            // A tab let go outside every window: its panel, to whoever floats it there.
            bar.SetOnTabDragEnded((tab, result) =>
            {
                if (!result.Outside || (m_onDraggedOutside == null))
                {
                    return;
                }

                Node? page = tab.Page;
                string? panel = (page != null) ? PanelOf(page) : null;
                if (panel == null)
                {
                    return;
                }

                m_onDraggedOutside(
                    new DockDragged(panel, Docking.NoDock, Docking.NoDock), result);
            });

            _ = bar.AddEventListener(EventType.DragLeave, e => WithdrawInternal(bar));
            made.Group = "dock";
            made.Reorderable = true;
            DockStack stackView = made;
            made.SetOnSelected(index => NoteActive(id, stackView, index));
            made.SetOnPageMoved(to => NoteMoved(id, stackView, to));
            made.Bar.SetCloseHandler(index => CloseTab(id, stackView, index));
            entry.Widget = made;
        }

        // The node's parts copied: making pages may show one, and its content come.
        DockNode node = m_controller!.Layout.FindNode(id)!;
        bool central = node.Has(Docking.DockStackCentral);
        uint active = node.Active;
        List<string> panels = [..node.Panels];
        Shown shown = Find(id)!;
        TabView view = (TabView)shown.Widget!;
        if (central)
        {
            view.AddClass("dock-central");
        }

        // Its pages: one a panel, in the panels' order; a panel gone takes its page with it.
        List<Page> pages = [];
        foreach (string panel in panels)
        {
            bool registered = m_controller.Describe(panel) != null;
            TabPage? page = null;
            foreach (Page had in shown.Pages)
            {
                // A placeholder whose panel came is made again.
                if (string.Equals(had.Panel, panel, StringComparison.Ordinal)
                    && (had.Registered || !registered))
                {
                    page = had.Widget;
                }
            }

            if (page != null)
            {
                // Its title or tab classes may have changed.
                ShowDescription(page, panel);
                pages.Add(new Page(panel, page, registered));
            }
            else
            {
                pages.Add(new Page(panel, MakePage(panel), registered));
            }
        }

        bool inOrder = view.PageCount == pages.Count;
        for (int i = 0; inOrder && (i < pages.Count); i++)
        {
            inOrder = view.GetPage(i) == pages[i].Widget;
        }

        if (!inOrder)
        {
            while (view.PageCount > 0)
            {
                view.RemovePage(view.PageCount - 1);
            }

            // The active tab chosen before the pages come, so the first to come is not shown (and
            // its content made) on the way.
            view.SelectedIndex = (int)active;
            foreach (Page page in pages)
            {
                if (page.Widget.Parent != null)
                {
                    page.Widget.RemoveFromParent();
                }

                view.AddPage(page.Widget);
            }
        }

        shown.Pages = pages;
        if ((panels.Count != 0) && (view.SelectedIndex != (int)active))
        {
            view.SelectedIndex = (int)active;
        }

        return shown.Widget!;
    }

    // A panel's page: its title, icon and close from its description; its content made when its
    // tab is first shown, or a placeholder for a panel not registered.
    private TabPage MakePage(string panel)
    {
        TabPage page = new TabPage();
        ShowDescription(page, panel);
        DockController controller = m_controller!;
        page.SetContentFactory(into =>
        {
            Node? content = controller.Content(panel);
            if (content == null)
            {
                Label label = new Label();
                label.AddClass("dock-placeholder");
                label.Text = string.Create(
                    CultureInfo.InvariantCulture, $"{panel} is not available");
                content = label;
            }

            if (content.Parent != null)
            {
                // It was shown elsewhere.
                content.RemoveFromParent();
            }

            into.AddChild(content);
        });

        return page;
    }

    // A page's tab as its panel's description has it now.
    private void ShowDescription(TabPage page, string panel)
    {
        DockPanelDescription? description = m_controller!.Describe(panel);
        string title = ((description != null) && (description.Title.Length != 0))
            ? description.Title
            : panel;
        if (!string.Equals(page.Title, title, StringComparison.Ordinal))
        {
            page.Title = title;
        }

        if ((description != null)
            && !string.Equals(page.Icon, description.Icon, StringComparison.Ordinal))
        {
            page.Icon = description.Icon;
        }

        page.Closable = (description == null) || description.Closable;
        string classes = (description != null) ? description.TabClasses : string.Empty;
        if (!string.Equals(page.TabClasses, classes, StringComparison.Ordinal))
        {
            page.TabClasses = classes;
        }
    }

    // The panel of a stack's page at `index`; null when none.
    private string? PanelAt(DockNodeId stack, TabView view, int index)
    {
        Node? page = view.GetPage(index);
        foreach (Shown shown in m_shown)
        {
            if (shown.Id != stack)
            {
                continue;
            }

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

    private void NoteActive(DockNodeId stack, TabView view, int index)
    {
        string? panel = PanelAt(stack, view, index);
        if (panel != null)
        {
            m_controller!.NoteActive(panel);
        }
    }

    private void NoteMoved(DockNodeId stack, TabView view, int to)
    {
        string? panel = PanelAt(stack, view, to);
        if (panel == null)
        {
            return;
        }

        m_controller!.NoteTabPlace(panel, stack, to);

        // The pages' order is the strip's now: kept so, without showing the layout again.
        Shown? shown = Find(stack);
        if (shown == null)
        {
            return;
        }

        List<Page> ordered = [];
        for (int i = 0; i < view.PageCount; i++)
        {
            foreach (Page p in shown.Pages)
            {
                if (ReferenceEquals(p.Widget, view.GetPage(i)))
                {
                    ordered.Add(p);
                    break;
                }
            }
        }

        shown.Pages = ordered;
    }

    private void CloseTab(DockNodeId stack, TabView view, int index)
    {
        string? panel = PanelAt(stack, view, index);
        if (panel == null)
        {
            return;
        }

        m_controller!.Close(panel);
    }
}
