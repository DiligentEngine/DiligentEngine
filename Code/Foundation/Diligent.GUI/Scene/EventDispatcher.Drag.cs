using Diligent.Core;

namespace Diligent.GUI;

// Drag and drop.
//
// A DRAG IS OFFERED, NOT DECLARED. A left press, or a finger's after a long press, that moves past
// the threshold asks the pressed node and then each node above it for a request; the first that
// fills one starts the drag, and a node that owns its press, such as a slider or a scroll bar,
// ends the walk so its own gesture is not stolen.
//
// WHILE IT GOES, EVERY MOVE ASKS AGAIN. Each move, modifier change and scroll asks the node under
// the pointer and up its ancestors what a drop would do; the first that takes it is the target.
// A refusal WITH A REASON also ends the walk, so a node can say no on behalf of its subtree and
// have the reason shown.
//
// THE DRAG CAN LEAVE THE ROOT IT STARTED IN. Where a host has told the GUI where its roots are on
// the screen, the pointer is located among them and the drag's layer, which carries the preview
// and the hint, is MOVED into whichever root it is over as a popup there. Where the places are
// not known, past this root's edge counts as outside, and what lies there is still asked, since a
// node may reach past the edge.
//
// THE PAYLOAD IS MOVED OUT BEFORE THE SOURCE IS TOLD, in FinishDrag, and the Beef's comment says
// why: a drag ended by one of a drop's own listeners would otherwise leave the rest of them
// reading a payload that had been reset underneath them. The copy is told to the source; the
// dispatcher's own is left empty.

public partial class EventDispatcher
{
    public bool IsDragging => m_dragActive;

    /// What the drag shows under the pointer while one runs (null when none, or when the source
    /// shows itself instead of a ghost).
    public Node? DragPreview => m_dragPreview;

    /// How far a press moves before it drags, in DIPs, scaled by the display.
    public float DragThreshold
    {
        get => m_dragThreshold;
        set => m_dragThreshold = Math.Max(0.0f, value);
    }

    /// How long a drag rests on a node before it opens, such as a tree node, an expander or a tab.
    public float DragHoverOpenDelay
    {
        get => m_dragHoverOpenDelay;
        set => m_dragHoverOpenDelay = Math.Max(0.0f, value);
    }

    /// Where the GUI's roots are on the screen, set by the host; null means this root alone, and
    /// a drag past its edge is outside. Borrowed.
    public IRootPlaces? RootPlaces
    {
        get => m_rootPlaces;
        set => m_rootPlaces = value;
    }

    /// What styles a popup's subtree as it opens, set by the host; null means a popup built this
    /// frame is measured at its markup's own sizes first. Borrowed.
    public IStylePass? StylePass
    {
        get => m_stylePass;
        set => m_stylePass = value;
    }

    /// Starts a drag from code: `source` gives no request itself. The request stays the caller's;
    /// the drag copies its payload, holds its preview and takes its follow callback.
    public void StartDrag(Node source, DragRequest request) =>
        BeginDrag(source, request, m_mousePos);

    public void CancelDrag()
    {
        if (m_dragActive)
        {
            FinishDrag(DropEffect.None, null, true);
        }
    }

    /// How deep the band at a scroller's edge is that scrolls it while a drag is near it, and how
    /// fast it scrolls at its edge; it ramps up with depth.
    public void SetDragScrollBand(float band, float speed = 900.0f)
    {
        m_dragScrollBand = Math.Max(1.0f, band);
        m_dragScrollSpeed = Math.Max(0.0f, speed);
    }

