using System;
using System.Collections.Generic;
using Diligent.Core;
using CoreMath = Diligent.Core.Math;

namespace Diligent.GUI;

// DockController: a layout and the panels it places.
//
// Panels are registered by id with a description: the title and icon their tab shows, a factory
// for their content, what closing them does, whether they can be closed, and where they go when a
// restored layout does not place them. The controller owns each panel's content once made, so a
// panel moved to another stack or window, or hidden, keeps it. Closing a panel follows its policy:
// Hide keeps its content and its place, Rebuild lets its content go and keeps its place (the
// factory makes it again when shown), Destroy lets both go. A panel may ask before it closes (a
// document with unsaved changes), and its title and tab classes change while it is docked.
//
// The active panel is the one the user works in: the chosen panel of the stack the focus was last
// in. An application follows it (its active document, say) through SetOnActiveChanged.
//
// The layout changes through the controller, which tells every DockSpace showing it to show it
// again. What the user already did in the widgets (a separator dragged, a tab chosen or dragged to
// another place in its strip) is noted into the layout quietly: the widgets already show it.
//
// TWO THINGS THE PORT CHANGED. Register no longer takes ownership of the description it refuses
// (nothing is deleted; the caller still holds it). And a panel's content, which the Beef held a
// reference to and released, is disposed when the controller lets it go, which is what the GUI's
// own end of life became here.

/// What closing a panel does with its content and its place.
public enum DockClosePolicy : byte
{
    /// Content kept, place kept.
    Hide,

    /// Content let go, place kept: made again when shown.
    Rebuild,

    /// Content and place let go.
    Destroy,
}

public sealed class DockPanelDescription
{
    public string Id { get; set; } = string.Empty;

    /// Its tab's text (the id when empty).
    public string Title { get; set; } = string.Empty;

    /// Its tab's icon, by path.
    public string Icon { get; set; } = string.Empty;

    /// Its tab's classes, space-separated (a document's unsaved mark).
    public string TabClasses { get; set; } = string.Empty;

    /// Makes its content.
    public System.Func<Node?>? Factory { get; set; }

    public DockClosePolicy Close { get; set; } = DockClosePolicy.Hide;

    public bool Closable { get; set; } = true;

    /// Asked before it closes, by its tab, a menu, a key or its window: false keeps it open (a
    /// document with unsaved changes asks the user first, and closes with CloseNow after). It
    /// registers no panel while it asks.
    public System.Func<bool>? CanClose { get; set; }

    /// Where it goes when a restored layout does not place it (its Panel: the id, set when it
    /// registers).
    public DockDefault Default { get; set; }
}

/// What shows a controller's layout: told to show it again when it changed.
public interface IDockView
{
    void ShowLayout();

    /// The panel a page it shows is for; null for a page it does not show.
    string? PanelOf(Node page);
}

/// Where a dragged panel goes when dropped: into a stack's strip at a tab's place, into a stack
/// (its middle), beside a stack (its edge band) or along a whole surface's edge.
public enum DockDropKind : byte
{
    Tab,
    Middle,
    Beside,
    Edge,
}

public readonly struct DockDrop : IEquatable<DockDrop>
{
    public DockDrop(DockDropKind kind, DockNodeId stack, DockSurfaceId surface, int index,
        DockSide side)
    {
        Kind = kind;
        Stack = stack;
        Surface = surface;
        Index = index;
        Side = side;
    }

    public DockDropKind Kind { get; }

    /// Tab, Middle, Beside: the stack dropped on.
    public DockNodeId Stack { get; }

    /// Edge: the surface.
    public DockSurfaceId Surface { get; }

    /// Tab: its place among the stack's tabs, as they are now.
    public int Index { get; }

    /// Beside, Edge.
    public DockSide Side { get; }

    /// A drop of nothing on nothing: Middle, no stack, no surface, index -1. The Beef's field
    /// initializers made this its default; a C# struct's default is the zero, so an index of -1
    /// has to be said.
    public static DockDrop Create() =>
        new DockDrop(DockDropKind.Middle, Docking.NoDock, Docking.NoDock, -1, DockSide.Start);

    public static bool operator ==(DockDrop left, DockDrop right) => left.Equals(right);

    public static bool operator !=(DockDrop left, DockDrop right) => !left.Equals(right);

    public bool Equals(DockDrop other) =>
        (Kind == other.Kind) && (Stack == other.Stack) && (Surface == other.Surface)
            && (Index == other.Index) && (Side == other.Side);

    public override bool Equals(object? obj) => (obj is DockDrop other) && Equals(other);

    public override int GetHashCode() => HashCode.Combine(Kind, Stack, Surface, Index, Side);
}

