using System.Collections.Generic;
using Diligent.Core;

namespace Diligent.GUI;

// The dispatcher's mutable state, kept in one file because reading it together is the only way to
// see what the thing actually tracks: a pointer, a focus, a press, a drag, a gesture, a tooltip,
// a set of popups, and a clock that counts clicks.
//
// FOUR FIELDS HOLD A NODE AND MEAN DIFFERENT THINGS BY IT, which is worth knowing before reading
// any of the input sections:
//
//   m_overNode     the deepest node of the hover path, so what the pointer is ON.
//   m_downNode     what a press went down on, which the release is matched against.
//   m_captureNode  a node that ASKED for every pointer event until it lets go.
//   m_focusNode    where the keys go, which the pointer may not have touched at all.
//
// A fifth, m_dragRestNode, is compared and never followed, so it is allowed to be stale.
//
// THE FOCUS HAS FOUR FIELDS BECAUSE SETTING IT IS REENTRANT. Telling a node it lost focus can run
// a handler that asks for a different focus, so the setter records that a request arrived while it
// was settling, keeps the node it is moving to alive across the telling, and finishes by taking
// the latest request rather than the first. m_pendingFocus is a different thing again: a focus
// asked for before the sheet had shown its node, granted after the next style pass.

public partial class EventDispatcher
{
    /// The gesture in progress: its node, its two fingers, and its totals so far.
    private bool m_gesturing;
    private Node? m_gestureTarget;
    private ulong m_gestureIdA;
    private ulong m_gestureIdB;

    /// Two fingers, or a trackpad's pinch.
    private PointerType m_gesturePointer = PointerType.Touch;

    private float m_gestureSpan0 = 1.0f;

    /// The fingers' line, as last seen.
    private float m_gestureAngle;

    private Float2 m_gestureFocus0 = new Float2(0.0f, 0.0f);
    private float m_gestureScale = 1.0f;
    private float m_gestureRotation;
    private Float2 m_gestureTranslation = new Float2(0.0f, 0.0f);

    /// Borrowed system-clipboard adapter, which is optional.
    private IClipboard? m_clipboard;

    private ModalInterceptor? m_modalInterceptor;

    /// The deepest node of the hover path.
    private Node? m_overNode;

    /// Explicit pointer capture.
    private Node? m_captureNode;

    /// Seconds, advanced by Tick, which is what counts clicks.
    private float m_time;

    private float m_lastPressTime = -1000.0f;
    private Float2 m_lastPressAt = new Float2(0.0f, 0.0f);
    private MouseButton m_lastPressButton = MouseButton.Left;
    private uint m_clickCount;

    /// The first finger is down, and it drives the pointer.
    private bool m_touchActive;

    private ulong m_touchFinger;
    private Node? m_downNode;

    private PanSampleBuffer m_panSamples;
    private int m_panSampleCount;

    /// A pad's right stick.
    private Float2 m_scrollStick = new Float2(0.0f, 0.0f);

    /// The finger pans m_panScroller.
    private bool m_panning;

    /// Cleared when its subtree leaves.
    private Node? m_panScroller;

    /// Where the finger was at the last pan step.
    private Float2 m_panLast = new Float2(0.0f, 0.0f);

    /// The press activated already.
    private bool m_clickSuppressed;

    private Node? m_focusNode;

    /// FocusNode's setter is telling the nodes: a new request waits.
    private bool m_settlingFocus;

    /// One waits in m_focusRequest; null means no focus.
    private bool m_focusRequested;

    /// The latest focus asked for while it settled.
    private Node? m_focusRequest;

    /// A focus asked before the sheet showed its node.
    private Node? m_pendingFocus;

    private Keystroke m_captureRelease =
        new Keystroke((uint)KeyCode.F1, Events.KeyModShift, false);

    /// A press that closed a popup: its release is consumed too.
    private bool m_swallowing;

    // Tooltips: the node whose text shows or waits, the content shown, and the clock.
    private Node? m_tipProvider;
    private Node? m_tip;

    /// What the shown one says, so a change in its provider's text is seen.
    private string m_tipText = string.Empty;

    private float m_tipTimer;
    private float m_tipDelay = 0.5f;
    private float m_tipHiddenAt = -1000.0f;
    private bool m_tipSuppressed;

