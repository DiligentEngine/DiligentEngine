using System;
using System.Collections.Generic;
using Diligent.Core;
using CoreMath = Diligent.Core.Math;
using GraphId = System.UInt64;

namespace Diligent.GUI;

// The graph view's layout (the nodes and frames in view, made and placed) and its gestures: the
// moves, the box, the pan, the links, a frame's resize, the keys and the menus.

public partial class GraphView
{
    public override void OnLayout()
    {
        Dictionary<GraphId, GraphNodeWidget> live = [];
        Dictionary<GraphId, Float2> sizes = [];
        List<GraphId> order = [];

        // Made only to be measured.
        List<GraphNodeWidget> unseen = [];
        if (m_source != null)
        {
            PaintOrder(order);
        }

        Rect box = ContentBounds;
        Rect reach = new Rect(
            box.X - ViewMargin,
            box.Y - ViewMargin,
            box.Width + (2.0f * ViewMargin),
            box.Height + (2.0f * ViewMargin));
        int index = 0;

        // The frames first, under the nodes; few, each made while it is in the graph.
        {
            List<GraphFrameInfo> frames = [];
            m_source?.GetFrames(frames);
            Dictionary<GraphId, GraphFrameWidget> made = [];
            foreach (GraphFrameInfo frame in frames)
            {
                if (!m_frameWidgets.Remove(frame.Id, out GraphFrameWidget? widget))
                {
                    widget = new GraphFrameWidget();
                    widget.SetOnCommitted(EditFrameText);
                    AddChild(widget);
                }

                widget.Show(frame);
                widget.IsSelected = Holds(m_selectedFrames, frame.Id);
                Rect at = FrameRect(frame.Id);
                widget.Arrange(
                    new Rect(at.X, at.Y, at.Width / m_zoom, at.Height / m_zoom));
                if ((widget.Scale.X != m_zoom) || (widget.Scale.Y != m_zoom))
                {
                    widget.Scale = new Float2(m_zoom, m_zoom);
                }

                if ((index < ChildCount) && (GetChildAt(index) != widget))
                {
                    SetChildIndex(widget, index);
                }

                index++;
                made[frame.Id] = widget;
            }

            foreach (GraphFrameWidget gone in m_frameWidgets.Values)
            {
                RemoveChild(gone);
            }

            m_frameWidgets = made;
        }

        foreach (GraphId id in order)
        {
            GraphNodeInfo info = m_source!.GetNode(id)!;
            bool known = m_sizes.TryGetValue(id, out Float2 knownSize);
            Float2 at = GraphToView(info.Position);
            Float2 guess = known ? knownSize : EstimatedNodeSize();
            bool inView = reach.Intersects(
                new Rect(at.X, at.Y, guess.X * m_zoom, guess.Y * m_zoom));
            if (!inView && known)
            {
                sizes[id] = knownSize;
                continue;
            }

            if (!m_live.Remove(id, out GraphNodeWidget? widget))
            {
                widget = TakeWidget();
                if (widget.Parent != this)
                {
                    AddChild(widget);
                }
            }

            widget.Show(info);
            widget.IsSelected = Holds(m_selection, id);
            widget.IsHighlighted = Holds(m_highlightedNodes, id);
            // `new LayoutConstraints()`, not `default`: the Beef's `LayoutConstraints()` is
            // unbounded, and a C# default struct would measure every node into no room at all.
            Float2 size = widget.Measure(new LayoutConstraints());
            sizes[id] = size;
            widget.Arrange(new Rect(at.X, at.Y, size.X, size.Y));

            // The pins' places, kept for the links.
            for (int i = 0; i < widget.PinRowCount; i++)
            {
                GraphPinRow row = widget.PinRowAt(i);
                if (widget.PinPoint(row.PinId, out Float2 offset))
                {
                    m_pins[row.PinId] = new PinPlace(
                        id, offset, row.PinDirection, row.TypeColor);
                }
            }

            if ((widget.Scale.X != m_zoom) || (widget.Scale.Y != m_zoom))
            {
                widget.Scale = new Float2(m_zoom, m_zoom);
            }

            if ((index < ChildCount) && (GetChildAt(index) != widget))
            {
                // Drawn in the paint order.
                SetChildIndex(widget, index);
            }

            index++;
            if (!reach.Intersects(
                new Rect(at.X, at.Y, size.X * m_zoom, size.Y * m_zoom)))
            {
                unseen.Add(widget);
            }

            live[id] = widget;
        }

        // Those that left the view (or the graph) go back to the pool, as do those made only to be
        // measured.
        foreach (GraphNodeWidget gone in m_live.Values)
        {
            RemoveChild(gone);
            m_pool.Add(gone);
        }

        foreach (GraphNodeWidget widget in unseen)
        {
            if (live.Remove(widget.NodeId, out GraphNodeWidget? held))
            {
                RemoveChild(held);
                m_pool.Add(held);
            }
        }

        m_live = live;
        m_sizes = sizes;

        // Those of nodes gone go.
        Dictionary<GraphId, PinPlace> pins = [];
        foreach (KeyValuePair<GraphId, PinPlace> entry in m_pins)
        {
            if (m_sizes.ContainsKey(entry.Value.Node))
            {
                pins[entry.Key] = entry.Value;
            }
        }

        m_pins = pins;
        ShowLinkStates();
        if (m_fitting)
        {
            // Every node measured now; laid out again where that moves them.
            Frame(false);
        }
    }