/// What a dock drag carries: a docked panel (a tab torn out), a whole floating surface (a float
/// dragged by its title) or a whole stack (its strip's grip).
public sealed class DockDragged
{
    public DockDragged()
    {
    }

    public DockDragged(string panel, DockSurfaceId surface = Docking.NoDock,
        DockNodeId stack = Docking.NoDock)
    {
        Panel = panel;
        Surface = surface;
        Stack = stack;
    }

    public string Panel { get; set; } = string.Empty;

    public DockSurfaceId Surface { get; set; } = Docking.NoDock;

    public DockNodeId Stack { get; set; } = Docking.NoDock;

    public bool IsSurface => Surface != Docking.NoDock;

    public bool IsStack => Stack != Docking.NoDock;

    public void Set(DockDragged other)
    {
        ArgumentNullException.ThrowIfNull(other);

        Panel = other.Panel;
        Surface = other.Surface;
        Stack = other.Stack;
    }

    public void Clear()
    {
        Panel = string.Empty;
        Surface = Docking.NoDock;
        Stack = Docking.NoDock;
    }
}

public static partial class Docking
{
    /// The drag type of a whole floating surface; its value the surface's id.
    public const string DockSurfaceDragType = "gui/dock-surface";

    /// The drag type of a whole stack; its value the stack's id.
    public const string DockStackDragType = "gui/dock-stack";

    /// A docked panel dropped: the move it is, done on `layout` (a copy, to preview it and say why
    /// not, or the controller's).
    public static DockOutcome ApplyDrop(DockLayout layout, string panel, DockDrop drop)
    {
        ArgumentNullException.ThrowIfNull(layout);

        switch (drop.Kind)
        {
            case DockDropKind.Tab:
                {
                    int index = drop.Index;

                    // Among its own tabs: counted with it where it is, so a place past it is one
                    // less.
                    DockNode? stack = layout.FindNode(drop.Stack);
                    if ((stack != null) && (layout.StackOf(panel) == drop.Stack))
                    {
                        for (int i = 0; i < stack.Panels.Count; i++)
                        {
                            if (string.Equals(stack.Panels[i], panel, StringComparison.Ordinal)
                                && (index > i))
                            {
                                index--;
                            }
                        }
                    }

                    return layout.MoveToTab(panel, drop.Stack, index);
                }

            case DockDropKind.Middle:
                return layout.MoveToTab(panel, drop.Stack);

            case DockDropKind.Beside:
                return layout.MoveBeside(panel, drop.Stack, drop.Side);

            default:
                return layout.MoveToEdge(panel, drop.Surface, drop.Side);
        }
    }

    /// A drop of what a drag carries: a panel as above; a floating surface docked whole (into the
    /// stack over its strip or its middle, beside it, along the surface's edge); a stack moved
    /// whole the same ways (at a tab's place over a strip).
    public static DockOutcome ApplyDrop(DockLayout layout, DockDragged dragged, DockDrop drop)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(dragged);

        if (dragged.IsStack)
        {
            return drop.Kind switch
            {
                DockDropKind.Tab => layout.MoveStackInto(dragged.Stack, drop.Stack, drop.Index),
                DockDropKind.Middle => layout.MoveStackInto(dragged.Stack, drop.Stack),
                DockDropKind.Beside =>
                    layout.MoveStackBeside(dragged.Stack, drop.Stack, drop.Side),
                _ => layout.MoveStackToEdge(dragged.Stack, drop.Surface, drop.Side),
            };
        }

        if (!dragged.IsSurface)
        {
            return ApplyDrop(layout, dragged.Panel, drop);
        }

