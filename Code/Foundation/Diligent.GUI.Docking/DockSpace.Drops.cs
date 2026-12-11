using System;
using System.Collections.Generic;
using Diligent.Core;
using CoreMath = Diligent.Core.Math;

namespace Diligent.GUI;

// A DockSpace's drops: what a drag carries, what a point over it means, the offer tried on a copy
// of the layout, and the preview of where what it carries would stand.
public partial class DockSpace
{
    /// How far into a stack its edge band reaches (a third of it at most); the sheet's
    /// `edge-band`, the theme's `--dock-edge`.
    [GuiProperty("edge-band")]
    public float EdgeBand
    {
        get => m_edgeBand;
        set => m_edgeBand = CoreMath.Max(0.0f, value);
    }

    /// How far into the surface its own edge band reaches (`surface-band`,
    /// `--dock-surface-edge`); over a strip along the edge, its outer third (the rest is the
    /// strip's).
    [GuiProperty("surface-band")]
    public float SurfaceBand
    {
        get => m_surfaceBand;
        set => m_surfaceBand = CoreMath.Max(0.0f, value);
    }

    /// What a tab torn out of its stack leaves while it is dragged (`torn-tab`, the theme's
    /// `--dock-torn-tab`): `dim` (the default), it stays where it is, dimmed; `close`, its strip
    /// closing up and its stack showing a neighbour's panel. Nothing moves in the layout until the
    /// drop, and a drag that ends without one shows the stack as it was. A stack's only tab, or a
    /// tab picked up from the keyboard (the focus stays on it), is dimmed either way.
    public DockTornTab TornTab
    {
        get => m_tornTab;
        set => m_tornTab = value;
    }

    /// "dim" or "close" (a sheet's `torn-tab`).
    [GuiProperty("torn-tab")]
    public string TornTabName
    {
        get => (m_tornTab == DockTornTab.Close) ? "close" : "dim";
        set => m_tornTab = string.Equals(value, "close", StringComparison.Ordinal)
            ? DockTornTab.Close
            : DockTornTab.Dim;
    }

    /// The docked panel a drag carries (a torn-out tab of a page some view of the controller
    /// shows); null for anything else.
    public string? DraggedPanel(DragPayload payload)
    {
        ArgumentNullException.ThrowIfNull(payload);

        if ((m_controller == null) || !string.Equals(payload.Type, "gui/tab",
            StringComparison.Ordinal))
        {
            return null;
        }

        Tab? tab = TabBar.DraggedTab(payload);
        Node? page = tab?.Page;
        return (page != null) ? m_controller.PanelShownBy(page) : null;
    }

    /// The floating surface a drag carries whole (a float dragged by its title); NoDock for
    /// anything else.
    public DockSurfaceId DraggedSurface(DragPayload payload)
    {
        ArgumentNullException.ThrowIfNull(payload);

        if ((m_controller == null)
            || !string.Equals(payload.Type, Docking.DockSurfaceDragType,
                StringComparison.Ordinal)
            || (payload.Value is not ulong id))
        {
            return Docking.NoDock;
        }

        DockSurface? surface = m_controller.Layout.FindSurface((DockSurfaceId)id);
        return ((surface != null) && (surface.Kind == DockSurfaceKind.Floating))
            ? surface.Id
            : Docking.NoDock;
    }

    /// The stack a drag carries whole (its strip's grip dragged); NoDock for anything else.
    public DockNodeId DraggedStack(DragPayload payload)
    {
        ArgumentNullException.ThrowIfNull(payload);

        if ((m_controller == null)
            || !string.Equals(payload.Type, Docking.DockStackDragType, StringComparison.Ordinal)
            || (payload.Value is not ulong id))
        {
            return Docking.NoDock;
        }

        DockNode? stack = m_controller.Layout.FindNode((DockNodeId)id);
        return ((stack != null) && stack.IsStack) ? stack.Id : Docking.NoDock;
    }

    /// What a dock drag carries (a panel, a floating surface or a stack), into `outDragged`; false
    /// for any other drag.
    public bool Dragged(DragPayload payload, DockDragged outDragged)
    {
        ArgumentNullException.ThrowIfNull(outDragged);

        outDragged.Clear();
        string? panel = DraggedPanel(payload);
        if (panel != null)
        {
            outDragged.Panel = panel;
            return true;
        }

        DockNodeId stack = DraggedStack(payload);
        if (stack != Docking.NoDock)
        {
            outDragged.Stack = stack;
            return true;
        }

        outDragged.Surface = DraggedSurface(payload);
        return outDragged.Surface != Docking.NoDock;
    }

