using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Core;
using CoreMath = Diligent.Core.Math;

namespace Diligent.GUI;

// A DockArea's floats: the drops that ask for one, the windows its host opens for them, and what
// each is named, sized and placed as.
public partial class DockArea
{
    // A float asked for (Shift held): the drop the dock spaces passed on lands here, the window at
    // the pointer, its title bar under it.
    protected override void OnDragQuery(DropQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);

        if (!DockSpace.AsksToFloat(query) || (m_controller == null))
        {
            return;
        }

        // A float dragged by its title with Shift: only moved, where it is let go.
        DockSurfaceId surface = m_main.DraggedSurface(query.Payload);
        if (surface != Docking.NoDock)
        {
            HidePreview();
            m_moving = surface;
            query.Accept(DropEffect.Move);
            return;
        }

        // A whole stack from its grip, floated as it is.
        DockNodeId stack = m_main.DraggedStack(query.Payload);
        if (stack != Docking.NoDock)
        {
            DockNode? node = m_controller.Layout.FindNode(stack);
            Float2 stackSize = ((node == null) || (node.Panels.Count == 0))
                ? FloatSizeOf(FloatSize)
                : FloatSizeFrom(node.Panels[0]);
            Rectangle stackBounds = FloatBoundsAt(
                query.Local,
                stackSize,
                new Float2(CoreMath.Min(60.0f, stackSize.X * 0.25f), 14.0f));
            DockLayout floated = new DockLayout();
            floated.Set(m_controller.Layout);
            DockOutcome refusal = floated.FloatStack(stack, stackBounds);
            if (!refusal.Ok)
            {
                HidePreview();
                query.Refuse(refusal.Refused);
                return;
            }

            query.Accept(DropEffect.Move);
            m_floatStack = stack;
            ShowFloatPreview(stackBounds);
            return;
        }

        string? panel = m_main.DraggedPanel(query.Payload);
        if (panel == null)
        {
            return;
        }

        DockLayout after = new DockLayout();
        after.Set(m_controller.Layout);
        Float2 size = FloatSizeFrom(panel);
        Rectangle bounds = FloatBoundsAt(
            query.Local, size, new Float2(CoreMath.Min(60.0f, size.X * 0.25f), 14.0f));
        DockOutcome refused = after.Float(panel, bounds);
        if (!refused.Ok)
        {
            HidePreview();
            query.Refuse(refused.Refused);
            return;
        }