    /// The modifiers' choice among the effects the source allows, which is Ctrl for copy, Shift
    /// for move and both for link; else move, copy or link, whichever it allows first.
    private DropEffect PreferredEffect()
    {
        bool ctrl = (m_dragModifiers & Events.KeyModCtrl) != 0;
        bool shift = (m_dragModifiers & Events.KeyModShift) != 0;
        DropEffect asked = (ctrl && shift)
            ? DropEffect.Link
            : (ctrl ? DropEffect.Copy : (shift ? DropEffect.Move : DropEffect.None));
        if ((asked != DropEffect.None)
            && ((m_dragPayload.Allowed & Events.DropEffectFlag(asked)) != 0))
        {
            return asked;
        }

        foreach (DropEffect e in (DropEffect[])[DropEffect.Move, DropEffect.Copy, DropEffect.Link])
        {
            if ((m_dragPayload.Allowed & Events.DropEffectFlag(e)) != 0)
            {
                return e;
            }
        }

        return DropEffect.None;
    }

    /// Whether a press on `node` would offer a drag that something takes, asked WITHOUT starting
    /// it: a source's answer must not change anything.
    private bool HasDragSource(Node node)
    {
        for (Node? n = node; n != null; n = n.Parent)
        {
            Float2 local = n.ConvertToNodeSpace(m_pressAt);
            if (n.OwnsPressDrag(local))
            {
                return false;
            }

            DragRequest request = new DragRequest
            {
                Press = local,
                Pointer = PointerType.Touch,
            };
            if (n.HandleDragRequested(request))
            {
                return true;
            }
        }

        return false;
    }

    /// A press past the threshold: the drag offered up from the pressed node.
    private bool TryDrag(Float2 position, uint modifiers, PointerType pointer)
    {
        m_dragTried = true;
        for (Node? n = m_downNode; n != null; n = n.Parent)
        {
            if (!n.IsTreeEnabled)
            {
                return false;
            }

            Float2 local = n.ConvertToNodeSpace(m_pressAt);
            if (n.OwnsPressDrag(local))
            {
                // Its press is its own: a slider, a scroll bar, a field selecting.
                return false;
            }

            DragRequest request = new DragRequest
            {
                Press = local,
                Modifiers = modifiers,
                Pointer = pointer,
            };
            if (n.HandleDragRequested(request))
            {
                m_dragModifiers = modifiers;
                BeginDrag(n, request, position);
                return true;
            }
        }

        return false;
    }

    private void BeginDrag(Node source, DragRequest request, Float2 at)
    {
        System.ArgumentNullException.ThrowIfNull(source);
        System.ArgumentNullException.ThrowIfNull(request);

        if (m_dragActive)
        {
            CancelDrag();
        }

        // The press is the drag's now: no release or click follows.
        CancelPointer();
        HideTooltip();

        m_dragActive = true;
        m_dragSource = source;
        m_dragFromKeyboard = request.FromKeyboard;
        m_dragPayload.Set(request.Payload);
        if (m_dragPayload.Label.Length == 0)
        {
            m_dragPayload.Label = m_dragPayload.Type;
        }

        source.DragSourceState = true;

        // The preview, held where the press was on the source, or beside the pointer.
        m_dragPreview = request.Preview;
        if (request.HasGrabOffset)
        {
            m_grabOffset = request.GrabOffset;
        }
        else if (m_dragPreview != null)
        {
            m_grabOffset = request.Press;
        }
        else
        {
            m_grabOffset = new Float2(-14.0f, -12.0f);
        }

        m_dragFollow = request.Follow;
        request.Follow = null;

        // A SOURCE THAT FOLLOWS THE DRAG ITSELF GETS NO PREVIEW: it shows itself where the drag is,
        // so a ghost beside the pointer would be a second copy of it.
        if ((m_dragPreview == null) && (m_dragFollow == null))
        {
            m_dragPreview = source.CreateDragPreview(m_dragPayload);
        }

        m_dragLayer = new DragLayer
        {
            Position = new Float2(0.0f, 0.0f),
            Size = m_root.Size,
        };
        if (m_dragPreview != null)
        {
            m_dragPreview.HitTestVisible = false;
            m_dragLayer.AddChild(m_dragPreview);
        }

        OpenPopup(m_root, m_dragLayer, new PopupOptions
        {
            Kind = PopupKind.Manual,
            PassesPointer = true,
        });
        m_dragLayerIn = this;

        m_dragOver = this;
        m_dragOutside = false;

        DragEvent started = new DragEvent(EventType.DragStart, source, m_dragPayload)
        {
            Position = RootPoint(at),
            Modifiers = m_dragModifiers,
        };
        source.SendEvent(started);
        QueryDrop(at);
    }