    public override Cursor CursorNow
    {
        get
        {
            if (m_drag == Drag.Pan)
            {
                return Cursor.Grabbing;
            }

            byte edges = (m_drag == Drag.Resize) ? m_resizeEdges : (byte)0;
            if ((m_drag == Drag.None) && m_pointerInside && !m_readOnly
                && (HitNode(m_pointer) == 0) && (HitLink(m_pointer) == 0))
            {
                _ = HitFrame(m_pointer, out edges, out _);
            }

            bool horizontal = (edges & (EdgeLeftBit | EdgeRightBit)) != 0;
            bool vertical = (edges & (EdgeTopBit | EdgeBottomBit)) != 0;
            if (horizontal && vertical)
            {
                bool falling = ((edges & EdgeLeftBit) != 0)
                    ? ((edges & EdgeTopBit) != 0)
                    : ((edges & EdgeBottomBit) != 0);
                return falling ? Cursor.NwseResize : Cursor.NeswResize;
            }

            if (horizontal)
            {
                return Cursor.EwResize;
            }

            if (vertical)
            {
                return Cursor.NsResize;
            }

            return base.CursorNow;
        }
    }

    private float PinReach =>
        CoreMath.Max(PinReachLeast, (GraphNodeWidget.PinRadius + 3.0f) * m_zoom);

    protected override void OnMouseDown(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if ((m_source == null)
            || ((m_drag != Drag.None) && !((m_drag == Drag.Link) && m_sticky)))
        {
            return;
        }

        // The canvas is the user's now.
        m_fitting = false;

        // Events come in screen space.
        Float2 local = ConvertToNodeSpace(e.Position);
        if (e.Button == MouseButton.Middle)
        {
            e.Handled = true;
            m_drag = Drag.Pan;
            m_pressAt = local;
            m_panFrom = m_pan;
            CapturePointer();
            return;
        }

        if ((m_drag == Drag.Link) && m_sticky)
        {
            // A link begun from a menu: a click ends it.
            e.Handled = true;
            LinkTo(local);
            EndLink(e.Button == MouseButton.Left);
            return;
        }

        if (e.Button != MouseButton.Left)
        {
            return;
        }

        e.Handled = true;
        RequestFocus();
        m_pressAt = local;
        m_boxTo = local;
        m_additive = (e.Modifiers & (Events.KeyModShift | Events.KeyModCtrl)) != 0;
        if (!m_readOnly && BeginLink(local))
        {
            CapturePointer();
            return;
        }

        GraphId hit = HitNode(local);
        if ((hit != 0) && (e.ClickCount == 2) && !m_additive)
        {
            SelectOnly(hit);
            m_onNodeDoubleClick?.Invoke(hit);
            return;
        }

        GraphId link = (hit == 0) ? HitLink(local) : 0;
        byte edges = 0;
        bool header = false;
        GraphId frame = ((hit == 0) && (link == 0))
            ? HitFrame(local, out edges, out header)
            : 0;
        if (!m_additive)
        {
            ReselectLinks([]);
        }

        m_pressed = 0;
        m_pressedFrame = 0;
        if (hit != 0)
        {
            m_pressed = hit;
            if (!m_additive && !IsNodeSelected(hit))
            {
                ReselectFrames([]);
            }

            if (m_additive)
            {
                Toggle(hit);
            }
            else if (!IsNodeSelected(hit))
            {
                SelectOnly(hit);
            }

            m_drag = IsNodeSelected(hit) ? Drag.Pending : Drag.None;
        }
        else if ((frame != 0) && (edges != 0) && !m_readOnly)
        {
            if (!m_additive)
            {
                SelectOnly(0);
                GraphId[] only = [frame];
                SetSelectedFrames(only);
            }

            GraphFrameInfo info = new GraphFrameInfo();
            _ = FindFrame(frame, info);
            m_resizeFrame = frame;
            m_resizeEdges = edges;
            m_resizeFrom = new Rect(
                info.Position.X, info.Position.Y, info.Size.X, info.Size.Y);
            m_resizeTo = m_resizeFrom;
            m_drag = Drag.Resize;
        }
        else if ((frame != 0) && header)
        {
            m_pressedFrame = frame;
            if (m_additive)
            {
                List<GraphId> next = [];
                next.AddRange(m_selectedFrames);
                if (Holds(next, frame))
                {
                    for (int i = 0; i < next.Count; i++)
                    {
                        if (next[i] == frame)
                        {
                            next.RemoveAt(i);
                            break;
                        }
                    }
                }
                else
                {
                    next.Add(frame);
                }

                ReselectFrames(next);
            }
            else if (!IsFrameSelected(frame))
            {
                SelectOnly(0);
                GraphId[] only = [frame];
                SetSelectedFrames(only);
            }

            m_drag = IsFrameSelected(frame) ? Drag.Pending : Drag.None;
        }
        else if (link != 0)
        {
            if (!m_additive)
            {
                SelectOnly(0);
            }

            List<GraphId> next = [];
            next.AddRange(m_selectedLinks);
            if (Holds(next, link))
            {
                for (int i = 0; i < next.Count; i++)
                {
                    if (next[i] == link)
                    {
                        next.RemoveAt(i);
                        break;
                    }
                }
            }
            else
            {
                next.Add(link);
            }

            ReselectLinks(next);
            m_drag = Drag.None;
        }
        else
        {
            if (!m_additive)
            {
                SelectOnly(0);
                ReselectFrames([]);
            }

            m_boxBase.Clear();
            m_boxBase.AddRange(m_selection);
            m_frameBoxBase.Clear();
            m_frameBoxBase.AddRange(m_selectedFrames);
            m_drag = Drag.Box;
        }

        if ((link != 0) && !m_additive)
        {
            ReselectFrames([]);
        }

        if (m_drag != Drag.None)
        {
            CapturePointer();
        }
    }

