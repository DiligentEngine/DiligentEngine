using System;
using System.Collections.Generic;
using Diligent.Core;
using CoreMath = Diligent.Core.Math;

namespace Diligent.GUI;

// DockArea: floating surfaces within one window, the virtual surface host for the web and
// one-window platforms. The main surface's DockSpace fills it; each floating surface of the layout
// is a DockFloat over it, a Window holding a DockSpace of its own, so a float is a whole dock tree
// that is docked into like the main one. The area keeps the floats with the layout as it changes
// (one made for a surface that came, one ended for a surface that went), each at its surface's
// bounds (this widget's space), and notes back what the user does to a window: moved or resized,
// its bounds; closed, its panels closed as their policies say. A tab dragged with Shift held
// floats: the dock spaces pass the drop on, and the area shows the window at the pointer and makes
// it there. A float dragged by its title bar follows the pointer and docks whole where it is let
// go over a target (the preview the area its content would take); with Shift it is only moved;
// Escape puts it back. The dock keys reach across its surfaces: an arrow past a float's edge goes
// on to the stack beyond it, `dock.next-surface` and `dock.previous-surface` take the focus from
// one surface to the next, and the Move to menu lists every surface's stacks.
//
// Floats as OS windows: given an IDockWindows (a host's), each floating surface is a dock space in
// a window of its own instead, its bounds in screen units; the window's moves, resizes and close
// come back through NoteWindowBounds and CloseFloat. A tab or stack let go outside every window
// floats there; with Shift, at the pointer; Move to's Float, over its stack. No window follows the
// pointer: the system moves a window by its own frame. Going from one to the other converts the
// floats' bounds between the area's units and the screen's.
[GuiReflect]
public partial class DockArea : UIWidget, IDockView, IDockSurroundings
{
    /// A float placed with no bounds of its own (a layout written by hand) takes this size.
    public static readonly Float2 FloatSize = new Float2(360.0f, 260.0f);

    /// How much of a float's title bar stays in the area however far it is moved.
    public const float KeepInView = 48.0f;

    private readonly DockSpace m_main;
    private readonly List<DockFloat> m_floats = [];
    private readonly List<OsFloat> m_osFloats = [];
    private readonly Panel m_preview;

    // Each surface's stack the focus last left.
    private readonly List<LastFocused> m_lastFocused = [];

    // The layout it shows (borrowed: the controller outlives its views).
    private DockController? m_controller;

    // Floats as windows of their own; not owned.
    private IDockWindows? m_windows;

    // Where a float asked for would stand.
    private Rectangle m_previewBounds;

    // The panel it is for.
    private string m_floatPanel = string.Empty;

    // Or the stack.
    private DockNodeId m_floatStack = Docking.NoDock;

    // A float dragged with Shift: only moved.
    private DockSurfaceId m_moving = Docking.NoDock;

    public DockArea()
    {
        Tag = "dockarea";
        ClipChildren = true;
        m_main = new DockSpace();
        AddChild(m_main);
        Placing(m_main);
        m_preview = new Panel();
        m_preview.AddClass("dock-preview");
        m_preview.HitTestVisible = false;
        m_preview.Visible = false;
        AddChild(m_preview);
        _ = OnCommand(
            "dock.next-surface",
            (ref CommandEvent e) => e.Propagate = !FocusNextSurface(false));
        _ = OnCommand(
            "dock.previous-surface",
            (ref CommandEvent e) => e.Propagate = !FocusNextSurface(true));
    }

    public DockController? Controller => m_controller;

    /// The main surface's DockSpace.
    public DockSpace MainSpace => m_main;

    public int FloatCount => m_floats.Count;

    public IDockWindows? Windows => m_windows;

    /// Shows `controller`'s layout: its main surface, and its floating surfaces over it. The
    /// controller is borrowed and outlives this widget.
    public void Show(DockController controller)
    {
        ArgumentNullException.ThrowIfNull(controller);

        m_controller?.RemoveView(this);
        m_controller = controller;
        controller.AddView(this);
        m_main.Show(controller, controller.Layout.MainSurface);
        ShowLayout();
    }

    public DockFloat? GetFloat(int index) =>
        ((index >= 0) && (index < m_floats.Count)) ? m_floats[index] : null;

    /// The window of a floating surface; null for a surface it does not show.
    public DockFloat? FloatOf(DockSurfaceId surface)
    {
        foreach (DockFloat window in m_floats)
        {
            if (window.Surface == surface)
            {
                return window;
            }
        }

        return null;
    }

