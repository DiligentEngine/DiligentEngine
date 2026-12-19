using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Diligent.Shell.Web;

/// Every input device for a canvas, fed by the browser's HTML5 listeners.
///
/// Keys are listened for on the WINDOW and pointers on the CANVAS. That split is deliberate: a
/// canvas only receives key events while it holds DOM focus, which it loses to any other element
/// on the page, whereas the pointer must not fire for clicks outside the canvas.
///
/// The listeners do not touch the devices. They queue, and Update drains the queue once a frame,
/// so a frame reads one coherent snapshot. See WebRawEvent.
///
/// THE MANAGER REACHES ITS CALLBACKS THROUGH A GCHANDLE. The Beef passed
/// `Internal.UnsafeCastToPtr(this)` as userData, which a tracing collector cannot be given: the
/// browser keeps that pointer for as long as the listener lives, across any number of
/// collections. So a normal (not pinned) GCHandle is allocated once, its IntPtr is the userData,
/// and the callback turns it back into the manager. The handle is what Dispose frees, and it is
/// why this type is IDisposable where the Beef's had only a destructor.
internal sealed unsafe class WebInputManager : IInputManager, IDisposable
{
    private const int MaxGamepads = 4;

    private readonly WebKeyboard m_keyboard = new WebKeyboard();
    private readonly WebMouse m_mouse = new WebMouse();
    private readonly WebTouch m_touch = new WebTouch();
    private readonly WebGamepad[] m_slots = new WebGamepad[MaxGamepads];
    private readonly List<IGamepad> m_connected = [];

    private readonly List<WebRawEvent> m_queue = [];
    private readonly List<InputEvent> m_events = [];

    private GCHandle m_self;
    private byte* m_selector;
    private uint m_mainWindow;

    /// The window whose text input (StartTextInput) decides whether a key press types.
    private IWindow? m_textWindow;
    private float m_pointerScaleX = 1.0f;
    private float m_pointerScaleY = 1.0f;

    /// The finger the mouse copies (CopyFingerToMouse), while one is down.
    private ulong m_mouseFinger;
    private bool m_mouseFingerDown;

    /// The canvas's backing size: touches normalize over it.
    private float m_backingWidth;
    private float m_backingHeight;

    public WebInputManager()
    {
        for (int i = 0; i < MaxGamepads; i++)
        {
            m_slots[i] = new WebGamepad();
        }
    }

    public IKeyboard Keyboard => m_keyboard;

    public IMouse Mouse => m_mouse;

    public ITouch Touch => m_touch;

    public int GamepadCount => m_connected.Count;

    public ReadOnlySpan<InputEvent> Events => CollectionsMarshal.AsSpan(m_events);

    /// One canvas, so whatever is hovered or focused is that window.
    public uint HoverWindow => m_mainWindow;

    public uint FocusedWindow => m_mainWindow;

    public IGamepad? GetGamepad(int index)
    {
        if ((index < 0) || (index >= m_connected.Count))
        {
            return null;
        }

        return m_connected[index];
    }

