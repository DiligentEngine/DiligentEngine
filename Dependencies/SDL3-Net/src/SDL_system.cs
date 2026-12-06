// Generated from SDL3's SDL_system.h by generate.py. Do not edit: edit the generator.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace SDL3;

/* An opaque SDL handle. A pointer in C, so a one field readonly struct here: the
   same thing to the ABI, and ordinary safe code to hold.

   CS0649 is off over the field because nothing in C# ever assigns it: the value
   comes back from the library through the ABI. */
#pragma warning disable CS0649
public readonly struct MSG : System.IEquatable<MSG>
{
    private readonly nint m_handle;
#pragma warning restore CS0649

    public bool IsNull => m_handle == 0;

    public bool Equals(MSG other) => m_handle == other.m_handle;
    public override bool Equals(object? obj) => obj is MSG other && Equals(other);
    public override int GetHashCode() => m_handle.GetHashCode();
    public static bool operator ==(MSG a, MSG b) => a.Equals(b);
    public static bool operator !=(MSG a, MSG b) => !a.Equals(b);
}
/* this is defined in Xlib's headers, just need a simple declaration here. */
/* An opaque SDL handle. A pointer in C, so a one field readonly struct here: the
   same thing to the ABI, and ordinary safe code to hold.

   CS0649 is off over the field because nothing in C# ever assigns it: the value
   comes back from the library through the ABI. */
#pragma warning disable CS0649
public readonly struct XEvent : System.IEquatable<XEvent>
{
    private readonly nint m_handle;
#pragma warning restore CS0649

    public bool IsNull => m_handle == 0;

    public bool Equals(XEvent other) => m_handle == other.m_handle;
    public override bool Equals(object? obj) => obj is XEvent other && Equals(other);
    public override int GetHashCode() => m_handle.GetHashCode();
    public static bool operator ==(XEvent a, XEvent b) => a.Equals(b);
    public static bool operator !=(XEvent a, XEvent b) => !a.Equals(b);
}
/* An opaque SDL handle. A pointer in C, so a one field readonly struct here: the
   same thing to the ABI, and ordinary safe code to hold.

   CS0649 is off over the field because nothing in C# ever assigns it: the value
   comes back from the library through the ABI. */
#pragma warning disable CS0649
public readonly struct XTaskQueueHandle : System.IEquatable<XTaskQueueHandle>
{
    private readonly nint m_handle;
#pragma warning restore CS0649

    public bool IsNull => m_handle == 0;

    public bool Equals(XTaskQueueHandle other) => m_handle == other.m_handle;
    public override bool Equals(object? obj) => obj is XTaskQueueHandle other && Equals(other);
    public override int GetHashCode() => m_handle.GetHashCode();
    public static bool operator ==(XTaskQueueHandle a, XTaskQueueHandle b) => a.Equals(b);
    public static bool operator !=(XTaskQueueHandle a, XTaskQueueHandle b) => !a.Equals(b);
}
/* An opaque SDL handle. A pointer in C, so a one field readonly struct here: the
   same thing to the ABI, and ordinary safe code to hold.

   CS0649 is off over the field because nothing in C# ever assigns it: the value
   comes back from the library through the ABI. */
#pragma warning disable CS0649
public readonly struct XUserHandle : System.IEquatable<XUserHandle>
{
    private readonly nint m_handle;
#pragma warning restore CS0649

    public bool IsNull => m_handle == 0;

    public bool Equals(XUserHandle other) => m_handle == other.m_handle;
    public override bool Equals(object? obj) => obj is XUserHandle other && Equals(other);
    public override int GetHashCode() => m_handle.GetHashCode();
    public static bool operator ==(XUserHandle a, XUserHandle b) => a.Equals(b);
    public static bool operator !=(XUserHandle a, XUserHandle b) => !a.Equals(b);
}
/*
 * Application sandbox environment.
 *
 * \since This enum is available since SDL 3.2.0.
 */
public enum SDL_Sandbox
{
    SDL_SANDBOX_NONE = 0,  /* 0 */
    SDL_SANDBOX_UNKNOWN_CONTAINER = 1,
    SDL_SANDBOX_FLATPAK = 2,
    SDL_SANDBOX_SNAP = 3,
    SDL_SANDBOX_MACOS = 4,
}

public static unsafe partial class SDL
{
    public const int SDL_ANDROID_EXTERNAL_STORAGE_READ = 0x1;  /* 0x01 */

    public const int SDL_ANDROID_EXTERNAL_STORAGE_WRITE = 0x2;  /* 0x02 */

