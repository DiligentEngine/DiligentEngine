namespace Diligent.Shell.SDL3;

using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using global::SDL3;
using Diligent.Core;

/// The desktop shell: one SDL3 backend covering Wayland, X11, Win32 and Cocoa.
///
/// We own the entry point, so SDL_SetMainReady is called before SDL_Init to stop SDL taking
/// main for itself.
///
/// DEGRADES rather than fails: with no display, MainWindow is null and IsRunning is false,
/// so a host exits immediately instead of crashing. That is what lets the whole shell be
/// exercised headlessly.
public sealed unsafe class SDL3Shell : IShell, IDisposable
{
    private readonly SDL3WindowManager m_windows = new SDL3WindowManager();
    private readonly SDL3InputManager m_input = new SDL3InputManager();
    private readonly SDL3DialogService m_dialogs;
    private bool m_initialized;
    private bool m_running = true;
    private Func<bool>? m_closeHandler;
    private bool m_inBackground;
    private Action? m_onEnterBackground;
    private Action? m_onEnterForeground;

    /// Collected during the pump and drained per frame by the host.
    private readonly List<DroppedFile> m_dropped = [];

    /// What SDL's event watch is handed as its user data: a handle to this shell. The Beef
    /// passed the object pointer, which a managed heap does not allow.
    private GCHandle m_self;

    public SDL3Shell()
        : this(WindowSettings.Create())
    {
    }

    public SDL3Shell(WindowSettings settings)
    {
        m_dialogs = new SDL3DialogService(m_windows);

        SDL.SDL_SetMainReady();

        // An application that draws the IME's composition in its fields asks for its text
        // (SDL reads the hint as it starts).
        if (settings.DrawsTextComposition)
        {
            SetHint(SDL.SDL_HINT_IME_IMPLEMENTED_UI, "composition");
        }

        if (RunningSystem.IsAndroid)
        {
            // The back button comes to the app as a key (KeyCode.Back), where by default
            // Android's activity takes it; what the game does not handle goes back to it
            // (PassBackToPlatform).
            SetHint(SDL.SDL_HINT_ANDROID_TRAP_BACK_BUTTON, "1");
        }

        if (!SDL.SDL_Init(SDL.SDL_INIT_VIDEO | SDL.SDL_INIT_GAMEPAD))
        {
            m_running = false;
            return;
        }

        m_initialized = true;
        m_self = GCHandle.Alloc(this);
        SDL.SDL_AddEventWatch(&OnWatchedEvent, (void*)GCHandle.ToIntPtr(m_self));
        m_windows.ReadScreens();

        if (m_windows.CreateWindow(settings).TryGetValue(out IWindow? main))
        {
            SDL3Window? window = m_windows.Find(main!.Id);
            if (window != null)
            {
                m_input.SetWindow(window.Handle);
            }
        }
        else
        {
            m_running = false;
        }
    }

    /// Android: the app goes to the background, kept as it is (Activity.moveTaskToBack).
    ///
    /// NOT PORTED, and deliberately left as nothing rather than as something that looks like
    /// it works. The Beef reached Android's activity through a hand laid out JNI function
    /// table, indexing jni.h's JNINativeInterface by ordinal. That is the kind of thing a
    /// .NET Android build does through its own Java interop, and this shell has no Android
    /// build yet (open question 1). A desktop has no back of its own, so the method is a no
    /// op there either way, which is what the interface's default already says.
    public void PassBackToPlatform()
    {
    }

    /// Devices and windows first, then SDL: anything SDL owned that is freed after
    /// SDL_Quit calls into a subsystem that no longer exists.
    ///
    /// The Beef did this from a destructor. A C# finalizer must not call into SDL from
    /// another thread, so the host disposes the shell.
    public void Dispose()
    {
        m_input.ReleaseDevices();
        m_windows.DestroyAllNow();
        m_dialogs.Destroy();
        if (m_initialized)
        {
            SDL.SDL_RemoveEventWatch(&OnWatchedEvent, (void*)GCHandle.ToIntPtr(m_self));
            SDL.SDL_Quit();
            m_initialized = false;
        }

        if (m_self.IsAllocated)
        {
            m_self.Free();
        }
    }

