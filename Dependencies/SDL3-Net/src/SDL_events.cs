// Generated from SDL3's SDL_events.h by generate.py. Do not edit: edit the generator.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace SDL3;

/*
 * The types of events that can be delivered.
 *
 * \since This enum is available since SDL 3.2.0.
 */
public enum SDL_EventType
{
    SDL_EVENT_FIRST = 0,  /* 0 */
    SDL_EVENT_QUIT = 256,  /* 0x100 */
    SDL_EVENT_TERMINATING = 257,
    SDL_EVENT_LOW_MEMORY = 258,
    SDL_EVENT_WILL_ENTER_BACKGROUND = 259,
    SDL_EVENT_DID_ENTER_BACKGROUND = 260,
    SDL_EVENT_WILL_ENTER_FOREGROUND = 261,
    SDL_EVENT_DID_ENTER_FOREGROUND = 262,
    SDL_EVENT_LOCALE_CHANGED = 263,
    SDL_EVENT_SYSTEM_THEME_CHANGED = 264,
    SDL_EVENT_DISPLAY_ORIENTATION = 337,  /* 0x151 */
    SDL_EVENT_DISPLAY_ADDED = 338,
    SDL_EVENT_DISPLAY_REMOVED = 339,
    SDL_EVENT_DISPLAY_MOVED = 340,
    SDL_EVENT_DISPLAY_DESKTOP_MODE_CHANGED = 341,
    SDL_EVENT_DISPLAY_CURRENT_MODE_CHANGED = 342,
    SDL_EVENT_DISPLAY_CONTENT_SCALE_CHANGED = 343,
    SDL_EVENT_DISPLAY_USABLE_BOUNDS_CHANGED = 344,
    SDL_EVENT_DISPLAY_FIRST = 337,  /* SDL_EVENT_DISPLAY_ORIENTATION */
    SDL_EVENT_DISPLAY_LAST = 344,  /* SDL_EVENT_DISPLAY_USABLE_BOUNDS_CHANGED */
    SDL_EVENT_WINDOW_SHOWN = 514,  /* 0x202 */
    SDL_EVENT_WINDOW_HIDDEN = 515,
    SDL_EVENT_WINDOW_EXPOSED = 516,
    SDL_EVENT_WINDOW_MOVED = 517,
    SDL_EVENT_WINDOW_RESIZED = 518,
    SDL_EVENT_WINDOW_PIXEL_SIZE_CHANGED = 519,
    SDL_EVENT_WINDOW_METAL_VIEW_RESIZED = 520,
    SDL_EVENT_WINDOW_MINIMIZED = 521,
    SDL_EVENT_WINDOW_MAXIMIZED = 522,
    SDL_EVENT_WINDOW_RESTORED = 523,
    SDL_EVENT_WINDOW_MOUSE_ENTER = 524,
    SDL_EVENT_WINDOW_MOUSE_LEAVE = 525,
    SDL_EVENT_WINDOW_FOCUS_GAINED = 526,
    SDL_EVENT_WINDOW_FOCUS_LOST = 527,
    SDL_EVENT_WINDOW_CLOSE_REQUESTED = 528,
    SDL_EVENT_WINDOW_HIT_TEST = 529,
    SDL_EVENT_WINDOW_ICCPROF_CHANGED = 530,
    SDL_EVENT_WINDOW_DISPLAY_CHANGED = 531,
    SDL_EVENT_WINDOW_DISPLAY_SCALE_CHANGED = 532,
    SDL_EVENT_WINDOW_SAFE_AREA_CHANGED = 533,
    SDL_EVENT_WINDOW_OCCLUDED = 534,
    SDL_EVENT_WINDOW_ENTER_FULLSCREEN = 535,
    SDL_EVENT_WINDOW_LEAVE_FULLSCREEN = 536,
    SDL_EVENT_WINDOW_DESTROYED = 537,
    SDL_EVENT_WINDOW_HDR_STATE_CHANGED = 538,
    SDL_EVENT_WINDOW_FIRST = 514,  /* SDL_EVENT_WINDOW_SHOWN */
    SDL_EVENT_WINDOW_LAST = 538,  /* SDL_EVENT_WINDOW_HDR_STATE_CHANGED */
    SDL_EVENT_KEY_DOWN = 768,  /* 0x300 */
    SDL_EVENT_KEY_UP = 769,
    SDL_EVENT_TEXT_EDITING = 770,
    SDL_EVENT_TEXT_INPUT = 771,
    SDL_EVENT_KEYMAP_CHANGED = 772,
    SDL_EVENT_KEYBOARD_ADDED = 773,
    SDL_EVENT_KEYBOARD_REMOVED = 774,
    SDL_EVENT_TEXT_EDITING_CANDIDATES = 775,
    SDL_EVENT_SCREEN_KEYBOARD_SHOWN = 776,
    SDL_EVENT_SCREEN_KEYBOARD_HIDDEN = 777,
    SDL_EVENT_MOUSE_MOTION = 1024,  /* 0x400 */
    SDL_EVENT_MOUSE_BUTTON_DOWN = 1025,
    SDL_EVENT_MOUSE_BUTTON_UP = 1026,
    SDL_EVENT_MOUSE_WHEEL = 1027,
    SDL_EVENT_MOUSE_ADDED = 1028,
    SDL_EVENT_MOUSE_REMOVED = 1029,
    SDL_EVENT_JOYSTICK_AXIS_MOTION = 1536,  /* 0x600 */
    SDL_EVENT_JOYSTICK_BALL_MOTION = 1537,
    SDL_EVENT_JOYSTICK_HAT_MOTION = 1538,
    SDL_EVENT_JOYSTICK_BUTTON_DOWN = 1539,
    SDL_EVENT_JOYSTICK_BUTTON_UP = 1540,
    SDL_EVENT_JOYSTICK_ADDED = 1541,
    SDL_EVENT_JOYSTICK_REMOVED = 1542,
    SDL_EVENT_JOYSTICK_BATTERY_UPDATED = 1543,
    SDL_EVENT_JOYSTICK_UPDATE_COMPLETE = 1544,
    SDL_EVENT_GAMEPAD_AXIS_MOTION = 1616,  /* 0x650 */
    SDL_EVENT_GAMEPAD_BUTTON_DOWN = 1617,
    SDL_EVENT_GAMEPAD_BUTTON_UP = 1618,
    SDL_EVENT_GAMEPAD_ADDED = 1619,
    SDL_EVENT_GAMEPAD_REMOVED = 1620,
    SDL_EVENT_GAMEPAD_REMAPPED = 1621,
    SDL_EVENT_GAMEPAD_TOUCHPAD_DOWN = 1622,
    SDL_EVENT_GAMEPAD_TOUCHPAD_MOTION = 1623,
    SDL_EVENT_GAMEPAD_TOUCHPAD_UP = 1624,
    SDL_EVENT_GAMEPAD_SENSOR_UPDATE = 1625,
    SDL_EVENT_GAMEPAD_UPDATE_COMPLETE = 1626,
    SDL_EVENT_GAMEPAD_STEAM_HANDLE_UPDATED = 1627,
    SDL_EVENT_FINGER_DOWN = 1792,  /* 0x700 */
    SDL_EVENT_FINGER_UP = 1793,
    SDL_EVENT_FINGER_MOTION = 1794,
    SDL_EVENT_FINGER_CANCELED = 1795,
    SDL_EVENT_PINCH_BEGIN = 1808,  /* 0x710 */
    SDL_EVENT_PINCH_UPDATE = 1809,
    SDL_EVENT_PINCH_END = 1810,
    SDL_EVENT_CLIPBOARD_UPDATE = 2304,  /* 0x900 */
    SDL_EVENT_DROP_FILE = 4096,  /* 0x1000 */
    SDL_EVENT_DROP_TEXT = 4097,
    SDL_EVENT_DROP_BEGIN = 4098,
    SDL_EVENT_DROP_COMPLETE = 4099,
    SDL_EVENT_DROP_POSITION = 4100,
    SDL_EVENT_AUDIO_DEVICE_ADDED = 4352,  /* 0x1100 */
    SDL_EVENT_AUDIO_DEVICE_REMOVED = 4353,
    SDL_EVENT_AUDIO_DEVICE_FORMAT_CHANGED = 4354,
    SDL_EVENT_SENSOR_UPDATE = 4608,  /* 0x1200 */
    SDL_EVENT_PEN_PROXIMITY_IN = 4864,  /* 0x1300 */
    SDL_EVENT_PEN_PROXIMITY_OUT = 4865,
    SDL_EVENT_PEN_DOWN = 4866,
    SDL_EVENT_PEN_UP = 4867,
    SDL_EVENT_PEN_BUTTON_DOWN = 4868,
    SDL_EVENT_PEN_BUTTON_UP = 4869,
    SDL_EVENT_PEN_MOTION = 4870,
    SDL_EVENT_PEN_AXIS = 4871,
    SDL_EVENT_CAMERA_DEVICE_ADDED = 5120,  /* 0x1400 */
    SDL_EVENT_CAMERA_DEVICE_REMOVED = 5121,
    SDL_EVENT_CAMERA_DEVICE_APPROVED = 5122,
    SDL_EVENT_CAMERA_DEVICE_DENIED = 5123,
    SDL_EVENT_RENDER_TARGETS_RESET = 8192,  /* 0x2000 */
    SDL_EVENT_RENDER_DEVICE_RESET = 8193,
    SDL_EVENT_RENDER_DEVICE_LOST = 8194,
    SDL_EVENT_PRIVATE0 = 16384,  /* 0x4000 */
    SDL_EVENT_PRIVATE1 = 16385,
    SDL_EVENT_PRIVATE2 = 16386,
    SDL_EVENT_PRIVATE3 = 16387,
    SDL_EVENT_POLL_SENTINEL = 32512,  /* 0x7F00 */
    SDL_EVENT_USER = 32768,  /* 0x8000 */
    SDL_EVENT_LAST = 65535,  /* 0xFFFF */
    SDL_EVENT_ENUM_PADDING = 2147483647,  /* 0x7FFFFFFF */
}
/*
 * The type of action to request from SDL_PeepEvents().
 *
 * \since This enum is available since SDL 3.2.0.
 */