    protected override void OnMouseMove(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        Float2 local = ConvertToNodeSpace(e.Position);
        m_pointer = local;
        m_pointerInside = true;
        if ((m_drag == Drag.None) || (m_source == null))
        {
            return;
        }

        switch (m_drag)
        {
            case Drag.Pending:
                if ((CoreMath.Abs(local.X - m_pressAt.X) < DragThreshold)
                    && (CoreMath.Abs(local.Y - m_pressAt.Y) < DragThreshold))
                {
                    return;
                }

                if (m_readOnly)
                {
                    return;
                }

                m_drag = Drag.Nodes;
                BeginMove();
                MoveTo(local);
                break;

            case Drag.Nodes:
                MoveTo(local);
                break;

            case Drag.Box:
                {
                    m_boxTo = local;
                    Rect area = new Rect(
                        CoreMath.Min(m_pressAt.X, local.X),
                        CoreMath.Min(m_pressAt.Y, local.Y),
                        CoreMath.Abs(local.X - m_pressAt.X),
                        CoreMath.Abs(local.Y - m_pressAt.Y));
                    List<GraphId> next = [];
                    next.AddRange(m_boxBase);
                    List<GraphId> ids = [];
                    m_source.GetNodes(ids);
                    foreach (GraphId id in ids)
                    {
                        if (!Holds(next, id) && area.Intersects(NodeRect(id)))
                        {
                            next.Add(id);
                        }
                    }

                    Reselect(next);

                    // A frame wholly inside.
                    List<GraphId> frames = [];
                    frames.AddRange(m_frameBoxBase);
                    List<GraphFrameInfo> all = [];
                    m_source.GetFrames(all);
                    foreach (GraphFrameInfo frame in all)
                    {
                        if (!Holds(frames, frame.Id)
                            && area.Contains(FrameRect(frame.Id)))
                        {
                            frames.Add(frame.Id);
                        }
                    }

                    ReselectFrames(frames);
                    Invalidate();
                    break;
                }

            case Drag.Link:
                LinkTo(local);
                break;

            case Drag.Resize:
                ResizeTo(local);
                break;

            case Drag.Pan:
                Pan = new Float2(
                    m_panFrom.X - ((local.X - m_pressAt.X) / m_zoom),
                    m_panFrom.Y - ((local.Y - m_pressAt.Y) / m_zoom));
                break;

            default:
                break;
        }
    }

    protected override void OnMouseUp(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if (m_drag == Drag.Pan)
        {
            if (e.Button == MouseButton.Middle)
            {
                m_drag = Drag.None;
                ReleasePointer();
            }

            return;
        }

        if (e.Button != MouseButton.Left)
        {
            return;
        }

        if (m_drag == Drag.Link)
        {
            if (m_sticky)
            {
                // The press that began it from a menu, or the one that ended it.
                return;
            }

            LinkTo(ConvertToNodeSpace(e.Position));
            EndLink(true);
            return;
        }

        if ((m_drag == Drag.Pending) && !m_additive)
        {
            // A click on one of several selected selects it alone.
            SelectOnly(m_pressed);
            List<GraphId> frames = [];
            if (m_pressedFrame != 0)
            {
                frames.Add(m_pressedFrame);
            }

            ReselectFrames(frames);
        }

        EndDrag(true);
    }

    protected override void OnPointerCancel(MouseEvent e)
    {
        if (m_drag == Drag.Link)
        {
            EndLink(false);
        }
        else
        {
            EndDrag(false);
        }
    }

    protected override void OnPointerCaptureLost()
    {
        // A link begun from a menu follows the pointer until a click or Escape, with no button
        // held: losing the pointer is no reason to end it. It took the pointer in the release that
        // chose the menu's item, and that release ending took it back.
        if ((m_drag == Drag.Link) && m_sticky)
        {
            return;
        }

        if (m_drag == Drag.Link)
        {
            EndLink(false);
        }
        else
        {
            EndDrag(false);
        }
    }

    protected override void OnMouseLeave(MouseEvent e) => m_pointerInside = false;

