using System;
using System.Collections.Generic;

namespace Diligent.GUI;

// Where a key goes, and in what order. The order is the whole of this file, and every step exists
// because something above it must get first refusal.
//
// A KEY CAPTURE TAKES PRECEDENCE OVER EVERYTHING, because a shortcut editor asking for the next
// keystroke must see the raw key rather than whatever the GUI would do with it. Escape cancels the
// wait unless the caller asked to capture Escape itself.
//
// A MODIFIER PRESSED DURING A CAPTURE IS REMEMBERED, NOT TAKEN. It becomes the captured stroke
// only if it is RELEASED before another key goes down, which is how "Shift" alone can be bound
// while "Shift+S" still binds as a pair.
//
// A DRAG TAKES THE KEYS NEXT, and which keys depends on how the drag started. A keyboard drag
// reads Escape as cancel and Return or Space as drop at the focus, and lets everything else move
// the focus and then asks the new focus what a drop would do. A pointer drag reads Escape as
// cancel and otherwise only watches the MODIFIERS, since those are what change a copy into a move.
//
// A FOCUS THAT CAPTURES EVERY KEY COMES BEFORE THE GUI'S OWN KEYS, so a game embedded in an
// editor's panel gets its WASD rather than the panel's navigation. Only the release chord, Shift+F1
// by default, frees it, and the node hears `keysreleased` when it does.
//
// THE FOCUSED WIDGET AND ITS ANCESTORS GET THE KEY BEFORE ANY BINDING, so a text field's Ctrl+A
// beats a global Ctrl+A. Only what nothing on that path took reaches the keymap.
//
// TAB IS NEGOTIATED, NOT CLAIMED. A widget that captures Tab keeps a bare Tab as its own key, and
// then Ctrl+Tab traverses instead; a widget that does not leaves bare Tab to traverse. Either way
// a captured Tab is reported handled even when the widget did nothing with it, so it never falls
// through to navigation.
//
// A MODIFIER KEY'S OWN CODE IS STRIPPED FROM THE STROKE before the keymap sees it, so pressing
// Left Shift is the stroke "leftshift" rather than "shift+leftshift".
//
// ACCESS KEYS COME AFTER THE BINDINGS, so a sheet or a keymap may claim Alt+F before a menu's
// `&File` does. The search runs inside the open menu rather than the whole GUI, since that is
// where the user is looking; a tooltip is never where keys go.
//
// NAVIGATION IS LAST, AND ONLY WITH NO MODIFIERS. Everything above it has refused the key, so an
// arrow moves focus and Return or Space activates.
//
// A PAD'S BUTTONS ENTER AS KEYS. South activates, as Return does; East becomes Escape so that a
// widget's own Escape handling works, rather than being read as a `back` command.
//
// A FOCUS GROUP IS ONE TAB STOP, where its first member stood, and the member focused now wins
// over the group's remembered entry. Otherwise Tab would walk every radio in a group rather than
// stepping past the group as a browser does.

public partial class EventDispatcher
{
    public bool IsCapturingKey => m_capture.Waiting;

    public EventDispatcher? DragOver =>
        (m_dragActive && !m_dragOutside) ? m_dragOver : null;

    public Node? DropHintNode => m_dropHint;

    /// Waits for the next keystroke and hands it to `onKey` rather than acting on it. See the file
    /// comment: a capture outranks everything.
    public void CaptureNextKey(KeyCaptureCallback? onKey, PopupGoneCallback? onCancel = null,
        bool takeEscape = false)
    {
        CancelKeyCapture();
        m_capture.OnKey = onKey;
        m_capture.OnCancel = onCancel;
        m_capture.TakeEscape = takeEscape;
        m_capture.Waiting = true;
        m_capture.PendingModifier = 0;
    }

    /// Stops a capture waiting, calling its cancel.
    public void CancelKeyCapture()
    {
        if (!m_capture.Waiting)
        {
            return;
        }

        m_capture.Waiting = false;
        PopupGoneCallback? cancel = m_capture.OnCancel;
        m_capture.OnCancel = null;
        m_capture.OnKey = null;
        cancel?.Invoke();
    }

    public bool InjectKeyDown(uint keyCode, uint modifiers = 0) =>
        KeyDownFrom(InputKind.Keyboard, keyCode, modifiers);