public enum SDL_EventAction
{
    SDL_ADDEVENT = 0,
    SDL_PEEKEVENT = 1,
    SDL_GETEVENT = 2,
}
/*
 * Fields shared by every event
 *
 * \since This struct is available since SDL 3.2.0.
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_CommonEvent
{
    public uint type;
    public uint reserved;
    public ulong timestamp;
}
/*
 * Display state change event data (event.display.*)
 *
 * \since This struct is available since SDL 3.2.0.
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_DisplayEvent
{
    public SDL_EventType type;
    public uint reserved;
    public ulong timestamp;
    public SDL_DisplayID displayID;
    public int data1;
    public int data2;
}
/*
 * Window state change event data (event.window.*)
 *
 * \since This struct is available since SDL 3.2.0.
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_WindowEvent
{
    public SDL_EventType type;
    public uint reserved;
    public ulong timestamp;
    public SDL_WindowID windowID;
    public int data1;
    public int data2;
}
/*
 * Keyboard device event structure (event.kdevice.*)
 *
 * \since This struct is available since SDL 3.2.0.
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_KeyboardDeviceEvent
{
    public SDL_EventType type;
    public uint reserved;
    public ulong timestamp;
    public SDL_KeyboardID which;
}
/*
 * Keyboard button event structure (event.key.*)
 *
 * The `key` is the base SDL_Keycode generated by pressing the `scancode`
 * using the current keyboard layout, applying any options specified in
 * SDL_HINT_KEYCODE_OPTIONS. You can get the SDL_Keycode corresponding to the
 * event scancode and modifiers directly from the keyboard layout, bypassing
 * SDL_HINT_KEYCODE_OPTIONS, by calling SDL_GetKeyFromScancode().
 *
 * \since This struct is available since SDL 3.2.0.
 *
 * \sa SDL_GetKeyFromScancode
 * \sa SDL_HINT_KEYCODE_OPTIONS
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_KeyboardEvent
{
    public SDL_EventType type;
    public uint reserved;
    public ulong timestamp;
    public SDL_WindowID windowID;
    public SDL_KeyboardID which;
    public SDL_Scancode scancode;
    public SDL_Keycode key;
    public SDL_Keymod mod;
    public ushort raw;
    public bool down;
    public bool repeat;
}
/*
 * Keyboard text editing event structure (event.edit.*)
 *
 * The start cursor is the position, in UTF-8 characters, where new typing
 * will be inserted into the editing text. The length is the number of UTF-8
 * characters that will be replaced by new typing.
 *
 * \since This struct is available since SDL 3.2.0.
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_TextEditingEvent
{
    public SDL_EventType type;
    public uint reserved;
    public ulong timestamp;
    public SDL_WindowID windowID;
    public byte* text;
    public int start;
    public int length;
}
/*
 * Keyboard IME candidates event structure (event.edit_candidates.*)
 *
 * \since This struct is available since SDL 3.2.0.
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_TextEditingCandidatesEvent
{
    public SDL_EventType type;
    public uint reserved;
    public ulong timestamp;
    public SDL_WindowID windowID;
    public byte** candidates;
    public int num_candidates;
    public int selected_candidate;
    public bool horizontal;
    public byte padding1;
    public byte padding2;
    public byte padding3;
}
/*
 * Keyboard text input event structure (event.text.*)
 *
 * This event will never be delivered unless text input is enabled by calling
 * SDL_StartTextInput(). Text input is disabled by default!
 *
 * \since This struct is available since SDL 3.2.0.
 *
 * \sa SDL_StartTextInput
 * \sa SDL_StopTextInput
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_TextInputEvent
{
    public SDL_EventType type;
    public uint reserved;
    public ulong timestamp;
    public SDL_WindowID windowID;
    public byte* text;
}
/*
 * Mouse device event structure (event.mdevice.*)
 *
 * \since This struct is available since SDL 3.2.0.
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_MouseDeviceEvent
{
    public SDL_EventType type;
    public uint reserved;
    public ulong timestamp;
    public SDL_MouseID which;
}
/*
 * Mouse motion event structure (event.motion.*)
 *
 * \since This struct is available since SDL 3.2.0.
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_MouseMotionEvent
{
    public SDL_EventType type;
    public uint reserved;
    public ulong timestamp;
    public SDL_WindowID windowID;
    public SDL_MouseID which;
    public SDL_MouseButtonFlags state;
    public float x;
    public float y;
    public float xrel;
    public float yrel;
}
/*
 * Mouse button event structure (event.button.*)
 *
 * \since This struct is available since SDL 3.2.0.
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_MouseButtonEvent
{
    public SDL_EventType type;
    public uint reserved;
    public ulong timestamp;
    public SDL_WindowID windowID;
    public SDL_MouseID which;
    public byte button;
    public bool down;
    public byte clicks;
    public byte padding;
    public float x;
    public float y;
}
/*
 * Mouse wheel event structure (event.wheel.*)
 *
 * \since This struct is available since SDL 3.2.0.
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_MouseWheelEvent
{
    public SDL_EventType type;
    public uint reserved;
    public ulong timestamp;
    public SDL_WindowID windowID;
    public SDL_MouseID which;
    public float x;
    public float y;
    public SDL_MouseWheelDirection direction;
    public float mouse_x;
    public float mouse_y;
    public int integer_x;
    public int integer_y;
}
/*
 * Joystick axis motion event structure (event.jaxis.*)
 *
 * \since This struct is available since SDL 3.2.0.
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_JoyAxisEvent
{
    public SDL_EventType type;
    public uint reserved;
    public ulong timestamp;
    public SDL_JoystickID which;
    public byte axis;
    public byte padding1;
    public byte padding2;
    public byte padding3;
    public short value;
    public ushort padding4;
}
/*
 * Joystick trackball motion event structure (event.jball.*)
 *
 * \since This struct is available since SDL 3.2.0.
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_JoyBallEvent
{
    public SDL_EventType type;
    public uint reserved;
    public ulong timestamp;
    public SDL_JoystickID which;
    public byte ball;
    public byte padding1;
    public byte padding2;
    public byte padding3;
    public short xrel;
    public short yrel;
}
/*
 * Joystick hat position change event structure (event.jhat.*)
 *
 * \since This struct is available since SDL 3.2.0.
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_JoyHatEvent
{
    public SDL_EventType type;
    public uint reserved;
    public ulong timestamp;
    public SDL_JoystickID which;
    public byte hat;
    public byte value;
    public byte padding1;
    public byte padding2;
}
/*
 * Joystick button event structure (event.jbutton.*)
 *
 * \since This struct is available since SDL 3.2.0.
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_JoyButtonEvent
{
    public SDL_EventType type;
    public uint reserved;
    public ulong timestamp;
    public SDL_JoystickID which;
    public byte button;
    public bool down;
    public byte padding1;
    public byte padding2;
}
/*
 * Joystick device event structure (event.jdevice.*)
 *
 * SDL will send JOYSTICK_ADDED events for devices that are already plugged in
 * during SDL_Init.
 *
 * \since This struct is available since SDL 3.2.0.
 *
 * \sa SDL_GamepadDeviceEvent
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_JoyDeviceEvent
{
    public SDL_EventType type;
    public uint reserved;
    public ulong timestamp;
    public SDL_JoystickID which;
}
/*
 * Joystick battery level change event structure (event.jbattery.*)
 *
 * \since This struct is available since SDL 3.2.0.
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_JoyBatteryEvent
{
    public SDL_EventType type;
    public uint reserved;
    public ulong timestamp;
    public SDL_JoystickID which;
    public SDL_PowerState state;
    public int percent;
}
/*
 * Gamepad axis motion event structure (event.gaxis.*)
 *
 * \since This struct is available since SDL 3.2.0.
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_GamepadAxisEvent
{
    public SDL_EventType type;
    public uint reserved;
    public ulong timestamp;
    public SDL_JoystickID which;
    public byte axis;
    public byte padding1;
    public byte padding2;
    public byte padding3;
    public short value;
    public ushort padding4;
}
/*
 * Gamepad button event structure (event.gbutton.*)
 *
 * \since This struct is available since SDL 3.2.0.
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_GamepadButtonEvent
{
    public SDL_EventType type;
    public uint reserved;
    public ulong timestamp;
    public SDL_JoystickID which;
    public byte button;
    public bool down;
    public byte padding1;
    public byte padding2;
}
/*
 * Gamepad device event structure (event.gdevice.*)
 *
 * Joysticks that are supported gamepads receive both an SDL_JoyDeviceEvent
 * and an SDL_GamepadDeviceEvent.
 *
 * SDL will send GAMEPAD_ADDED events for joysticks that are already plugged
 * in during SDL_Init() and are recognized as gamepads. It will also send
 * events for joysticks that get gamepad mappings at runtime.
 *
 * \since This struct is available since SDL 3.2.0.
 *
 * \sa SDL_JoyDeviceEvent
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_GamepadDeviceEvent
{
    public SDL_EventType type;
    public uint reserved;
    public ulong timestamp;
    public SDL_JoystickID which;
}
/*
 * Gamepad touchpad event structure (event.gtouchpad.*)
 *
 * \since This struct is available since SDL 3.2.0.
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_GamepadTouchpadEvent
{
    public SDL_EventType type;
    public uint reserved;
    public ulong timestamp;
    public SDL_JoystickID which;
    public int touchpad;
    public int finger;
    public float x;
    public float y;
    public float pressure;
}
/*
 * Gamepad sensor event structure (event.gsensor.*)
 *
 * \since This struct is available since SDL 3.2.0.
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_GamepadSensorEvent
{
    public SDL_EventType type;
    public uint reserved;
    public ulong timestamp;
    public SDL_JoystickID which;
    public int sensor;
    public fixed float data[3];
    public ulong sensor_timestamp;
}
/*
 * Audio device event structure (event.adevice.*)
 *
 * Note that SDL will send a SDL_EVENT_AUDIO_DEVICE_ADDED event for every
 * device it discovers during initialization. After that, this event will only
 * arrive when a device is hotplugged during the program's run.
 *
 * \since This struct is available since SDL 3.2.0.
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_AudioDeviceEvent
{
    public SDL_EventType type;
    public uint reserved;
    public ulong timestamp;
    public SDL_AudioDeviceID which;
    public bool recording;
    public byte padding1;
    public byte padding2;
    public byte padding3;
}
/*
 * Camera device event structure (event.cdevice.*)
 *
 * \since This struct is available since SDL 3.2.0.
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_CameraDeviceEvent
{
    public SDL_EventType type;
    public uint reserved;
    public ulong timestamp;
    public SDL_CameraID which;
}
/*
 * Renderer event structure (event.render.*)
 *
 * \since This struct is available since SDL 3.2.0.
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_RenderEvent
{
    public SDL_EventType type;
    public uint reserved;
    public ulong timestamp;
    public SDL_WindowID windowID;
}
/*
 * Touch finger event structure (event.tfinger.*)
 *
 * Coordinates in this event are normalized. `x` and `y` are normalized to a
 * range between 0.0f and 1.0f, relative to the window, so (0,0) is the top
 * left and (1,1) is the bottom right. Delta coordinates `dx` and `dy` are
 * normalized in the ranges of -1.0f (traversed all the way from the bottom or
 * right to all the way up or left) to 1.0f (traversed all the way from the
 * top or left to all the way down or right).
 *
 * Note that while the coordinates are _normalized_, they are not _clamped_,
 * which means in some circumstances you can get a value outside of this
 * range. For example, a renderer using logical presentation might give a
 * negative value when the touch is in the letterboxing. Some platforms might
 * report a touch outside of the window, which will also be outside of the
 * range.
 *
 * \since This struct is available since SDL 3.2.0.
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_TouchFingerEvent
{
    public SDL_EventType type;
    public uint reserved;
    public ulong timestamp;
    public SDL_TouchID touchID;
    public SDL_FingerID fingerID;
    public float x;
    public float y;
    public float dx;
    public float dy;
    public float pressure;
    public SDL_WindowID windowID;
}
/*
 * Pinch event structure (event.pinch.*)
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_PinchFingerEvent
{
    public SDL_EventType type;
    public uint reserved;
    public ulong timestamp;
    public float scale;
    public SDL_WindowID windowID;
}
/*
 * Pressure-sensitive pen proximity event structure (event.pproximity.*)
 *
 * When a pen becomes visible to the system (it is close enough to a tablet,
 * etc), SDL will send an SDL_EVENT_PEN_PROXIMITY_IN event with the new pen's
 * ID. This ID is valid until the pen leaves proximity again (has been removed
 * from the tablet's area, the tablet has been unplugged, etc). If the same
 * pen reenters proximity again, it will be given a new ID.
 *
 * Note that "proximity" means "close enough for the tablet to know the tool
 * is there." The pen touching and lifting off from the tablet while not
 * leaving the area are handled by SDL_EVENT_PEN_DOWN and SDL_EVENT_PEN_UP.
 *
 * Not all platforms have a window associated with the pen during proximity
 * events. Some wait until motion/button/etc events to offer this info.
 *
 * \since This struct is available since SDL 3.2.0.
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_PenProximityEvent
{
    public SDL_EventType type;
    public uint reserved;
    public ulong timestamp;
    public SDL_WindowID windowID;
    public SDL_PenID which;
}
/*
 * Pressure-sensitive pen motion event structure (event.pmotion.*)
 *
 * Depending on the hardware, you may get motion events when the pen is not
 * touching a tablet, for tracking a pen even when it isn't drawing. You
 * should listen for SDL_EVENT_PEN_DOWN and SDL_EVENT_PEN_UP events, or check
 * `pen_state & SDL_PEN_INPUT_DOWN` to decide if a pen is "drawing" when
 * dealing with pen motion.
 *
 * \since This struct is available since SDL 3.2.0.
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_PenMotionEvent
{
    public SDL_EventType type;
    public uint reserved;
    public ulong timestamp;
    public SDL_WindowID windowID;
    public SDL_PenID which;
    public SDL_PenInputFlags pen_state;
    public float x;
    public float y;
}
/*
 * Pressure-sensitive pen touched event structure (event.ptouch.*)
 *
 * These events come when a pen touches a surface (a tablet, etc), or lifts
 * off from one.
 *
 * \since This struct is available since SDL 3.2.0.
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_PenTouchEvent
{
    public SDL_EventType type;
    public uint reserved;
    public ulong timestamp;
    public SDL_WindowID windowID;
    public SDL_PenID which;
    public SDL_PenInputFlags pen_state;
    public float x;
    public float y;
    public bool eraser;
    public bool down;
}
/*
 * Pressure-sensitive pen button event structure (event.pbutton.*)
 *
 * This is for buttons on the pen itself that the user might click. The pen
 * itself pressing down to draw triggers a SDL_EVENT_PEN_DOWN event instead.
 *
 * \since This struct is available since SDL 3.2.0.
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_PenButtonEvent
{
    public SDL_EventType type;
    public uint reserved;
    public ulong timestamp;
    public SDL_WindowID windowID;
    public SDL_PenID which;
    public SDL_PenInputFlags pen_state;
    public float x;
    public float y;
    public byte button;
    public bool down;
}
/*
 * Pressure-sensitive pen pressure / angle event structure (event.paxis.*)
 *
 * You might get some of these events even if the pen isn't touching the
 * tablet.
 *
 * \since This struct is available since SDL 3.2.0.
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_PenAxisEvent
{
    public SDL_EventType type;
    public uint reserved;
    public ulong timestamp;
    public SDL_WindowID windowID;
    public SDL_PenID which;
    public SDL_PenInputFlags pen_state;
    public float x;
    public float y;
    public SDL_PenAxis axis;
    public float value;
}
/*
 * An event used to drop text or request a file open by the system
 * (event.drop.*)
 *
 * \since This struct is available since SDL 3.2.0.
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_DropEvent
{
    public SDL_EventType type;
    public uint reserved;
    public ulong timestamp;
    public SDL_WindowID windowID;
    public float x;
    public float y;
    public byte* source;
    public byte* data;
}
/*
 * An event triggered when the clipboard contents have changed
 * (event.clipboard.*)
 *
 * \since This struct is available since SDL 3.2.0.
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_ClipboardEvent
{
    public SDL_EventType type;
    public uint reserved;
    public ulong timestamp;
    public bool owner;
    public int num_mime_types;
    public byte** mime_types;
}
/*
 * Sensor event structure (event.sensor.*)
 *
 * \since This struct is available since SDL 3.2.0.
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_SensorEvent
{
    public SDL_EventType type;
    public uint reserved;
    public ulong timestamp;
    public SDL_SensorID which;
    public fixed float data[6];
    public ulong sensor_timestamp;
}
/*
 * The "quit requested" event
 *
 * \since This struct is available since SDL 3.2.0.
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_QuitEvent
{
    public SDL_EventType type;
    public uint reserved;
    public ulong timestamp;
}
/*
 * A user-defined event type (event.user.*)
 *
 * This event is unique; it is never created by SDL, but only by the
 * application. The event can be pushed onto the event queue using
 * SDL_PushEvent(). The contents of the structure members are completely up to
 * the programmer; the only requirement is that '''type''' is a value obtained
 * from SDL_RegisterEvents().
 *
 * \since This struct is available since SDL 3.2.0.
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_UserEvent
{
    public uint type;
    public uint reserved;
    public ulong timestamp;
    public SDL_WindowID windowID;
    public int code;
    public void* data1;
    public void* data2;
}
/*
 * The structure for all events in SDL.
 *
 * The SDL_Event structure is the core of all event handling in SDL. SDL_Event
 * is a union of all event structures used in SDL.
 *
 * \since This struct is available since SDL 3.2.0.
 */