    /// Wires the listeners to the page. Called once by the shell, after the canvas exists.
    ///
    /// Takes the canvas's ALREADY PINNED selector rather than a string: the browser holds the
    /// pointer for the life of the listener, and the window owns that memory.
    public void RegisterCallbacks(byte* selector, uint mainWindowId)
    {
        m_mainWindow = mainWindowId;
        m_selector = selector;

        if (!OperatingSystem.IsBrowser())
        {
            return;
        }

        m_self = GCHandle.Alloc(this);
        void* self = (void*)GCHandle.ToIntPtr(m_self);
        byte* canvas = selector;
        byte* window = EmscriptenHtml5.TargetWindow;

        _ = EmscriptenHtml5.SetKeyDownCallback(window, self, 0, &OnKey,
            EmscriptenHtml5.PthreadMain);
        _ = EmscriptenHtml5.SetKeyUpCallback(window, self, 0, &OnKey,
            EmscriptenHtml5.PthreadMain);

        _ = EmscriptenHtml5.SetMouseMoveCallback(canvas, self, 0, &OnMouseMove,
            EmscriptenHtml5.PthreadMain);
        _ = EmscriptenHtml5.SetMouseDownCallback(canvas, self, 0, &OnMouseButton,
            EmscriptenHtml5.PthreadMain);

        // Pointer lock (a game's mouse look): asked for the canvas, and the document says when
        // the lock holds or ends.
        m_mouse.SetCanvas(canvas);
        _ = EmscriptenHtml5.SetPointerLockChangeCallback(EmscriptenHtml5.TargetDocument, self, 0,
            &OnPointerLockChange, EmscriptenHtml5.PthreadMain);

        // The release on the window: a drag that leaves the canvas lets go out there, and only
        // the window hears it (a button never released stays held in the game).
        _ = EmscriptenHtml5.SetMouseUpCallback(window, self, 0, &OnMouseButton,
            EmscriptenHtml5.PthreadMain);
        _ = EmscriptenHtml5.SetWheelCallback(canvas, self, 0, &OnWheel,
            EmscriptenHtml5.PthreadMain);

        _ = EmscriptenHtml5.SetTouchStartCallback(canvas, self, 0, &OnTouch,
            EmscriptenHtml5.PthreadMain);
        _ = EmscriptenHtml5.SetTouchMoveCallback(canvas, self, 0, &OnTouch,
            EmscriptenHtml5.PthreadMain);
        _ = EmscriptenHtml5.SetTouchEndCallback(canvas, self, 0, &OnTouch,
            EmscriptenHtml5.PthreadMain);
        _ = EmscriptenHtml5.SetTouchCancelCallback(canvas, self, 0, &OnTouch,
            EmscriptenHtml5.PthreadMain);

        // Focus leaving the page, or the page hidden: the releases that follow go elsewhere, so
        // whatever is held is let go (no key stuck down after an Alt+Tab).
        _ = EmscriptenHtml5.SetBlurCallback(window, self, 0, &OnBlur,
            EmscriptenHtml5.PthreadMain);
        _ = EmscriptenHtml5.SetVisibilityChangeCallback(self, 0, &OnVisibilityChange,
            EmscriptenHtml5.PthreadMain);

        // Gamepads are POLLED in Update: a browser reveals a pad only after the user presses
        // something on it, so there is nothing to register for.
    }

    /// The window whose text input decides whether a key press types: the canvas's.
    internal void SetTextWindow(IWindow? window) => m_textWindow = window;

    /// Queues one key event, and the character it produced when the window takes text. `produced`
    /// is the DOM's `key`: a character for a key that types one, a name ("Enter", "Shift") for one
    /// that does not. Answers whether a character was queued, so the browser's own use of the key
    /// (Firefox's quick find on '/' and '\'') is stopped while a field takes it.
    internal bool QueueKey(KeyCode key, KeyModifiers modifiers, bool down, ReadOnlySpan<byte> produced)
    {
        m_queue.Add(new WebRawEvent
        {
            Type = WebRawEvent.Kind.Key,
            Key = key,
            Modifiers = modifiers,
            Down = down,
        });

        if (!down || (m_textWindow == null) || !m_textWindow.IsTextInputActive)
        {
            return false;
        }

        int length = TypedLength(produced, modifiers);
        if (length == 0)
        {
            return false;
        }

        WebRawEvent text = new WebRawEvent { Type = WebRawEvent.Kind.Text };
        InputEvent.CopyEventText(ref text.Text, produced[..length]);
        m_queue.Add(text);
        return true;
    }

    /// The length in bytes of the one character a DOM `key` value types, or 0 when it types none:
    /// a key's name ("Backspace", "Dead"), a control character, or a chord (Ctrl or the command
    /// key held, a shortcut). Ctrl with Alt is AltGr on Windows, which types ('@' on a German
    /// keyboard).
    internal static int TypedLength(ReadOnlySpan<byte> produced, KeyModifiers modifiers)
    {
        int end = produced.IndexOf((byte)0);
        ReadOnlySpan<byte> key = (end >= 0) ? produced[..end] : produced;
        if (modifiers.HasAny(KeyModifiers.Gui)
            || (modifiers.HasAny(KeyModifiers.Ctrl) && !modifiers.HasAny(KeyModifiers.Alt)))
        {
            return 0;
        }

        if ((System.Text.Rune.DecodeFromUtf8(key, out System.Text.Rune rune, out int consumed)
                != System.Buffers.OperationStatus.Done)
            || (consumed != key.Length) || System.Text.Rune.IsControl(rune))
        {
            return 0;
        }

        return consumed;
    }

    /// Rolls the frame, then applies everything the browser queued since the last one.
    public void Update()
    {
        RefreshPointerScale();

        m_keyboard.BeginFrame();
        m_mouse.BeginFrame();
        for (int i = 0; i < MaxGamepads; i++)
        {
            m_slots[i].BeginFrame();
        }

        m_events.Clear();
        foreach (WebRawEvent raw in m_queue)
        {
            Apply(raw);
        }

        m_queue.Clear();
        PollGamepads();
    }