    protected override void OnKeyDown(KeyEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if (e.Target != this)
        {
            // A frame's title being edited types its own keys.
            return;
        }

        KeyCode key = (KeyCode)e.KeyCode;
        if ((key == KeyCode.Escape) && ((m_drag == Drag.Nodes) || (m_drag == Drag.Resize)))
        {
            e.Handled = true;
            EndDrag(false);
        }
        else if ((key == KeyCode.Escape) && (m_drag == Drag.Link))
        {
            e.Handled = true;
            EndLink(false);
        }
        else if ((key == KeyCode.Escape) && (e.Modifiers == 0) && (m_drag == Drag.None)
            && ((m_selection.Count != 0) || (m_selectedLinks.Count != 0)
                || (m_selectedFrames.Count != 0)))
        {
            e.Handled = true;
            Reselect([]);
            ReselectLinks([]);
            ReselectFrames([]);
        }
        else if ((e.Modifiers == 0)
            && ((key == KeyCode.Delete) || (key == KeyCode.Backspace))
            && (m_drag == Drag.None))
        {
            e.Handled = DeleteSelected();
        }
        else if ((e.Modifiers == Events.KeyModCtrl) && (key == KeyCode.C)
            && (m_drag == Drag.None))
        {
            e.Handled = CopySelected();
        }
        else if ((e.Modifiers == Events.KeyModCtrl) && (key == KeyCode.V)
            && (m_drag == Drag.None))
        {
            Rect box = ContentBounds;
            Float2 at = m_pointerInside
                ? m_pointer
                : new Float2(
                    box.X + (box.Width * 0.5f), box.Y + (box.Height * 0.5f));
            e.Handled = PasteAt(ViewToGraph(at));
        }
    }

    protected override void OnMouseWheel(WheelEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        float steps = (e.Delta.Y != 0.0f) ? e.Delta.Y : e.Delta.X;
        if (steps == 0.0f)
        {
            return;
        }

        e.Handled = true;
        SetZoom(m_zoom * CoreMath.Pow(1.15f, steps), ConvertToNodeSpace(e.Position));
    }

    protected override void OnContextMenu(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if ((m_source == null) || (m_drag != Drag.None))
        {
            return;
        }

        e.Handled = true;
        OpenMenu(ConvertToNodeSpace(e.Position), e.Position);
    }

    protected override void OnTextStyleChange()
    {
        m_text.Font = Font;
        m_text.SetFontSelection(
            FontService, GetTextStyle().FontFamily, GetTextStyle().Selection);
        m_text.Color = TextColor;
        m_text.SetAlignment(TextHAlign.Start, TextVAlign.Top);
    }

    // The pin of a made node nearest `local` within `reach`; 0 when none.
    private GraphId NearestPin(Float2 local, float reach)
    {
        GraphId best = 0;
        float bestDistance = reach * reach;
        foreach (KeyValuePair<GraphId, PinPlace> entry in m_pins)
        {
            if (!m_live.ContainsKey(entry.Value.Node))
            {
                continue;
            }

            if (!PinPoint(entry.Key, out Float2 at))
            {
                continue;
            }

            float dx = at.X - local.X;
            float dy = at.Y - local.Y;
            if (((dx * dx) + (dy * dy)) <= bestDistance)
            {
                bestDistance = (dx * dx) + (dy * dy);
                best = entry.Key;
            }
        }

        return best;
    }

    // The node whose edge `local` is just outside of (none when it is inside a node).
    private GraphId HitNodeEdge(Float2 local)
    {
        if (m_source == null)
        {
            return 0;
        }

        List<GraphId> order = [];
        PaintOrder(order);
        for (int i = order.Count - 1; i >= 0; i--)
        {
            Rect r = NodeRect(order[i]);
            if (r.Contains(local))
            {
                return 0;
            }

            if (new Rect(
                r.X - EdgeReach,
                r.Y - EdgeReach,
                r.Width + (2.0f * EdgeReach),
                r.Height + (2.0f * EdgeReach)).Contains(local))
            {
                return order[i];
            }
        }

        return 0;
    }

    // The link a drag would make ending at `target` (a pin, or a node for a node link).
    private GraphLinkInfo Candidate(GraphId target)
    {
        GraphLinkInfo link = new GraphLinkInfo
        {
            Kind = m_linkKind,
        };

        if (m_linkKind == GraphLinkKind.Nodes)
        {
            link.FromNode = m_anchorNode;
            link.ToNode = target;
            return link;
        }

        GraphId targetNode = m_pins.TryGetValue(target, out PinPlace place) ? place.Node : 0;
        if (m_anchorOutput)
        {
            link.FromNode = m_anchorNode;
            link.FromPin = m_anchorPin;
            link.ToNode = targetNode;
            link.ToPin = target;
        }
        else
        {
            link.FromNode = targetNode;
            link.FromPin = target;
            link.ToNode = m_anchorNode;
            link.ToPin = m_anchorPin;
        }

        return link;
    }

    // A copy of frame `frame`, into `outInfo`; false when there is none.
    private bool FindFrame(GraphId frame, GraphFrameInfo outInfo)
    {
        if ((m_source == null) || (frame == 0))
        {
            return false;
        }

        List<GraphFrameInfo> frames = [];
        m_source.GetFrames(frames);
        foreach (GraphFrameInfo at in frames)
        {
            if (at.Id == frame)
            {
                outInfo.Set(at);
                return true;
            }
        }

        return false;
    }

