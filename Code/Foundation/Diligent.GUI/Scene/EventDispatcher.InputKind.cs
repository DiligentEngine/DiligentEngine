using Diligent.Core;

namespace Diligent.GUI;

// What kind of input is driving the GUI, the hooks its root installs, the modal interceptor, and
// the drag surface a host reads.
//
// THE INPUT KIND IS NOT JUST BOOKKEEPING: the focus ring follows it, shown for the keys and the
// pad and hidden for the pointer, a pad hides the cursor, a sheet reads it as
// `@media (input: ...)`, and the root hears an event when it changes. The dispatcher follows what
// it is GIVEN as well as what a host's tracker tells it, so a host with no tracker, or a test,
// still drives it correctly.
//
// POINTER INPUT CLEARS THE "KEYS MOVED THE FOCUS" FLAG, which is what stops a keyboard tooltip
// appearing after the reader has gone back to the mouse.
//
// THE MODAL INTERCEPTOR EXISTS FOR UNATTENDED RUNS. An agent driving the GUI cannot answer a
// dialog, so a host may refuse modal windows and have them report themselves cancelled rather
// than wait for a person who is not there. It is taken rather than cleared, so scopes nest.

public partial class EventDispatcher
{
    public Node? OverNode => m_overNode;

    /// Whether the keyboard or the pad drives it now, meaning the last input was a key, a pad
    /// button or a direction rather than the pointer: a menu opened then lights its first item.
    public bool IsUsingKeyboard => m_inputKind != InputKind.Pointer;

    /// What drives the GUI now. Set, a host's tracker saw another kind of input.
    public InputKind InputKind
    {
        get => m_inputKind;
        set => ApplyInputKind(value);
    }

    /// A pad direction pressed: it steps at once, then Tick repeats it while it is held.
    ///
    /// A HELD DIRECTION IS NOT A KEYBOARD REPEAT. A keyboard's held arrow repeats through the
    /// system's own key repeat and arrives as separate key events; a pad reports a press and a
    /// release, so the repeat has to be timed here.
    ///
    /// A FOCUS THAT CAPTURES THE PAD TAKES IT ENTIRELY, which is why this returns before noting
    /// any input at all: a game in a panel reads the pad itself.
    public void PressDirection(NavDirection direction)
    {
        if (PadCaptured)
        {
            return;
        }

        NoteInput();
        ApplyInputKind(InputKind.Pad);
        m_holding = true;
        m_heldDirection = direction;
        m_heldFor = 0.0f;
        m_nextRepeatAt = RepeatDelay;
        StepDirection(direction);
    }

    /// Released. ONLY THE HELD DIRECTION STOPS THE HOLD: releasing a different one, as a reader
    /// rolling off a d-pad does, leaves the one still held repeating.
    public void ReleaseDirection(NavDirection direction)
    {
        if (m_holding && (m_heldDirection == direction))
        {
            m_holding = false;
        }
    }

    public bool IsHoldingDirection => m_holding;

    /// A drag picked up from the keyboard rather than the pointer: the focus is what is asked
    /// where a drop would land, so a widget moving the keyboard about must not move its selection
    /// with it.
    public bool IsKeyboardDrag => m_dragActive && m_dragFromKeyboard;

    public DragPayload DragPayload => m_dragPayload;

    public Node? DragSource => m_dragSource;

    public Node? DropTarget => m_dropTarget;

    /// The effect a drop would have now.
    public DropEffect DropEffect => m_dropEffect;

    /// The target's reason, or a refusal's.
    public string DropReason => m_dropReason;

    /// A pad's right stick, each axis from -1 to 1 with down and right positive: while it is
    /// pushed past its dead zone, Tick scrolls the nearest scroller around the focus, or under
    /// the pointer with no focus, faster the further it is pushed.
    public Float2 ScrollStick
    {
        get => m_scrollStick;
        set => m_scrollStick = PadCaptured ? new Float2(0.0f, 0.0f) : value;
    }