    public void Dispose()
    {
        if (m_self.IsAllocated)
        {
            m_self.Free();
        }
    }

    /// The CSS pixel to backing pixel scale for pointer coordinates.
    ///
    /// Pointer events report CSS pixels while the window reports the canvas's BACKING size, and
    /// on any display with a device pixel ratio above one those differ. Unscaled, every click
    /// lands at a fraction of where it looks. Derived from the two live sizes rather than from
    /// the ratio, so whatever policy sized the backing store is honoured automatically.
    private void RefreshPointerScale()
    {
        m_pointerScaleX = 1.0f;
        m_pointerScaleY = 1.0f;

        if (!OperatingSystem.IsBrowser() || (m_selector == null))
        {
            return;
        }

        double cssWidth = 0.0;
        double cssHeight = 0.0;
        int backingWidth = 0;
        int backingHeight = 0;

        if ((EmscriptenHtml5.GetElementCssSize(m_selector, &cssWidth, &cssHeight)
                != EmscriptenResult.Success)
            || (EmscriptenHtml5.GetCanvasElementSize(m_selector, &backingWidth, &backingHeight)
                != EmscriptenResult.Success))
        {
            return;
        }

        m_backingWidth = backingWidth;
        m_backingHeight = backingHeight;
        if ((cssWidth > 0.0) && (backingWidth > 0))
        {
            m_pointerScaleX = (float)(backingWidth / cssWidth);
        }

        if ((cssHeight > 0.0) && (backingHeight > 0))
        {
            m_pointerScaleY = (float)(backingHeight / cssHeight);
        }
    }

    private void Apply(WebRawEvent raw)
    {
        switch (raw.Type)
        {
            case WebRawEvent.Kind.Key:
                m_keyboard.SetKey(raw.Key, raw.Down);
                m_keyboard.SetModifiers(raw.Modifiers);
                m_events.Add(new InputEvent
                {
                    Kind = raw.Down ? InputEventKind.KeyDown : InputEventKind.KeyUp,
                    Window = m_mainWindow,
                    Key = raw.Key,
                    Modifiers = raw.Modifiers,
                });
                break;

            case WebRawEvent.Kind.Text:
            {
                InputEvent text = new InputEvent
                {
                    Kind = InputEventKind.TextInput,
                    Window = m_mainWindow,
                };
                text.Text = raw.Text;
                m_events.Add(text);
                break;
            }

            case WebRawEvent.Kind.MouseMove:
            {
                float x = raw.X * m_pointerScaleX;
                float y = raw.Y * m_pointerScaleY;
                float dx = raw.DX * m_pointerScaleX;
                float dy = raw.DY * m_pointerScaleY;
                m_mouse.OnMotion(x, y, dx, dy, m_mainWindow, raw.Modifiers);
                m_events.Add(new InputEvent
                {
                    Kind = InputEventKind.MouseMove,
                    Window = m_mainWindow,
                    X = x,
                    Y = y,
                    DX = dx,
                    DY = dy,
                    Modifiers = raw.Modifiers,
                });
                break;
            }

            case WebRawEvent.Kind.MouseButton:
                // A release heard on the window for a button the canvas never pressed: a click
                // on the page around it, nothing of the game's.
                if (!raw.Down && !m_mouse.IsButtonDown(raw.Button))
                {
                    break;
                }

                m_mouse.OnButton(raw.Button, raw.Down, m_mainWindow, raw.Modifiers);
                m_events.Add(new InputEvent
                {
                    Kind = raw.Down ? InputEventKind.MouseButtonDown
                        : InputEventKind.MouseButtonUp,
                    Window = m_mainWindow,
                    Button = raw.Button,
                    Modifiers = raw.Modifiers,
                });
                break;

            case WebRawEvent.Kind.Wheel:
                m_mouse.OnWheel(raw.ScrollX, raw.ScrollY);
                m_events.Add(new InputEvent
                {
                    Kind = InputEventKind.MouseWheel,
                    Window = m_mainWindow,
                    X = raw.ScrollX,
                    Y = raw.ScrollY,
                    Modifiers = raw.Modifiers,
                });
                break;

            case WebRawEvent.Kind.Touch:
            {
                // Backing pixels, where the mouse reports; normalized over the canvas for the
                // touch bindings (the touch contract: they were pixels here, so no touch region
                // ever matched in a browser).
                float touchX = raw.X * m_pointerScaleX;
                float touchY = raw.Y * m_pointerScaleY;
                float normalX = (m_backingWidth > 0.0f) ? touchX / m_backingWidth : 0.0f;
                float normalY = (m_backingHeight > 0.0f) ? touchY / m_backingHeight : 0.0f;
                if (raw.Phase == WebRawEvent.TouchPhase.End)
                {
                    m_touch.Remove(raw.TouchId);
                }
                else
                {
                    m_touch.Upsert(new TouchPoint(raw.TouchId, normalX, normalY, 1.0f, touchX,
                        touchY));
                }

                m_events.Add(new InputEvent
                {
                    Kind = (raw.Phase == WebRawEvent.TouchPhase.Start) ? InputEventKind.TouchDown
                        : ((raw.Phase == WebRawEvent.TouchPhase.Move) ? InputEventKind.TouchMove
                            : InputEventKind.TouchUp),
                    Window = m_mainWindow,
                    TouchId = raw.TouchId,
                    X = touchX,
                    Y = touchY,
                });
                CopyFingerToMouse(raw.TouchId, raw.Phase, touchX, touchY);
                break;
            }

            case WebRawEvent.Kind.ReleaseAll:
                ReleaseAll();
                break;

            default:
                break;
        }
    }