    /*
     * Set a callback for every Windows message, run before TranslateMessage().
     *
     * The callback may modify the message, and should return true if the message
     * should continue to be processed, or false to prevent further processing.
     *
     * \param callback the SDL_WindowsMessageHook function to call.
     * \param userdata a pointer to pass to every iteration of `callback`.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_WindowsMessageHook
     * \sa SDL_HINT_WINDOWS_ENABLE_MESSAGELOOP
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_SetWindowsMessageHook(delegate* unmanaged[Cdecl]<void*, MSG, bool> callback, void* userdata);

    /*
     * Get the D3D9 adapter index that matches the specified display.
     *
     * The returned adapter index can be passed to `IDirect3D9::CreateDevice` and
     * controls on which monitor a full screen application will appear.
     *
     * \param displayID the instance of the display to query.
     * \returns the D3D9 adapter index on success or -1 on failure; call
     *          SDL_GetError() for more information.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial int SDL_GetDirect3D9AdapterIndex(SDL_DisplayID displayID);

    /*
     * Get the DXGI Adapter and Output indices for the specified display.
     *
     * The DXGI Adapter and Output indices can be passed to `EnumAdapters` and
     * `EnumOutputs` respectively to get the objects required to create a DX10 or
     * DX11 device and swap chain.
     *
     * \param displayID the instance of the display to query.
     * \param adapterIndex a pointer to be filled in with the adapter index.
     * \param outputIndex a pointer to be filled in with the output index.
     * \returns true on success or false on failure; call SDL_GetError() for more
     *          information.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_GetDXGIOutputInfo(SDL_DisplayID displayID, int* adapterIndex, int* outputIndex);

    /*
     * Set a callback for every X11 event.
     *
     * The callback may modify the event, and should return true if the event
     * should continue to be processed, or false to prevent further processing.
     *
     * \param callback the SDL_X11EventHook function to call.
     * \param userdata a pointer to pass to every iteration of `callback`.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_SetX11EventHook(delegate* unmanaged[Cdecl]<void*, XEvent, bool> callback, void* userdata);

    /*
     * Sets the UNIX nice value for a thread.
     *
     * This uses setpriority() if possible, and RealtimeKit if available.
     *
     * \param threadID the Unix thread ID to change priority of.
     * \param priority the new, Unix-specific, priority value.
     * \returns true on success or false on failure; call SDL_GetError() for more
     *          information.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_SetLinuxThreadPriority(long threadID, int priority);

    /*
     * Sets the priority (not nice level) and scheduling policy for a thread.
     *
     * This uses setpriority() if possible, and RealtimeKit if available.
     *
     * \param threadID the Unix thread ID to change priority of.
     * \param sdlPriority the new SDL_ThreadPriority value.
     * \param schedPolicy the new scheduling policy (SCHED_FIFO, SCHED_RR,
     *                    SCHED_OTHER, etc...).
     * \returns true on success or false on failure; call SDL_GetError() for more
     *          information.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_SetLinuxThreadPriorityAndPolicy(long threadID, int sdlPriority, int schedPolicy);

    /*
     * Use this function to set the animation callback on Apple iOS.
     *
     * The function prototype for `callback` is:
     *
     * ```c
     * void callback(void *callbackParam);
     * ```
     *
     * Where its parameter, `callbackParam`, is what was passed as `callbackParam`
     * to SDL_SetiOSAnimationCallback().
     *
     * This function is only available on Apple iOS.
     *
     * For more information see:
     *
     * https://wiki.libsdl.org/SDL3/README-ios
     *
     * Note that if you use the "main callbacks" instead of a standard C `main`
     * function, you don't have to use this API, as SDL will manage this for you.
     *
     * Details on main callbacks are here:
     *
     * https://wiki.libsdl.org/SDL3/README-main-functions
     *
     * \param window the window for which the animation callback should be set.
     * \param interval the number of frames after which **callback** will be
     *                 called.
     * \param callback the function to call for every frame.
     * \param callbackParam a pointer that is passed to `callback`.
     * \returns true on success or false on failure; call SDL_GetError() for more
     *          information.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_SetiOSEventPump
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_SetiOSAnimationCallback(SDL_Window window, int interval, delegate* unmanaged[Cdecl]<void*, void> callback, void* callbackParam);

    /*
     * Use this function to enable or disable the SDL event pump on Apple iOS.
     *
     * This function is only available on Apple iOS.
     *
     * \param enabled true to enable the event pump, false to disable it.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_SetiOSAnimationCallback
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_SetiOSEventPump([MarshalAs(UnmanagedType.U1)] bool enabled);

    /*
     * Get the Android Java Native Interface Environment of the current thread.
     *
     * This is the JNIEnv one needs to access the Java virtual machine from native
     * code, and is needed for many Android APIs to be usable from C.
     *
     * The prototype of the function in SDL's code actually declare a void* return
     * type, even if the implementation returns a pointer to a JNIEnv. The
     * rationale being that the SDL headers can avoid including jni.h.
     *
     * \returns a pointer to Java native interface object (JNIEnv) to which the
     *          current thread is attached, or NULL on failure; call
     *          SDL_GetError() for more information.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetAndroidActivity
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void* SDL_GetAndroidJNIEnv();

    /*
     * Retrieve the Java instance of the Android activity class.
     *
     * The prototype of the function in SDL's code actually declares a void*
     * return type, even if the implementation returns a jobject. The rationale
     * being that the SDL headers can avoid including jni.h.
     *
     * The jobject returned by the function is a local reference and must be
     * released by the caller. See the PushLocalFrame() and PopLocalFrame() or
     * DeleteLocalRef() functions of the Java native interface:
     *
     * https://docs.oracle.com/javase/1.5.0/docs/guide/jni/spec/functions.html
     *
     * \returns the jobject representing the instance of the Activity class of the
     *          Android application, or NULL on failure; call SDL_GetError() for
     *          more information.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetAndroidJNIEnv
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void* SDL_GetAndroidActivity();

    /*
     * Query Android API level of the current device.
     *
     * - API level 35: Android 15 (VANILLA_ICE_CREAM)
     * - API level 34: Android 14 (UPSIDE_DOWN_CAKE)
     * - API level 33: Android 13 (TIRAMISU)
     * - API level 32: Android 12L (S_V2)
     * - API level 31: Android 12 (S)
     * - API level 30: Android 11 (R)
     * - API level 29: Android 10 (Q)
     * - API level 28: Android 9 (P)
     * - API level 27: Android 8.1 (O_MR1)
     * - API level 26: Android 8.0 (O)
     * - API level 25: Android 7.1 (N_MR1)
     * - API level 24: Android 7.0 (N)
     * - API level 23: Android 6.0 (M)
     * - API level 22: Android 5.1 (LOLLIPOP_MR1)
     * - API level 21: Android 5.0 (LOLLIPOP, L)
     * - API level 20: Android 4.4W (KITKAT_WATCH)
     * - API level 19: Android 4.4 (KITKAT)
     * - API level 18: Android 4.3 (JELLY_BEAN_MR2)
     * - API level 17: Android 4.2 (JELLY_BEAN_MR1)
     * - API level 16: Android 4.1 (JELLY_BEAN)
     * - API level 15: Android 4.0.3 (ICE_CREAM_SANDWICH_MR1)
     * - API level 14: Android 4.0 (ICE_CREAM_SANDWICH)
     * - API level 13: Android 3.2 (HONEYCOMB_MR2)
     * - API level 12: Android 3.1 (HONEYCOMB_MR1)
     * - API level 11: Android 3.0 (HONEYCOMB)
     * - API level 10: Android 2.3.3 (GINGERBREAD_MR1)
     *
     * \returns the Android API level.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial int SDL_GetAndroidSDKVersion();

    /*
     * Query if the application is running on a Chromebook.
     *
     * \returns true if this is a Chromebook, false otherwise.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_IsChromebook();

    /*
     * Query if the application is running on a Samsung DeX docking station.
     *
     * \returns true if this is a DeX docking station, false otherwise.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_IsDeXMode();

    /*
     * Trigger the Android system back button behavior.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_SendAndroidBackButton();

    /*
     * Get the path used for internal storage for this Android application.
     *
     * This path is unique to your application and cannot be written to by other
     * applications.
     *
     * Your internal storage path is typically:
     * `/data/data/your.app.package/files`.
     *
     * This is a C wrapper over `android.content.Context.getFilesDir()`:
     *
     * https://developer.android.com/reference/android/content/Context#getFilesDir()
     *
     * \returns the path used for internal storage or NULL on failure; call
     *          SDL_GetError() for more information.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetAndroidExternalStoragePath
     * \sa SDL_GetAndroidCachePath
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial byte* SDL_GetAndroidInternalStoragePath();

    /*
     * Get the current state of external storage for this Android application.
     *
     * The current state of external storage, a bitmask of these values:
     * `SDL_ANDROID_EXTERNAL_STORAGE_READ`, `SDL_ANDROID_EXTERNAL_STORAGE_WRITE`.
     *
     * If external storage is currently unavailable, this will return 0.
     *
     * \returns the current state of external storage, or 0 if external storage is
     *          currently unavailable.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetAndroidExternalStoragePath
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial uint SDL_GetAndroidExternalStorageState();

    /*
     * Get the path used for external storage for this Android application.
     *
     * This path is unique to your application, but is public and can be written
     * to by other applications.
     *
     * Your external storage path is typically:
     * `/storage/sdcard0/Android/data/your.app.package/files`.
     *
     * This is a C wrapper over `android.content.Context.getExternalFilesDir()`:
     *
     * https://developer.android.com/reference/android/content/Context#getExternalFilesDir()
     *
     * \returns the path used for external storage for this application on success
     *          or NULL on failure; call SDL_GetError() for more information.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetAndroidExternalStorageState
     * \sa SDL_GetAndroidInternalStoragePath
     * \sa SDL_GetAndroidCachePath
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial byte* SDL_GetAndroidExternalStoragePath();

    /*
     * Get the path used for caching data for this Android application.
     *
     * This path is unique to your application, but is public and can be written
     * to by other applications.
     *
     * Your cache path is typically: `/data/data/your.app.package/cache/`.
     *
     * This is a C wrapper over `android.content.Context.getCacheDir()`:
     *
     * https://developer.android.com/reference/android/content/Context#getCacheDir()
     *
     * \returns the path used for caches for this application on success or NULL
     *          on failure; call SDL_GetError() for more information.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetAndroidInternalStoragePath
     * \sa SDL_GetAndroidExternalStoragePath
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial byte* SDL_GetAndroidCachePath();

    /*
     * Request permissions at runtime, asynchronously.
     *
     * You do not need to call this for built-in functionality of SDL; recording
     * from a microphone or reading images from a camera, using standard SDL APIs,
     * will manage permission requests for you.
     *
     * This function never blocks. Instead, the app-supplied callback will be
     * called when a decision has been made. This callback may happen on a
     * different thread, and possibly much later, as it might wait on a user to
     * respond to a system dialog. If permission has already been granted for a
     * specific entitlement, the callback will still fire, probably on the current
     * thread and before this function returns.
     *
     * If the request submission fails, this function returns -1 and the callback
     * will NOT be called, but this should only happen in catastrophic conditions,
     * like memory running out. Normally there will be a yes or no to the request
     * through the callback.
     *
     * For the `permission` parameter, choose a value from here:
     *
     * https://developer.android.com/reference/android/Manifest.permission
     *
     * \param permission the permission to request.
     * \param cb the callback to trigger when the request has a response.
     * \param userdata an app-controlled pointer that is passed to the callback.
     * \returns true if the request was submitted, false if there was an error
     *          submitting. The result of the request is only ever reported
     *          through the callback, not this return value.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_RequestAndroidPermission(byte* permission, delegate* unmanaged[Cdecl]<void*, byte*, bool, void> cb, void* userdata);

    /*
     * Shows an Android toast notification.
     *
     * Toasts are a sort of lightweight notification that are unique to Android.
     *
     * https://developer.android.com/guide/topics/ui/notifiers/toasts
     *
     * Shows toast in UI thread.
     *
     * For the `gravity` parameter, choose a value from here, or -1 if you don't
     * have a preference:
     *
     * https://developer.android.com/reference/android/view/Gravity
     *
     * \param message text message to be shown.
     * \param duration 0=short, 1=long.
     * \param gravity where the notification should appear on the screen.
     * \param xoffset set this parameter only when gravity >=0.
     * \param yoffset set this parameter only when gravity >=0.
     * \returns true on success or false on failure; call SDL_GetError() for more
     *          information.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_ShowAndroidToast(byte* message, int duration, int gravity, int xoffset, int yoffset);

    /*
     * Send a user command to SDLActivity.
     *
     * Override "boolean onUnhandledMessage(Message msg)" to handle the message.
     *
     * \param command user command that must be greater or equal to 0x8000.
     * \param param user parameter.
     * \returns true on success or false on failure; call SDL_GetError() for more
     *          information.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_SendAndroidMessage(uint command, int param);

    /*
     * Query if the current device is a tablet.
     *
     * If SDL can't determine this, it will return false.
     *
     * \returns true if the device is a tablet, false otherwise.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_IsTablet();

    /*
     * Query if the current device is a TV.
     *
     * If SDL can't determine this, it will return false.
     *
     * \returns true if the device is a TV, false otherwise.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_IsTV();

    /*
     * Get the application sandbox environment, if any.
     *
     * \returns the application sandbox environment or SDL_SANDBOX_NONE if the
     *          application is not running in a sandbox environment.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_Sandbox SDL_GetSandbox();

    /*
     * Let iOS apps with external event handling report
     * onApplicationWillTerminate.
     *
     * This functions allows iOS apps that have their own event handling to hook
     * into SDL to generate SDL events. This maps directly to an iOS-specific
     * event, but since it doesn't do anything iOS-specific internally, it is
     * available on all platforms, in case it might be useful for some specific
     * paradigm. Most apps do not need to use this directly; SDL's internal event
     * code will handle all this for windows created by SDL_CreateWindow!
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_OnApplicationWillTerminate();

    /*
     * Let iOS apps with external event handling report
     * onApplicationDidReceiveMemoryWarning.
     *
     * This functions allows iOS apps that have their own event handling to hook
     * into SDL to generate SDL events. This maps directly to an iOS-specific
     * event, but since it doesn't do anything iOS-specific internally, it is
     * available on all platforms, in case it might be useful for some specific
     * paradigm. Most apps do not need to use this directly; SDL's internal event
     * code will handle all this for windows created by SDL_CreateWindow!
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_OnApplicationDidReceiveMemoryWarning();

    /*
     * Let iOS apps with external event handling report
     * onApplicationWillResignActive.
     *
     * This functions allows iOS apps that have their own event handling to hook
     * into SDL to generate SDL events. This maps directly to an iOS-specific
     * event, but since it doesn't do anything iOS-specific internally, it is
     * available on all platforms, in case it might be useful for some specific
     * paradigm. Most apps do not need to use this directly; SDL's internal event
     * code will handle all this for windows created by SDL_CreateWindow!
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_OnApplicationWillEnterBackground();

    /*
     * Let iOS apps with external event handling report
     * onApplicationDidEnterBackground.
     *
     * This functions allows iOS apps that have their own event handling to hook
     * into SDL to generate SDL events. This maps directly to an iOS-specific
     * event, but since it doesn't do anything iOS-specific internally, it is
     * available on all platforms, in case it might be useful for some specific
     * paradigm. Most apps do not need to use this directly; SDL's internal event
     * code will handle all this for windows created by SDL_CreateWindow!
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_OnApplicationDidEnterBackground();

    /*
     * Let iOS apps with external event handling report
     * onApplicationWillEnterForeground.
     *
     * This functions allows iOS apps that have their own event handling to hook
     * into SDL to generate SDL events. This maps directly to an iOS-specific
     * event, but since it doesn't do anything iOS-specific internally, it is
     * available on all platforms, in case it might be useful for some specific
     * paradigm. Most apps do not need to use this directly; SDL's internal event
     * code will handle all this for windows created by SDL_CreateWindow!
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_OnApplicationWillEnterForeground();

    /*
     * Let iOS apps with external event handling report
     * onApplicationDidBecomeActive.
     *
     * This functions allows iOS apps that have their own event handling to hook
     * into SDL to generate SDL events. This maps directly to an iOS-specific
     * event, but since it doesn't do anything iOS-specific internally, it is
     * available on all platforms, in case it might be useful for some specific
     * paradigm. Most apps do not need to use this directly; SDL's internal event
     * code will handle all this for windows created by SDL_CreateWindow!
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_OnApplicationDidEnterForeground();

    /*
     * Let iOS apps with external event handling report
     * onApplicationDidChangeStatusBarOrientation.
     *
     * This functions allows iOS apps that have their own event handling to hook
     * into SDL to generate SDL events. This maps directly to an iOS-specific
     * event, but since it doesn't do anything iOS-specific internally, it is
     * available on all platforms, in case it might be useful for some specific
     * paradigm. Most apps do not need to use this directly; SDL's internal event
     * code will handle all this for windows created by SDL_CreateWindow!
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_OnApplicationDidChangeStatusBarOrientation();

    /*
     * Gets a reference to the global async task queue handle for GDK,
     * initializing if needed.
     *
     * Once you are done with the task queue, you should call
     * XTaskQueueCloseHandle to reduce the reference count to avoid a resource
     * leak.
     *
     * \param outTaskQueue a pointer to be filled in with task queue handle.
     * \returns true on success or false on failure; call SDL_GetError() for more
     *          information.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_GetGDKTaskQueue(XTaskQueueHandle* outTaskQueue);

    /*
     * Gets a reference to the default user handle for GDK.
     *
     * This is effectively a synchronous version of XUserAddAsync, which always
     * prefers the default user and allows a sign-in UI.
     *
     * \param outUserHandle a pointer to be filled in with the default user
     *                      handle.
     * \returns true if success or false on failure; call SDL_GetError() for more
     *          information.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_GetGDKDefaultUser(XUserHandle* outUserHandle);
}