    /// A focus that captures every key, such as a game in a panel, takes the gamepad too: it
    /// reads the pad itself, and the GUI neither moves focus, activates nor scrolls by it
    /// meanwhile.
    public bool PadCaptured => (m_focusNode != null) && m_focusNode.CapturesAllKeys;

    /// The input kind, read as a binding's dependency, which a button prompt follows.
    public InputKind ObserveInputKind()
    {
        m_inputKindChanged.Track();
        return m_inputKind;
    }

    /// Asked before a modal window opens here: false keeps it from opening and it answers as
    /// cancelled, so nothing waits for a person no one is there to be. Unset, every one opens.
    public void SetModalInterceptor(ModalInterceptor? interceptor) =>
        m_modalInterceptor = interceptor;

    /// The interceptor there, taken out, so none is there now. Take the one there to restore it
    /// after, since scopes nest.
    public ModalInterceptor? TakeModalInterceptor()
    {
        ModalInterceptor? interceptor = m_modalInterceptor;
        m_modalInterceptor = null;
        return interceptor;
    }

    /// Whether a modal window may open here now.
    public bool AllowsModal(Node window) =>
        (m_modalInterceptor == null) || m_modalInterceptor(window);

    /// Tells this dispatcher that this root took input from the user.
    public void SetOnInput(InputNoticed? onInput) => m_onInput = onInput;

    /// Where unhandled keystrokes go: the SceneRoot's keymap, true when it took one.
    public void SetKeystrokeRouter(KeystrokeHandler? router) => m_keystrokes = router;

    /// The press in progress already activated what it pressed, as a button acting on the press
    /// or a repeating one does: its release makes no click.
    public void SuppressClick() => m_clickSuppressed = true;

    /// Another root of the GUI has gone: a drag over it forgets it.
    public void ForgetRoot(EventDispatcher gone)
    {
        if (gone == this)
        {
            return;
        }

        if (m_dragOver == gone)
        {
            m_dragOver = this;
            m_dragOutside = true;
            if ((m_dropTarget != null) && (m_dropTarget.RootNode == gone.m_root))
            {
                // Its tree goes with it: nothing to tell.
                HoldDropTarget(null);
            }
        }

        if (m_dragLayerIn == gone)
        {
            m_dragLayerIn = null;
        }
    }

    /// Picks a drag up at the focus, which is what the `drag.pick` command does.
    public bool PickDrag()
    {
        if (m_dragActive)
        {
            CancelDrag();
        }

        for (Node? n = m_focusNode; n != null; n = n.Parent)
        {
            if (!n.IsTreeEnabled)
            {
                return false;
            }

            DragRequest request = new DragRequest
            {
                Press = new Float2(n.Size.X * 0.5f, n.Size.Y * 0.5f),
                FromKeyboard = true,
            };
            if (n.HandleDragRequested(request))
            {
                request.FromKeyboard = true;
                UseKeyboard();
                m_dragModifiers = 0;
                BeginDrag(n, request, FocusPoint());
                return true;
            }
        }

        return false;
    }

    private void NoteInput() => m_onInput?.Invoke();

    /// A key or a d-pad move: the focus ring shows, and the pointer's kind gives way to the keys'.
    private void UseKeyboard()
    {
        if (m_inputKind == InputKind.Pointer)
        {
            ApplyInputKind(InputKind.Keyboard);
        }

        m_keysMovedFocus = true;
        if (m_focusNode != null)
        {
            m_focusNode.FocusVisible = true;
        }
    }

    private void ApplyInputKind(InputKind kind)
    {
        if (kind == m_inputKind)
        {
            return;
        }

        m_inputKind = kind;
        if (kind == InputKind.Pointer)
        {
            m_keysMovedFocus = false;
        }

        if (m_focusNode != null)
        {
            m_focusNode.FocusVisible = kind != InputKind.Pointer;
        }

        m_inputKindChanged.Notify();

        // The cursor, and what a sheet shows for it.
        m_root.Invalidate();
        m_root.SendEvent(new Event(EventType.InputKindChanged, m_root));
    }
}