    // The topmost frame at `local`: on which of its edges, and whether on its title band.
    private GraphId HitFrame(Float2 local, out byte edges, out bool header)
    {
        edges = 0;
        header = false;
        if (m_source == null)
        {
            return 0;
        }

        List<GraphFrameInfo> frames = [];
        m_source.GetFrames(frames);
        for (int i = frames.Count - 1; i >= 0; i--)
        {
            Rect r = FrameRect(frames[i].Id);
            if (!r.Contains(local))
            {
                continue;
            }

            if (local.X < (r.X + FrameEdge))
            {
                edges |= EdgeLeftBit;
            }

            if (local.X > (r.Right - FrameEdge))
            {
                edges |= EdgeRightBit;
            }

            if (local.Y < (r.Y + FrameEdge))
            {
                edges |= EdgeTopBit;
            }

            if (local.Y > (r.Bottom - FrameEdge))
            {
                edges |= EdgeBottomBit;
            }

            GraphFrameWidget? widget = GetFrameWidget(frames[i].Id);
            float band = ((widget != null) ? widget.HeaderHeight : GraphFrameWidget.HeaderMin)
                * m_zoom;
            header = local.Y < (r.Y + band);
            return frames[i].Id;
        }

        return 0;
    }

    private void EditFrameText(GraphId frame, string text, bool body)
    {
        GraphFrameInfo info = new GraphFrameInfo();
        if (m_readOnly || !FindFrame(frame, info))
        {
            return;
        }

        if (body)
        {
            info.Body = text;
        }
        else
        {
            info.Title = text;
        }

        _ = m_source!.EditFrame(info);
    }

    private void ResizeTo(Float2 local)
    {
        float dx = (local.X - m_pressAt.X) / m_zoom;
        float dy = (local.Y - m_pressAt.Y) / m_zoom;

        float Snap(float v) =>
            m_snap ? (CoreMath.Round(v / m_gridSize) * m_gridSize) : v;

        Rect from = m_resizeFrom;
        float left = from.X;
        float top = from.Y;
        float right = from.Right;
        float bottom = from.Bottom;
        if ((m_resizeEdges & EdgeLeftBit) != 0)
        {
            left = CoreMath.Min(Snap(from.X + dx), right - FrameMinWidth);
        }

        if ((m_resizeEdges & EdgeRightBit) != 0)
        {
            right = CoreMath.Max(Snap(from.Right + dx), left + FrameMinWidth);
        }

        if ((m_resizeEdges & EdgeTopBit) != 0)
        {
            top = CoreMath.Min(Snap(from.Y + dy), bottom - FrameMinHeight);
        }

        if ((m_resizeEdges & EdgeBottomBit) != 0)
        {
            bottom = CoreMath.Max(Snap(from.Bottom + dy), top + FrameMinHeight);
        }

        m_resizeTo = new Rect(left, top, right - left, bottom - top);
        RequestLayout();
        Invalidate();
    }

    private bool BeginLink(Float2 local)
    {
        m_relinking = 0;
        m_relinkFrom = 0;
        m_target = 0;
        m_targetCheck.Clear();
        m_linkMoved = false;
        m_leftAnchor = false;
        m_linkTo = local;
        m_fits.Clear();
        GraphLinkInfo begin = default;
        GraphId pin = HitPin(local);
        if (pin != 0)
        {
            PinPlace place = m_pins[pin];
            m_linkKind = GraphLinkKind.Pins;

            // An input with a link: its end is taken (the last made), to rewire it or let it go.
            if (place.Direction == GraphPinDirection.Input)
            {
                List<GraphLinkInfo> links = [];
                m_source!.GetLinks(links);
                foreach (GraphLinkInfo link in links)
                {
                    if ((link.Kind == GraphLinkKind.Pins) && (link.ToPin == pin))
                    {
                        m_relinking = link.Id;
                        m_anchorNode = link.FromNode;
                        m_anchorPin = link.FromPin;
                    }
                }
            }

            if (m_relinking != 0)
            {
                m_relinkFrom = pin;
                m_anchorOutput = true;
            }
            else
            {
                m_anchorNode = place.Node;
                m_anchorPin = pin;
                m_anchorOutput = place.Direction == GraphPinDirection.Output;
                begin.FromNode = place.Node;
                begin.FromPin = pin;
                GraphLinkCheck first = new GraphLinkCheck();
                m_source!.CheckLink(begin, first);
                if (!first.Allowed)
                {
                    return false;
                }
            }

            // Each pin asked once: where this link may end.
            GraphLinkCheck check = new GraphLinkCheck();
            foreach (GraphId key in m_pins.Keys)
            {
                if (key == m_anchorPin)
                {
                    continue;
                }

                bool fits = key == m_relinkFrom;
                if (!fits)
                {
                    m_source!.CheckLink(Candidate(key), check);
                    fits = check.Allowed;
                }

                m_fits[key] = fits;
            }
        }
        else
        {
            GraphId node = HitNodeEdge(local);
            if (node == 0)
            {
                return false;
            }

            m_pressAt = local;
            return BeginNodeLinkFrom(node);
        }

        m_drag = Drag.Link;
        m_pressAt = local;
        ShowLinkStates();
        Invalidate();
        return true;
    }