    /// A key down, from the keyboard or standing in for a pad's button. See the file comment for
    /// the order.
    public bool KeyDownFrom(InputKind from, uint keyCode, uint modifiers)
    {
        NoteInput();
        DropHiddenFocus();
        ApplyInputKind(from);
        m_capture.DropText = false;

        if ((keyCode == (uint)KeyCode.LeftAlt) || (keyCode == (uint)KeyCode.RightAlt))
        {
            SetAltHeld(true);
        }

        if (m_capture.Waiting)
        {
            KeyCode key = (KeyCode)keyCode;
            if ((key == KeyCode.Escape) && (modifiers == 0) && !m_capture.TakeEscape)
            {
                CancelKeyCapture();
                return true;
            }

            if (Events.ModifierOfKey(key) != 0)
            {
                // Remembered, not taken. See the file comment.
                m_capture.PendingModifier = keyCode;
                return true;
            }

            // What it types is not text now.
            m_capture.DropText = true;
            TakeCapturedKey(new Keystroke(keyCode, modifiers, false));
            return true;
        }

        // A keyboard drag. See the file comment.
        if (m_dragActive && m_dragFromKeyboard)
        {
            if (keyCode == (uint)KeyCode.Escape)
            {
                CancelDrag();
                return true;
            }

            if (((keyCode == (uint)KeyCode.Return) || (keyCode == (uint)KeyCode.Space))
                && (modifiers == 0))
            {
                QueryAtFocus();
                Drop();
                return true;
            }
        }

        // A pointer drag watches only the modifiers. See the file comment.
        if (m_dragActive && !m_dragFromKeyboard)
        {
            if (keyCode == (uint)KeyCode.Escape)
            {
                CancelDrag();
            }
            else if (modifiers != m_dragModifiers)
            {
                m_dragModifiers = modifiers;
                QueryDrop(m_mousePos);
            }

            return true;
        }

        // A focus that captures every key. See the file comment.
        if ((m_focusNode != null) && m_focusNode.CapturesAllKeys)
        {
            uint capturedModifiers = modifiers & ~Events.ModifierOfKey((KeyCode)keyCode);
            if (new Keystroke(keyCode, capturedModifiers, false) == m_captureRelease)
            {
                Node released = m_focusNode;
                released.CapturesAllKeys = false;
                released.SendEvent(new NamedEvent(released, "keysreleased"));
                return true;
            }

            RouteKey(EventType.KeyDown, keyCode, modifiers);
            return true;
        }

        // A key hides a tooltip, and keeps it hidden until the pointer moves on, as a press does.
        if (m_tipProvider != null)
        {
            m_tipSuppressed = true;
        }

        ClosePopupsOfKind(PopupKind.Hint, PopupCloseReason.Code);

        // The focused widget and its ancestors first. See the file comment.
        if (RouteKey(EventType.KeyDown, keyCode, modifiers))
        {
            if (m_dragActive && m_dragFromKeyboard)
            {
                // The focus's own key, as a list's arrows, moved where it would drop.
                QueryAtFocus();
            }

            return true;
        }

        // Tab, negotiated. See the file comment.
        if (keyCode == (uint)KeyCode.Tab)
        {
            bool captured = (m_focusNode != null) && m_focusNode.TabCaptures;
            uint traverse = captured ? Events.KeyModCtrl : 0u;
            if ((modifiers & ~Events.KeyModShift) == traverse)
            {
                return ((modifiers & Events.KeyModShift) != 0) ? FocusPrevious() : FocusNext();
            }

            if (captured && ((modifiers & ~Events.KeyModShift) == 0))
            {
                // Its own key, though it did nothing with it.
                return true;
            }
        }

        // Then the bindings. The modifier key's own code is stripped; see the file comment.
        uint strokeModifiers = modifiers & ~Events.ModifierOfKey((KeyCode)keyCode);
        if ((m_keystrokes != null) && m_keystrokes(new Keystroke(keyCode, strokeModifiers, false)))
        {
            return true;
        }

        // Then an access key. See the file comment.
        if ((modifiers == Events.KeyModAlt) && ActivateMnemonic(MnemonicOfKey((KeyCode)keyCode)))
        {
            return true;
        }

        if (modifiers != 0)
        {
            return false;
        }

        // What is left is navigation's.
        return (KeyCode)keyCode switch
        {
            KeyCode.Up => MoveFocus(NavDirection.Up),
            KeyCode.Down => MoveFocus(NavDirection.Down),
            KeyCode.Left => MoveFocus(NavDirection.Left),
            KeyCode.Right => MoveFocus(NavDirection.Right),
            KeyCode.Return or KeyCode.Space => Activate(),
            _ => false,
        };
    }

    /// A pad's button, which enters as a key. See the file comment.
    public void InjectPadButton(PadButton button)
    {
        if (PadCaptured)
        {
            return;
        }

        NoteInput();
        DropHiddenFocus();
        ApplyInputKind(InputKind.Pad);
        UseKeyboard();

        if (m_capture.Waiting)
        {
            TakeCapturedKey(new Keystroke((uint)button, 0, true));
            return;
        }

        if ((m_keystrokes != null) && m_keystrokes(new Keystroke((uint)button, 0, true)))
        {
            return;
        }

        if (button == PadButton.South)
        {
            Activate();
        }
        else if (button == PadButton.East)
        {
            // Not taken as `back`: a widget's own Escape.
            KeyDownFrom(InputKind.Pad, (uint)KeyCode.Escape, 0);
        }
    }

    /// Activates the focused widget, which is what a click does.
    public bool Activate()
    {
        if (m_dragActive && m_dragFromKeyboard)
        {
            // The pad's South while dragging from the keys: dropped at the focus.
            QueryAtFocus();
            Drop();
            return true;
        }

        return (m_focusNode != null) && m_focusNode.IsTreeEnabled && m_focusNode.HandleActivate();
    }