    /// Floats as windows of their own through `windows` (a host's, outliving the area or taken
    /// back first; borrowed), or in the area (null). The floats' bounds are converted between the
    /// area's units and the screen's.
    public void SetWindows(IDockWindows? windows)
    {
        if (ReferenceEquals(windows, m_windows))
        {
            return;
        }

        // One of the two is there: they differ, and both null would have returned above.
        IDockWindows via = (windows ?? m_windows)!;
        bool known = via.ToScreen(this, default, out Float2 origin);
        EndFloats();
        m_windows = windows;
        if (m_controller != null)
        {
            float sign = (windows != null) ? 1.0f : -1.0f;
            List<FloatingBounds> floating = [];
            foreach (DockSurface surface in m_controller.Layout.Surfaces)
            {
                if ((surface.Kind == DockSurfaceKind.Floating) && (surface.Bounds.Width > 0.0f)
                    && (surface.Bounds.Height > 0.0f))
                {
                    floating.Add(new FloatingBounds(surface.Id, surface.Bounds));
                }
            }

            foreach (FloatingBounds surface in floating)
            {
                Rectangle bounds = surface.Bounds;
                if (known)
                {
                    bounds.X += sign * origin.X;
                    bounds.Y += sign * origin.Y;
                }
                else
                {
                    // Where the system puts it (its place unknown).
                    bounds.X = 0.0f;
                    bounds.Y = 0.0f;
                }

                m_controller.NoteSurfaceBounds(surface.Surface, bounds);
            }
        }

        ShowLayout();
    }

    /// A floating surface's window was moved or resized by the user (its host's report, in screen
    /// units).
    public void NoteWindowBounds(DockSurfaceId surface, Rectangle bounds)
    {
        if (m_controller == null)
        {
            return;
        }

        OsFloat? shown = OsFloatOf(surface);
        if (shown != null)
        {
            // Where it is: not placed there again.
            shown.Placed = bounds;
        }

        m_controller.NoteSurfaceBounds(surface, bounds);
    }

    /// The dock space showing a floating surface in its own window; null when none does.
    public DockSpace? WindowSpaceOf(DockSurfaceId surface)
    {
        foreach (OsFloat shown in m_osFloats)
        {
            if (shown.Surface == surface)
            {
                return shown.Space;
            }
        }

        return null;
    }

    /// Its panels closed as their policies say (one that may not close stays, and the window with
    /// it): a float's close button, or its own window's.
    public void CloseFloat(DockSurfaceId surface)
    {
        if (m_controller == null)
        {
            return;
        }

        List<string> panels = [];
        DockLayout layout = m_controller.Layout;
        foreach (DockNode node in layout.Nodes)
        {
            if (!node.IsStack || (layout.SurfaceOf(node.Id) != surface))
            {
                continue;
            }

            panels.AddRange(node.Panels);
        }

        foreach (string panel in panels)
        {
            _ = m_controller.Close(panel);
        }
    }

    /// Where a float of `size` let go at `at` (this widget's space) stands: its title bar under
    /// the pointer, `grab` along it, kept in the area.
    public Rectangle FloatBoundsAt(Float2 at, Float2 size, Float2 grab)
    {
        Float2 place = KeptInView(new Float2(at.X - grab.X, at.Y - grab.Y), size);
        return new Rectangle(place.X, place.Y, size.X, size.Y);
    }

    // === IDockView ===

    public void ShowLayout()
    {
        if (m_controller == null)
        {
            return;
        }

        DockLayout layout = m_controller.Layout;
        if (m_windows != null)
        {
            ShowWindows(layout);
            return;
        }

        // The floats whose surfaces went (docked away, emptied) end; their dock spaces leave the
        // controller's views as they do.
        for (int i = m_floats.Count; i > 0; i--)
        {
            if (layout.FindSurface(m_floats[i - 1].Surface) != null)
            {
                continue;
            }

            DockFloat gone = m_floats[i - 1];
            m_floats.RemoveAt(i - 1);
            gone.Space.StopShowing();
            gone.RemoveFromParent();
        }

        // Its place among the floats.
        int cascade = 0;
        foreach (DockSurface surface in layout.Surfaces)
        {
            if (surface.Kind != DockSurfaceKind.Floating)
            {
                continue;
            }

            cascade++;
            DockFloat? window = FloatOf(surface.Id);
            if (window == null)
            {
                DockFloat made = new DockFloat(this, surface.Id);
                made.AddClass("dock-float");
                made.SetOnUserArranged(() => NoteArrangedInternal(made));
                AddChild(made);
                m_floats.Add(made);
                window = made;
                Placing(window.Space);
                window.Space.Show(m_controller, surface.Id);
            }

            Rectangle bounds = surface.Bounds;
            if ((bounds.Width <= 0.0f) || (bounds.Height <= 0.0f))
            {
                // None of its own: a cascade from the top left, noted as its own from then.
                float step = 28.0f * (cascade - 1);
                bounds = new Rectangle(40.0f + step, 40.0f + step, FloatSize.X, FloatSize.Y);
                m_controller.NoteSurfaceBounds(surface.Id, bounds);
            }

            window.Position = new Float2(bounds.X, bounds.Y);
            window.Size = new Float2(bounds.Width, bounds.Height);
            window.Title = TitleOf(layout, surface.Id);
        }

        if (GetChildAt(ChildCount - 1) != m_preview)
        {
            // Over the floats.
            m_preview.ToFront();
        }

        RequestLayout();
    }