    /// The one shown takes the pointer.
    private bool m_tipInteractive;

    private float m_tipGrace;
    private bool m_keyboardTooltips = true;

    /// Keys moved the focus since the pointer was last used.
    private bool m_keysMovedFocus;

    // A long press: armed by a finger's press, disarmed by moving or lifting it.
    private bool m_longPressArmed;
    private float m_pressHeld;
    private Float2 m_pressAt = new Float2(0.0f, 0.0f);

    /// Drag and drop in progress.
    private bool m_dragActive;

    /// This press offered its drag already.
    private bool m_dragTried = true;

    /// A finger held long enough over a source.
    private bool m_touchDragArmed;

    private bool m_dragFromKeyboard;
    private float m_dragThreshold = 6.0f;
    private uint m_dragModifiers;
    private DropEffect m_dropEffect = DropEffect.None;
    private int m_dropPlace;
    private string m_dropReason = string.Empty;
    private bool m_dropRefused;
    private Float2 m_grabOffset = new Float2(0.0f, 0.0f);
    private DragLayer? m_dragLayer;
    private Node? m_dragPreview;

    /// A source that shows itself where the drag is. Typed as DragRequest.Follow already is,
    /// rather than through a named delegate of its own: Event.cs made that choice for the
    /// request, and two names for one signature is one too many.
    private System.Action<Float2>? m_dragFollow;

    private Node? m_dropHint;
    private FileDropCallback? m_onFileDrop;
    private float m_dragScrollBand = 24.0f;
    private float m_dragScrollSpeed = 900.0f;
    private float m_dragHoverOpenDelay = 0.6f;

    /// Compared, never followed.
    private Node? m_dragRestNode;

    /// The GUI's, from its host; borrowed.
    private IRootPlaces? m_rootPlaces;

    /// The GUI's, from its host; borrowed.
    private IStylePass? m_stylePass;

    /// The root's a drag is over: this one, or another root's.
    private EventDispatcher? m_dragOver;

    /// The pointer in that root.
    private Float2 m_dragOverAt;

    /// Over no root.
    private bool m_dragOutside;

    /// Where on the screen is known, meaning a host placed the roots.
    private bool m_dragScreenKnown;

    private Float2 m_dragScreen;

    /// Where the drag's layer is a popup.
    private EventDispatcher? m_dragLayerIn;

    private float m_dragRest;
    private bool m_dragRestOpened;
    private Node? m_dragSource;

    /// The current target. A drag over another root's window keeps it, and only that root's
    /// dispatcher hears of its removal.
    private Node? m_dropTarget;

    private Float2 m_mousePos = new Float2(0.0f, 0.0f);

    /// The keymap, from the SceneRoot.
    private KeystrokeHandler? m_keystrokes;

    /// Access keys show while it is held.
    private bool m_altHeld;

    /// Access keys always show.
    private bool m_mnemonicsAlways;

    /// This root took input.
    private InputNoticed? m_onInput;

    /// What drives the GUI: the keys until the pointer is used, so a menu opening with focus on
    /// its first button shows it, as games do.
    private InputKind m_inputKind = InputKind.Keyboard;

    /// A direction held.
    private bool m_holding;

    private NavDirection m_heldDirection = NavDirection.Down;
    private float m_heldFor;
    private float m_nextRepeatAt;

    /// The system-clipboard adapter, borrowed, supplied by the shell bridge or the app. Widgets
    /// reach it through here; null means no clipboard, so cut, copy and paste do nothing.
    public IClipboard? Clipboard
    {
        get => m_clipboard;
        set => m_clipboard = value;
    }

    /// The samples of a finger's path, in the dispatcher rather than on the heap.
    [System.Runtime.CompilerServices.InlineArray(PanSampleCount)]
    private struct PanSampleBuffer
    {
        private PanSample m_element;
    }
}

/// Asked whether a modal window may open; false refuses it, as an unattended run does.
public delegate bool ModalInterceptor(Node window);

/// Takes the files the OS dropped; true when it handled them.
public delegate bool FileDropCallback(IReadOnlyList<string> paths, Float2 at);

/// Offers a keystroke to the keymap; true when a binding took it.
public delegate bool KeystrokeHandler(Keystroke stroke);

/// Tells the GUI that this root took input.
public delegate void InputNoticed();