        query.Accept(DropEffect.Move);
        m_floatPanel = panel;
        ShowFloatPreview(bounds);
    }

    protected override void OnDragLeave(DragEvent e)
    {
        HidePreview();
        m_moving = Docking.NoDock;
    }

    protected override void OnDrop(DragEvent e)
    {
        DockSurfaceId moving = m_moving;
        if (moving != Docking.NoDock)
        {
            m_moving = Docking.NoDock;
            DockFloat? window = FloatOf(moving);
            if (window != null)
            {
                // Where it was let go.
                NoteArrangedInternal(window);
            }

            return;
        }

        string panel = m_floatPanel;
        DockNodeId stack = m_floatStack;

        // Its own window, where the preview was.
        Rectangle bounds = OnScreen(m_previewBounds);
        HidePreview();
        if (m_controller == null)
        {
            return;
        }

        if (stack != Docking.NoDock)
        {
            _ = m_controller.Edit(layout => layout.FloatStack(stack, bounds));
        }
        else if (panel.Length != 0)
        {
            _ = m_controller.Edit(layout => layout.Float(panel, bounds));
        }
    }

    /// Its windows close with it, and its dock spaces leave the controller's views (what the
    /// Beef's destructor did).
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            if (m_windows != null)
            {
                EndFloats();
            }

            m_controller?.RemoveView(this);
            m_controller = null;
        }

        base.Dispose(disposing);
    }

    // A dock space of the area places its floats as the area does.
    private void Placing(DockSpace space)
    {
        space.SetFloatPlacer(FloatBoundsFor);
        space.Surroundings = this;
        space.SetOnDraggedOutside(FloatOutside);
    }

    // The dock spaces of its floats, in the area or in windows of their own, as they were made,
    // appended to `outSpaces`.
    private void FloatSpaces(List<DockSpace> outSpaces)
    {
        foreach (DockFloat window in m_floats)
        {
            outSpaces.Add(window.Space);
        }

        foreach (OsFloat shown in m_osFloats)
        {
            outSpaces.Add(shown.Space);
        }
    }

    private OsFloat? OsFloatOf(DockSurfaceId surface)
    {
        foreach (OsFloat shown in m_osFloats)
        {
            if (shown.Surface == surface)
            {
                return shown;
            }
        }

        return null;
    }

    // Bounds in the area made the screen's when its floats are windows of their own (where the
    // screen is not known, of their size where the system puts them).
    private Rectangle OnScreen(Rectangle bounds)
    {
        if (m_windows == null)
        {
            return bounds;
        }

        if (m_windows.ToScreen(this, new Float2(bounds.X, bounds.Y), out Float2 screen))
        {
            return new Rectangle(screen.X, screen.Y, bounds.Width, bounds.Height);
        }

        return new Rectangle(0.0f, 0.0f, bounds.Width, bounds.Height);
    }

    // Every float ended, in the area or its window (the layout keeps the surfaces).
    private void EndFloats()
    {
        foreach (DockFloat window in m_floats)
        {
            window.Space.StopShowing();
            window.RemoveFromParent();
        }

        m_floats.Clear();
        while (m_osFloats.Count != 0)
        {
            OsFloat gone = m_osFloats[^1];
            m_osFloats.RemoveAt(m_osFloats.Count - 1);
            m_windows!.Close(gone.Surface);
            gone.Space.StopShowing();
        }
    }

    // Each floating surface in a window of its own: made for a surface that came, closed for one
    // that went, retitled and placed as the layout has it. A window that cannot be opened takes
    // the area back to floats in it.
    private void ShowWindows(DockLayout layout)
    {
        for (int i = m_osFloats.Count; i > 0; i--)
        {
            if (layout.FindSurface(m_osFloats[i - 1].Surface) != null)
            {
                continue;
            }

            OsFloat gone = m_osFloats[i - 1];
            m_osFloats.RemoveAt(i - 1);
            m_windows!.Close(gone.Surface);
            gone.Space.StopShowing();
        }

        int cascade = 0;
        List<DockSurfaceId> floating = [];
        foreach (DockSurface surface in layout.Surfaces)
        {
            if (surface.Kind == DockSurfaceKind.Floating)
            {
                floating.Add(surface.Id);
            }
        }

        foreach (DockSurfaceId surfaceId in floating)
        {
            cascade++;
            DockSurface? surface = layout.FindSurface(surfaceId);
            if (surface == null)
            {
                continue;
            }

            Rectangle bounds = surface.Bounds;
            if ((bounds.Width <= 0.0f) || (bounds.Height <= 0.0f))
            {
                // None of its own: a cascade from the area's top left, on the screen.
                float step = 40.0f + (28.0f * (cascade - 1));
                bounds = OnScreen(new Rectangle(step, step, FloatSize.X, FloatSize.Y));
                m_controller!.NoteSurfaceBounds(surfaceId, bounds);
            }

            string title = TitleOf(m_controller!.Layout, surfaceId);
            OsFloat? shown = OsFloatOf(surfaceId);
            if (shown != null)
            {
                if (!string.Equals(shown.Title, title, StringComparison.Ordinal))
                {
                    shown.Title = title;
                    m_windows!.SetTitle(surfaceId, title);
                }

                Rectangle was = shown.Placed;
                if ((was.X != bounds.X) || (was.Y != bounds.Y) || (was.Width != bounds.Width)
                    || (was.Height != bounds.Height))
                {
                    shown.Placed = bounds;
                    m_windows!.Place(surfaceId, bounds);
                }

                continue;
            }

            Panel content = new Panel();
            content.AddClass("dock-window");
            content.EditLayoutStyle(s =>
            {
                s.Width = LayoutLength.Percent(100.0f);
                s.Height = LayoutLength.Percent(100.0f);
            });

            DockSpace space = new DockSpace();
            space.EditLayoutStyle(s =>
            {
                s.Width = LayoutLength.Percent(100.0f);
                s.Height = LayoutLength.Percent(100.0f);
            });

            content.AddChild(space);
            OsFloat made = new OsFloat
            {
                Surface = surfaceId,
                Title = title,
                Placed = bounds,
                Content = content,
                Space = space,
            };

            Placing(made.Space);
            made.Space.Show(m_controller, surfaceId);
            m_osFloats.Add(made);
            if (!m_windows!.Open(surfaceId, made.Content, bounds, title))
            {
                m_osFloats.RemoveAt(m_osFloats.Count - 1);
                made.Space.StopShowing();

                // No window of its own: the floats in the area, all of them.
                SetWindows(null);
                return;
            }
        }
    }

    // A panel or a stack let go outside every window: floated there, in a window of its own, its
    // title bar under the pointer (where the pointer is not known, where the system puts it).
    private void FloatOutside(DockDragged dragged, DragResult result)
    {
        if ((m_windows == null) || (m_controller == null) || dragged.IsSurface)
        {
            // In the area, outside it is nowhere.
            return;
        }

        DockLayout layout = m_controller.Layout;
        string first = dragged.Panel;
        if (dragged.IsStack)
        {
            DockNode? node = layout.FindNode(dragged.Stack);
            if ((node != null) && (node.Panels.Count != 0))
            {
                first = node.Panels[0];
            }
        }

        Float2 size = (first.Length == 0) ? FloatSizeOf(FloatSize) : FloatSizeFrom(first);
        Rectangle bounds = result.ScreenKnown
            ? new Rectangle(
                result.Screen.X - CoreMath.Min(60.0f, size.X * 0.25f),
                result.Screen.Y - 14.0f,
                size.X,
                size.Y)
            : new Rectangle(0.0f, 0.0f, size.X, size.Y);
        DockDragged moving = new DockDragged();
        moving.Set(dragged);
        if (moving.IsStack)
        {
            _ = m_controller.Edit(edit => edit.FloatStack(moving.Stack, bounds));
        }
        else
        {
            _ = m_controller.Edit(edit => edit.Float(moving.Panel, bounds));
        }
    }

    private DockFloat? FloatShowing(DockSpace space)
    {
        foreach (DockFloat window in m_floats)
        {
            if (window.Space == space)
            {
                return window;
            }
        }

        return null;
    }

    // The stack the focus is in noted as its surface's last, for the focus to come back to.
    private void NoteFocusedStack()
    {
        DockSpace? focused = (m_main.FocusedStack != Docking.NoDock) ? m_main : null;
        List<DockSpace> spaces = [];
        FloatSpaces(spaces);
        foreach (DockSpace space in spaces)
        {
            if ((focused == null) && (space.FocusedStack != Docking.NoDock))
            {
                focused = space;
            }
        }

        if (focused == null)
        {
            return;
        }

        DockSurfaceId surface = focused.Surface;
        for (int i = 0; i < m_lastFocused.Count; i++)
        {
            if (m_lastFocused[i].Surface == surface)
            {
                m_lastFocused[i] = new LastFocused(surface, focused.FocusedStack);
                return;
            }
        }

        m_lastFocused.Add(new LastFocused(surface, focused.FocusedStack));
    }

    private DockNodeId LastFocusedIn(DockSurfaceId surface)
    {
        foreach (LastFocused last in m_lastFocused)
        {
            if (last.Surface == surface)
            {
                return last.Stack;
            }
        }

        return Docking.NoDock;
    }

    private DockSpace? SpaceOf(string panel)
    {
        if (m_main.PageOf(panel) != null)
        {
            return m_main;
        }

        List<DockSpace> spaces = [];
        FloatSpaces(spaces);
        foreach (DockSpace space in spaces)
        {
            if (space.PageOf(panel) != null)
            {
                return space;
            }
        }

        return null;
    }

    // A float's size from what it came from: no larger than most of the area, no smaller than a
    // window can be used at.
    private Float2 FloatSizeOf(Float2 from)
    {
        Float2 room = Size;
        return new Float2(
            CoreMath.Clamp(from.X, 200.0f, CoreMath.Max(200.0f, room.X * 0.7f)),
            CoreMath.Clamp(from.Y, 140.0f, CoreMath.Max(140.0f, room.Y * 0.7f)));
    }

    private Float2 FloatSizeFrom(string panel)
    {
        DockSpace? space = SpaceOf(panel);
        UIWidget? stack = space?.WidgetOf(m_controller!.Layout.StackOf(panel));
        return FloatSizeOf((stack != null) ? stack.Size : FloatSize);
    }

    // The float's preview at `bounds`, over everything.
    private void ShowFloatPreview(Rectangle bounds)
    {
        m_previewBounds = bounds;
        m_preview.Visible = true;
        m_preview.ToFront();
        RequestLayout();
    }

    private void HidePreview()
    {
        m_floatPanel = string.Empty;
        m_floatStack = Docking.NoDock;
        if (m_preview.Visible)
        {
            m_preview.Visible = false;
        }
    }

    // Its first stack's panel shown, and how many more it holds.
    private string TitleOf(DockLayout layout, DockSurfaceId surface)
    {
        int count = 0;
        string first = string.Empty;
        foreach (DockNode node in layout.Nodes)
        {
            if (!node.IsStack || (layout.SurfaceOf(node.Id) != surface))
            {
                continue;
            }

            if ((first.Length == 0) && (node.Panels.Count != 0))
            {
                first = node.Panels[CoreMath.Min((int)node.Active, node.Panels.Count - 1)];
            }

            count += node.Panels.Count;
        }

        DockPanelDescription? description = m_controller!.Describe(first);
        string title = ((description != null) && (description.Title.Length != 0))
            ? description.Title
            : first;
        return (count > 1)
            ? title + string.Create(CultureInfo.InvariantCulture, $" +{count - 1}")
            : title;
    }
}