        return drop.Kind switch
        {
            DockDropKind.Tab or DockDropKind.Middle =>
                layout.DockSurfaceInto(dragged.Surface, drop.Stack),
            DockDropKind.Beside =>
                layout.DockSurfaceBeside(dragged.Surface, drop.Stack, drop.Side),
            _ => layout.DockSurfaceAtEdge(dragged.Surface, drop.Surface, drop.Side),
        };
    }

    /// The panels a drag carries, as `layout` has them (a surface's, in its stacks' order),
    /// appended to `outPanels`.
    public static void PanelsOf(DockLayout layout, DockDragged dragged, List<string> outPanels)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(dragged);
        ArgumentNullException.ThrowIfNull(outPanels);

        if (dragged.IsStack)
        {
            DockNode? stack = layout.FindNode(dragged.Stack);
            if (stack != null)
            {
                outPanels.AddRange(stack.Panels);
            }

            return;
        }

        if (!dragged.IsSurface)
        {
            outPanels.Add(dragged.Panel);
            return;
        }

        foreach (DockNode node in layout.Nodes)
        {
            if (!node.IsStack || (layout.SurfaceOf(node.Id) != dragged.Surface))
            {
                continue;
            }

            outPanels.AddRange(node.Panels);
        }
    }
}

public sealed class DockController : IDisposable
{
    private readonly DockLayout m_layout = new DockLayout();
    private readonly List<DockPanelDescription> m_panels = [];
    private readonly List<Made> m_contents = [];

    // The views showing it (not owned: each takes itself out as it goes).
    private readonly List<IDockView> m_views = [];

    // A pass of ShowEverywhere is on.
    private bool m_showing;

    // The layout changed during it.
    private bool m_showAgain;

    // The view it is at.
    private int m_showAt;

    // The active panel (empty: none).
    private string m_active = string.Empty;

    // The stack it is in, or was in when it closed.
    private DockNodeId m_activeStack = Docking.NoDock;

    private System.Action<string>? m_onActiveChanged;

    private bool m_disposed;

    /// The registered panels, in the order they registered.
    public IReadOnlyList<DockPanelDescription> Panels => m_panels;

    /// The layout, to read; it changes through Edit and the controller's other calls.
    public DockLayout Layout => m_layout;

    /// The panel the user works in: the chosen one of the stack the focus was last in (empty
    /// before the focus was in any). It follows a tab chosen in that stack, the focus going into
    /// another stack, and a close: the stack's next chosen panel, or none when the stack went.
    public string ActivePanel => m_active;

    /// A panel the layout may place; false when its id is empty or taken.
    public bool Register(DockPanelDescription description)
    {
        ArgumentNullException.ThrowIfNull(description);

        if ((description.Id.Length == 0) || (Describe(description.Id) != null))
        {
            return false;
        }

        DockDefault had = description.Default;
        description.Default = new DockDefault(description.Id, had.Central, had.Side, had.Share);
        m_panels.Add(description);

        // A placeholder for it may show it now.
        ShowEverywhere();
        return true;
    }

    /// A panel let go for good (a document closed): out of the layout without asking, its content
    /// and its place forgotten, its description gone. False for one not registered.
    public bool Unregister(string panel)
    {
        int index = -1;
        for (int i = 0; i < m_panels.Count; i++)
        {
            if (string.Equals(m_panels[i].Id, panel, StringComparison.Ordinal))
            {
                index = i;
            }
        }

        if (index < 0)
        {
            return false;
        }

        ForgetContent(panel);
        if (m_layout.StackOf(panel) != Docking.NoDock)
        {
            m_layout.Close(panel);
        }

        m_layout.Forget(panel);
        m_panels.RemoveAt(index);
        ShowEverywhere();
        return true;
    }

    public DockPanelDescription? Describe(ReadOnlySpan<char> panel)
    {
        foreach (DockPanelDescription description in m_panels)
        {
            if (panel.Equals(description.Id, StringComparison.Ordinal))
            {
                return description;
            }
        }

        return null;
    }

    /// Changes the layout through `edit`; when it did something, every view shows it.
    public DockOutcome Edit(System.Func<DockLayout, DockOutcome> edit)
    {
        ArgumentNullException.ThrowIfNull(edit);

        DockOutcome outcome = edit(m_layout);
        if (outcome.Ok)
        {
            ShowEverywhere();
        }

        return outcome;
    }

    /// Closes a docked panel as its description says, once it agrees (its CanClose).
    public DockOutcome Close(string panel)
    {
        DockPanelDescription? description = Describe(panel);
        if ((description != null) && !description.Closable)
        {
            return DockOutcome.Refuse("it cannot be closed");
        }

        if ((description != null) && (description.CanClose != null) && !description.CanClose())
        {
            return DockOutcome.Refuse("it asked to stay open");
        }

        return CloseNow(panel);
    }

