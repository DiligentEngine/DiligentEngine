using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Core;

namespace Diligent.GUI;

// Event, EventType and EventCallback: the typed events nodes listen for. Input events (pointer,
// wheel, keys, text) travel a route: from the root down to the target (the capture phase), at the
// target, and back up (the bubble phase); a handler marking one Handled ends its route. The rest
// (geometry, focus, change) go to the one node they are about.
//
// Events are classes: a listener is given the base and casts to the type its EventType names.
//
// WHAT THE BEEF CARRIED AS A VIEW, THIS CARRIES AS A STRING. The Beef made an event for the length
// of a dispatch and the text it carried was a StringView of the dispatcher's own buffer, so the
// event could not outlive the dispatch. A C# string is immutable and the event holds a reference
// to it, so nothing here is only valid for the call: a handler may keep the text it was given.
//
// COPYVARIANT IS GONE, and that is the collector rather than a decision. The Beef's CopyVariant
// promised "text copied, a value type copied, an object other than text shared by reference",
// which is exactly what assigning an object does in C#: a string and a boxed value are immutable,
// so sharing one IS owning a copy of it, and anything else was shared by reference there too.
// DragPayload.Set assigns, and means what the Beef's deep copy meant. IsText and TextOf go the
// same way: `is string` says it.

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
/// and the effects its source allows.
public partial class DragPayload
{
    public string Type { get; set; } = string.Empty;

    /// A boxed value: a string, a number, a List of boxed values for a files drop, or a node
    /// reference. The Beef's System.Variant, which a C# object already is.
    public object? Value { get; set; }

    public string Label { get; set; } = string.Empty;

    public byte Allowed { get; set; } = Events.DropEffectsAll;

    public void Set(DragPayload other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(other, this))
        {
            return;
        }

        Type = other.Type;
        Value = other.Value;
        Label = other.Label;
        Allowed = other.Allowed;
    }

    /// Empty again, as a fresh payload is.
    public void Reset()
    {
        Type = string.Empty;
        Value = null;
        Label = string.Empty;
        Allowed = Events.DropEffectsAll;
    }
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
/// pad. A host that tracks it gives it; without one the dispatcher follows what it is given: a
/// press, a key, a pad button or direction.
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

/// Platform-agnostic key identity for the navigation and editing keys the GUI interprets
/// (printable characters arrive as TextInput, not here). The shell bridge maps platform key codes
/// to these explicitly; a KeyEvent carries the value as a uint, so handlers compare against
/// (uint)KeyCode.X. Only the letter keys that back editing shortcuts (Ctrl with A, C, V and X for
/// select-all, copy, paste and cut) came first; other printable characters still arrive as
/// TextInput.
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

/// A listener for one event type.
public delegate void EventCallback(Event e);

/// The drop effects, the touch actions, the cursor and event names, and the key questions: what
/// the Beef wrote as free functions in static blocks through Event.bf.
public static class Events
{
    /// The effects a drag's source allows, as flags.
    public const byte DropEffectsNone = 0;
    public const byte DropEffectsCopy = 1 << 0;
    public const byte DropEffectsMove = 1 << 1;
    public const byte DropEffectsLink = 1 << 2;
    public const byte DropEffectsAll = DropEffectsCopy | DropEffectsMove | DropEffectsLink;

    /// What a finger may do that the GUI does itself, which is CSS's touch-action: pan across, pan
    /// up and down (a scroller's), and pinch, turn and pan with two (a gesture). What a node
    /// leaves out comes to it instead: a one-finger move along an axis it does not leave to the
    /// GUI goes on as the pointer, its own drag, and two fingers over a node that does not leave
    /// pinch-zoom make a gesture.
    public const byte TouchPanX = 1;
    public const byte TouchPanY = 2;
    public const byte TouchPinchZoom = 4;
    public const byte TouchAuto = TouchPanX | TouchPanY | TouchPinchZoom;

    /// Key modifier bits, combined into a KeyEvent's Modifiers.
    public const uint KeyModNone = 0;
    public const uint KeyModShift = 1 << 0;
    public const uint KeyModCtrl = 1 << 1;
    public const uint KeyModAlt = 1 << 2;
    public const uint KeyModSuper = 1 << 3;