    /// Where a drag's pointer is: over this root, over another root of the GUI, or outside every
    /// root. Where the roots' places are not known, past its own root's edge is outside.
    private void LocateDrag(Float2 at)
    {
        m_dragOver = this;
        m_dragOverAt = at;
        m_dragOutside = false;
        m_dragScreenKnown = false;
        if (m_dragFromKeyboard)
        {
            // The focus is what is asked.
            return;
        }

        if ((m_rootPlaces != null) && m_rootPlaces.ToScreen(this, at, out Float2 screen))
        {
            m_dragScreenKnown = true;
            m_dragScreen = screen;
            EventDispatcher? over = m_rootPlaces.DispatcherAt(screen, out Float2 local);
            if (over != null)
            {
                m_dragOver = over;
                m_dragOverAt = local;
            }
            else
            {
                m_dragOutside = true;
            }

            return;
        }

        Float2 p = RootPoint(at);
        Float2 size = m_root.Size;
        m_dragOutside = (p.X < 0.0f) || (p.Y < 0.0f) || (p.X >= size.X) || (p.Y >= size.Y);
    }

    /// The drag's layer, with its preview and hint, into the root the pointer is over, as a popup
    /// there.
    private void MoveDragLayerTo(EventDispatcher over)
    {
        if ((m_dragLayer == null) || (m_dragLayerIn == over))
        {
            return;
        }

        if ((m_dragLayerIn != null) && m_dragLayerIn.IsPopupOpen(m_dragLayer))
        {
            m_dragLayerIn.ClosePopup(m_dragLayer, PopupCloseReason.Code);
        }

        m_dragLayer.Size = over.m_root.Size;
        over.OpenPopup(over.m_root, m_dragLayer, new PopupOptions
        {
            Kind = PopupKind.Manual,
            PassesPointer = true,
        });
        m_dragLayerIn = over;
    }

    /// What a drop at `at` would do: asked of the node there and up its ancestors, in the root
    /// the pointer is over, which may be another root of the GUI.
    private void QueryDrop(Float2 at)
    {
        m_mousePos = at;

        // The source moves first: what it leaves is asked.
        m_dragFollow?.Invoke(RootPoint(at));

        LocateDrag(at);
        if (!m_dragOutside)
        {
            MoveDragLayerTo(m_dragOver!);
        }

        Float2 overAt = m_dragOverAt;

        // Over no root of the placed ones: nothing to ask. Past its own root's edge where the
        // places are not known, what lies there is still asked, since a node may reach past it.
        Node? hit = (m_dragOutside && m_dragScreenKnown) ? null : m_dragOver!.HitTest(overAt);
        NoteDragRest(hit);

        DropQuery query = new DropQuery(m_dragPayload)
        {
            Modifiers = m_dragModifiers,
            Preferred = PreferredEffect(),
        };

        Node? target = null;
        for (Node? n = hit; n != null; n = n.Parent)
        {
            if (!n.IsTreeEnabled)
            {
                break;
            }

            query.Local = n.ConvertToNodeSpace(overAt);
            query.Effect = DropEffect.None;
            n.HandleDragQuery(query);
            if (query.Effect != DropEffect.None)
            {
                target = n;
                break;
            }

            if (query.Refused)
            {
                // Refused with a reason: the walk ends, and the reason shows.
                break;
            }
        }

        SetDropTarget(target, query, at);
    }