[StructLayout(LayoutKind.Explicit)]
public unsafe struct SDL_Event
{
    [FieldOffset(0)] public uint type;
    [FieldOffset(0)] public SDL_CommonEvent common;
    [FieldOffset(0)] public SDL_DisplayEvent display;
    [FieldOffset(0)] public SDL_WindowEvent window;
    [FieldOffset(0)] public SDL_KeyboardDeviceEvent kdevice;
    [FieldOffset(0)] public SDL_KeyboardEvent key;
    [FieldOffset(0)] public SDL_TextEditingEvent edit;
    [FieldOffset(0)] public SDL_TextEditingCandidatesEvent edit_candidates;
    [FieldOffset(0)] public SDL_TextInputEvent text;
    [FieldOffset(0)] public SDL_MouseDeviceEvent mdevice;
    [FieldOffset(0)] public SDL_MouseMotionEvent motion;
    [FieldOffset(0)] public SDL_MouseButtonEvent button;
    [FieldOffset(0)] public SDL_MouseWheelEvent wheel;
    [FieldOffset(0)] public SDL_JoyDeviceEvent jdevice;
    [FieldOffset(0)] public SDL_JoyAxisEvent jaxis;
    [FieldOffset(0)] public SDL_JoyBallEvent jball;
    [FieldOffset(0)] public SDL_JoyHatEvent jhat;
    [FieldOffset(0)] public SDL_JoyButtonEvent jbutton;
    [FieldOffset(0)] public SDL_JoyBatteryEvent jbattery;
    [FieldOffset(0)] public SDL_GamepadDeviceEvent gdevice;
    [FieldOffset(0)] public SDL_GamepadAxisEvent gaxis;
    [FieldOffset(0)] public SDL_GamepadButtonEvent gbutton;
    [FieldOffset(0)] public SDL_GamepadTouchpadEvent gtouchpad;
    [FieldOffset(0)] public SDL_GamepadSensorEvent gsensor;
    [FieldOffset(0)] public SDL_AudioDeviceEvent adevice;
    [FieldOffset(0)] public SDL_CameraDeviceEvent cdevice;
    [FieldOffset(0)] public SDL_SensorEvent sensor;
    [FieldOffset(0)] public SDL_QuitEvent quit;
    [FieldOffset(0)] public SDL_UserEvent user;
    [FieldOffset(0)] public SDL_TouchFingerEvent tfinger;
    [FieldOffset(0)] public SDL_PinchFingerEvent pinch;
    [FieldOffset(0)] public SDL_PenProximityEvent pproximity;
    [FieldOffset(0)] public SDL_PenTouchEvent ptouch;
    [FieldOffset(0)] public SDL_PenMotionEvent pmotion;
    [FieldOffset(0)] public SDL_PenButtonEvent pbutton;
    [FieldOffset(0)] public SDL_PenAxisEvent paxis;
    [FieldOffset(0)] public SDL_RenderEvent render;
    [FieldOffset(0)] public SDL_DropEvent drop;
    [FieldOffset(0)] public SDL_ClipboardEvent clipboard;
    [FieldOffset(0)] public fixed byte padding[128];
}