    /// Every held key, button and finger lets go, with the events a real release brings.
    private void ReleaseAll()
    {
        while (m_touch.GetTouchPoint(0, out TouchPoint point))
        {
            Apply(new WebRawEvent
            {
                Type = WebRawEvent.Kind.Touch,
                TouchId = point.Id,
                Phase = WebRawEvent.TouchPhase.End,
                X = (m_pointerScaleX > 0.0f) ? point.PointerX / m_pointerScaleX : 0.0f,
                Y = (m_pointerScaleY > 0.0f) ? point.PointerY / m_pointerScaleY : 0.0f,
            });
        }

        for (int b = 0; b < (int)MouseButton.Count; b++)
        {
            if (!m_mouse.IsButtonDown((MouseButton)b))
            {
                continue;
            }

            Apply(new WebRawEvent
            {
                Type = WebRawEvent.Kind.MouseButton,
                Button = (MouseButton)b,
            });
        }

        for (int k = 0; k < (int)KeyCode.Count; k++)
        {
            if (!m_keyboard.IsKeyDown((KeyCode)k))
            {
                continue;
            }

            Apply(new WebRawEvent
            {
                Type = WebRawEvent.Kind.Key,
                Key = (KeyCode)k,
            });
        }

        m_keyboard.SetModifiers(KeyModifiers.None);
    }

    /// The first finger down is the mouse too, its left button held while it is: as SDL copies a
    /// finger to the mouse, so a GUI that takes the pointer from the mouse (a screen fitted to
    /// its own resolution) is tapped on the web as on a phone's native app. Its events come after
    /// the finger's, and a GUI that also reads the fingers knows them for the copy and drops
    /// them.
    private void CopyFingerToMouse(ulong finger, WebRawEvent.TouchPhase phase, float x, float y)
    {
        if ((phase == WebRawEvent.TouchPhase.Start) && !m_mouseFingerDown)
        {
            m_mouseFinger = finger;
            m_mouseFingerDown = true;
        }
        else if (!m_mouseFingerDown || (finger != m_mouseFinger))
        {
            return;
        }

        float dx = x - m_mouse.X;
        float dy = y - m_mouse.Y;
        m_mouse.OnMotion(x, y, dx, dy, m_mainWindow, KeyModifiers.None);
        m_events.Add(new InputEvent
        {
            Kind = InputEventKind.MouseMove,
            Window = m_mainWindow,
            X = x,
            Y = y,
            DX = dx,
            DY = dy,
        });

        if (phase == WebRawEvent.TouchPhase.Move)
        {
            return;
        }

        bool down = phase == WebRawEvent.TouchPhase.Start;
        if (!down)
        {
            m_mouseFingerDown = false;
        }

        m_mouse.OnButton(MouseButton.Left, down, m_mainWindow, KeyModifiers.None);
        m_events.Add(new InputEvent
        {
            Kind = down ? InputEventKind.MouseButtonDown : InputEventKind.MouseButtonUp,
            Window = m_mainWindow,
            Button = MouseButton.Left,
        });
    }

