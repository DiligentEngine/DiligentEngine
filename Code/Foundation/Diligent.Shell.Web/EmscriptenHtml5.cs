using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Diligent.Shell.Web;

/// The slice of emscripten/html5.h and emscripten.h this shell needs.
///
/// Declared here rather than vendored as a binding project: it is a dozen entry points and five
/// event structs, against a header that only exists when the target is wasm. Every signature is
/// taken from the emsdk's own html5.h.
///
/// The `target` of every registration is a CSS selector for the element the listener goes on,
/// which is the canvas for pointer and touch and the window for keys.
///
/// `[LibraryImport("*")]` is how this port names a symbol the wasm module itself exports, as
/// RHI.WebGPU's `emscripten_sleep` does. .NET resolves an import at its FIRST CALL, so an entry
/// point a desktop build has no definition for is never resolved as long as nothing calls it,
/// which is what the `OperatingSystem.IsBrowser()` guards at every call site are for. That is
/// the run time split this port uses in place of Beef's `#if BF_PLATFORM_WASM`.
internal static unsafe partial class EmscriptenHtml5
{
    /// Passed as the thread to run the callback on. Zero is "the calling thread", which for a
    /// non pthreads build is the only one there is. `pthread_t` is pointer sized, hence nint.
    public const nint PthreadMain = 0;

    /// What a registration takes as its target when the listener belongs on the page rather than
    /// on one element.
    ///
    /// These are MAGIC POINTER VALUES, not strings: html5.h spells them `((const char*)1)` and
    /// up, and the JS side compares the pointer before it ever tries to read a selector out of
    /// it. Passing "#window" instead registers against a target that does not resolve, and
    /// emscripten reports "the target element for event handler registration does not exist"
    /// with an undefined target, so the keyboard silently never arrives.
    public static byte* TargetDocument => (byte*)1;

    public static byte* TargetWindow => (byte*)2;

    public static byte* TargetScreen => (byte*)3;

    // ---- the canvas ----