public static unsafe partial class SDL
{
    /*
     * Pump the event loop, gathering events from the input devices.
     *
     * This function updates the event queue and internal input device state.
     *
     * SDL_PumpEvents() gathers all the pending input information from devices and
     * places it in the event queue. Without calls to SDL_PumpEvents() no events
     * would ever be placed on the queue. Often the need for calls to
     * SDL_PumpEvents() is hidden from the user since SDL_PollEvent() and
     * SDL_WaitEvent() implicitly call SDL_PumpEvents(). However, if you are not
     * polling or waiting for events (e.g. you are filtering them), then you must
     * call SDL_PumpEvents() to force an event queue update.
     *
     * \threadsafety This function should only be called on the main thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_PollEvent
     * \sa SDL_WaitEvent
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_PumpEvents();

    /*
     * Check the event queue for messages and optionally return them.
     *
     * `action` may be any of the following:
     *
     * - `SDL_ADDEVENT`: up to `numevents` events will be added to the back of the
     *   event queue.
     * - `SDL_PEEKEVENT`: `numevents` events at the front of the event queue,
     *   within the specified minimum and maximum type, will be returned to the
     *   caller and will _not_ be removed from the queue. If you pass NULL for
     *   `events`, then `numevents` is ignored and the total number of matching
     *   events will be returned.
     * - `SDL_GETEVENT`: up to `numevents` events at the front of the event queue,
     *   within the specified minimum and maximum type, will be returned to the
     *   caller and will be removed from the queue.
     *
     * You may have to call SDL_PumpEvents() before calling this function.
     * Otherwise, the events may not be ready to be filtered when you call
     * SDL_PeepEvents().
     *
     * \param events destination buffer for the retrieved events, may be NULL to
     *               leave the events in the queue and return the number of events
     *               that would have been stored.
     * \param numevents if action is SDL_ADDEVENT, the number of events to add
     *                  back to the event queue; if action is SDL_PEEKEVENT or
     *                  SDL_GETEVENT, the maximum number of events to retrieve.
     * \param action action to take; see [Remarks](#remarks) for details.
     * \param minType minimum value of the event type to be considered;
     *                SDL_EVENT_FIRST is a safe choice.
     * \param maxType maximum value of the event type to be considered;
     *                SDL_EVENT_LAST is a safe choice.
     * \returns the number of events actually stored or -1 on failure; call
     *          SDL_GetError() for more information.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_PollEvent
     * \sa SDL_PumpEvents
     * \sa SDL_PushEvent
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial int SDL_PeepEvents(SDL_Event* events, int numevents, SDL_EventAction action, uint minType, uint maxType);

    /*
     * Check for the existence of a certain event type in the event queue.
     *
     * If you need to check for a range of event types, use SDL_HasEvents()
     * instead.
     *
     * \param type the type of event to be queried; see SDL_EventType for details.
     * \returns true if events matching `type` are present, or false if events
     *          matching `type` are not present.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_HasEvents
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_HasEvent(uint type);

    /*
     * Check for the existence of certain event types in the event queue.
     *
     * If you need to check for a single event type, use SDL_HasEvent() instead.
     *
     * \param minType the low end of event type to be queried, inclusive; see
     *                SDL_EventType for details.
     * \param maxType the high end of event type to be queried, inclusive; see
     *                SDL_EventType for details.
     * \returns true if events with type >= `minType` and <= `maxType` are
     *          present, or false if not.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_HasEvents
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_HasEvents(uint minType, uint maxType);

    /*
     * Clear events of a specific type from the event queue.
     *
     * This will unconditionally remove any events from the queue that match
     * `type`. If you need to remove a range of event types, use SDL_FlushEvents()
     * instead.
     *
     * It's also normal to just ignore events you don't care about in your event
     * loop without calling this function.
     *
     * This function only affects currently queued events. If you want to make
     * sure that all pending OS events are flushed, you can call SDL_PumpEvents()
     * on the main thread immediately before the flush call.
     *
     * If you have user events with custom data that needs to be freed, you should
     * use SDL_PeepEvents() to remove and clean up those events before calling
     * this function.
     *
     * \param type the type of event to be cleared; see SDL_EventType for details.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_FlushEvents
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_FlushEvent(uint type);

    /*
     * Clear events of a range of types from the event queue.
     *
     * This will unconditionally remove any events from the queue that are in the
     * range of `minType` to `maxType`, inclusive. If you need to remove a single
     * event type, use SDL_FlushEvent() instead.
     *
     * It's also normal to just ignore events you don't care about in your event
     * loop without calling this function.
     *
     * This function only affects currently queued events. If you want to make
     * sure that all pending OS events are flushed, you can call SDL_PumpEvents()
     * on the main thread immediately before the flush call.
     *
     * \param minType the low end of event type to be cleared, inclusive; see
     *                SDL_EventType for details.
     * \param maxType the high end of event type to be cleared, inclusive; see
     *                SDL_EventType for details.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_FlushEvent
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_FlushEvents(uint minType, uint maxType);

    /*
     * Poll for currently pending events.
     *
     * If `event` is not NULL, the next event is removed from the queue and stored
     * in the SDL_Event structure pointed to by `event`. The 1 returned refers to
     * this event, immediately stored in the SDL Event structure -- not an event
     * to follow.
     *
     * If `event` is NULL, it simply returns 1 if there is an event in the queue,
     * but will not remove it from the queue.
     *
     * As this function may implicitly call SDL_PumpEvents(), you can only call
     * this function in the thread that set the video mode.
     *
     * SDL_PollEvent() is the favored way of receiving system events since it can
     * be done from the main loop and does not suspend the main loop while waiting
     * on an event to be posted.
     *
     * The common practice is to fully process the event queue once every frame,
     * usually as a first step before updating the game's state:
     *
     * ```c
     * while (game_is_still_running) {
     *     SDL_Event event;
     *     while (SDL_PollEvent(&event)) {  // poll until all events are handled!
     *         // decide what to do with this event.
     *     }
     *
     *     // update game state, draw the current frame
     * }
     * ```
     *
     * Note that Windows (and possibly other platforms) has a quirk about how it
     * handles events while dragging/resizing a window, which can cause this
     * function to block for significant amounts of time. Technical explanations
     * and solutions are discussed on the wiki:
     *
     * https://wiki.libsdl.org/SDL3/AppFreezeDuringDrag
     *
     * \param event the SDL_Event structure to be filled with the next event from
     *              the queue, or NULL.
     * \returns true if this got an event or false if there are none available.
     *
     * \threadsafety This function should only be called on the main thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_PushEvent
     * \sa SDL_WaitEvent
     * \sa SDL_WaitEventTimeout
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_PollEvent(SDL_Event* @event);

    /*
     * Wait indefinitely for the next available event.
     *
     * If `event` is not NULL, the next event is removed from the queue and stored
     * in the SDL_Event structure pointed to by `event`.
     *
     * As this function may implicitly call SDL_PumpEvents(), you can only call
     * this function in the thread that initialized the video subsystem.
     *
     * \param event the SDL_Event structure to be filled in with the next event
     *              from the queue, or NULL.
     * \returns true on success or false if there was an error while waiting for
     *          events; call SDL_GetError() for more information.
     *
     * \threadsafety This function should only be called on the main thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_PollEvent
     * \sa SDL_PushEvent
     * \sa SDL_WaitEventTimeout
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_WaitEvent(SDL_Event* @event);

    /*
     * Wait until the specified timeout (in milliseconds) for the next available
     * event.
     *
     * If `event` is not NULL, the next event is removed from the queue and stored
     * in the SDL_Event structure pointed to by `event`.
     *
     * As this function may implicitly call SDL_PumpEvents(), you can only call
     * this function in the thread that initialized the video subsystem.
     *
     * The timeout is not guaranteed, the actual wait time could be longer due to
     * system scheduling.
     *
     * \param event the SDL_Event structure to be filled in with the next event
     *              from the queue, or NULL.
     * \param timeoutMS the maximum number of milliseconds to wait for the next
     *                  available event.
     * \returns true if this got an event or false if the timeout elapsed without
     *          any events available.
     *
     * \threadsafety This function should only be called on the main thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_PollEvent
     * \sa SDL_PushEvent
     * \sa SDL_WaitEvent
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_WaitEventTimeout(SDL_Event* @event, int timeoutMS);

    /*
     * Add an event to the event queue.
     *
     * The event queue can actually be used as a two way communication channel.
     * Not only can events be read from the queue, but the user can also push
     * their own events onto it. `event` is a pointer to the event structure you
     * wish to push onto the queue. The event is copied into the queue, and the
     * caller may dispose of the memory pointed to after SDL_PushEvent() returns.
     *
     * Note: Pushing device input events onto the queue doesn't modify the state
     * of the device within SDL.
     *
     * Note: Events pushed onto the queue with SDL_PushEvent() get passed through
     * the event filter but events added with SDL_PeepEvents() do not.
     *
     * For pushing application-specific events, please use SDL_RegisterEvents() to
     * get an event type that does not conflict with other code that also wants
     * its own custom event types.
     *
     * \param event the SDL_Event to be added to the queue.
     * \returns true on success, false if the event was filtered or on failure;
     *          call SDL_GetError() for more information. A common reason for
     *          error is the event queue being full.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_PeepEvents
     * \sa SDL_PollEvent
     * \sa SDL_RegisterEvents
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_PushEvent(SDL_Event* @event);

    /*
     * Set up a filter to process all events before they are added to the internal
     * event queue.
     *
     * If you just want to see events without modifying them or preventing them
     * from being queued, you should use SDL_AddEventWatch() instead.
     *
     * If the filter function returns true when called, then the event will be
     * added to the internal queue. If it returns false, then the event will be
     * dropped from the queue, but the internal state will still be updated. This
     * allows selective filtering of dynamically arriving events.
     *
     * **WARNING**: Be very careful of what you do in the event filter function,
     * as it may run in a different thread! The exception is handling of
     * SDL_EVENT_WINDOW_EXPOSED, which is guaranteed to be sent from the OS on the
     * main thread and you are expected to redraw your window in response to this
     * event.
     *
     * On platforms that support it, if the quit event is generated by an
     * interrupt signal (e.g. pressing Ctrl-C), it will be delivered to the
     * application at the next event poll.
     *
     * Note: Disabled events never make it to the event filter function; see
     * SDL_SetEventEnabled().
     *
     * Note: Events pushed onto the queue with SDL_PushEvent() get passed through
     * the event filter, but events pushed onto the queue with SDL_PeepEvents() do
     * not.
     *
     * \param filter a function to call when an event happens.
     * \param userdata a pointer that is passed to `filter`.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_AddEventWatch
     * \sa SDL_SetEventEnabled
     * \sa SDL_GetEventFilter
     * \sa SDL_PeepEvents
     * \sa SDL_PushEvent
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_SetEventFilter(delegate* unmanaged[Cdecl]<void*, SDL_Event*, bool> filter, void* userdata);

    /*
     * Query the current event filter.
     *
     * This function can be used to "chain" filters, by saving the existing filter
     * before replacing it with a function that will call that saved filter.
     *
     * \param filter the current callback function will be stored here.
     * \param userdata the pointer that is passed to the current event filter will
     *                 be stored here.
     * \returns true on success or false if there is no event filter set.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_SetEventFilter
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_GetEventFilter(delegate* unmanaged[Cdecl]<void*, SDL_Event*, bool>* filter, void** userdata);

    /*
     * Add a callback to be triggered when an event is added to the event queue.
     *
     * `filter` will be called when an event happens, and its return value is
     * ignored.
     *
     * **WARNING**: Be very careful of what you do in the event filter function,
     * as it may run in a different thread!
     *
     * If the quit event is generated by a signal (e.g. SIGINT), it will bypass
     * the internal queue and be delivered to the watch callback immediately, and
     * arrive at the next event poll.
     *
     * Note: the callback is called for events posted by the user through
     * SDL_PushEvent(), but not for disabled events, nor for events by a filter
     * callback set with SDL_SetEventFilter(), nor for events posted by the user
     * through SDL_PeepEvents().
     *
     * \param filter an SDL_EventFilter function to call when an event happens.
     * \param userdata a pointer that is passed to `filter`.
     * \returns true on success or false on failure; call SDL_GetError() for more
     *          information.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_RemoveEventWatch
     * \sa SDL_SetEventFilter
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_AddEventWatch(delegate* unmanaged[Cdecl]<void*, SDL_Event*, bool> filter, void* userdata);

    /*
     * Remove an event watch callback added with SDL_AddEventWatch().
     *
     * This function takes the same input as SDL_AddEventWatch() to identify and
     * delete the corresponding callback.
     *
     * \param filter the function originally passed to SDL_AddEventWatch().
     * \param userdata the pointer originally passed to SDL_AddEventWatch().
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_AddEventWatch
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_RemoveEventWatch(delegate* unmanaged[Cdecl]<void*, SDL_Event*, bool> filter, void* userdata);

    /*
     * Run a specific filter function on the current event queue, removing any
     * events for which the filter returns false.
     *
     * See SDL_SetEventFilter() for more information. Unlike SDL_SetEventFilter(),
     * this function does not change the filter permanently, it only uses the
     * supplied filter until this function returns.
     *
     * \param filter the SDL_EventFilter function to call when an event happens.
     * \param userdata a pointer that is passed to `filter`.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetEventFilter
     * \sa SDL_SetEventFilter
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_FilterEvents(delegate* unmanaged[Cdecl]<void*, SDL_Event*, bool> filter, void* userdata);

    /*
     * Set the state of processing events by type.
     *
     * \param type the type of event; see SDL_EventType for details.
     * \param enabled whether to process the event or not.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_EventEnabled
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_SetEventEnabled(uint type, [MarshalAs(UnmanagedType.U1)] bool enabled);

    /*
     * Query the state of processing events by type.
     *
     * \param type the type of event; see SDL_EventType for details.
     * \returns true if the event is being processed, false otherwise.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_SetEventEnabled
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_EventEnabled(uint type);

    /*
     * Allocate a set of user-defined events, and return the beginning event
     * number for that set of events.
     *
     * \param numevents the number of events to be allocated.
     * \returns the beginning event number, or 0 if numevents is invalid or if
     *          there are not enough user-defined events left.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_PushEvent
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial uint SDL_RegisterEvents(int numevents);

    /*
     * Get window associated with an event.
     *
     * \param event an event containing a `windowID`.
     * \returns the associated window on success or NULL if there is none.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_PollEvent
     * \sa SDL_WaitEvent
     * \sa SDL_WaitEventTimeout
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_Window SDL_GetWindowFromEvent(SDL_Event* @event);

    /*
     * Generate an English description of an event.
     *
     * This will fill `buf` with a null-terminated string that might look
     * something like this:
     *
     * ```
     * SDL_EVENT_MOUSE_MOTION (timestamp=1140256324 windowid=2 which=0 state=0 x=492.99 y=139.09 xrel=52 yrel=6)
     * ```
     *
     * The exact format of the string is not guaranteed; it is intended for
     * logging purposes, to be read by a human, and not parsed by a computer.
     *
     * The returned value follows the same rules as SDL_snprintf(): `buf` will
     * always be NULL-terminated (unless `buflen` is zero), and will be truncated
     * if `buflen` is too small. The return code is the number of bytes needed for
     * the complete string, not counting the NULL-terminator, whether the string
     * was truncated or not. Unlike SDL_snprintf(), though, this function never
     * returns -1.
     *
     * \param event an event to describe. May be NULL.
     * \param buf the buffer to fill with the description string. May be NULL.
     * \param buflen the maximum bytes that can be written to `buf`.
     * \returns number of bytes needed for the full string, not counting the
     *          null-terminator byte.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.4.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial int SDL_GetEventDescription(SDL_Event* @event, byte* buf, int buflen);
}