    private bool BeginNodeLinkFrom(GraphId node)
    {
        GraphLinkInfo begin = new GraphLinkInfo
        {
            Kind = GraphLinkKind.Nodes,
            FromNode = node,
        };

        GraphLinkCheck check = new GraphLinkCheck();
        m_source!.CheckLink(begin, check);
        if (!check.Allowed)
        {
            return false;
        }

        m_linkKind = GraphLinkKind.Nodes;
        m_anchorNode = node;
        m_anchorPin = 0;
        m_anchorOutput = true;
        List<GraphId> ids = [];
        m_source.GetNodes(ids);
        foreach (GraphId id in ids)
        {
            m_source.CheckLink(Candidate(id), check);
            m_fits[id] = check.Allowed;
        }

        m_drag = Drag.Link;
        ShowLinkStates();
        Invalidate();
        return true;
    }

    private void OpenMenu(Float2 local, Float2 screen)
    {
        Node? top = RootNode;
        if (top == null)
        {
            return;
        }

        m_menu = new Menu();
        ShareTextStyle(m_menu, false);
        m_menu.SetAutoWidth(true);
        GraphId node = HitNode(local);
        GraphId link = (node == 0) ? HitLink(local) : 0;
        bool header = false;
        GraphId frame = ((node == 0) && (link == 0))
            ? HitFrame(local, out _, out header)
            : 0;
        if ((frame != 0) && header)
        {
            if (m_readOnly)
            {
                return;
            }

            if (!IsFrameSelected(frame))
            {
                SelectOnly(0);
                ReselectLinks([]);
                GraphId[] only = [frame];
                SetSelectedFrames(only);
            }

            _ = m_menu.AddItem("Rename", () => GetFrameWidget(frame)?.TitleLabel.BeginEdit());
            _ = m_menu.AddItem("Edit comment", () => GetFrameWidget(frame)?.EditBody());
            m_menu.AddSeparator();
            _ = m_menu.AddItem("Delete", () => _ = DeleteSelected());
        }
        else if (node != 0)
        {
            if (!IsNodeSelected(node))
            {
                SelectOnly(node);
                ReselectLinks([]);
            }

            _ = m_menu.AddItem("Copy", () => _ = CopySelected());
            if (!m_readOnly)
            {
                _ = m_menu.AddItem("Duplicate", () => _ = DuplicateSelected());
                bool deletable = false;
                foreach (GraphId at in m_selection)
                {
                    GraphNodeInfo? info = m_source!.GetNode(at);
                    if (info != null)
                    {
                        deletable = deletable || info.Deletable;
                    }
                }

                m_menu.AddItem("Delete", () => _ = DeleteSelected()).Enabled = deletable;
                GraphLinkInfo begin = new GraphLinkInfo
                {
                    Kind = GraphLinkKind.Nodes,
                    FromNode = node,
                };

                GraphLinkCheck check = new GraphLinkCheck();
                m_source!.CheckLink(begin, check);
                if (check.Allowed)
                {
                    _ = m_menu.AddItem("Add transition", () => _ = BeginNodeLink(node));
                }
            }

            m_menu.AddSeparator();
            _ = m_menu.AddItem("Frame selection", FrameSelection);
        }
        else if (link != 0)
        {
            if (m_readOnly)
            {
                return;
            }

            if (!IsLinkSelected(link))
            {
                SelectOnly(0);
                GraphId[] only = [link];
                SetSelectedLinks(only);
            }

            _ = m_menu.AddItem("Delete", () => _ = DeleteSelected());
        }
        else
        {
            if (!m_readOnly)
            {
                List<GraphNodeType> types = [];
                m_source!.GetNodeTypes(0, types);
                m_menu.AddItem(
                    "Add node…", () => _ = OpenNodePicker(local)).Enabled =
                    types.Count != 0;
                IClipboard? clipboard = EventDispatcher?.Clipboard;
                Float2 at = ViewToGraph(local);
                m_menu.AddItem("Paste", () => _ = PasteAt(at)).Enabled =
                    (clipboard != null) && clipboard.HasText;
                _ = m_menu.AddItem("Add frame", () => _ = AddFrame(at));
                _ = m_menu.AddItem("Add comment", () => _ = AddFrame(at, true));
                m_menu.AddSeparator();
            }

            _ = m_menu.AddItem("Frame all", FrameAll);
            m_menu.AddItem("Frame selection", FrameSelection).Enabled =
                m_selection.Count != 0;
        }

        m_menu.Open(this, top.ConvertToNodeSpace(screen));
    }

    private void PopupAt(Node popup, Float2 local, PopupOptions options)
    {
        EventDispatcher? dispatcher = EventDispatcher;
        Node? top = RootNode;
        if ((dispatcher == null) || (top == null))
        {
            return;
        }

        Float2 at = top.ConvertToNodeSpace(ConvertToWorldSpace(local));
        options.AnchorRect = new Rect(at.X, at.Y, 0.0f, 0.0f);
        options.HasAnchorRect = true;
        PopupPlacement placement = options.Placement;
        placement.Side = PopupSide.Below;
        placement.Align = PopupAlign.Start;
        placement.Gap = 0.0f;
        placement.Shrink = true;
        options.Placement = placement;
        dispatcher.OpenPopup(this, popup, options);
    }