    /// The drop a point means (in this widget's space), over `stack` (NoDock: over none): the
    /// surface's edge within its band, else the stack's edge within its band, else its middle;
    /// false when it means none.
    public bool DropAt(Float2 at, DockNodeId stack, out DockDrop drop, float surfaceShare = 1.0f)
    {
        drop = DockDrop.Create();
        Rect bounds = ScreenBounds;
        float w = bounds.Width;
        float h = bounds.Height;
        if (NearestEdge(
            at,
            new Rect(0.0f, 0.0f, w, h),
            CoreMath.Min(m_surfaceBand, CoreMath.Min(w, h) / 3.0f) * surfaceShare,
            out DockSide side))
        {
            drop = new DockDrop(DockDropKind.Edge, Docking.NoDock, m_surface, -1, side);
            return true;
        }

        UIWidget? widget = (stack != Docking.NoDock) ? WidgetOf(stack) : null;
        if (widget == null)
        {
            return false;
        }

        Rect sb = widget.ScreenBounds;
        Rect r = new Rect(sb.X - bounds.X, sb.Y - bounds.Y, sb.Width, sb.Height);
        drop = NearestEdge(
            at, r, CoreMath.Min(m_edgeBand, CoreMath.Min(r.Width, r.Height) / 3.0f), out side)
            ? new DockDrop(DockDropKind.Beside, stack, Docking.NoDock, -1, side)
            : new DockDrop(DockDropKind.Middle, stack, Docking.NoDock, -1, DockSide.Start);
        return true;
    }

    /// Where the preview of the drop being offered stands (this widget's space); false when none
    /// shows.
    public bool GetPreviewBounds(out Rect outBounds)
    {
        outBounds = default;
        if ((m_preview == null) || !m_preview.Visible)
        {
            return false;
        }

        outBounds = m_previewBounds;
        return true;
    }

    protected override void OnDragQuery(DropQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);

