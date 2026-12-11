using System;
using Diligent.Core;

namespace Diligent.GUI;

// A node's part in a drag: offering one, answering what a drop would do, and hearing how it ended.
//
// A DRAG IS OFFERED UP THE ANCESTORS, not just to the node pressed. A press that moves past the
// GUI's threshold asks the pressed node and then each node above it; the first that fills the
// request starts the drag, and a node that owns its press, such as a slider, a scroll bar's thumb
// or a field selecting, ends the walk so its own gesture is not stolen.
//
// EACH HANDLE METHOD TRIES FOUR ANSWERERS IN ORDER, and the order is the point: the virtual
// override first, then a listener, then the callback set on the node, then the declarative
// drop-types list. Every step after the first is skipped once something has decided, which is why
// each is guarded on the effect still being None and the query not refused. A node can therefore
// be given drop behaviour by subclassing it, by listening to it, by a callback, or by one markup
// attribute, and the four cannot fight.

public partial class Node
{
    private DragSourceCallback? m_dragSource;
    private DropQueryCallback? m_dropQuery;
    private DragEndCallback? m_dragEnd;

    /// Null until set.
    private string? m_dropTypes;

    private bool m_dropTargetState;
    private bool m_dragSourceState;

    /// Takes drops of these types, as markup's `drop-types`, space separated, with the source's
    /// preferred effect. An alternative to overriding OnDragQuery or setting a callback.
    [GuiProperty("drop-types")]
    public string DropTypes
    {
        get => m_dropTypes ?? string.Empty;
        set => m_dropTypes = value;
    }

    /// The dispatcher's: whether it is the drag's target now, which is `:drop-target`.
    public bool DropTargetState
    {
        get => m_dropTargetState;
        set
        {
            if (value == m_dropTargetState)
            {
                return;
            }

            m_dropTargetState = value;
            MarkStyleStateDirty(StateDropTarget);
            Invalidate();
        }
    }

    public bool IsDropTarget => m_dropTargetState;

    /// The dispatcher's: whether it is the drag's source now, which is `:drag-source`.
    public bool DragSourceState
    {
        get => m_dragSourceState;
        set
        {
            if (value == m_dragSourceState)
            {
                return;
            }

            m_dragSourceState = value;
            MarkStyleStateDirty(StateDragSource);
            Invalidate();
        }
    }

    public bool IsDragSource => m_dragSourceState;

    /// Gives what a press on it drags, as an alternative to overriding OnDragRequested.
    public void SetDragSource(DragSourceCallback? source) => m_dragSource = source;

    /// Answers each drop query here, after OnDragQuery leaves it undecided.
    public void SetOnDragQuery(DropQueryCallback? query) => m_dropQuery = query;

    /// How a drag from here ended.
    public void SetOnDragEnd(DragEndCallback? callback) => m_dragEnd = callback;

    /// Whether it takes drops of a type, by its drop types.
    public bool TakesDropType(ReadOnlySpan<char> type)
    {
        ReadOnlySpan<char> rest = ParseUtil.Trim(DropTypes);
        while (rest.Length != 0)
        {
            int end = 0;
            while ((end < rest.Length) && (rest[end] != ' '))
            {
                end++;
            }

            if (rest[..end].SequenceEqual(type))
            {
                return true;
            }

            rest = ParseUtil.Trim(rest[end..]);
        }

        return false;
    }

    // The dispatcher's calls. Each runs the virtual, then the callbacks, then the listeners.

    public bool HandleDragRequested(DragRequest request)
    {
        if (OnDragRequested(request))
        {
            return true;
        }

        return (m_dragSource != null) && m_dragSource(request);
    }

    public void HandleDragQuery(DropQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);

        OnDragQuery(query);

        // A listener that takes the event takes the drop.
        if ((query.Effect == DropEffect.None) && !query.Refused
            && HasListener(EventType.DragQuery))
        {
            DragEvent asked = new DragEvent(EventType.DragQuery, this, query.Payload)
            {
                Effect = query.Preferred,
                Modifiers = query.Modifiers,
            };
            SendEvent(asked);
            if (asked.Handled)
            {
                query.Accept();
            }
        }

        if ((query.Effect == DropEffect.None) && !query.Refused && (m_dropQuery != null))
        {
            m_dropQuery(query);
        }

        if ((query.Effect == DropEffect.None) && !query.Refused
            && TakesDropType(query.Payload.Type))
        {
            query.Accept();
        }
    }

    public void HandleDragEvent(DragEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        switch (e.Type)
        {
            case EventType.DragEnter: OnDragEnter(e); break;
            case EventType.DragOver: OnDragOver(e); break;
            case EventType.DragLeave: OnDragLeave(e); break;
            case EventType.Drop: OnDrop(e); break;
            default: break;
        }

        SendEvent(e);
    }

    public bool HandleDragHoverOpen(Float2 local) => OnDragHoverOpen(local);

    public void HandleDragEnd(DragResult result, DragEvent e)
    {
        OnDragEnd(result);
        m_dragEnd?.Invoke(result);
        SendEvent(e);
    }

    protected virtual bool OnDragRequested(DragRequest request) => false;

    protected virtual void OnDragQuery(DropQuery query)
    {
    }

    protected virtual void OnDragEnter(DragEvent e)
    {
    }

    protected virtual void OnDragOver(DragEvent e)
    {
    }

    protected virtual void OnDragLeave(DragEvent e)
    {
    }

    protected virtual void OnDrop(DragEvent e)
    {
    }

    protected virtual void OnDragEnd(DragResult result)
    {
    }

    /// A drag resting on it long enough to open it, such as a tree node, an expander or a tab.
    protected virtual bool OnDragHoverOpen(Float2 local) => false;
}

/// What a press on a node drags, or false for nothing.
public delegate bool DragSourceCallback(DragRequest request);

/// Answers what a drop on a node would do.
public delegate void DropQueryCallback(DropQuery query);

/// Hears how a drag from a node ended.
public delegate void DragEndCallback(DragResult result);