    /// Rebuilds the connected list and emits this frame's button transitions.
    private void PollGamepads()
    {
        m_connected.Clear();

        if (!OperatingSystem.IsBrowser())
        {
            return;
        }

        // THE SAMPLE'S RESULT GATES THE POLL, which is a divergence from the Beef and not a
        // tidy up. emscripten_get_num_gamepads reads JSEvents.lastGamepadState, and sampling is
        // what creates it; where sampling FAILS (a browser with no Gamepad API, or any host
        // without navigator.getGamepads) that field stays undefined and the getter throws a JS
        // TypeError that takes the WHOLE MODULE down. The Beef discarded the sample result and
        // called the getter anyway, trusting the header's documented negative return, which
        // emscripten does not actually give. Measured under node, where the module died with
        // "Cannot read properties of undefined (reading 'length')".
        if (EmscriptenHtml5.SampleGamepadData() != EmscriptenResult.Success)
        {
            return;
        }

        int reported = EmscriptenHtml5.GetNumGamepads();

        // NEGATIVE means the browser has no Gamepad API at all, which is not zero pads. Kept
        // even though the sample above already refused that case, because it costs one compare
        // and the header promises it.
        if (reported < 0)
        {
            return;
        }

        int count = System.Math.Min(reported, MaxGamepads);
        for (int i = 0; i < count; i++)
        {
            EmscriptenGamepadEvent state = default;
            if ((EmscriptenHtml5.GetGamepadStatus(i, &state) != EmscriptenResult.Success)
                || (state.Connected == 0))
            {
                m_slots[i].SetDisconnected();
                continue;
            }

            WebGamepad pad = m_slots[i];
            pad.Ingest(i, state);
            m_connected.Add(pad);
            EmitGamepadTransitions(pad, i);
        }
    }

    private void EmitGamepadTransitions(WebGamepad pad, int index)
    {
        for (GamepadButton button = GamepadButton.South; button < GamepadButton.Count; button++)
        {
            if (pad.IsButtonPressed(button))
            {
                m_events.Add(new InputEvent
                {
                    Kind = InputEventKind.GamepadButtonDown,
                    Window = m_mainWindow,
                    PadButton = button,
                    Gamepad = index,
                });
            }
            else if (pad.IsButtonReleased(button))
            {
                m_events.Add(new InputEvent
                {
                    Kind = InputEventKind.GamepadButtonUp,
                    Window = m_mainWindow,
                    PadButton = button,
                    Gamepad = index,
                });
            }
        }
    }

    // ---- the browser's listeners ----
    //
    // [UnmanagedCallersOnly] statics, so the manager arrives as userData. Each one QUEUES and
    // returns zero, which lets the event keep propagating: a page that wants to handle it too
    // still can, and the browser's own defaults, scrolling and text selection, are left to the
    // page's CSS rather than suppressed from here.
    //
    // EVERY SIGNATURE IS BLITTABLE, which is why the EM_BOOL return is a byte rather than a bool:
    // [UnmanagedCallersOnly] refuses a non blittable type outright.

