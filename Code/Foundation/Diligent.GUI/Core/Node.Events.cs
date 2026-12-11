using System;
using System.Collections.Generic;

namespace Diligent.GUI;

// A node's listeners and command handlers, and the one rule they share: while they run, the lists
// HOLD STILL. One removed from inside its own callback is marked and goes when the outermost run
// returns; one added waits for the same moment. Without that, a handler that unsubscribes itself
// would free the function it is running inside.
//
// PINWHILELIVE IS GONE, and it is the clearest retirement in this file. The Beef took a reference
// on the node across every dispatch, and the comment said exactly why: a listener may drop the
// node's last reference. It then had to not take one when the count was already zero, since a node
// being destroyed would have been deleted twice. All of that was the collector's job, and the two
// defers it needed go with it; the m_dispatching depth stays, because that is about the LISTS
// holding still, not about memory.

public partial class Node
{
    private readonly List<Listener> m_listeners = [];
    private readonly List<Listener> m_pendingListeners = [];
    private readonly List<CommandHandlerEntry> m_commandHandlers = [];
    private readonly List<CommandHandlerEntry> m_pendingCommandHandlers = [];

    private uint m_nextListenerId;

    /// How deep the dispatch is: the lists settle when it returns to 0.
    private int m_dispatching;

    /// Listens for `type`. An input event reaches a `capture` listener on its way down from the
    /// root, before the target's own handling, and any other on its way back up. The id is for
    /// RemoveEventListener.
    public uint AddEventListener(EventType type, EventCallback callback, bool capture = false)
    {
        ArgumentNullException.ThrowIfNull(callback);

        uint id = ++m_nextListenerId;
        Listener listener = new Listener
        {
            Id = id,
            Type = type,
            Callback = callback,
            Capture = capture,
        };

        if (m_dispatching != 0)
        {
            // After the running ones.
            m_pendingListeners.Add(listener);
        }
        else
        {
            m_listeners.Add(listener);
        }

        return id;
    }

    public bool HasListener(EventType type)
    {
        foreach (Listener l in m_listeners)
        {
            if ((l.Type == type) && !l.Removed)
            {
                return true;
            }
        }

        foreach (Listener l in m_pendingListeners)
        {
            if (l.Type == type)
            {
                return true;
            }
        }

        return false;
    }

    /// Removes a listener. One removed while listeners run, which means its own from inside
    /// itself, is marked and goes once they return. False when the id is none of its.
    public bool RemoveEventListener(uint id)
    {
        for (int i = 0; i < m_listeners.Count; i++)
        {
            Listener listener = m_listeners[i];
            if ((listener.Id == id) && !listener.Removed)
            {
                if (m_dispatching != 0)
                {
                    listener.Removed = true;
                }
                else
                {
                    m_listeners.RemoveAt(i);
                }

                return true;
            }
        }

        for (int i = 0; i < m_pendingListeners.Count; i++)
        {
            if (m_pendingListeners[i].Id == id)
            {
                m_pendingListeners.RemoveAt(i);
                return true;
            }
        }

        return false;
    }

    /// Tells this node's listeners of an event about it: not routed, so geometry, focus and
    /// change events rather than input.
    public void SendEvent(Event e)
    {
        ArgumentNullException.ThrowIfNull(e);

        m_dispatching++;
        try
        {
            for (int i = 0; i < m_listeners.Count; i++)
            {
                Listener listener = m_listeners[i];
                if (!listener.Removed && (listener.Type == e.Type))
                {
                    listener.Callback(e);
                }
            }
        }
        finally
        {
            if (--m_dispatching == 0)
            {
                SettleHandlers();
            }
        }
    }

