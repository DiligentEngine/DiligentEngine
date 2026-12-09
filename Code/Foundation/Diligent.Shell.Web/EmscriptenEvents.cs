using System.Runtime.InteropServices;

namespace Diligent.Shell.Web;

/// html5.h's event structs, FIELD FOR FIELD, because the browser writes them and hands over a
/// pointer: a field out of place reads the next one's bytes. Checked against the emsdk's own
/// html5.h rather than transcribed from the Beef.
///
/// EVERY C `bool` IS A `byte` HERE. html5.h declares them as C's one byte `bool`, while a C#
/// `bool` is not blittable: it marshals as a four byte Win32 BOOL by default, and
/// `[UnmanagedCallersOnly]` refuses it outright, which is what every one of these is read
/// through. A byte makes the layout explicit and immune to anyone later marshalling the struct,
/// at the cost of `!= 0` at the read sites.

/// html5.h's EmscriptenKeyboardEvent.
///
/// `Code` is the PHYSICAL key, layout independent, which is what a game wants: "KeyW" is the
/// same key whatever the keyboard prints on it. `Key` is the produced character and follows the
/// layout, so it belongs to text input rather than to a binding.
[StructLayout(LayoutKind.Sequential)]
internal struct EmscriptenKeyboardEvent
{
    public double Timestamp;
    public uint Location;
    public byte CtrlKey;
    public byte ShiftKey;
    public byte AltKey;
    public byte MetaKey;
    public byte Repeat;
    public uint CharCode;
    public uint KeyCode;
    public uint Which;
    public Utf8Short Key;
    public Utf8Short Code;
    public Utf8Short CharValue;
    public Utf8Short Locale;
}

/// html5.h's EmscriptenMouseEvent.
///
/// TargetX and TargetY are the position within the listened-to element, so with the listener on
/// the canvas they are already canvas relative. They are in CSS pixels, which is not the canvas's
/// backing size when the device pixel ratio is not one.
///
/// CanvasX, CanvasY and Padding are DEPRECATED upstream and always zero, but they are still in
/// the struct and dropping them would shift nothing here while breaking WheelEvent, which embeds
/// this whole thing.
[StructLayout(LayoutKind.Sequential)]
internal struct EmscriptenMouseEvent
{
    public double Timestamp;
    public int ScreenX;
    public int ScreenY;
    public int ClientX;
    public int ClientY;
    public byte CtrlKey;
    public byte ShiftKey;
    public byte AltKey;
    public byte MetaKey;
    public ushort Button;
    public ushort Buttons;
    public int MovementX;
    public int MovementY;
    public int TargetX;
    public int TargetY;
    public int CanvasX;
    public int CanvasY;
    public int Padding;
}

/// html5.h's EmscriptenWheelEvent: a whole mouse event followed by the deltas.
///
/// DeltaMode says what the deltas are COUNTED IN, and the browser picks it: 0 is pixels, 1 is
/// lines, 2 is pages. A reader that assumes pixels scrolls by a hundredth of what it should on a
/// mouse that reports lines.
[StructLayout(LayoutKind.Sequential)]
internal struct EmscriptenWheelEvent
{
    public const uint DeltaModePixel = 0;
    public const uint DeltaModeLine = 1;
    public const uint DeltaModePage = 2;

    public EmscriptenMouseEvent Mouse;
    public double DeltaX;
    public double DeltaY;
    public double DeltaZ;
    public uint DeltaMode;
}

/// One finger in an EmscriptenTouchEvent.
///
/// IsChanged marks the points this particular event is ABOUT: a touchmove carries every live
/// finger, and acting on all of them moves fingers that did not move.
[StructLayout(LayoutKind.Sequential)]
internal struct EmscriptenTouchPoint
{
    public int Identifier;
    public int ScreenX;
    public int ScreenY;
    public int ClientX;
    public int ClientY;
    public int PageX;
    public int PageY;
    public byte IsChanged;
    public byte OnTarget;
    public int TargetX;
    public int TargetY;
    public int CanvasX;
    public int CanvasY;
}

/// html5.h's EmscriptenTouchEvent. The point array is a FIXED 32 and NumTouches says how many of
/// them are live, so reading past it reads stale fingers.
[StructLayout(LayoutKind.Sequential)]
internal struct EmscriptenTouchEvent
{
    public const int MaxTouches = 32;

    public double Timestamp;
    public int NumTouches;
    public byte CtrlKey;
    public byte ShiftKey;
    public byte AltKey;
    public byte MetaKey;
    public TouchPointArray Touches;
}

/// html5.h's EmscriptenFocusEvent. Only its arrival matters here, not which node, but the struct
/// still has to be the right size because the browser writes the whole of it.
[StructLayout(LayoutKind.Sequential)]
internal struct EmscriptenFocusEvent
{
    public Utf8Long NodeName;
    public Utf8Long Id;
}

/// html5.h's EmscriptenVisibilityChangeEvent: whether the page is hidden now.
[StructLayout(LayoutKind.Sequential)]
internal struct EmscriptenVisibilityChangeEvent
{
    public byte Hidden;
    public int VisibilityState;
}

/// html5.h's EmscriptenPointerlockChangeEvent: whether an element holds the pointer lock now, and
/// which. Only the flag is read, but the struct has to be the right size because the browser
/// writes the whole of it.
[StructLayout(LayoutKind.Sequential)]
internal struct EmscriptenPointerlockChangeEvent
{
    public byte IsActive;
    public Utf8Long NodeName;
    public Utf8Long Id;
}

/// html5.h's EmscriptenGamepadEvent.
///
/// The browser reports pads through the W3C STANDARD MAPPING, where button and axis indices mean
/// fixed things whatever the physical pad is. Mapping says whether that holds: an empty string
/// means the browser could not map the device and the indices mean nothing in particular.
///
/// The arrays are a fixed 64 and NumButtons and NumAxes say how many are real.
[StructLayout(LayoutKind.Sequential)]
internal struct EmscriptenGamepadEvent
{
    public const int MaxEntries = 64;

    public double Timestamp;
    public int NumAxes;
    public int NumButtons;
    public GamepadDoubleArray Axis;
    public GamepadDoubleArray AnalogButton;
    public GamepadBoolArray DigitalButton;
    public byte Connected;
    public int Index;
    public Utf8Medium Id;
    public Utf8Medium Mapping;
}