    private static WebInputManager FromUserData(void* userData) =>
        (WebInputManager)GCHandle.FromIntPtr((nint)userData).Target!;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static byte OnKey(int eventType, EmscriptenKeyboardEvent* keyEvent, void* userData)
    {
        WebInputManager self = FromUserData(userData);
        string code = EmscriptenLayout.ReadUtf8(keyEvent->Code);
        bool typed = self.QueueKey(WebKeyMap.FromDom(code),
            WebKeyMap.Modifiers(keyEvent->CtrlKey != 0, keyEvent->ShiftKey != 0,
                keyEvent->AltKey != 0, keyEvent->MetaKey != 0),
            eventType == EmscriptenEventType.KeyDown, keyEvent->Key);
        return typed ? (byte)1 : (byte)0;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static byte OnMouseMove(int eventType, EmscriptenMouseEvent* mouseEvent,
        void* userData)
    {
        WebInputManager self = FromUserData(userData);
        self.m_queue.Add(new WebRawEvent
        {
            Type = WebRawEvent.Kind.MouseMove,
            X = mouseEvent->TargetX,
            Y = mouseEvent->TargetY,
            DX = mouseEvent->MovementX,
            DY = mouseEvent->MovementY,
            Modifiers = MouseModifiers(mouseEvent),
        });
        return 0;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static byte OnMouseButton(int eventType, EmscriptenMouseEvent* mouseEvent,
        void* userData)
    {
        WebInputManager self = FromUserData(userData);
        bool down = eventType == EmscriptenEventType.MouseDown;
        self.m_queue.Add(new WebRawEvent
        {
            Type = WebRawEvent.Kind.MouseButton,
            Button = FromDomButton(mouseEvent->Button),
            Down = down,
            Modifiers = MouseModifiers(mouseEvent),
        });

        if (down)
        {
            // Inside the press: the browser grants it here.
            self.m_mouse.RequestLockOnPress();
        }

        return 0;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static byte OnPointerLockChange(int eventType,
        EmscriptenPointerlockChangeEvent* lockEvent, void* userData)
    {
        // Only the canvas asks for one.
        FromUserData(userData).m_mouse.OnLockChanged(lockEvent->IsActive != 0);
        return 0;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static byte OnWheel(int eventType, EmscriptenWheelEvent* wheelEvent, void* userData)
    {
        WebInputManager self = FromUserData(userData);

        // deltaMode says what the browser COUNTED IN, and it varies by device: a trackpad reports
        // pixels and many mice report lines. Reading either as the other scrolls by about a
        // factor of sixteen.
        double scale = wheelEvent->DeltaMode switch
        {
            EmscriptenWheelEvent.DeltaModeLine => 1.0 / 16.0,
            EmscriptenWheelEvent.DeltaModePage => 1.0,

            // Pixels.
            _ => 1.0 / 100.0,
        };

        self.m_queue.Add(new WebRawEvent
        {
            Type = WebRawEvent.Kind.Wheel,

            // Negated: the DOM counts a downward scroll POSITIVE, and every other backend here
            // reports a scroll away from the user as positive.
            ScrollX = (float)(-wheelEvent->DeltaX * scale),
            ScrollY = (float)(-wheelEvent->DeltaY * scale),
            Modifiers = MouseModifiers(&wheelEvent->Mouse),
        });
        return 0;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static byte OnTouch(int eventType, EmscriptenTouchEvent* touchEvent, void* userData)
    {
        WebInputManager self = FromUserData(userData);

        WebRawEvent.TouchPhase phase = (eventType == EmscriptenEventType.TouchStart)
            ? WebRawEvent.TouchPhase.Start
            : ((eventType == EmscriptenEventType.TouchMove) ? WebRawEvent.TouchPhase.Move
                : WebRawEvent.TouchPhase.End);

        int count = System.Math.Min(touchEvent->NumTouches, EmscriptenTouchEvent.MaxTouches);
        for (int i = 0; i < count; i++)
        {
            ref EmscriptenTouchPoint touch = ref touchEvent->Touches[i];

            // A touch event carries EVERY live finger, and only the changed ones are what it is
            // about. Acting on all of them moves fingers that did not move.
            if (touch.IsChanged == 0)
            {
                continue;
            }

            self.m_queue.Add(new WebRawEvent
            {
                Type = WebRawEvent.Kind.Touch,
                TouchId = (ulong)touch.Identifier,
                X = touch.TargetX,
                Y = touch.TargetY,
                Phase = phase,
            });
        }

        return 0;
    }

    /// Queued as an event, so the releases come in order with the rest of the frame's input and
    /// carry the events a real release brings (a GUI drag ends).
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static byte OnBlur(int eventType, EmscriptenFocusEvent* focusEvent, void* userData)
    {
        FromUserData(userData).m_queue.Add(new WebRawEvent
        {
            Type = WebRawEvent.Kind.ReleaseAll,
        });
        return 0;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static byte OnVisibilityChange(int eventType,
        EmscriptenVisibilityChangeEvent* visibilityEvent, void* userData)
    {
        if (visibilityEvent->Hidden != 0)
        {
            FromUserData(userData).m_queue.Add(new WebRawEvent
            {
                Type = WebRawEvent.Kind.ReleaseAll,
            });
        }

        return 0;
    }

    /// The modifiers a DOM mouse or wheel event says were held: a Shift+click, a Ctrl+wheel.
    private static KeyModifiers MouseModifiers(EmscriptenMouseEvent* mouseEvent) =>
        WebKeyMap.Modifiers(mouseEvent->CtrlKey != 0, mouseEvent->ShiftKey != 0,
            mouseEvent->AltKey != 0, mouseEvent->MetaKey != 0);

    /// The DOM's button number. Its middle and right are the other way round from ours.
    private static MouseButton FromDomButton(ushort button) => button switch
    {
        0 => MouseButton.Left,
        1 => MouseButton.Middle,
        2 => MouseButton.Right,
        3 => MouseButton.X1,
        4 => MouseButton.X2,
        _ => MouseButton.Left,
    };
}
