namespace Diligent.GUI;

/// What a drop does with what is dragged.
public enum DropEffect : byte
{
    None,
    Copy,
    Move,
    Link,
}

/// What a drag carries: a type that targets choose by (`text`, `files`, `gui/tab`), a value (a
/// string, a number, a list, a weak node handle), a label for the preview and for accessibility,
/// and the effects its source allows. It owns its text and its value (disposed with it).
public partial class DragPayload
{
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
    B,
    D,
    E,
    F,
    G,
    H,
    I,
    J,
    K,
    L,
    M,
    N,
    O,
    P,
    Q,
    R,
    S,
    T,
    U,
    W,
    Y,
    Z,
    Num0,
    Num1,
    Num2,
    Num3,
    Num4,
    Num5,
    Num6,
    Num7,
    Num8,
    Num9,
    F1,
    F2,
    F3,
    F4,
    F5,
    F6,
    F7,
    F8,
    F9,
    F10,
    F11,
    F12,
    // The rest of the keyboard: punctuation, the keypad with codes of its own (a game binds
    // Numpad 5 apart from 5), the lock and system keys, and the modifier keys themselves (a game
    // binds Left Shift to sprint).
    F13,
    F14,
    F15,
    F16,
    F17,
    F18,
    F19,
    F20,
    F21,
    F22,
    F23,
    F24,
    Minus,
    Equals,
    LeftBracket,
    RightBracket,
    Backslash,
    Semicolon,
    Apostrophe,
    Grave,
    Comma,
    Period,
    Slash,
    CapsLock,
    ScrollLock,
    NumLock,
    PrintScreen,
    Pause,
    Menu,
    Keypad0,
    Keypad1,
    Keypad2,
    Keypad3,
    Keypad4,
    Keypad5,
    Keypad6,
    Keypad7,
    Keypad8,
    Keypad9,
    KeypadDivide,
    KeypadMultiply,
    KeypadMinus,
    KeypadPlus,
    KeypadEnter,
    KeypadDecimal,
    LeftCtrl,
    LeftShift,
    LeftAlt,
    LeftSuper,
    RightCtrl,
    RightShift,
    RightAlt,
    RightSuper,
    // The back button: a phone's, or a keyboard's or a browser's Back key (the `back` command by
    // default, as Escape is).
    Back,
}

/// Base event. A listener registered for a given EventType may cast to the matching subclass
/// below (the dispatcher always constructs the payload type that matches the EventType).
public partial class Event
{
}

public partial class MouseEvent
{
}

public partial class WheelEvent
{
}

/// A two-finger gesture: pinch, turn and pan as one, as Safari's and aui's are. Each value is the
/// total since it began and the change since the last event; the translation is in the GUI's
/// units (the root's, not a node's own, which its gesture may turn), about the fingers' middle
/// (`Focus`, device pixels, as positions come).
public partial class GestureEvent
{
}

public partial class KeyEvent
{
}

public partial class TextInputEvent
{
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

/// A popup opened, or closed and why (the web's `toggle`).
public partial class ToggleEvent
{
}

/// About one tab of a bar or a view: which, by index.
public partial class TabEvent
{
}

/// About one row of an item view: its item (the view's row number) and its model index.
public partial class ItemEvent
{
}

/// An IME's composition so far: its text (empty when the composition ended or was committed,
/// the committed text then arriving as TextInput) and the caret within it, in characters.
public partial class CompositionEvent
{
}

/// A rich text's link, clicked: the id its markup gave it ([link=door]).
public partial class LinkEvent
{
}

/// A sheet's motion that ended on its node: the property a transition moved, or the
/// @keyframes an animation ran, and the seconds it ran (its delay not counted).
public partial class MotionEndEvent
{
}

/// An event a library names (EventType.Named): its name, which `on` listens by, and a detail
/// it may carry as text (a script reads it as `text`).
public partial class NamedEvent
{
}

/// A drag's events: its payload, the effect a drop would have (or had: none when a drag
/// ended cancelled), where the pointer is (in the root's space) and the modifiers held.
public partial class DragEvent
{
}

/// A source asked for a drag: the press, in its space; it fills the payload, and may give a
/// preview and where in the preview the pointer holds it (else it holds it where the press was
/// on the source, or beside a default preview).
public partial class DragRequest
{
}

/// What a drop here would do, asked of the node under the pointer and up its ancestors every
/// move, modifier change and scroll (Godot's walk, Zero's test drop). The node sets the effect
/// (from those the source allows; Preferred is the modifiers' choice), a reason (what it would
/// do, or why not), and a place it draws; one that refuses with a reason ends the walk.
public partial class DropQuery
{
}

/// How a drag ended, told to its source: the effect (none when cancelled or dropped nowhere)
/// and the node that took it.
public partial struct DragResult
{
}

/// What Event.bf keeps out of the public surface: the names scripts use for events.
internal static partial class EventDetail
{
    public partial struct NamedEventType
    {
    }
}