    private void LinkTo(Float2 local)
    {
        m_linkTo = local;
        if (!m_linkMoved && (CoreMath.Abs(local.X - m_pressAt.X) < DragThreshold)
            && (CoreMath.Abs(local.Y - m_pressAt.Y) < DragThreshold))
        {
            return;
        }

        m_linkMoved = true;
        GraphId target;
        if (m_linkKind == GraphLinkKind.Pins)
        {
            target = NearestPin(local, CoreMath.Max(PinReach, 14.0f));
            if (target == m_anchorPin)
            {
                target = 0;
            }
        }
        else
        {
            target = HitNode(local);
            if ((target != m_anchorNode) && (HitNodeEdge(local) != m_anchorNode))
            {
                m_leftAnchor = true;
            }

            if ((target == m_anchorNode) && !m_leftAnchor)
            {
                // To itself only once it has left and come back.
                target = 0;
            }
        }

        if (target != m_target)
        {
            m_target = target;
            m_targetCheck.Clear();
            if ((target != 0) && (target == m_relinkFrom))
            {
                // Back where it came from: nothing changes.
                m_targetCheck.Allowed = true;
            }
            else if (target != 0)
            {
                m_source!.CheckLink(Candidate(target), m_targetCheck);
            }

            ShowLinkStates();
        }

        Invalidate();
    }

    private void EndLink(bool commit)
    {
        if (m_drag != Drag.Link)
        {
            return;
        }

        m_drag = Drag.None;
        m_sticky = false;
        GraphId target = m_target;
        bool allowed = m_targetCheck.Allowed;
        m_target = 0;
        m_targetCheck.Clear();
        m_fits.Clear();
        ShowLinkStates();
        ReleasePointer();
        Invalidate();
        if (!commit || !m_linkMoved || (m_source == null))
        {
            return;
        }

        if (target == 0)
        {
            if (m_relinking != 0)
            {
                // An end dropped on nothing lets the link go.
                GraphId[] gone = [m_relinking];
                _ = m_source.Disconnect(gone);
            }
            else if (m_linkKind == GraphLinkKind.Pins)
            {
                // A new one: the kinds of node it may reach.
                _ = OpenNodePicker(m_linkTo, m_anchorPin);
            }

            return;
        }

        if (!allowed || (target == m_relinkFrom))
        {
            return;
        }

        if (m_relinking != 0)
        {
            _ = m_source.Relink(m_relinking, Candidate(target));
        }
        else
        {
            _ = m_source.Connect(Candidate(target));
        }
    }

    private void ShowLinkStates()
    {
        bool linking = m_drag == Drag.Link;

        GraphLinkState StateOf(GraphId id, bool kind)
        {
            if (!linking || !kind)
            {
                return GraphLinkState.None;
            }

            if (!m_fits.TryGetValue(id, out bool fits))
            {
                return GraphLinkState.None;
            }

            if ((id == m_target) && m_targetCheck.Allowed)
            {
                return GraphLinkState.Target;
            }

            return fits ? GraphLinkState.Fits : GraphLinkState.Refused;
        }

        foreach (KeyValuePair<GraphId, GraphNodeWidget> entry in m_live)
        {
            GraphNodeWidget widget = entry.Value;
            widget.LinkState = StateOf(entry.Key, m_linkKind == GraphLinkKind.Nodes);
            for (int i = 0; i < widget.PinRowCount; i++)
            {
                GraphPinRow row = widget.PinRowAt(i);
                row.LinkState = StateOf(row.PinId, m_linkKind == GraphLinkKind.Pins);
            }
        }
    }

    private void BeginMove()
    {
        GraphNodeInfo? pressed = m_source!.GetNode(m_pressed);
        m_pressedFrom = (pressed != null) ? pressed.Position : new Float2(0.0f, 0.0f);
        GraphFrameInfo pressedFrame = new GraphFrameInfo();
        if ((pressed == null) && FindFrame(m_pressedFrame, pressedFrame))
        {
            m_pressedFrom = pressedFrame.Position;
        }

        // What moves: the selected nodes and frames, and what lies wholly inside the selected
        // frames.
        m_moveNodes.Clear();
        m_moveNodes.AddRange(m_selection);
        m_moveFrames.Clear();
        m_moveFrames.AddRange(m_selectedFrames);
        List<GraphFrameInfo> frames = [];
        m_source.GetFrames(frames);
        List<GraphId> nodes = [];
        m_source.GetNodes(nodes);
        foreach (GraphFrameInfo frame in frames)
        {
            if (!Holds(m_selectedFrames, frame.Id))
            {
                continue;
            }

            Rect inside = new Rect(
                frame.Position.X, frame.Position.Y, frame.Size.X, frame.Size.Y);
            foreach (GraphId node in nodes)
            {
                GraphNodeInfo? info = m_source.GetNode(node);
                if (info == null)
                {
                    continue;
                }

                Float2 size = NodeSize(node);
                if (!Holds(m_moveNodes, node)
                    && inside.Contains(
                        new Rect(info.Position.X, info.Position.Y, size.X, size.Y)))
                {
                    m_moveNodes.Add(node);
                }
            }

            foreach (GraphFrameInfo other in frames)
            {
                if (!Holds(m_moveFrames, other.Id)
                    && inside.Contains(
                        new Rect(
                            other.Position.X,
                            other.Position.Y,
                            other.Size.X,
                            other.Size.Y)))
                {
                    m_moveFrames.Add(other.Id);
                }
            }
        }

        m_source.BeginMove();
    }

