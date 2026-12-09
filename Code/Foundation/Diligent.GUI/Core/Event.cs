namespace Diligent.GUI;

/// What a drop does with what is dragged.
public enum DropEffect : byte
{
    None,
    Copy,
    Move,
    Link,
}

public enum EventType : uint
{
    // Geometry / tree (fired now)
    PositionChanged,
    SizeChanged,
    VisibilityChanged,
    EnabledChanged,
    ParentChanged,
    Close,
    // Input
    MouseDown,
    MouseUp,
    MouseMove,
    MouseEnter,
    MouseLeave,
    MouseClick,
    MouseWheel,
    KeyDown,
    KeyUp,
    TextInput,
    FocusGained,
    FocusLost,
    // Drag and drop (DragEvents): a drag starting and ending at its source, entering, over,
    // leaving and dropped on its target.
    DragEnter,
    DragOver,
    DragLeave,
    Drop,
    DragStart,
    DragEnd,
    // Asked what a drop here would do (a DragEvent): a listener that takes it takes the drop.
    DragQuery,
    // A widget's value changed (a check box, a slider; a text field's committed value).
    Changed,
    // A text field's text changed with an edit (each one; Changed waits for the commit).
    Input,
    // A text field's Return: its value submitted.
    Submit,
    // A node lost the pointer it had captured (released, taken by another, or the node left).
    PointerCaptureLost,
    // The press in progress was cancelled (a scroller began panning under a finger): no
    // release and no click follow; a widget drops what the press started.
    PointerCancel,
    // A rich text's link was clicked (a LinkEvent, its id).
    Link,
    // An IME's composition so far, at the focused node (a CompositionEvent; empty text: it ended).
    Composition,
    // A popup opened or closed (a ToggleEvent, at the popup; it bubbles to its owner).
    Toggle,
    // A context menu asked for (a MouseEvent): a right release, a long press, Shift+F10.
    ContextMenu,
    // A scroll container's offset moved (its own listeners hear it; it does not bubble).
    Scroll,
    // A tab asked to close (a TabEvent, at its bar or view): unless a listener takes it, it goes.
    TabClose,
    // An item view's row was activated (an ItemEvent): a double-click, Return, the pad's South.
    ItemActivate,
    // Two fingers (or a trackpad's pinch) over a node whose touch-action leaves pinch-zoom out
    // (a GestureEvent): begun, moved (scale, rotation, translation), ended, or cancelled (a
    // finger the platform took back, the node gone).
    GestureStart,
    GestureChange,
    GestureEnd,
    GestureCancel,
    // A sheet's transition of one property ended, or a keyframe animation ran its last
    // iteration (a MotionEndEvent): told to the node it moved, not routed. One replaced or
    // stopped before its end is not told.
    TransitionEnd,
    AnimationEnd,
    // The input kind changed, told to the GUI's root, not routed: its input kind says which.
    InputKindChanged,
    // An event a library names for itself (a NamedEvent: a gamekit screen's `screenenter`),
    // told to the node it is about, not routed; a script listens for it by its name.
    Named,
    // A node's entrance ended (Node.Enter), told to it, not routed.
    Entered,
}

/// What drives the pointer: the mouse, or a finger (the first one down).
public enum PointerType : byte
{
    Mouse,
    Touch,
}

/// The pointer's look over a node (CSS `cursor`). Auto takes the look of the node around it,
/// as CSS's inherited cursor does; the host shows the dispatcher's answer.
public enum Cursor : byte
{
    Auto,
    Default,
    Pointer,
    Text,
    Move,
    Grab,
    Grabbing,
    NotAllowed,
    Wait,
    Progress,
    Crosshair,
    Help,
    EwResize,
    NsResize,
    NwseResize,
    NeswResize,
    /// A drop would copy.
    Copy,
    /// A drop would link.
    Alias,
    /// Nothing here takes the drag.
    NoDrop,
    /// No cursor shows (a pad in use hides it; CSS's `none`).
    None,
}

/// What the player drives the GUI with now: the pointer (a mouse, a finger), the keyboard or a
/// pad. A host that tracks it (Sedulous.Input's InputKindTracker, through GUI.Shell's bridge)
/// gives it; without one the dispatcher follows what it is given: a press, a key, a pad button
/// or direction.
public enum InputKind : byte
{
    Pointer,
    Keyboard,
    Pad,
}

/// Where on its route an input event is: going down from the root (Capture), at the node it
/// is for (Target), or coming back up (Bubble).
public enum EventPhase : byte
{
    Capture,
    Target,
    Bubble,
}

public enum MouseButton : uint
{
    Left,
    Right,
    Middle,
    X1,
    X2,
}

/// Platform-agnostic key identity for the navigation/editing keys the GUI interprets (printable
/// characters arrive as TextInput, not here). The GUI.Shell bridge maps platform key codes to
/// these explicitly; a KeyEvent carries the value as a uint32, so handlers compare against
/// (uint32)KeyCode.X. Only the letter keys that back editing shortcuts (Ctrl+A/C/V/X for
/// select-all/copy/paste/cut) came first; other printable characters still arrive as TextInput.
public enum KeyCode : uint
{
    Unknown = 0,
    Return,
    Escape,
    Backspace,
    Tab,
    Space,
    Delete,
    Insert,
    Home,
    End,
    PageUp,
    PageDown,
    Left,
    Right,
    Up,
    Down,
    A,
    C,
    V,
    X,
    // The rest of the keyboard bindings name, after the first set so its values hold.
    B, D, E, F, G, H, I, J, K, L, M, N, O, P, Q, R, S, T, U, W, Y, Z,
    Num0, Num1, Num2, Num3, Num4, Num5, Num6, Num7, Num8, Num9,
    F1, F2, F3, F4, F5, F6, F7, F8, F9, F10, F11, F12,
    // The rest of the keyboard: punctuation, the keypad with codes of its own (a game binds
    // Numpad 5 apart from 5), the lock and system keys, and the modifier keys themselves (a game
    // binds Left Shift to sprint).
    F13, F14, F15, F16, F17, F18, F19, F20, F21, F22, F23, F24,
    Minus, Equals, LeftBracket, RightBracket, Backslash, Semicolon, Apostrophe, Grave, Comma, Period, Slash,
    CapsLock, ScrollLock, NumLock, PrintScreen, Pause, Menu,
    Keypad0, Keypad1, Keypad2, Keypad3, Keypad4, Keypad5, Keypad6, Keypad7, Keypad8, Keypad9,
    KeypadDivide, KeypadMultiply, KeypadMinus, KeypadPlus, KeypadEnter, KeypadDecimal,
    LeftCtrl, LeftShift, LeftAlt, LeftSuper, RightCtrl, RightShift, RightAlt, RightSuper,
    // The back button: a phone's, or a keyboard's or a browser's Back key (the `back` command by
    // default, as Escape is).
    Back,
}

/// Why a popup closed: code closed it, Escape, a press outside it, another popup opening that it
/// does not hold, or its owner leaving the tree.
public enum PopupCloseReason : byte
{
    Code,
    Escape,
    OutsidePress,
    Replaced,
    OwnerRemoved,
}