    /// Runs this node's listeners for `e` in one phase, which is how a routed input event reaches
    /// it: the capture listeners on the way down, the others on the way up.
    protected void RunListeners(Event e, bool capture)
    {
        ArgumentNullException.ThrowIfNull(e);

        m_dispatching++;
        try
        {
            for (int i = 0; i < m_listeners.Count; i++)
            {
                Listener listener = m_listeners[i];
                if (!listener.Removed && (listener.Type == e.Type)
                    && (listener.Capture == capture))
                {
                    listener.Callback(e);
                }
            }
        }
        finally
        {
            if (--m_dispatching == 0)
            {
                SettleHandlers();
            }
        }
    }

    /// Tells this node's listeners of the event a library names `name`, as EventType.Named, with
    /// a detail as text.
    public void SendNamedEvent(ReadOnlySpan<char> name, ReadOnlySpan<char> detail = default) =>
        SendEvent(new NamedEvent(this, new string(name), new string(detail)));

    /// Calls `callback` on each event named `name` this node is told; the token is for
    /// RemoveEventListener.
    public uint AddNamedListener(ReadOnlySpan<char> name, EventCallback callback)
    {
        ArgumentNullException.ThrowIfNull(callback);

        string wanted = new string(name);
        return AddEventListener(EventType.Named, e =>
        {
            if (((NamedEvent)e).Name == wanted)
            {
                callback(e);
            }
        });
    }

    /// Handles command `id` in `phase`; the token is for RemoveCommandHandler.
    public uint OnCommand(ReadOnlySpan<char> id, CommandHandler handler,
        CommandPhase phase = CommandPhase.Bubble)
    {
        ArgumentNullException.ThrowIfNull(handler);

        CommandHandlerEntry entry = new CommandHandlerEntry
        {
            Id = new string(id),
            Phase = phase,
            Handler = handler,
            Token = ++m_nextListenerId,
        };

        if (m_dispatching != 0)
        {
            // Joins once the running ones return.
            m_pendingCommandHandlers.Add(entry);
        }
        else
        {
            m_commandHandlers.Add(entry);
        }

        NotifyCommandsChanged();

        // THE BEEF RETURNED THE COUNTER HERE, not the token it had just taken from it. The two are
        // the same value except in one case, and the call above is that case: NotifyCommandsChanged
        // runs BEFORE the return, and anything it reaches that adds a handler of its own bumps the
        // counter, so the caller would be handed a token belonging to that other handler and could
        // never remove its own. Returning the entry's own token cannot be wrong.
        return entry.Token;
    }

    /// Removes a handler. One removed while handlers run is marked and goes once they return.
    /// False when the token is none of its.
    public bool RemoveCommandHandler(uint token)
    {
        for (int i = 0; i < m_commandHandlers.Count; i++)
        {
            CommandHandlerEntry entry = m_commandHandlers[i];
            if ((entry.Token == token) && !entry.Removed)
            {
                if (m_dispatching != 0)
                {
                    entry.Removed = true;
                }
                else
                {
                    m_commandHandlers.RemoveAt(i);
                }

                NotifyCommandsChanged();
                return true;
            }
        }

        for (int i = 0; i < m_pendingCommandHandlers.Count; i++)
        {
            if (m_pendingCommandHandlers[i].Token == token)
            {
                m_pendingCommandHandlers.RemoveAt(i);
                NotifyCommandsChanged();
                return true;
            }
        }

        return false;
    }