    /// Its dock spaces answer.
    public string? PanelOf(Node page) => null;

    // === IDockSurroundings ===

    /// What is just past the surface's edge (its window's, for a float) the way `way` goes, level
    /// with the middle of `stack`: the topmost other float there, else the main surface; of it,
    /// the stack there or the one nearest. Past the main surface's edge is outside the area:
    /// nothing (`dock.next-surface` reaches the floats from it).
    public DockNodeId StackBeyond(DockSpace from, DockNodeId stack, DockDirection way)
    {
        ArgumentNullException.ThrowIfNull(from);

        UIWidget? shown = from.WidgetOf(stack);
        DockFloat? own = FloatShowing(from);
        if ((shown == null) || ((own == null) && (from != m_main)))
        {
            return Docking.NoDock;
        }

        Rect edge = (own != null) ? own.ScreenBounds : from.ScreenBounds;
        Rect a = shown.ScreenBounds;
        const float past = 2.0f;
        Float2 probe = new Float2(
            a.X + (a.Width * 0.5f), a.Y + (a.Height * 0.5f));
        switch (way)
        {
            case DockDirection.Left: probe.X = edge.X - past; break;
            case DockDirection.Right: probe.X = edge.X + edge.Width + past; break;
            case DockDirection.Up: probe.Y = edge.Y - past; break;
            default: probe.Y = edge.Y + edge.Height + past; break;
        }

        // The floats front to back, as they are drawn.
        for (int i = ChildCount; i > 0; i--)
        {
            if ((GetChildAt(i - 1) is DockFloat window) && (window != own) && window.Visible
                && Holds(window.ScreenBounds, probe))
            {
                return window.Space.StackAt(probe);
            }
        }

        return ((own != null) && Holds(m_main.ScreenBounds, probe))
            ? m_main.StackAt(probe)
            : Docking.NoDock;
    }

    public void OtherStacks(DockSpace from, List<DockNodeId> outStacks)
    {
        if (from != m_main)
        {
            m_main.StacksShown(outStacks);
        }

        List<DockSpace> spaces = [];
        FloatSpaces(spaces);
        foreach (DockSpace space in spaces)
        {
            if (space != from)
            {
                space.StacksShown(outStacks);
            }
        }
    }

    public bool FocusStackAnywhere(DockNodeId stack)
    {
        NoteFocusedStack();
        if (m_main.FocusStack(stack))
        {
            return true;
        }

        foreach (DockFloat window in m_floats)
        {
            if (window.Space.WidgetOf(stack) == null)
            {
                continue;
            }

            // The float it is in comes to the front.
            window.ToFront();
            m_preview.ToFront();
            return window.Space.FocusStack(stack);
        }

        foreach (OsFloat shown in m_osFloats)
        {
            if (shown.Space.WidgetOf(stack) == null)
            {
                continue;
            }

            m_windows!.Raise(shown.Surface);
            return shown.Space.FocusStack(stack);
        }

        return false;
    }

    /// The focus taken to the next surface (`backward`, the one before): the main one, then the
    /// floats as they were made, around; to the stack last focused there, else its first. With the
    /// focus in none of them, to the first (the last). False when there is no other surface.
    public bool FocusNextSurface(bool backward)
    {
        List<DockSpace> spaces = [m_main];
        FloatSpaces(spaces);

        // None focused.
        int at = spaces.Count;
        for (int i = 0; i < spaces.Count; i++)
        {
            if (spaces[i].FocusedStack != Docking.NoDock)
            {
                at = i;
            }
        }

        int count = spaces.Count;
        for (int step = 1; step <= count; step++)
        {
            int next;
            if (at == count)
            {
                next = backward ? (count - step) : (step - 1);
            }
            else if (step == count)
            {
                // Round to where it is.
                break;
            }
            else
            {
                next = backward ? ((at + count - step) % count) : ((at + step) % count);
            }

            DockSpace space = spaces[next];
            DockNodeId stack = LastFocusedIn(space.Surface);
            if ((stack == Docking.NoDock) || (space.WidgetOf(stack) == null))
            {
                List<DockNodeId> stacks = [];
                space.StacksShown(stacks);
                stack = (stacks.Count == 0) ? Docking.NoDock : stacks[0];
            }

            if ((stack != Docking.NoDock) && FocusStackAnywhere(stack))
            {
                return true;
            }
        }

        return false;
    }