    /// Closes a docked panel as its description says without asking it (what a panel that asked
    /// the user calls once they agreed).
    public DockOutcome CloseNow(string panel)
    {
        DockPanelDescription? description = Describe(panel);
        if ((description != null) && !description.Closable)
        {
            return DockOutcome.Refuse("it cannot be closed");
        }

        DockOutcome outcome = m_layout.Close(panel);
        if (!outcome.Ok)
        {
            return outcome;
        }

        DockClosePolicy policy =
            (description != null) ? description.Close : DockClosePolicy.Hide;
        if (policy != DockClosePolicy.Hide)
        {
            ForgetContent(panel);
        }

        if (policy == DockClosePolicy.Destroy)
        {
            m_layout.Forget(panel);
        }

        ShowEverywhere();
        return outcome;
    }

    /// Shows a registered panel: where it was closed, else at its default place.
    public DockOutcome Show(string panel)
    {
        if (m_layout.StackOf(panel) != Docking.NoDock)
        {
            return DockOutcome.Refuse("it is docked");
        }

        if (m_layout.FindHidden(panel) != null)
        {
            return Edit(layout => layout.Show(panel));
        }

        DockPanelDescription? description = Describe(panel);
        if (description == null)
        {
            return DockOutcome.Refuse("it is not registered");
        }

        DockDefault place = description.Default;
        return Edit(layout => place.Central
            ? layout.InsertTab(panel, layout.CentralStack)
            : layout.InsertAtEdge(panel, layout.MainSurface, place.Side, place.Share));
    }

    /// A restored layout taken (DockLayout.Adopt with the registered panels' default places);
    /// `read` is left as it is.
    public DockOutcome Adopt(DockLayout read, ReadOnlySpan<Rectangle> screens = default)
    {
        ArgumentNullException.ThrowIfNull(read);

        List<DockDefault> defaults = [];
        foreach (DockPanelDescription description in m_panels)
        {
            defaults.Add(description.Default);
        }

        DockOutcome outcome = m_layout.Adopt(read, defaults.ToArray(), screens);
        if (outcome.Ok)
        {
            ShowEverywhere();
        }

        return outcome;
    }

    /// A registered panel's tab text, shown at once wherever it is docked; false for a panel not
    /// registered.
    public bool SetTitle(string panel, string title)
    {
        DockPanelDescription? description = Describe(panel);
        if (description == null)
        {
            return false;
        }

        if (!string.Equals(description.Title, title, StringComparison.Ordinal))
        {
            description.Title = title;
            ShowEverywhere();
        }

        return true;
    }

    /// A registered panel's tab classes (space-separated), replacing the ones before, shown at
    /// once wherever it is docked; false for a panel not registered.
    public bool SetTabClasses(string panel, string classes)
    {
        DockPanelDescription? description = Describe(panel);
        if (description == null)
        {
            return false;
        }

        if (!string.Equals(description.TabClasses, classes, StringComparison.Ordinal))
        {
            description.TabClasses = classes;
            ShowEverywhere();
        }

        return true;
    }

    /// Told each time the active panel changes (its id, empty when none is).
    public void SetOnActiveChanged(System.Action<string>? handler) => m_onActiveChanged = handler;

    /// A registered panel's content: made by its factory the first time it is asked for, kept
    /// after; null for a panel not registered (or one whose factory makes none). The controller
    /// keeps it.
    public Node? Content(string panel)
    {
        foreach (Made made in m_contents)
        {
            if (string.Equals(made.Panel, panel, StringComparison.Ordinal))
            {
                return made.Content;
            }
        }

        DockPanelDescription? description = Describe(panel);
        if ((description == null) || (description.Factory == null))
        {
            return null;
        }

        Node? content = description.Factory();
        if (content != null)
        {
            m_contents.Add(new Made { Panel = panel, Content = content });
        }

        return content;
    }