    /// The letter keys in alphabetical order. Their codes are not contiguous, A, C, V and X having
    /// come first.
    public static readonly KeyCode[] LetterKeys =
    [
        KeyCode.A, KeyCode.B, KeyCode.C, KeyCode.D, KeyCode.E, KeyCode.F, KeyCode.G, KeyCode.H,
        KeyCode.I, KeyCode.J, KeyCode.K, KeyCode.L, KeyCode.M, KeyCode.N, KeyCode.O, KeyCode.P,
        KeyCode.Q, KeyCode.R, KeyCode.S, KeyCode.T, KeyCode.U, KeyCode.V, KeyCode.W, KeyCode.X,
        KeyCode.Y, KeyCode.Z,
    ];

    public static byte DropEffectFlag(DropEffect effect) => effect switch
    {
        DropEffect.Copy => DropEffectsCopy,
        DropEffect.Move => DropEffectsMove,
        DropEffect.Link => DropEffectsLink,
        _ => DropEffectsNone,
    };

    /// A files payload's paths, which an OS drop carries as a list of strings, added to
    /// `outPaths`.
    ///
    /// The Beef asked IsText and TextOf of each item, both of them out of DataModel.bf; `is
    /// string` is the whole of what they did.
    public static void DroppedPaths(DragPayload payload, List<string> outPaths)
    {
        ArgumentNullException.ThrowIfNull(payload);
        ArgumentNullException.ThrowIfNull(outPaths);

        // The dispatcher's own file drop carries the paths AS STRINGS (List<string>), which is
        // what a C# host has; a payload a game filled itself may carry a list of objects, as the
        // Beef's list of Variants did. Both read here, and a suite case that read none is how the
        // first was missed.
        if (payload.Value is IReadOnlyList<string> paths)
        {
            foreach (string path in paths)
            {
                outPaths.Add(path);
            }

            return;
        }

        if (payload.Value is not IReadOnlyList<object?> list)
        {
            return;
        }

        foreach (object? item in list)
        {
            if (item is string text)
            {
                outPaths.Add(text);
            }
        }
    }

    /// touch-action's value: auto, none, manipulation, or any of pan-x, pan-y and pinch-zoom; null
    /// for a word it does not know, the declaration then being dropped as CSS drops it.
    public static byte? TouchActionsNamed(ReadOnlySpan<char> text)
    {
        ReadOnlySpan<char> k = ParseUtil.Trim(text);
        if (k.Equals("auto", StringComparison.Ordinal)
            || k.Equals("manipulation", StringComparison.Ordinal))
        {
            return TouchAuto;
        }

        if (k.Equals("none", StringComparison.Ordinal))
        {
            return 0;
        }

        byte bits = 0;
        int at = 0;
        while (at < k.Length)
        {
            while ((at < k.Length) && (k[at] == ' '))
            {
                at++;
            }

            int end = at;
            while ((end < k.Length) && (k[end] != ' '))
            {
                end++;
            }

            ReadOnlySpan<char> word = k[at..end];
            if (word.Equals("pan-x", StringComparison.Ordinal))
            {
                bits |= TouchPanX;
            }
            else if (word.Equals("pan-y", StringComparison.Ordinal))
            {
                bits |= TouchPanY;
            }
            else if (word.Equals("pinch-zoom", StringComparison.Ordinal))
            {
                bits |= TouchPinchZoom;
            }
            else if (word.Length != 0)
            {
                return null;
            }

            at = end;
        }

        return (bits == 0) ? null : bits;
    }

    /// touch-action's text for `bits`.
    public static void TouchActionsName(byte bits, StringBuilder outText)
    {
        ArgumentNullException.ThrowIfNull(outText);

        if (bits == TouchAuto)
        {
            outText.Append("auto");
            return;
        }

        if (bits == 0)
        {
            outText.Append("none");
            return;
        }

        bool any = false;
        void Add(string word)
        {
            if (any)
            {
                outText.Append(' ');
            }

            outText.Append(word);
            any = true;
        }

        if ((bits & TouchPanX) != 0)
        {
            Add("pan-x");
        }

        if ((bits & TouchPanY) != 0)
        {
            Add("pan-y");
        }

        if ((bits & TouchPinchZoom) != 0)
        {
            Add("pinch-zoom");
        }
    }