    /// A keyboard drag asks the focus and up its ancestors, not what lies under a point.
    private void QueryAtFocus()
    {
        if (!m_dragActive)
        {
            return;
        }

        Float2 at = FocusPoint();
        m_mousePos = at;

        DropQuery query = new DropQuery(m_dragPayload)
        {
            Preferred = PreferredEffect(),
            FromKeyboard = true,
        };

        Node? target = null;
        for (Node? n = m_focusNode; n != null; n = n.Parent)
        {
            if (!n.IsTreeEnabled)
            {
                break;
            }

            query.Local = n.ConvertToNodeSpace(at);
            query.Effect = DropEffect.None;
            n.HandleDragQuery(query);
            if (query.Effect != DropEffect.None)
            {
                target = n;
                break;
            }

            if (query.Refused)
            {
                break;
            }
        }

        SetDropTarget(target, query, at);
    }

    private void SetDropTarget(Node? target, DropQuery query, Float2 at)
    {
        Float2 rootAt = DragRootPoint();
        if (target != m_dropTarget)
        {
            Node? left = m_dropTarget;
            if (left != null)
            {
                m_dropTarget = null;
                left.DropTargetState = false;
                DragEvent e = new DragEvent(EventType.DragLeave, left, m_dragPayload);
                FillDragEvent(e, query, rootAt);
                left.HandleDragEvent(e);
            }

            HoldDropTarget(target);
            if (target != null)
            {
                target.DropTargetState = true;
                DragEvent e = new DragEvent(EventType.DragEnter, target, m_dragPayload);
                FillDragEvent(e, query, rootAt);
                target.HandleDragEvent(e);
            }
        }

        if (m_dropTarget != null)
        {
            DragEvent e = new DragEvent(EventType.DragOver, m_dropTarget, m_dragPayload);
            FillDragEvent(e, query, rootAt);
            m_dropTarget.HandleDragEvent(e);
        }

        m_dropEffect = (target != null) ? query.Effect : DropEffect.None;
        m_dropPlace = query.Place;
        ShowDropState(query.Reason, query.Refused, rootAt);
    }

    /// A drag event's fields as a query answered them.
    private void FillDragEvent(DragEvent e, DropQuery query, Float2 rootAt)
    {
        e.Effect = query.Effect;
        e.Position = rootAt;
        e.Modifiers = m_dragModifiers;
        e.Place = query.Place;
    }

    /// The preview at the pointer with the effect shown, and the reason's hint beside it.
    private void ShowDropState(string reason, bool refused, Float2 rootAt)
    {
        if (m_dragLayer == null)
        {
            return;
        }

        if (m_dragPreview != null)
        {
            m_dragPreview.OnDragPreviewEffect(m_dropEffect);
            m_dragLayer.Place(m_dragPreview,
                new Float2(rootAt.X - m_grabOffset.X, rootAt.Y - m_grabOffset.Y));
        }

        bool showHint = reason.Length != 0;
        if (showHint && ((m_dropReason != reason) || (m_dropRefused != refused)
            || (m_dropHint == null)))
        {
            m_dropHint?.RemoveFromParent();
            m_dropHint = m_dragSource?.CreateDropHint(reason, refused);
            if (m_dropHint != null)
            {
                m_dropHint.HitTestVisible = false;
                m_dragLayer.AddChild(m_dropHint);
            }
        }
        else if (!showHint && (m_dropHint != null))
        {
            m_dropHint.RemoveFromParent();
            m_dropHint = null;
        }

        m_dropReason = reason;
        m_dropRefused = refused;

        if (m_dropHint != null)
        {
            // Below the preview, or beside the pointer when it has none; never over it.
            Float2 hintAt = new Float2(rootAt.X + 16.0f, rootAt.Y + 22.0f);
            if (m_dragPreview != null)
            {
                Float2 size = m_dragPreview.Measure(new LayoutConstraints());
                hintAt = new Float2(rootAt.X - m_grabOffset.X,
                    rootAt.Y - m_grabOffset.Y + size.Y + 4.0f);
            }

            m_dragLayer.Place(m_dropHint, hintAt);
        }
    }