    [LibraryImport("*", EntryPoint = "emscripten_get_canvas_element_size")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial EmscriptenResult GetCanvasElementSize(byte* target, int* width,
        int* height);

    [LibraryImport("*", EntryPoint = "emscripten_set_canvas_element_size")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial EmscriptenResult SetCanvasElementSize(byte* target, int width,
        int height);

    [LibraryImport("*", EntryPoint = "emscripten_get_device_pixel_ratio")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial double GetDevicePixelRatio();

    /// The element's CSS size in pixels, which is what a pointer event's coordinates are in. The
    /// BACKING size, what the canvas renders at, is the one above, and the two differ by the
    /// device pixel ratio.
    [LibraryImport("*", EntryPoint = "emscripten_get_element_css_size")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial EmscriptenResult GetElementCssSize(byte* target, double* width,
        double* height);

    // ---- the frame loop ----

    [LibraryImport("*", EntryPoint = "emscripten_set_main_loop_arg")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial void SetMainLoopArg(delegate* unmanaged[Cdecl]<void*, void> callback,
        void* arg, int fps, int simulateInfiniteLoop);

    [LibraryImport("*", EntryPoint = "emscripten_cancel_main_loop")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial void CancelMainLoop();

    // ---- the listeners ----
    //
    // useCapture zero throughout: the engine listens in the bubble phase, so a page that wants to
    // handle something before the canvas still can.

    [LibraryImport("*", EntryPoint = "emscripten_set_keydown_callback_on_thread")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial EmscriptenResult SetKeyDownCallback(byte* target, void* userData,
        byte useCapture, delegate* unmanaged[Cdecl]<int, EmscriptenKeyboardEvent*, void*, byte>
            callback, nint targetThread);

    [LibraryImport("*", EntryPoint = "emscripten_set_keyup_callback_on_thread")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial EmscriptenResult SetKeyUpCallback(byte* target, void* userData,
        byte useCapture, delegate* unmanaged[Cdecl]<int, EmscriptenKeyboardEvent*, void*, byte>
            callback, nint targetThread);

    [LibraryImport("*", EntryPoint = "emscripten_set_mousedown_callback_on_thread")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial EmscriptenResult SetMouseDownCallback(byte* target, void* userData,
        byte useCapture, delegate* unmanaged[Cdecl]<int, EmscriptenMouseEvent*, void*, byte>
            callback, nint targetThread);

    [LibraryImport("*", EntryPoint = "emscripten_set_mouseup_callback_on_thread")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial EmscriptenResult SetMouseUpCallback(byte* target, void* userData,
        byte useCapture, delegate* unmanaged[Cdecl]<int, EmscriptenMouseEvent*, void*, byte>
            callback, nint targetThread);

    [LibraryImport("*", EntryPoint = "emscripten_set_mousemove_callback_on_thread")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial EmscriptenResult SetMouseMoveCallback(byte* target, void* userData,
        byte useCapture, delegate* unmanaged[Cdecl]<int, EmscriptenMouseEvent*, void*, byte>
            callback, nint targetThread);

    [LibraryImport("*", EntryPoint = "emscripten_set_wheel_callback_on_thread")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial EmscriptenResult SetWheelCallback(byte* target, void* userData,
        byte useCapture, delegate* unmanaged[Cdecl]<int, EmscriptenWheelEvent*, void*, byte>
            callback, nint targetThread);

    [LibraryImport("*", EntryPoint = "emscripten_set_touchstart_callback_on_thread")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial EmscriptenResult SetTouchStartCallback(byte* target, void* userData,
        byte useCapture, delegate* unmanaged[Cdecl]<int, EmscriptenTouchEvent*, void*, byte>
            callback, nint targetThread);

    [LibraryImport("*", EntryPoint = "emscripten_set_touchend_callback_on_thread")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial EmscriptenResult SetTouchEndCallback(byte* target, void* userData,
        byte useCapture, delegate* unmanaged[Cdecl]<int, EmscriptenTouchEvent*, void*, byte>
            callback, nint targetThread);

    [LibraryImport("*", EntryPoint = "emscripten_set_touchmove_callback_on_thread")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial EmscriptenResult SetTouchMoveCallback(byte* target, void* userData,
        byte useCapture, delegate* unmanaged[Cdecl]<int, EmscriptenTouchEvent*, void*, byte>
            callback, nint targetThread);

    [LibraryImport("*", EntryPoint = "emscripten_set_touchcancel_callback_on_thread")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial EmscriptenResult SetTouchCancelCallback(byte* target, void* userData,
        byte useCapture, delegate* unmanaged[Cdecl]<int, EmscriptenTouchEvent*, void*, byte>
            callback, nint targetThread);

    [LibraryImport("*", EntryPoint = "emscripten_set_blur_callback_on_thread")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial EmscriptenResult SetBlurCallback(byte* target, void* userData,
        byte useCapture, delegate* unmanaged[Cdecl]<int, EmscriptenFocusEvent*, void*, byte>
            callback, nint targetThread);

    [LibraryImport("*", EntryPoint = "emscripten_set_focus_callback_on_thread")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial EmscriptenResult SetFocusCallback(byte* target, void* userData,
        byte useCapture, delegate* unmanaged[Cdecl]<int, EmscriptenFocusEvent*, void*, byte>
            callback, nint targetThread);

    /// No target: visibility belongs to the document, so html5.h takes none.
    [LibraryImport("*", EntryPoint = "emscripten_set_visibilitychange_callback_on_thread")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial EmscriptenResult SetVisibilityChangeCallback(void* userData,
        byte useCapture,
        delegate* unmanaged[Cdecl]<int, EmscriptenVisibilityChangeEvent*, void*, byte> callback,
        nint targetThread);

    // ---- pointer lock ----
    //
    // A page may lock the pointer only from a user action (a press): asked outside one, the
    // browser refuses it. The change callback says whether a lock holds now, which the browser's
    // Escape ends.

    [LibraryImport("*", EntryPoint = "emscripten_set_pointerlockchange_callback_on_thread")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial EmscriptenResult SetPointerLockChangeCallback(byte* target,
        void* userData, byte useCapture,
        delegate* unmanaged[Cdecl]<int, EmscriptenPointerlockChangeEvent*, void*, byte> callback,
        nint targetThread);

    [LibraryImport("*", EntryPoint = "emscripten_request_pointerlock")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial EmscriptenResult RequestPointerLock(byte* target,
        byte deferUntilInEventHandler);

    [LibraryImport("*", EntryPoint = "emscripten_exit_pointerlock")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial EmscriptenResult ExitPointerLock();

    // ---- gamepads ----
    //
    // POLLED, not listened to, unlike everything above. A browser reveals a pad only after the
    // user presses something on it, so a pad connected at load appears mid run.

    /// Latches this frame's pad state. Nothing below reads anything new until it is called.
    [LibraryImport("*", EntryPoint = "emscripten_sample_gamepad_data")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial EmscriptenResult SampleGamepadData();

    /// NEGATIVE when the browser has no Gamepad API at all, which is not the same as zero pads.
    [LibraryImport("*", EntryPoint = "emscripten_get_num_gamepads")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int GetNumGamepads();

    [LibraryImport("*", EntryPoint = "emscripten_get_gamepad_status")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial EmscriptenResult GetGamepadStatus(int index,
        EmscriptenGamepadEvent* state);
}