    /// The cursor CSS names `name`; Auto for an unknown name.
    public static Cursor CursorNamed(ReadOnlySpan<char> name)
    {
        for (int i = 0; i < EventDetail.CursorNames.Length; i++)
        {
            if (name.Equals(EventDetail.CursorNames[i], StringComparison.Ordinal))
            {
                return (Cursor)i;
            }
        }

        return Cursor.Auto;
    }

    public static string CursorName(Cursor cursor) => EventDetail.CursorNames[(int)cursor];

    /// What a sheet's input media query and a script name an input kind.
    public static string InputKindName(InputKind kind) => kind switch
    {
        InputKind.Keyboard => "keyboard",
        InputKind.Pad => "pad",
        _ => "pointer",
    };

    /// Whether a key types a character (a letter, a digit, punctuation, the keypad's digits and
    /// signs): what a widget that takes typed text, for type-ahead, claims, so a binding of the
    /// bare key does not take it from under the text.
    public static bool KeyTypesText(KeyCode key)
    {
        if (Array.IndexOf(LetterKeys, key) >= 0)
        {
            return true;
        }

        uint k = (uint)key;
        return ((k >= (uint)KeyCode.Num0) && (k <= (uint)KeyCode.Num9))
            || ((k >= (uint)KeyCode.Minus) && (k <= (uint)KeyCode.Slash))
            || ((k >= (uint)KeyCode.Keypad0) && (k <= (uint)KeyCode.KeypadDecimal)
                && (key != KeyCode.KeypadEnter));
    }

    /// The modifier a modifier key is, Left Shift being Shift, else none: pressed alone, the key
    /// is itself, not Shift plus itself.
    public static uint ModifierOfKey(KeyCode key) => key switch
    {
        KeyCode.LeftShift or KeyCode.RightShift => KeyModShift,
        KeyCode.LeftCtrl or KeyCode.RightCtrl => KeyModCtrl,
        KeyCode.LeftAlt or KeyCode.RightAlt => KeyModAlt,
        KeyCode.LeftSuper or KeyCode.RightSuper => KeyModSuper,
        _ => KeyModNone,
    };

    public static string PopupCloseReasonName(PopupCloseReason reason) => reason switch
    {
        PopupCloseReason.Escape => "escape",
        PopupCloseReason.OutsidePress => "outside-press",
        PopupCloseReason.Replaced => "replaced",
        PopupCloseReason.OwnerRemoved => "owner-removed",
        _ => "code",
    };

    /// The event type markup and scripts call `name` ("click", "keydown"); false for one they do
    /// not, `outType` then being the first type, PositionChanged.
    public static bool EventTypeNamed(ReadOnlySpan<char> name, out EventType outType)
    {
        foreach (EventDetail.NamedEventType named in EventDetail.EventTypeNames)
        {
            if (name.Equals(named.Name, StringComparison.Ordinal))
            {
                outType = named.Type;
                return true;
            }
        }

        outType = default;
        return false;
    }

    /// The name markup and scripts give `type`; empty for one they have no name for.
    public static string EventTypeName(EventType type)
    {
        foreach (EventDetail.NamedEventType named in EventDetail.EventTypeNames)
        {
            if (named.Type == type)
            {
                return named.Name;
            }
        }

        return string.Empty;
    }
}

/// Base event. A listener registered for a given EventType may cast to the matching subclass
/// below: the dispatcher always constructs the payload type that matches the EventType.
public partial class Event
{
    public Event(EventType type, Node? target = null)
    {
        Type = type;
        Target = target;
        CurrentTarget = target;
    }

    public EventType Type { get; set; }

    public EventPhase Phase { get; set; } = EventPhase.Target;

    /// Set by a handler that used the event: its route ends there. A key a widget leaves unhandled
    /// goes on to the keymap and navigation.
    public bool Handled { get; set; }