    private void Drop()
    {
        Node? target = m_dropTarget;
        DropEffect effect = m_dropEffect;
        if ((target == null) || (effect == DropEffect.None))
        {
            FinishDrag(DropEffect.None, null, false);
            return;
        }

        DragEvent dropped = new DragEvent(EventType.Drop, target, m_dragPayload)
        {
            Effect = effect,
            Position = DragRootPoint(),
            Modifiers = m_dragModifiers,
            Place = m_dropPlace,
        };
        target.HandleDragEvent(dropped);
        FinishDrag(effect, target, false);
    }

    /// The drag ends: the layer goes, the states clear, the source is told.
    private void FinishDrag(DropEffect effect, Node? target, bool cancelled)
    {
        if (!m_dragActive)
        {
            return;
        }

        m_dragActive = false;
        Node? source = m_dragSource;

        // The drag's payload, told to the source, then gone. Moved out so that a drag ended by
        // one of a drop's listeners does not leave the rest reading a payload reset underneath
        // them.
        DragPayload payload = new DragPayload();
        payload.Set(m_dragPayload);
        m_dragPayload.Reset();

        Node? left = m_dropTarget;
        if (left != null)
        {
            m_dropTarget = null;
            left.DropTargetState = false;
            if (target == null)
            {
                DragEvent leave = new DragEvent(EventType.DragLeave, left, payload)
                {
                    Position = DragRootPoint(),
                };
                left.HandleDragEvent(leave);
            }
        }

        if ((m_dragLayer != null) && (m_dragLayerIn != null)
            && m_dragLayerIn.IsPopupOpen(m_dragLayer))
        {
            m_dragLayerIn.ClosePopup(m_dragLayer, PopupCloseReason.Code);
        }

        // The layer was made for this drag and the drag is over: disposed rather than dropped, so
        // its slot and its preview's go back now rather than at the collector's convenience.
        m_dragLayer?.Dispose();
        m_dragLayer = null;
        m_dragLayerIn = null;

        bool outside = m_dragOutside && (target == null) && !cancelled;
        bool screenKnown = m_dragScreenKnown;
        Float2 screen = m_dragScreen;
        m_dragOver = null;
        m_dragOutside = false;
        m_dragPreview = null;
        m_dragFollow = null;
        m_dropHint = null;
        m_dragSource = null;
        m_dropEffect = DropEffect.None;
        m_dropReason = string.Empty;
        m_dropRefused = false;
        m_dragFromKeyboard = false;
        m_dragRestNode = null;

        if (source != null)
        {
            source.DragSourceState = false;
            DragResult result = new DragResult
            {
                Effect = effect,
                Target = target,
                Cancelled = cancelled,
                Outside = outside,
                ScreenKnown = screenKnown,
                Screen = screen,
            };
            DragEvent ended = new DragEvent(EventType.DragEnd, source, payload)
            {
                Effect = effect,
                Position = RootPoint(m_mousePos),
            };
            source.HandleDragEnd(result, ended);
        }
    }

    /// The node a drag rests on: another one starts the clock again.
    private void NoteDragRest(Node? hit)
    {
        if (hit == m_dragRestNode)
        {
            return;
        }

        m_dragRestNode = hit;
        m_dragRest = 0.0f;
        m_dragRestOpened = false;
    }

    /// A point in the root's space, which is what hit tests and places the preview, from the
    /// device pixels input arrives in.
    private Float2 RootPoint(Float2 at) => m_root.ConvertToNodeSpace(at);

    /// The drag's pointer in the root it is over, and this root's when outside every root.
    private Float2 DragRootPoint()
    {
        if ((m_dragOver != null) && (m_dragOver != this) && !m_dragOutside)
        {
            return m_dragOver.RootPoint(m_dragOverAt);
        }

        return RootPoint(m_mousePos);
    }

    /// The middle of the focused node, in device pixels, which a keyboard drag asks from.
    private Float2 FocusPoint()
    {
        if (m_focusNode == null)
        {
            return m_mousePos;
        }

        return m_focusNode.ConvertToWorldSpace(
            new Float2(m_focusNode.Size.X * 0.5f, m_focusNode.Size.Y * 0.5f));
    }
}