    public bool InjectKeyUp(uint keyCode, uint modifiers = 0)
    {
        if ((keyCode == (uint)KeyCode.LeftAlt) || (keyCode == (uint)KeyCode.RightAlt))
        {
            SetAltHeld(false);
        }

        if (m_capture.Waiting)
        {
            // A modifier released with nothing pressed after it IS the stroke. See the file
            // comment.
            if (m_capture.PendingModifier == keyCode)
            {
                TakeCapturedKey(new Keystroke(keyCode,
                    modifiers & ~Events.ModifierOfKey((KeyCode)keyCode), false));
            }

            return true;
        }

        if (m_dragActive && !m_dragFromKeyboard)
        {
            if (modifiers != m_dragModifiers)
            {
                m_dragModifiers = modifiers;
                QueryDrop(m_mousePos);
            }

            return true;
        }

        return RouteKey(EventType.KeyUp, keyCode, modifiers);
    }

    public bool InjectText(ReadOnlySpan<char> text)
    {
        if (m_capture.Waiting || m_capture.DropText)
        {
            // A captured key's text.
            m_capture.DropText = false;
            return true;
        }

        Node? target = KeyTarget();
        return (target != null) && target.RouteEvent(new TextInputEvent(target, text.ToString()));
    }

    /// An IME's composition so far, empty when it ended, to the focused node, which shows it in
    /// place; the committed text follows as InjectText. `cursor` is in characters.
    public bool InjectComposition(ReadOnlySpan<char> text, int cursor = 0)
    {
        Node? target = KeyTarget();
        return (target != null)
            && target.RouteEvent(new CompositionEvent(target, text.ToString(), cursor));
    }

    /// Asks again what a drop would do, after the thing under the pointer or the focus changed.
    public void RequeryDrag()
    {
        if (m_dragFromKeyboard)
        {
            QueryAtFocus();
        }
        else if (m_dragActive)
        {
            QueryDrop(m_mousePos);
        }
    }

    public bool FocusNext()
    {
        UseKeyboard();
        return MoveTabFocus(1);
    }

    public bool FocusPrevious()
    {
        UseKeyboard();
        return MoveTabFocus(-1);
    }

    private static uint MnemonicOfKey(KeyCode key)
    {
        for (int i = 0; i < 26; i++)
        {
            if (Events.LetterKeys[i] == key)
            {
                return (uint)('a' + i);
            }
        }

        if (((uint)key >= (uint)KeyCode.Num0) && ((uint)key <= (uint)KeyCode.Num9))
        {
            return (uint)'0' + ((uint)key - (uint)KeyCode.Num0);
        }

        return 0;
    }

    /// The first shown, enabled widget marked `key` in the open menu, else the focus scope, takes
    /// focus where it can and acts. See the file comment.
    private bool ActivateMnemonic(uint key)
    {
        if (key == 0)
        {
            return false;
        }

        Node? within = FocusScopeRoot;
        for (int i = m_popups.Count - 1; i >= 0; i--)
        {
            if (m_popups[i].Options!.Kind != PopupKind.Hint)
            {
                // A tooltip is never where keys go.
                within = m_popups[i].Popup;
                break;
            }
        }

        if (within == null)
        {
            return false;
        }

        Node? found = EventDispatcherDetail.FindMnemonic(within, key);
        if (found == null)
        {
            return false;
        }

        UseKeyboard();
        if (found.TabFocusable)
        {
            FocusNode = found;
        }

        found.HandleActivate();
        return true;
    }

    private void TakeCapturedKey(Keystroke stroke)
    {
        m_capture.Waiting = false;
        KeyCaptureCallback? onKey = m_capture.OnKey;
        m_capture.OnKey = null;
        m_capture.OnCancel = null;
        onKey?.Invoke(stroke);
    }

    private bool MoveTabFocus(int direction)
    {
        // nav-next and nav-prev first: an author's own order beats the tree's.
        if (m_focusNode != null)
        {
            Node? root = FocusScopeRoot;
            Node? overridden = null;
            bool stop = false;
            if (root != null)
            {
                overridden = Navigation.FollowOverride(root, m_focusNode,
                    (direction > 0) ? Node.NavOverride.Next : Node.NavOverride.Previous,
                    out stop);
            }

            if (overridden != null)
            {
                FocusNode = overridden;
                return true;
            }

            if (stop)
            {
                return false;
            }
        }

        List<Node> stops = [];
        TabStops(stops);

        int count = stops.Count;
        if (count == 0)
        {
            return false;
        }

        // Where the focus is among the stops; `count` means it is in none of them.
        int current = count;
        for (int i = 0; i < count; i++)
        {
            if (ReferenceEquals(stops[i], m_focusNode))
            {
                current = i;
                break;
            }
        }

        int next = (current == count)
            ? ((direction > 0) ? 0 : count - 1)
            : ((direction > 0) ? (current + 1) % count : (current + count - 1) % count);

        FocusNode = stops[next];
        return true;
    }
}