    /// The node the event is for: the hovered or pressed node, the focus. Not owned.
    public Node? Target { get; set; }

    /// The node whose handlers are running now, on the event's route. Not owned.
    public Node? CurrentTarget { get; set; }
}

public partial class MouseEvent : Event
{
    public MouseEvent(EventType type, Node? target, Float2 position,
        MouseButton button = MouseButton.Left, uint modifiers = 0)
        : base(type, target)
    {
        Position = position;
        Button = button;
        Modifiers = modifiers;
    }

    public Float2 Position { get; set; }

    public MouseButton Button { get; set; }

    public uint Modifiers { get; set; }

    /// 1 for a press, 2 for the second of a double press, 3 for a triple (near in time and place,
    /// the same button): a press, its release and its click carry the same count.
    public uint ClickCount { get; set; } = 1;

    public PointerType Pointer { get; set; } = PointerType.Mouse;

    /// The finger, for touch.
    public ulong PointerId { get; set; }
}

public partial class WheelEvent : Event
{
    public WheelEvent(Node? target, Float2 position, Float2 delta, uint modifiers = 0)
        : base(EventType.MouseWheel, target)
    {
        Position = position;
        Delta = delta;
        Modifiers = modifiers;
    }

    public Float2 Position { get; set; }

    public Float2 Delta { get; set; }

    /// Shift turns a vertical wheel to the other axis.
    public uint Modifiers { get; set; }
}

/// A two-finger gesture: pinch, turn and pan as one. Each value is the total since it began and
/// the change since the last event; the translation is in the GUI's units, the root's and not a
/// node's own, which its gesture may turn, about the fingers' middle (`Focus`, device pixels, as
/// positions come).
public partial class GestureEvent : Event
{
    public GestureEvent(EventType type, Node? target)
        : base(type, target)
    {
    }

    public Float2 Focus { get; set; }

    /// The fingers' span over their span when it began.
    public float Scale { get; set; } = 1.0f;

    /// Radians the line between them has turned, clockwise.
    public float Rotation { get; set; }

    public Float2 Translation { get; set; }

    /// This event's factor; the totals multiply up from them.
    public float ScaleDelta { get; set; } = 1.0f;

    public float RotationDelta { get; set; }

    public Float2 TranslationDelta { get; set; }

    /// Touch, or the mouse's trackpad.
    public PointerType Pointer { get; set; } = PointerType.Touch;
}

public partial class KeyEvent : Event
{
    public KeyEvent(EventType type, Node? target, uint keyCode, uint modifiers = 0)
        : base(type, target)
    {
        KeyCode = keyCode;
        Modifiers = modifiers;
    }

    public uint KeyCode { get; set; }

    public uint Modifiers { get; set; }
}

public partial class TextInputEvent : Event
{
    public TextInputEvent(Node? target, string text)
        : base(EventType.TextInput, target)
    {
        Text = text;
    }

    public string Text { get; set; }
}

/// A popup opened, or closed and why (the web's toggle).
public partial class ToggleEvent : Event
{
    public ToggleEvent(Node? target, bool open, PopupCloseReason reason)
        : base(EventType.Toggle, target)
    {
        Open = open;
        Reason = reason;
    }

    public bool Open { get; set; }

    /// When closed.
    public PopupCloseReason Reason { get; set; } = PopupCloseReason.Code;
}

/// About one tab of a bar or a view: which, by index.
public partial class TabEvent : Event
{
    public TabEvent(EventType type, Node? target, int index)
        : base(type, target)
    {
        Index = index;
    }

    public int Index { get; set; } = -1;
}

/// About one row of an item view: its item, the view's row number, and its model index.
public partial class ItemEvent : Event
{
    public ItemEvent(EventType type, Node? target, int item, ModelIndex index)
        : base(type, target)
    {
        Item = item;
        Index = index;
    }

    public int Item { get; set; } = -1;

    public ModelIndex Index { get; set; }
}

/// An IME's composition so far: its text (empty when the composition ended or was committed, the
/// committed text then arriving as TextInput) and the caret within it, in characters.
public partial class CompositionEvent : Event
{
    public CompositionEvent(Node? target, string text, int cursor)
        : base(EventType.Composition, target)
    {
        Text = text;
        Cursor = cursor;
    }