    /// SDL's event watch: the app's going to the background and coming back are answered as
    /// SDL raises them, not when the queue is next drained (the platform may take the
    /// window's surface away once the background one returns). The earliest word of going,
    /// and the last of coming back (the window's new surface is there by then). On Android
    /// SDL raises both on the thread that pumps its events, the app's own.
    /// Returns a BYTE, not a bool: an `[UnmanagedCallersOnly]` method may only use blittable
    /// types and C# `bool` is not one, which the runtime says as "Non-blittable parameter
    /// types are invalid for UnmanagedCallersOnly methods" the first time the method is
    /// prepared. SDL's own bool is one byte, so the binding spells the callback type with
    /// `byte` and one is what this answers: non zero to keep the event.
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static byte OnWatchedEvent(void* userData, SDL_Event* e)
    {
        if ((userData == null)
            || GCHandle.FromIntPtr((IntPtr)userData).Target is not SDL3Shell shell)
        {
            return 1;
        }

        if (((SDL_EventType)e->type == SDL_EventType.SDL_EVENT_WILL_ENTER_BACKGROUND)
            && !shell.m_inBackground)
        {
            shell.m_inBackground = true;
            shell.m_onEnterBackground?.Invoke();
        }
        else if (((SDL_EventType)e->type == SDL_EventType.SDL_EVENT_DID_ENTER_FOREGROUND)
            && shell.m_inBackground)
        {
            shell.m_inBackground = false;
            shell.m_onEnterForeground?.Invoke();
        }

        return 1;
    }

    public IWindowManager WindowManager => m_windows;

    public IWindow? MainWindow => m_windows.MainWindow;

    public IInputManager Input => m_input;

    public IDialogService Dialogs => m_dialogs;

    /// Running until an exit is asked for or the main window goes.
    public bool IsRunning
    {
        get
        {
            IWindow? main = m_windows.MainWindow;
            return m_running && (main != null) && main.IsOpen;
        }
    }

    public void RequestExit() => m_running = false;

    public bool InBackground => m_inBackground;

    public void SetBackgroundHandlers(Action? onEnterBackground, Action? onEnterForeground)
    {
        m_onEnterBackground = onEnterBackground;
        m_onEnterForeground = onEnterForeground;
    }

    /// Replaces any previous handler. The Beef took ownership of the delegate and deleted
    /// the old one; the collector owns it here, so it is only a field assignment.
    public void SetMainWindowCloseHandler(Func<bool>? handler) => m_closeHandler = handler;

    public void DrainDroppedFiles(List<DroppedFile> outFiles)
    {
        ArgumentNullException.ThrowIfNull(outFiles);

        foreach (DroppedFile dropped in m_dropped)
        {
            outFiles.Add(dropped);
        }

        m_dropped.Clear();
    }

    public void SetClipboardText(string text)
    {
        // Null terminated for the C call.
        using Utf8String owned = new Utf8String(text);
        SDL.SDL_SetClipboardText(owned.Pointer);
    }

    /// SDL allocates the text and the caller frees it.
    public string GetClipboardText()
    {
        byte* text = SDL.SDL_GetClipboardText();
        if (text == null)
        {
            return string.Empty;
        }

        try
        {
            return Marshal.PtrToStringUTF8((IntPtr)text) ?? string.Empty;
        }
        finally
        {
            SDL.SDL_free(text);
        }
    }

    public bool HasClipboardText => SDL.SDL_HasClipboardText();