        // Reached over a separator, or past a stack that left it the surface's band.
        DockDragged dragged = new DockDragged();
        if (Dragged(query.Payload, dragged) && !query.FromKeyboard && !AsksToFloat(query)
            && DropAt(query.Local, Docking.NoDock, out DockDrop drop))
        {
            OfferInternal(this, query, dragged, drop);
        }
    }

    protected override void OnDragLeave(DragEvent e) => WithdrawInternal(this);

    protected override void OnDrop(DragEvent e) => TakeOfferInternal(this);

    // A point in `node`'s space, in this widget's.
    internal Float2 FromNodeInternal(Node node, Float2 local)
    {
        Rect space = ScreenBounds;
        Rect from = node.ScreenBounds;
        return new Float2(local.X + from.X - space.X, local.Y + from.Y - space.Y);
    }

    // A drop offered by `owner` (a stack, its strip, or this widget): tried on a copy of the
    // layout, refused with the layout's reason, or accepted with the preview where the panel would
    // be.
    internal void OfferInternal(Node owner, DropQuery query, DockDragged dragged, DockDrop drop)
    {
        DockLayout after = new DockLayout();
        after.Set(m_controller!.Layout);
        List<string> panels = [];

        // Where they are now.
        Docking.PanelsOf(after, dragged, panels);
        DockOutcome outcome = Docking.ApplyDrop(after, dragged, drop);
        m_offerOwner = owner;
        if (!outcome.Ok)
        {
            m_offerValid = false;
            m_offerDragged.Clear();
            query.Refuse(outcome.Refused);
            HidePreview();
            return;
        }

        query.Accept(DropEffect.Move);
        m_offerDragged.Set(dragged);
        m_offerDrop = drop;
        m_offerValid = true;

        // Where what it carries would stand: its stacks' bounds together, in this surface.
        Rect at = default;
        bool any = false;
        foreach (string panel in panels)
        {
            if (!BoundsIn(after, after.StackOf(panel), out Rect each))
            {
                continue;
            }

            if (!any)
            {
                at = each;
            }
            else
            {
                float right = CoreMath.Max(at.X + at.Width, each.X + each.Width);
                float bottom = CoreMath.Max(at.Y + at.Height, each.Y + each.Height);
                at.X = CoreMath.Min(at.X, each.X);
                at.Y = CoreMath.Min(at.Y, each.Y);
                at.Width = right - at.X;
                at.Height = bottom - at.Y;
            }

            any = true;
        }

        if (any)
        {
            ShowPreview(at);
        }
        else
        {
            // It would go to another surface.
            HidePreview();
        }
    }

    internal void WithdrawInternal(Node owner)
    {
        if (m_offerOwner != owner)
        {
            // Another took the drag over already.
            return;
        }

        m_offerOwner = null;
        m_offerValid = false;
        m_offerDragged.Clear();
        HidePreview();
    }

    internal void TakeOfferInternal(Node owner)
    {
        bool valid = (m_offerOwner == owner) && m_offerValid;
        DockDragged dragged = new DockDragged();
        dragged.Set(m_offerDragged);
        DockDrop drop = m_offerDrop;
        m_offerOwner = null;
        m_offerValid = false;
        m_offerDragged.Clear();
        HidePreview();
        if (valid && (m_controller != null))
        {
            _ = m_controller.Edit(layout => Docking.ApplyDrop(layout, dragged, drop));
        }

        // A stack carried by its grip is dimmed while it goes; dropped, it is shown again where
        // the drop left it. Moved, its widgets left the tree and came back, and its grip may never
        // hear the drag end.
        if (dragged.IsStack)
        {
            WidgetOf(dragged.Stack)?.RemoveClass("dock-torn");
        }
    }

    // The side of `r` whose band of `band` holds `at`, nearest first; false when none does.
    private bool NearestEdge(Float2 at, Rect r, float band, out DockSide side)
    {
        side = DockSide.Start;
        if ((band <= 0.0f) || (at.X < r.X) || (at.Y < r.Y) || (at.X > r.X + r.Width)
            || (at.Y > r.Y + r.Height))
        {
            return false;
        }

        float left = at.X - r.X;
        float right = r.X + r.Width - at.X;
        float top = at.Y - r.Y;
        float bottom = r.Y + r.Height - at.Y;
        float nearest = CoreMath.Min(
            CoreMath.Min(left, right), CoreMath.Min(top, bottom));
        if (nearest > band)
        {
            return false;
        }

        bool rtl = IsRightToLeft;
        if (nearest == left)
        {
            side = rtl ? DockSide.End : DockSide.Start;
        }
        else if (nearest == right)
        {
            side = rtl ? DockSide.Start : DockSide.End;
        }
        else
        {
            side = (nearest == top) ? DockSide.Top : DockSide.Bottom;
        }

        return true;
    }

    // Where `node` stands in `layout`'s surface as this widget would show it: the shares of each
    // split from its root (the separators' room left out).
    private bool BoundsIn(DockLayout layout, DockNodeId node, out Rect outBounds)
    {
        outBounds = default;
        DockSurface? surface = layout.FindSurface(m_surface);
        if ((surface == null) || (node == Docking.NoDock)
            || (layout.SurfaceOf(node) != m_surface))
        {
            return false;
        }

        Rect bounds = ScreenBounds;
        Rect whole = new Rect(0.0f, 0.0f, bounds.Width, bounds.Height);
        if (surface.Maximized != Docking.NoDock)
        {
            outBounds = whole;
            return node == surface.Maximized;
        }

        return BoundsUnder(layout, surface.Root, node, whole, out outBounds);
    }

    private bool BoundsUnder(DockLayout layout, DockNodeId at, DockNodeId node, Rect r,
        out Rect outBounds)
    {
        outBounds = default;
        if (at == node)
        {
            outBounds = r;
            return true;
        }

        DockNode? split = layout.FindNode(at);
        if ((split == null) || split.IsStack)
        {
            return false;
        }

        bool vertical = split.Axis == DockAxis.Vertical;
        bool mirrored = !vertical && IsRightToLeft;
        float extent = vertical ? r.Height : r.Width;
        float from = 0.0f;
        for (int i = 0; i < split.Children.Count; i++)
        {
            float size = extent * split.Weights[i];
            Rect part = r;
            if (vertical)
            {
                part.Y = r.Y + from;
                part.Height = size;
            }
            else
            {
                part.X = mirrored ? (r.X + r.Width - from - size) : (r.X + from);
                part.Width = size;
            }

            if (BoundsUnder(layout, split.Children[i], node, part, out outBounds))
            {
                return true;
            }

            from += size;
        }

        return false;
    }

    private void ShowPreview(Rect at)
    {
        if (m_preview == null)
        {
            m_preview = new Panel();
            m_preview.AddClass("dock-preview");

            // The drag sees what is under it.
            m_preview.HitTestVisible = false;
            AddChild(m_preview);
        }

        m_previewBounds = at;
        m_preview.EditLayoutStyle(s =>
        {
            // Position is the layout enum here, not the Node's own point of that name.
            s.Placement = Diligent.GUI.Position.Absolute;
            s.Left = LayoutLength.Px(at.X);
            s.Top = LayoutLength.Px(at.Y);
            s.Width = LayoutLength.Px(at.Width);
            s.Height = LayoutLength.Px(at.Height);
        });

        m_preview.Visible = true;
    }

    private void HidePreview()
    {
        if (m_preview != null)
        {
            m_preview.Visible = false;
        }
    }
}