    public string Text { get; set; }

    public int Cursor { get; set; }
}

/// A rich text's link, clicked: the id its markup gave it.
public partial class LinkEvent : Event
{
    public LinkEvent(Node? target, string link)
        : base(EventType.Link, target)
    {
        Link = link;
    }

    public string Link { get; set; }
}

/// A sheet's motion that ended on its node: the property a transition moved, or the keyframes an
/// animation ran, and the seconds it ran, its delay not counted.
public partial class MotionEndEvent : Event
{
    public MotionEndEvent(EventType type, Node? target, string name, float elapsed)
        : base(type, target)
    {
        Name = name;
        Elapsed = elapsed;
    }

    public string Name { get; set; }

    public float Elapsed { get; set; }
}

/// An event a library names: its name, which `on` listens by, and a detail it may carry as text.
public partial class NamedEvent : Event
{
    public NamedEvent(Node? target, string name, string detail = "")
        : base(EventType.Named, target)
    {
        Name = name;
        Detail = detail;
    }

    public string Name { get; set; }

    public string Detail { get; set; }
}

/// A drag's events: its payload, the effect a drop would have (or had: none when a drag ended
/// cancelled), where the pointer is, in the root's space, and the modifiers held.
public partial class DragEvent : Event
{
    public DragEvent(EventType type, Node? target, DragPayload payload)
        : base(type, target)
    {
        Payload = payload;
    }

    /// The drag's own, not owned here.
    public DragPayload Payload { get; set; }

    public DropEffect Effect { get; set; } = DropEffect.None;

    public Float2 Position { get; set; }

    public uint Modifiers { get; set; }

    /// Where in the target, as the target said: an index, a side.
    public int Place { get; set; }
}

/// A source asked for a drag: the press, in its space; it fills the payload, and may give a
/// preview and where in the preview the pointer holds it, else it holds it where the press was on
/// the source, or beside a default preview.
public partial class DragRequest
{
    public Float2 Press { get; set; }

    public uint Modifiers { get; set; }

    public PointerType Pointer { get; set; } = PointerType.Mouse;

    /// A drag picked at the focus rather than a press.
    public bool FromKeyboard { get; set; }

    public DragPayload Payload { get; } = new DragPayload();

    public Float2 GrabOffset { get; set; }

    public bool HasGrabOffset { get; set; }

    /// A source that shows itself where the drag is, such as a window dragged by its title: no
    /// preview is made, and each move of the drag calls this with the pointer in the root's space,
    /// before the drop is asked about, the source keeping itself out of hit tests.
    public Action<Float2>? Follow { get; set; }

    /// What the drag shows under the pointer; null means a default one.
    ///
    /// The Beef's setter added a reference to the node it was given and released the one before,
    /// which the collector does.
    public Node? Preview { get; set; }
}

/// What a drop here would do, asked of the node under the pointer and up its ancestors every
/// move, modifier change and scroll. The node sets the effect (from those the source allows;
/// Preferred is the modifiers' choice), a reason (what it would do, or why not), and a place it
/// draws; one that refuses with a reason ends the walk.
public partial class DropQuery
{
    public DropQuery(DragPayload payload)
    {
        Payload = payload;
    }

    /// The drag's own, not owned here.
    public DragPayload Payload { get; set; }

    /// The pointer in the asked node's space.
    public Float2 Local { get; set; }

    public uint Modifiers { get; set; }

    public DropEffect Preferred { get; set; } = DropEffect.Move;

    /// A keyboard drag: the asked node is the focus, Local its centre.
    public bool FromKeyboard { get; set; }

    public DropEffect Effect { get; set; } = DropEffect.None;

    public string Reason { get; set; } = string.Empty;

    public bool Refused { get; set; }

    public int Place { get; set; }

    /// Takes the drop with the preferred effect, or `effect` where the source allows it.
    public void Accept(DropEffect effect = DropEffect.None)
    {
        DropEffect want = (effect == DropEffect.None) ? Preferred : effect;
        Effect = ((Payload.Allowed & Events.DropEffectFlag(want)) != 0) ? want : Preferred;
    }