    /// Drains SDL's queue into this frame's state.
    ///
    /// The devices are rolled FIRST, so everything the loop then delivers belongs to this
    /// frame and the pressed and released edges compare against the last one.
    ///
    /// Every input event is both EMITTED and folded into the device snapshot. The stream is
    /// the source of truth and the snapshot is a fold over it; maintaining them separately
    /// is how polling and event handling come to disagree.
    public void ProcessEvents()
    {
        m_input.Update();
        m_windows.ClearEvents();

        SDL_Event e = default;
        while (SDL.SDL_PollEvent(&e))
        {
            // SDL types the field as a raw integer so user events, which are outside the
            // enumeration, still fit. Everything switched on here IS in it.
            switch ((SDL_EventType)e.type)
            {
                case SDL_EventType.SDL_EVENT_DROP_FILE:
                    if (e.drop.data != null)
                    {
                        DroppedFile dropped = new DroppedFile();
                        dropped.Window = e.drop.windowID;
                        dropped.X = e.drop.x;
                        dropped.Y = e.drop.y;
                        dropped.Path =
                            Marshal.PtrToStringUTF8((IntPtr)e.drop.data) ?? string.Empty;
                        m_dropped.Add(dropped);
                    }

                    break;

                case SDL_EventType.SDL_EVENT_QUIT:
                {
                    // Interceptable, like the close button: an application with unsaved work
                    // gets to ask before it goes.
                    if (!RequestMainWindowClose())
                    {
                        break;
                    }

                    IWindow? main = m_windows.MainWindow;
                    if (main != null)
                    {
                        main.Close();
                        m_windows.PushEvent(CloseEvent(main.Id));
                    }

                    m_running = false;
                    break;
                }

                case SDL_EventType.SDL_EVENT_WINDOW_CLOSE_REQUESTED:
                    HandleCloseRequested(e.window.windowID);
                    break;

                case SDL_EventType.SDL_EVENT_WINDOW_RESIZED:
                {
                    uint resizedId = e.window.windowID;
                    SDL3Window? window = m_windows.Find(resizedId);
                    if (window != null)
                    {
                        uint width = (uint)e.window.data1;
                        uint height = (uint)e.window.data2;
                        window.OnResized(width, height);

                        WindowEvent resized = default;
                        resized.Type = WindowEventType.Resized;
                        resized.WindowId = resizedId;
                        resized.Width = width;
                        resized.Height = height;
                        m_windows.PushEvent(resized);
                    }

                    break;
                }

                case SDL_EventType.SDL_EVENT_WINDOW_PIXEL_SIZE_CHANGED:
                {
                    // The pixels changed without the units (the window moved to a display of
                    // another scale, or the scale changed): a resize to whoever sizes by
                    // pixels.
                    uint changedId = e.window.windowID;
                    SDL3Window? window = m_windows.Find(changedId);
                    if (window != null)
                    {
                        WindowEvent changed = default;
                        changed.Type = WindowEventType.Resized;
                        changed.WindowId = changedId;
                        changed.Width = window.Width;
                        changed.Height = window.Height;
                        m_windows.PushEvent(changed);
                    }

                    break;
                }

                case SDL_EventType.SDL_EVENT_WINDOW_MOVED:
                {
                    WindowEvent moved =
                        SimpleEvent(WindowEventType.Moved, e.window.windowID);
                    moved.X = e.window.data1;
                    moved.Y = e.window.data2;
                    m_windows.PushEvent(moved);
                    break;
                }

                // A screen came, went, moved or was rescaled.
                case SDL_EventType.SDL_EVENT_DISPLAY_ORIENTATION:
                case SDL_EventType.SDL_EVENT_DISPLAY_ADDED:
                case SDL_EventType.SDL_EVENT_DISPLAY_REMOVED:
                case SDL_EventType.SDL_EVENT_DISPLAY_MOVED:
                case SDL_EventType.SDL_EVENT_DISPLAY_DESKTOP_MODE_CHANGED:
                case SDL_EventType.SDL_EVENT_DISPLAY_CONTENT_SCALE_CHANGED:
                case SDL_EventType.SDL_EVENT_DISPLAY_USABLE_BOUNDS_CHANGED:
                    m_windows.ReadScreens();
                    break;

                case SDL_EventType.SDL_EVENT_WINDOW_EXPOSED:
                    m_windows.PushEvent(
                        SimpleEvent(WindowEventType.Exposed, e.window.windowID));
                    break;

                case SDL_EventType.SDL_EVENT_WINDOW_FOCUS_GAINED:
                {
                    uint focusedId = e.window.windowID;

                    // The routing authority for the keyboard and the pads, which are not
                    // bound to a window the way the pointer is.
                    m_input.SetFocusWindow(focusedId);
                    m_windows.PushEvent(
                        SimpleEvent(WindowEventType.FocusGained, focusedId));
                    break;
                }

                case SDL_EventType.SDL_EVENT_WINDOW_FOCUS_LOST:
                {
                    uint blurredId = e.window.windowID;

                    // Only if it is still the focused one: focus can have moved on already.
                    if (m_input.FocusedWindow == blurredId)
                    {
                        m_input.SetFocusWindow(0);
                    }

                    m_windows.PushEvent(SimpleEvent(WindowEventType.FocusLost, blurredId));
                    break;
                }

                case SDL_EventType.SDL_EVENT_WINDOW_MOUSE_ENTER:
                    m_input.SetHoverWindow(e.window.windowID);
                    break;

                case SDL_EventType.SDL_EVENT_WINDOW_MOUSE_LEAVE:
                    if (m_input.HoverWindow == e.window.windowID)
                    {
                        m_input.SetHoverWindow(0);
                    }

                    break;

                case SDL_EventType.SDL_EVENT_KEY_DOWN:
                case SDL_EventType.SDL_EVENT_KEY_UP:
                {
                    InputEvent key = default;
                    key.Kind = e.key.down ? InputEventKind.KeyDown : InputEventKind.KeyUp;
                    key.Window = e.key.windowID;
                    key.Key = SDL3KeyMap.Key(e.key.scancode);
                    key.Modifiers = SDL3KeyMap.Modifiers(e.key.mod);
                    m_input.EmitEvent(key);

                    // A key this shell does not name still reaches the stream, so a consumer
                    // that works in scancodes is not cut off; it is simply not folded into
                    // the snapshot, which is indexed by KeyCode.
                    if (key.Key != KeyCode.Unknown)
                    {
                        m_input.KeyboardDevice.SetKey(key.Key, e.key.down);
                        m_input.KeyboardDevice.SetModifiers(key.Modifiers);
                    }

                    break;
                }

                case SDL_EventType.SDL_EVENT_TEXT_INPUT:
                {
                    // Only arrives once SDL_StartTextInput has run, which the UI drives from
                    // whatever holds focus. One event may carry SEVERAL characters, so the
                    // whole UTF-8 run is copied and the consumer decodes it.
                    InputEvent text = default;
                    text.Kind = InputEventKind.TextInput;
                    text.Window = e.text.windowID;

                    // Bounded by the payload, so a long composition is TRUNCATED, between
                    // whole characters, rather than written past the end of a fixed array.
                    InputEvent.CopyEventText(ref text.Text, NulTerminated(e.text.text));
                    m_input.EmitEvent(text);
                    break;
                }

                case SDL_EventType.SDL_EVENT_TEXT_EDITING:
                {
                    // An IME's composition, when the application draws it
                    // (DrawsTextComposition).
                    InputEvent editing = default;
                    editing.Kind = InputEventKind.TextEditing;
                    editing.Window = e.edit.windowID;
                    InputEvent.CopyEventText(ref editing.Text,
                        NulTerminated(e.edit.text));
                    editing.EditCursor = e.edit.start;
                    editing.EditLength = e.edit.length;
                    m_input.EmitEvent(editing);
                    break;
                }

                case SDL_EventType.SDL_EVENT_MOUSE_MOTION:
                {
                    m_input.SetHoverWindow(e.motion.windowID);
                    InputEvent motion = default;
                    motion.Kind = InputEventKind.MouseMove;
                    motion.Window = e.motion.windowID;
                    motion.X = e.motion.x;
                    motion.Y = e.motion.y;
                    motion.DX = e.motion.xrel;
                    motion.DY = e.motion.yrel;

                    // A Shift drag: SDL's mouse events carry no modifiers.
                    motion.Modifiers = SDL3KeyMap.Modifiers(SDL.SDL_GetModState());
                    m_input.EmitEvent(motion);
                    m_input.MouseDevice.OnMotion(e.motion.x, e.motion.y, e.motion.xrel,
                        e.motion.yrel, motion.Window, motion.Modifiers);
                    break;
                }

                case SDL_EventType.SDL_EVENT_MOUSE_BUTTON_DOWN:
                case SDL_EventType.SDL_EVENT_MOUSE_BUTTON_UP:
                {
                    bool down = (SDL_EventType)e.type
                        == SDL_EventType.SDL_EVENT_MOUSE_BUTTON_DOWN;
                    InputEvent button = default;
                    button.Kind = down
                        ? InputEventKind.MouseButtonDown
                        : InputEventKind.MouseButtonUp;
                    button.Window = e.button.windowID;
                    button.Button = SDL3KeyMap.Mouse(e.button.button);
                    button.X = e.button.x;
                    button.Y = e.button.y;

                    // A Shift+click.
                    button.Modifiers = SDL3KeyMap.Modifiers(SDL.SDL_GetModState());
                    m_input.EmitEvent(button);
                    m_input.MouseDevice.OnButton(e.button.button, down, button.X, button.Y,
                        button.Window, button.Modifiers);
                    break;
                }

                case SDL_EventType.SDL_EVENT_MOUSE_WHEEL:
                {
                    InputEvent wheel = default;
                    wheel.Kind = InputEventKind.MouseWheel;
                    wheel.Window = e.wheel.windowID;
                    wheel.X = e.wheel.x;
                    wheel.Y = e.wheel.y;

                    // A Ctrl+wheel.
                    wheel.Modifiers = SDL3KeyMap.Modifiers(SDL.SDL_GetModState());
                    m_input.EmitEvent(wheel);
                    m_input.MouseDevice.OnWheel(e.wheel.x, e.wheel.y);
                    break;
                }

                // A touchscreen's fingers only: a trackpad's are the mouse already, and its
                // pinch comes as one gesture (below), so they are not taken for touches on
                // the window.
                case SDL_EventType.SDL_EVENT_FINGER_DOWN:
                case SDL_EventType.SDL_EVENT_FINGER_MOTION:
                {
                    if (IsTrackpad(e.tfinger.touchID))
                    {
                        break;
                    }

                    InputEvent finger = default;
                    finger.Kind = ((SDL_EventType)e.type
                        == SDL_EventType.SDL_EVENT_FINGER_DOWN)
                        ? InputEventKind.TouchDown
                        : InputEventKind.TouchMove;
                    finger.Window = e.tfinger.windowID;
                    finger.TouchId = e.tfinger.fingerID;
                    finger.X = e.tfinger.x;
                    finger.Y = e.tfinger.y;
                    finger.Value = e.tfinger.pressure;
                    m_input.EmitEvent(finger);

                    // In the mouse's coordinates too (SDL window coordinates): normalized
                    // times the window's size.
                    int width = 0;
                    int height = 0;
                    SDL_Window touched = SDL.SDL_GetWindowFromID(e.tfinger.windowID);
                    if (!touched.IsNull)
                    {
                        SDL.SDL_GetWindowSize(touched, &width, &height);
                    }

                    m_input.TouchDevice.AddOrUpdate(new TouchPoint(finger.TouchId,
                        finger.X, finger.Y, finger.Value, finger.X * width,
                        finger.Y * height));
                    break;
                }

                case SDL_EventType.SDL_EVENT_FINGER_UP:
                case SDL_EventType.SDL_EVENT_FINGER_CANCELED:
                {
                    if (IsTrackpad(e.tfinger.touchID))
                    {
                        break;
                    }

                    InputEvent lifted = default;
                    lifted.Kind = ((SDL_EventType)e.type
                        == SDL_EventType.SDL_EVENT_FINGER_UP)
                        ? InputEventKind.TouchUp
                        : InputEventKind.TouchCancel;
                    lifted.Window = e.tfinger.windowID;
                    lifted.TouchId = e.tfinger.fingerID;
                    lifted.X = e.tfinger.x;
                    lifted.Y = e.tfinger.y;
                    m_input.EmitEvent(lifted);
                    m_input.TouchDevice.Remove(lifted.TouchId);
                    break;
                }

                case SDL_EventType.SDL_EVENT_PINCH_BEGIN:
                case SDL_EventType.SDL_EVENT_PINCH_UPDATE:
                case SDL_EventType.SDL_EVENT_PINCH_END:
                {
                    InputEvent pinch = default;
                    pinch.Kind = (SDL_EventType)e.type switch
                    {
                        SDL_EventType.SDL_EVENT_PINCH_BEGIN => InputEventKind.PinchBegin,
                        SDL_EventType.SDL_EVENT_PINCH_UPDATE => InputEventKind.PinchUpdate,
                        _ => InputEventKind.PinchEnd,
                    };
                    pinch.Window = e.pinch.windowID;
                    pinch.Value = e.pinch.scale;
                    m_input.EmitEvent(pinch);
                    break;
                }

                case SDL_EventType.SDL_EVENT_GAMEPAD_ADDED:
                    m_input.AddGamepad(e.gdevice.which);
                    break;

                case SDL_EventType.SDL_EVENT_GAMEPAD_REMOVED:
                    m_input.RemoveGamepad(e.gdevice.which);
                    break;

                case SDL_EventType.SDL_EVENT_GAMEPAD_BUTTON_DOWN:
                case SDL_EventType.SDL_EVENT_GAMEPAD_BUTTON_UP:
                {
                    SDL3Gamepad? pad = m_input.FindGamepadById(e.gbutton.which);
                    if (pad == null)
                    {
                        break;
                    }

                    GamepadButton mapped =
                        SDL3KeyMap.Button((SDL_GamepadButton)e.gbutton.button);

                    // A button this shell does not name is DROPPED rather than folded onto
                    // a neighbour, which would fire the wrong action.
                    if (mapped == GamepadButton.Count)
                    {
                        break;
                    }

                    bool down = (SDL_EventType)e.type
                        == SDL_EventType.SDL_EVENT_GAMEPAD_BUTTON_DOWN;
                    InputEvent padEvent = default;
                    padEvent.Kind = down
                        ? InputEventKind.GamepadButtonDown
                        : InputEventKind.GamepadButtonUp;

                    // Pads are not bound to a window, so they are tagged with whichever
                    // one has the focus.
                    padEvent.Window = m_input.FocusedWindow;
                    padEvent.Gamepad = pad.Index;
                    padEvent.PadButton = mapped;
                    m_input.EmitEvent(padEvent);
                    pad.SetButton(mapped, down);
                    break;
                }

                case SDL_EventType.SDL_EVENT_GAMEPAD_AXIS_MOTION:
                {
                    SDL3Gamepad? pad = m_input.FindGamepadById(e.gaxis.which);
                    if (pad == null)
                    {
                        break;
                    }

                    GamepadAxis axis = SDL3KeyMap.Axis((SDL_GamepadAxis)e.gaxis.axis);
                    if (axis == GamepadAxis.Count)
                    {
                        break;
                    }

                    InputEvent moved = default;
                    moved.Kind = InputEventKind.GamepadAxis;
                    moved.Window = m_input.FocusedWindow;
                    moved.Gamepad = pad.Index;
                    moved.PadAxis = axis;
                    moved.Value = e.gaxis.value / 32767.0f;
                    m_input.EmitEvent(moved);

                    // Not folded: the pad reads its axes live from SDL, so there is no
                    // snapshot to update.
                    break;
                }

                default:
                    break;
            }
        }
    }