    private void MoveTo(Float2 local)
    {
        Float2 delta = new Float2(
            (local.X - m_pressAt.X) / m_zoom, (local.Y - m_pressAt.Y) / m_zoom);
        if (m_snap)
        {
            // The pressed node lands on the grid; the rest keep their places to it.
            float x = CoreMath.Round((m_pressedFrom.X + delta.X) / m_gridSize) * m_gridSize;
            float y = CoreMath.Round((m_pressedFrom.Y + delta.Y) / m_gridSize) * m_gridSize;
            delta = new Float2(x - m_pressedFrom.X, y - m_pressedFrom.Y);
        }

        m_source!.PreviewMove(
            System.Runtime.InteropServices.CollectionsMarshal.AsSpan(m_moveNodes),
            System.Runtime.InteropServices.CollectionsMarshal.AsSpan(m_moveFrames),
            delta);
    }

    private void EndDrag(bool commit)
    {
        Drag drag = m_drag;
        m_drag = Drag.None;
        if (drag == Drag.None)
        {
            return;
        }

        ReleasePointer();
        if (drag == Drag.Box)
        {
            Invalidate();
        }

        if (drag == Drag.Resize)
        {
            RequestLayout();
            GraphFrameInfo info = new GraphFrameInfo();
            bool changed = (m_resizeTo.X != m_resizeFrom.X)
                || (m_resizeTo.Y != m_resizeFrom.Y)
                || (m_resizeTo.Width != m_resizeFrom.Width)
                || (m_resizeTo.Height != m_resizeFrom.Height);
            if (commit && changed && FindFrame(m_resizeFrame, info))
            {
                info.Position = new Float2(m_resizeTo.X, m_resizeTo.Y);
                info.Size = new Float2(m_resizeTo.Width, m_resizeTo.Height);
                _ = m_source!.EditFrame(info);
            }

            return;
        }

        if ((drag != Drag.Nodes) || (m_source == null))
        {
            return;
        }

        if (commit)
        {
            m_source.CommitMove();
        }
        else
        {
            m_source.CancelMove();
        }
    }

    private void Frame(bool selectionOnly)
    {
        if (m_source == null)
        {
            return;
        }

        List<GraphId> ids = [];
        if (selectionOnly)
        {
            ids.AddRange(m_selection);
        }
        else
        {
            m_source.GetNodes(ids);
        }

        bool any = false;
        float left = 0.0f;
        float top = 0.0f;
        float right = 0.0f;
        float bottom = 0.0f;
        foreach (GraphId id in ids)
        {
            GraphNodeInfo? info = m_source.GetNode(id);
            if (info == null)
            {
                continue;
            }

            Float2 size = NodeSize(id);
            float l = info.Position.X;
            float t = info.Position.Y;
            float r = l + size.X;
            float b = t + size.Y;
            left = any ? CoreMath.Min(left, l) : l;
            top = any ? CoreMath.Min(top, t) : t;
            right = any ? CoreMath.Max(right, r) : r;
            bottom = any ? CoreMath.Max(bottom, b) : b;
            any = true;
        }

        if (!any)
        {
            return;
        }

        Rect box = ContentBounds;
        if ((box.Width <= 0.0f) || (box.Height <= 0.0f))
        {
            // Not laid out yet: fitting does it once it is.
            return;
        }

        const float margin = 32.0f;
        float width = right - left + (2.0f * margin);
        float height = bottom - top + (2.0f * margin);
        float zoom = CoreMath.Clamp(
            CoreMath.Min(1.0f, CoreMath.Min(box.Width / width, box.Height / height)),
            m_zoomMin,
            m_zoomMax);
        Float2 middle = new Float2((left + right) * 0.5f, (top + bottom) * 0.5f);
        Float2 pan = new Float2(
            middle.X - (box.Width * 0.5f / zoom), middle.Y - (box.Height * 0.5f / zoom));
        if ((CoreMath.Abs(zoom - m_zoom) < 1e-5f) && (CoreMath.Abs(pan.X - m_pan.X) < 0.01f)
            && (CoreMath.Abs(pan.Y - m_pan.Y) < 0.01f))
        {
            // Where it is already: nothing to lay out again.
            return;
        }

        m_zoom = zoom;
        m_pan = pan;
        RequestLayout();
    }

    // A widget for a node: one from the pool, else a new one.
    private GraphNodeWidget TakeWidget()
    {
        if (m_pool.Count != 0)
        {
            GraphNodeWidget last = m_pool[^1];
            m_pool.RemoveAt(m_pool.Count - 1);
            return last;
        }

        return new GraphNodeWidget();
    }
}