    public bool HandlesCommand(ReadOnlySpan<char> id)
    {
        foreach (CommandHandlerEntry entry in m_commandHandlers)
        {
            if (!entry.Removed && id.Equals(entry.Id, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// Runs this node's handlers for `e` in its phase; whether any ran.
    public bool RunCommandHandlers(ref CommandEvent e)
    {
        bool ran = false;
        m_dispatching++;
        try
        {
            for (int i = 0; i < m_commandHandlers.Count; i++)
            {
                CommandHandlerEntry entry = m_commandHandlers[i];
                if (entry.Removed || (entry.Phase != e.Phase)
                    || !string.Equals(entry.Id, e.Id, StringComparison.Ordinal))
                {
                    continue;
                }

                entry.Handler(ref e);
                ran = true;
            }
        }
        finally
        {
            if (--m_dispatching == 0)
            {
                SettleHandlers();
            }
        }

        return ran;
    }

    /// While its listeners or handlers run, the lists hold still: one removed is marked, one added
    /// waits, and both settle when the outermost run returns.
    protected void SettleHandlers()
    {
        for (int i = 0; i < m_listeners.Count;)
        {
            if (m_listeners[i].Removed)
            {
                m_listeners.RemoveAt(i);
            }
            else
            {
                i++;
            }
        }

        m_listeners.AddRange(m_pendingListeners);
        m_pendingListeners.Clear();

        for (int i = 0; i < m_commandHandlers.Count;)
        {
            if (m_commandHandlers[i].Removed)
            {
                m_commandHandlers.RemoveAt(i);
            }
            else
            {
                i++;
            }
        }

        m_commandHandlers.AddRange(m_pendingCommandHandlers);
        m_pendingCommandHandlers.Clear();
    }

    /// The commands a node handles changed, so what is available on the focus path changed too.
    ///
    /// ONE OF NODE'S THREE OUTWARD SEAMS. SceneRoot is where the walk upward ends, and it answers
    /// null outside a GUI, so a node assembled before it joins a tree reaches nothing here.
    private void NotifyCommandsChanged() => SceneRoot?.Context.Commands.NotifyChanged();

    // Change hooks a subclass overrides; the Handle* wrappers above fire the matching event too.

    public virtual void OnPositionChange()
    {
    }

    public virtual void OnSizeChange()
    {
    }

    public virtual void OnVisibilityChange()
    {
    }

    public virtual void OnEnabledChange()
    {
    }

    public virtual void OnParentChange()
    {
    }

    /// Called on this node after a child is added or removed; containers re-layout here.
    public virtual void OnChildrenChanged()
    {
    }

    /// Its scroll offset moved; a container realising what is in view follows it here.
    public virtual void OnScrollChange()
    {
    }

    // The input hooks a widget overrides. Each is protected: an event reaches a node through its
    // route, not by a caller picking a hook, and the dispatcher runs the route.

    protected virtual void OnMouseEnter(MouseEvent e)
    {
    }

    protected virtual void OnMouseLeave(MouseEvent e)
    {
    }

    protected virtual void OnMouseMove(MouseEvent e)
    {
    }

    protected virtual void OnMouseDown(MouseEvent e)
    {
    }

    protected virtual void OnMouseUp(MouseEvent e)
    {
    }

    protected virtual void OnMouseClick(MouseEvent e)
    {
    }

    protected virtual void OnMouseWheel(WheelEvent e)
    {
    }

    protected virtual void OnKeyDown(KeyEvent e)
    {
    }

    protected virtual void OnKeyUp(KeyEvent e)
    {
    }

    protected virtual void OnTextInput(TextInputEvent e)
    {
    }

    protected virtual void OnComposition(CompositionEvent e)
    {
    }

    /// A context menu asked for at the event's position, by a right release, a long press or
    /// Shift+F10: open one and mark it Handled; unhandled, it bubbles up.
    protected virtual void OnContextMenu(MouseEvent e)
    {
    }

    /// Return or Space, or a gamepad's South, on the focused widget when it used neither: what a
    /// click does, for the widgets a click acts on. True when it did something.
    protected virtual bool OnActivate() => false;

    protected virtual void OnFocusGained()
    {
    }

    protected virtual void OnFocusLost()
    {
    }

    /// The pointer this node captured was taken away or released.
    protected virtual void OnPointerCaptureLost()
    {
    }

    /// The press on this node, or inside it, was cancelled: no release or click follows.
    protected virtual void OnPointerCancel(MouseEvent e)
    {
    }

    /// The device pixels per logical unit the top of a tree lays out on; its children take theirs
    /// from it. 1, or a GUI root's display scale.
    protected virtual float TopPixelScale => 1.0f;
}