    /// Asks the installed handler whether the main window may close. No handler means yes.
    public bool RequestMainWindowClose() => (m_closeHandler == null) || m_closeHandler();

    /// A vetoed main window close does NOTHING: no event, no teardown. The application
    /// carries on and exits later on its own terms.
    private void HandleCloseRequested(uint id)
    {
        IWindow? main = m_windows.MainWindow;
        bool isMain = (main != null) && (main.Id == id);

        if (isMain && !RequestMainWindowClose())
        {
            return;
        }

        m_windows.PushEvent(CloseEvent(id));

        // A secondary window closing is the application's business, delivered as an event.
        // The main one closing stops the shell.
        if (isMain)
        {
            main!.Close();
            m_running = false;
        }
    }

    private static WindowEvent CloseEvent(uint id) =>
        SimpleEvent(WindowEventType.CloseRequested, id);

    private static WindowEvent SimpleEvent(WindowEventType type, uint id)
    {
        WindowEvent e = default;
        e.Type = type;
        e.WindowId = id;
        return e;
    }

    /// A trackpad's touch device: SDL reports its fingers as touches too, and its pinch as a
    /// gesture.
    private static bool IsTrackpad(ulong touch)
    {
        SDL_TouchDeviceType type = SDL.SDL_GetTouchDeviceType(touch);
        return (type == SDL_TouchDeviceType.SDL_TOUCH_DEVICE_INDIRECT_ABSOLUTE)
            || (type == SDL_TouchDeviceType.SDL_TOUCH_DEVICE_INDIRECT_RELATIVE);
    }

    /// SDL's event text is a `char*` into the event; the copier takes a span, so the length
    /// is found here. Bounded by the event's own payload.
    private static ReadOnlySpan<byte> NulTerminated(byte* text)
    {
        if (text == null)
        {
            return default;
        }

        return MemoryMarshal.CreateReadOnlySpanFromNullTerminated(text);
    }

    private static void SetHint(string name, string value)
    {
        using Utf8String ownedName = new Utf8String(name);
        using Utf8String ownedValue = new Utf8String(value);
        SDL.SDL_SetHint(ownedName.Pointer, ownedValue.Pointer);
    }
}