    /// Whether a panel's content is made (and kept).
    public bool HasContent(ReadOnlySpan<char> panel)
    {
        foreach (Made made in m_contents)
        {
            if (panel.Equals(made.Panel, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    // === What the widgets already show, noted quietly ===

    public void NoteWeights(DockNodeId split, ReadOnlySpan<float> weights) =>
        m_layout.SetWeights(split, weights);

    public void NoteActive(string panel)
    {
        m_layout.Activate(panel);
        DockNodeId stack = m_layout.StackOf(panel);
        if ((stack != Docking.NoDock) && (stack == m_activeStack))
        {
            SetActive(panel, stack);
        }
    }

    /// The focus went into a stack: its chosen panel is the active one.
    public void NoteFocused(DockNodeId stack)
    {
        DockNode? node = m_layout.FindNode(stack);
        if ((node == null) || !node.IsStack || (node.Panels.Count == 0))
        {
            return;
        }

        string panel = node.Panels[CoreMath.Min((int)node.Active, node.Panels.Count - 1)];
        SetActive(panel, stack);
    }

    public void NoteTabPlace(string panel, DockNodeId stack, int index) =>
        m_layout.MoveToTab(panel, stack, index);

    public void NoteSurfaceBounds(DockSurfaceId surface, Rectangle bounds)
    {
        DockSurface? found = m_layout.FindSurface(surface);
        if (found != null)
        {
            m_layout.SetSurfaceBounds(surface, bounds, found.Screen, found.Scale);
        }
    }

    /// The panel a page some view shows is for (a dragged tab's); null when none shows it.
    public string? PanelShownBy(Node page)
    {
        foreach (IDockView view in m_views)
        {
            string? panel = view.PanelOf(page);
            if (panel != null)
            {
                return panel;
            }
        }

        return null;
    }

    // === The views ===

    public void AddView(IDockView view)
    {
        foreach (IDockView known in m_views)
        {
            if (ReferenceEquals(known, view))
            {
                return;
            }
        }

        m_views.Add(view);
    }

    public void RemoveView(IDockView view)
    {
        for (int i = 0; i < m_views.Count; i++)
        {
            if (!ReferenceEquals(m_views[i], view))
            {
                continue;
            }

            m_views.RemoveAt(i);
            if (m_showing && (i <= m_showAt))
            {
                // The pass goes on with the view that took its place.
                m_showAt--;
            }

            return;
        }
    }

    /// The content the controller made and still holds goes with it.
    public void Dispose()
    {
        if (m_disposed)
        {
            return;
        }

        m_disposed = true;
        foreach (Made made in m_contents)
        {
            made.Content?.Dispose();
        }

        m_contents.Clear();
    }

    private void SetActive(string panel, DockNodeId stack)
    {
        m_activeStack = stack;
        if (string.Equals(m_active, panel, StringComparison.Ordinal))
        {
            return;
        }

        m_active = panel;

        // A handler may change the layout: nothing after.
        m_onActiveChanged?.Invoke(m_active);
    }

    // After a change: the active panel moved stays active (in its new stack); one closed gives
    // way to its stack's chosen panel, or to none when its stack went.
    private void KeepActive()
    {
        if (m_active.Length == 0)
        {
            return;
        }

        DockNodeId stack = m_layout.StackOf(m_active);
        if (stack != Docking.NoDock)
        {
            m_activeStack = stack;
            return;
        }

        DockNode? node = m_layout.FindNode(m_activeStack);
        if ((node != null) && node.IsStack && (node.Panels.Count != 0))
        {
            string next = node.Panels[CoreMath.Min((int)node.Active, node.Panels.Count - 1)];
            SetActive(next, m_activeStack);
            return;
        }

        m_activeStack = Docking.NoDock;
        m_active = string.Empty;
        m_onActiveChanged?.Invoke(string.Empty);
    }

    private void ForgetContent(ReadOnlySpan<char> panel)
    {
        for (int i = 0; i < m_contents.Count; i++)
        {
            if (!panel.Equals(m_contents[i].Panel, StringComparison.Ordinal))
            {
                continue;
            }

            Made made = m_contents[i];
            m_contents.RemoveAt(i);
            made.Content?.RemoveFromParent();
            made.Content?.Dispose();
            return;
        }
    }

    // Each view shows the layout. A view may make or end others as it does (a floating surface's
    // window and its dock space): one made joins the pass, one ended leaves it; a change asked
    // for during the pass runs it again after.
    private void ShowEverywhere()
    {
        if (m_showing)
        {
            m_showAgain = true;
            return;
        }

        m_showing = true;
        do
        {
            m_showAgain = false;
            for (m_showAt = 0; m_showAt < m_views.Count; m_showAt++)
            {
                m_views[m_showAt].ShowLayout();
            }
        }
        while (m_showAgain);

        m_showing = false;
        KeepActive();
    }

    // Content a factory made, kept with its panel's id.
    private sealed class Made
    {
        public string Panel { get; set; } = string.Empty;

        public Node? Content { get; set; }
    }
}