    /// Where a float being asked for would stand (this widget's space); false when none is.
    public bool GetFloatPreview(out Rectangle outBounds)
    {
        outBounds = new Rectangle(0.0f, 0.0f, 0.0f, 0.0f);
        if (!m_preview.Visible)
        {
            return false;
        }

        outBounds = m_previewBounds;
        return true;
    }

    /// Where a panel floated from its stack stands: over the stack, a little in, at most the
    /// stack's size (and at least a usable one).
    public Rectangle FloatBoundsFor(string panel)
    {
        DockSpace? space = SpaceOf(panel);
        UIWidget? stack = space?.WidgetOf(m_controller!.Layout.StackOf(panel));
        if (stack == null)
        {
            // Cascaded.
            return new Rectangle(0.0f, 0.0f, 0.0f, 0.0f);
        }

        if (m_windows != null)
        {
            // Its own window over the stack, a little in, on the screen.
            Float2 windowSize = FloatSizeOf(stack.Size);
            if (m_windows.ToScreen(stack, new Float2(24.0f, 24.0f), out Float2 screen))
            {
                return new Rectangle(screen.X, screen.Y, windowSize.X, windowSize.Y);
            }

            // Where the system puts it.
            return new Rectangle(0.0f, 0.0f, windowSize.X, windowSize.Y);
        }

        Rect at = stack.ScreenBounds;
        Float2 origin = ConvertToNodeSpace(new Float2(at.X, at.Y));
        Float2 size = FloatSizeOf(new Float2(at.Width, at.Height));
        Float2 place = KeptInView(new Float2(origin.X + 24.0f, origin.Y + 24.0f), size);
        return new Rectangle(place.X, place.Y, size.X, size.Y);
    }

    // The main surface fills it; each float at its surface's place (where the pointer has it while
    // it is dragged), kept in view.
    public override void OnLayout()
    {
        Rect box = ContentBounds;
        m_main.Arrange(box);
        if (m_preview.Visible)
        {
            m_preview.Arrange(new Rect(
                m_previewBounds.X,
                m_previewBounds.Y,
                m_previewBounds.Width,
                m_previewBounds.Height));
        }

        foreach (DockFloat window in m_floats)
        {
            Float2 place = window.Position;
            DockSurface? surface = m_controller?.Layout.FindSurface(window.Surface);
            if ((surface != null) && !window.IsBeingDragged)
            {
                place = new Float2(surface.Bounds.X, surface.Bounds.Y);
            }

            Float2 at = KeptInView(place, window.Size);
            window.Arrange(new Rect(at.X, at.Y, window.Size.X, window.Size.Y));
        }
    }

    // The window's bounds noted as the user left them: moved back where its title can be taken.
    internal void NoteArrangedInternal(DockFloat window)
    {
        if (m_controller == null)
        {
            return;
        }

        Float2 at = KeptInView(window.Position, window.Size);

        // Let go out of reach: back where its title can be taken.
        window.Position = at;
        m_controller.NoteSurfaceBounds(
            window.Surface, new Rectangle(at.X, at.Y, window.Size.X, window.Size.Y));
    }

    // A window's place moved so a part of its title bar stays in the area.
    private Float2 KeptInView(Float2 at, Float2 size)
    {
        Float2 room = Size;
        float keep = CoreMath.Min(KeepInView, size.X);
        return new Float2(
            CoreMath.Clamp(at.X, keep - size.X, CoreMath.Max(0.0f, room.X - keep)),
            CoreMath.Clamp(at.Y, 0.0f, CoreMath.Max(0.0f, room.Y - 28.0f)));
    }

    // Whether `r` holds `probe`.
    private static bool Holds(Rect r, Float2 probe) =>
        (probe.X >= r.X) && (probe.X < r.X + r.Width) && (probe.Y >= r.Y)
            && (probe.Y < r.Y + r.Height);

    // A floating surface in a window of its own.
    private sealed class OsFloat
    {
        public DockSurfaceId Surface { get; set; } = Docking.NoDock;

        /// Its window's root holds it.
        public Panel? Content { get; set; }

        public DockSpace Space { get; set; } = null!;

        public string Title { get; set; } = string.Empty;

        /// Where its window was put or reported.
        public Rectangle Placed { get; set; } = new Rectangle(0.0f, 0.0f, 0.0f, 0.0f);
    }

    private struct LastFocused
    {
        public LastFocused(DockSurfaceId surface, DockNodeId stack)
        {
            Surface = surface;
            Stack = stack;
        }

        public DockSurfaceId Surface { get; set; }

        public DockNodeId Stack { get; set; }
    }

    // A floating surface's id and bounds, as the layout had them.
    private readonly struct FloatingBounds
    {
        public FloatingBounds(DockSurfaceId surface, Rectangle bounds)
        {
            Surface = surface;
            Bounds = bounds;
        }

        public DockSurfaceId Surface { get; }

        public Rectangle Bounds { get; }
    }
}