    /// Refuses, saying why: the walk ends here and the reason shows.
    public void Refuse(ReadOnlySpan<char> reason)
    {
        Effect = DropEffect.None;
        Refused = true;
        Reason = new string(reason);
    }
}

/// How a drag ended, told to its source: the effect (none when cancelled or dropped nowhere) and
/// the node that took it.
public partial struct DragResult
{
    public DropEffect Effect { get; set; }

    public bool Cancelled { get; set; }

    /// Let go over no root of the GUI: no window of its own there.
    public bool Outside { get; set; }

    /// Screen is known, a host having placed the roots.
    public bool ScreenKnown { get; set; }

    /// Where on the screen the pointer was when it ended.
    public Float2 Screen { get; set; }

    /// The node that took it, not owned.
    public Node? Target { get; set; }
}

/// What Event keeps out of the public surface: the names scripts use for events, and the cursors'.
internal static partial class EventDetail
{
    /// By Cursor.
    public static readonly string[] CursorNames =
    [
        "auto", "default", "pointer", "text", "move", "grab", "grabbing", "not-allowed",
        "wait", "progress", "crosshair", "help", "ew-resize", "ns-resize", "nwse-resize",
        "nesw-resize", "copy", "alias", "no-drop", "none",
    ];

    /// The names scripts use for events, as in a listener for "click", and the inspector shows.
    public static readonly NamedEventType[] EventTypeNames =
    [
        new NamedEventType("click", EventType.MouseClick),
        new NamedEventType("mousedown", EventType.MouseDown),
        new NamedEventType("mouseup", EventType.MouseUp),
        new NamedEventType("mouseenter", EventType.MouseEnter),
        new NamedEventType("mouseleave", EventType.MouseLeave),
        new NamedEventType("mousemove", EventType.MouseMove),
        new NamedEventType("wheel", EventType.MouseWheel),
        new NamedEventType("keydown", EventType.KeyDown),
        new NamedEventType("keyup", EventType.KeyUp),
        new NamedEventType("textinput", EventType.TextInput),
        new NamedEventType("focus", EventType.FocusGained),
        new NamedEventType("blur", EventType.FocusLost),
        new NamedEventType("change", EventType.Changed),
        new NamedEventType("pointercancel", EventType.PointerCancel),
        new NamedEventType("link", EventType.Link),
        new NamedEventType("input", EventType.Input),
        new NamedEventType("submit", EventType.Submit),
        new NamedEventType("composition", EventType.Composition),
        new NamedEventType("toggle", EventType.Toggle),
        new NamedEventType("close", EventType.Close),
        new NamedEventType("contextmenu", EventType.ContextMenu),
        new NamedEventType("scroll", EventType.Scroll),
        new NamedEventType("tabclose", EventType.TabClose),
        new NamedEventType("activate", EventType.ItemActivate),
        new NamedEventType("dragstart", EventType.DragStart),
        new NamedEventType("dragend", EventType.DragEnd),
        new NamedEventType("dragenter", EventType.DragEnter),
        new NamedEventType("dragover", EventType.DragOver),
        new NamedEventType("dragleave", EventType.DragLeave),
        new NamedEventType("drop", EventType.Drop),
        new NamedEventType("dragquery", EventType.DragQuery),
        new NamedEventType("gesturestart", EventType.GestureStart),
        new NamedEventType("gesturechange", EventType.GestureChange),
        new NamedEventType("gestureend", EventType.GestureEnd),
        new NamedEventType("gesturecancel", EventType.GestureCancel),
        new NamedEventType("transitionend", EventType.TransitionEnd),
        new NamedEventType("animationend", EventType.AnimationEnd),
        new NamedEventType("inputkind", EventType.InputKindChanged),
        new NamedEventType("entered", EventType.Entered),
    ];

    public partial struct NamedEventType
    {
        public NamedEventType(string name, EventType type)
        {
            Name = name;
            Type = type;
        }

        public string Name { get; }

        public EventType Type { get; }
    }
}
