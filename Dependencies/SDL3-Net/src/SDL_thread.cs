// Generated from SDL3's SDL_thread.h by generate.py. Do not edit: edit the generator.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace SDL3;

/*
 * The SDL thread object.
 *
 * These are opaque data.
 *
 * \since This datatype is available since SDL 3.2.0.
 *
 * \sa SDL_CreateThread
 * \sa SDL_WaitThread
 */
/* An opaque SDL handle. A pointer in C, so a one field readonly struct here: the
   same thing to the ABI, and ordinary safe code to hold.

   CS0649 is off over the field because nothing in C# ever assigns it: the value
   comes back from the library through the ABI. */
#pragma warning disable CS0649
public readonly struct SDL_Thread : System.IEquatable<SDL_Thread>
{
    private readonly nint m_handle;
#pragma warning restore CS0649

    public bool IsNull => m_handle == 0;

    public bool Equals(SDL_Thread other) => m_handle == other.m_handle;
    public override bool Equals(object? obj) => obj is SDL_Thread other && Equals(other);
    public override int GetHashCode() => m_handle.GetHashCode();
    public static bool operator ==(SDL_Thread a, SDL_Thread b) => a.Equals(b);
    public static bool operator !=(SDL_Thread a, SDL_Thread b) => !a.Equals(b);
}
/*
 * The SDL thread priority.
 *
 * SDL will make system changes as necessary in order to apply the thread
 * priority. Code which attempts to control thread state related to priority
 * should be aware that calling SDL_SetCurrentThreadPriority may alter such
 * state. SDL_HINT_THREAD_PRIORITY_POLICY can be used to control aspects of
 * this behavior.
 *
 * \since This enum is available since SDL 3.2.0.
 */
public enum SDL_ThreadPriority
{
    SDL_THREAD_PRIORITY_LOW = 0,
    SDL_THREAD_PRIORITY_NORMAL = 1,
    SDL_THREAD_PRIORITY_HIGH = 2,
    SDL_THREAD_PRIORITY_TIME_CRITICAL = 3,
}
/*
 * The SDL thread state.
 *
 * The current state of a thread can be checked by calling SDL_GetThreadState.
 *
 * \since This enum is available since SDL 3.2.0.
 *
 * \sa SDL_GetThreadState
 */
public enum SDL_ThreadState
{
    SDL_THREAD_UNKNOWN = 0,
    SDL_THREAD_ALIVE = 1,
    SDL_THREAD_DETACHED = 2,
    SDL_THREAD_COMPLETE = 3,
}

public static unsafe partial class SDL
{
    public const string SDL_PROP_THREAD_CREATE_ENTRY_FUNCTION_POINTER = "SDL.thread.create.entry_function";

    public const string SDL_PROP_THREAD_CREATE_NAME_STRING = "SDL.thread.create.name";

    public const string SDL_PROP_THREAD_CREATE_USERDATA_POINTER = "SDL.thread.create.userdata";

    public const string SDL_PROP_THREAD_CREATE_STACKSIZE_NUMBER = "SDL.thread.create.stacksize";

    /*
     * Create a new thread with a default stack size.
     *
     * This is a convenience function, equivalent to calling
     * SDL_CreateThreadWithProperties with the following properties set:
     *
     * - `SDL_PROP_THREAD_CREATE_ENTRY_FUNCTION_POINTER`: `fn`
     * - `SDL_PROP_THREAD_CREATE_NAME_STRING`: `name`
     * - `SDL_PROP_THREAD_CREATE_USERDATA_POINTER`: `data`
     *
     * Note that this "function" is actually a macro that calls an internal
     * function with two extra parameters not listed here; they are hidden through
     * preprocessor macros and are needed to support various C runtimes at the
     * point of the function call. Language bindings that aren't using the C
     * headers will need to deal with this.
     *
     * Usually, apps should just call this function the same way on every platform
     * and let the macros hide the details.
     *
     * \param fn the SDL_ThreadFunction function to call in the new thread.
     * \param name the name of the thread.
     * \param data a pointer that is passed to `fn`.
     * \returns an opaque pointer to the new thread object on success, NULL if the
     *          new thread could not be created; call SDL_GetError() for more
     *          information.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_CreateThreadWithProperties
     * \sa SDL_WaitThread
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_Thread SDL_CreateThread(delegate* unmanaged[Cdecl]<void*, int> fn, byte* name, void* data);

    /*
     * Create a new thread with with the specified properties.
     *
     * These are the supported properties:
     *
     * - `SDL_PROP_THREAD_CREATE_ENTRY_FUNCTION_POINTER`: an SDL_ThreadFunction
     *   value that will be called at the start of the new thread's life.
     *   Required.
     * - `SDL_PROP_THREAD_CREATE_NAME_STRING`: the name of the new thread, which
     *   might be available to debuggers. Optional, defaults to NULL.
     * - `SDL_PROP_THREAD_CREATE_USERDATA_POINTER`: an arbitrary app-defined
     *   pointer, which is passed to the entry function on the new thread, as its
     *   only parameter. Optional, defaults to NULL.
     * - `SDL_PROP_THREAD_CREATE_STACKSIZE_NUMBER`: the size, in bytes, of the new
     *   thread's stack. Optional, defaults to 0 (system-defined default).
     *
     * SDL makes an attempt to report `SDL_PROP_THREAD_CREATE_NAME_STRING` to the
     * system, so that debuggers can display it. Not all platforms support this.
     *
     * Thread naming is a little complicated: Most systems have very small limits
     * for the string length (Haiku has 32 bytes, Linux currently has 16, Visual
     * C++ 6.0 has _nine_!), and possibly other arbitrary rules. You'll have to
     * see what happens with your system's debugger. The name should be UTF-8 (but
     * using the naming limits of C identifiers is a better bet). There are no
     * requirements for thread naming conventions, so long as the string is
     * null-terminated UTF-8, but these guidelines are helpful in choosing a name:
     *
     * https://stackoverflow.com/questions/149932/naming-conventions-for-threads
     *
     * If a system imposes requirements, SDL will try to munge the string for it
     * (truncate, etc), but the original string contents will be available from
     * SDL_GetThreadName().
     *
     * The size (in bytes) of the new stack can be specified with
     * `SDL_PROP_THREAD_CREATE_STACKSIZE_NUMBER`. Zero means "use the system
     * default" which might be wildly different between platforms. x86 Linux
     * generally defaults to eight megabytes, an embedded device might be a few
     * kilobytes instead. You generally need to specify a stack that is a multiple
     * of the system's page size (in many cases, this is 4 kilobytes, but check
     * your system documentation).
     *
     * Note that this "function" is actually a macro that calls an internal
     * function with two extra parameters not listed here; they are hidden through
     * preprocessor macros and are needed to support various C runtimes at the
     * point of the function call. Language bindings that aren't using the C
     * headers will need to deal with this.
     *
     * The actual symbol in SDL is `SDL_CreateThreadWithPropertiesRuntime`, so
     * there is no symbol clash, but trying to load an SDL shared library and look
     * for "SDL_CreateThreadWithProperties" will fail.
     *
     * Usually, apps should just call this function the same way on every platform
     * and let the macros hide the details.
     *
     * \param props the properties to use.
     * \returns an opaque pointer to the new thread object on success, NULL if the
     *          new thread could not be created; call SDL_GetError() for more
     *          information.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_CreateThread
     * \sa SDL_WaitThread
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_Thread SDL_CreateThreadWithProperties(SDL_PropertiesID props);

    /*
     * The actual entry point for SDL_CreateThread.
     *
     * \param fn the SDL_ThreadFunction function to call in the new thread
     * \param name the name of the thread
     * \param data a pointer that is passed to `fn`
     * \param pfnBeginThread the C runtime's _beginthreadex (or whatnot). Can be NULL.
     * \param pfnEndThread the C runtime's _endthreadex (or whatnot). Can be NULL.
     * \returns an opaque pointer to the new thread object on success, NULL if the
     *          new thread could not be created; call SDL_GetError() for more
     *          information.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_Thread SDL_CreateThreadRuntime(delegate* unmanaged[Cdecl]<void*, int> fn, byte* name, void* data, SDL_FunctionPointer pfnBeginThread, SDL_FunctionPointer pfnEndThread);

    /*
     * The actual entry point for SDL_CreateThreadWithProperties.
     *
     * \param props the properties to use
     * \param pfnBeginThread the C runtime's _beginthreadex (or whatnot). Can be NULL.
     * \param pfnEndThread the C runtime's _endthreadex (or whatnot). Can be NULL.
     * \returns an opaque pointer to the new thread object on success, NULL if the
     *          new thread could not be created; call SDL_GetError() for more
     *          information.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_Thread SDL_CreateThreadWithPropertiesRuntime(SDL_PropertiesID props, SDL_FunctionPointer pfnBeginThread, SDL_FunctionPointer pfnEndThread);

    /*
     * Get the thread name as it was specified in SDL_CreateThread().
     *
     * \param thread the thread to query.
     * \returns a pointer to a UTF-8 string that names the specified thread, or
     *          NULL if it doesn't have a name.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial byte* SDL_GetThreadName(SDL_Thread thread);

    /*
     * Get the thread identifier for the current thread.
     *
     * This thread identifier is as reported by the underlying operating system.
     * If SDL is running on a platform that does not support threads the return
     * value will always be zero.
     *
     * This function also returns a valid thread ID when called from the main
     * thread.
     *
     * \returns the ID of the current thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetThreadID
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_ThreadID SDL_GetCurrentThreadID();

    /*
     * Get the thread identifier for the specified thread.
     *
     * This thread identifier is as reported by the underlying operating system.
     * If SDL is running on a platform that does not support threads the return
     * value will always be zero.
     *
     * \param thread the thread to query.
     * \returns the ID of the specified thread, or the ID of the current thread if
     *          `thread` is NULL.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetCurrentThreadID
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_ThreadID SDL_GetThreadID(SDL_Thread thread);

    /*
     * Set the priority for the current thread.
     *
     * Note that some platforms will not let you alter the priority (or at least,
     * promote the thread to a higher priority) at all, and some require you to be
     * an administrator account. Be prepared for this to fail.
     *
     * \param priority the SDL_ThreadPriority to set.
     * \returns true on success or false on failure; call SDL_GetError() for more
     *          information.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_SetCurrentThreadPriority(SDL_ThreadPriority priority);

    /*
     * Wait for a thread to finish.
     *
     * Threads that haven't been detached will remain until this function cleans
     * them up. Not doing so is a resource leak.
     *
     * Once a thread has been cleaned up through this function, the SDL_Thread
     * that references it becomes invalid and should not be referenced again. As
     * such, only one thread may call SDL_WaitThread() on another.
     *
     * The return code from the thread function is placed in the area pointed to
     * by `status`, if `status` is not NULL.
     *
     * You may not wait on a thread that has been used in a call to
     * SDL_DetachThread(). Use either that function or this one, but not both, or
     * behavior is undefined.
     *
     * It is safe to pass a NULL thread to this function; it is a no-op.
     *
     * Note that the thread pointer is freed by this function and is not valid
     * afterward.
     *
     * \param thread the SDL_Thread pointer that was returned from the
     *               SDL_CreateThread() call that started this thread.
     * \param status a pointer filled in with the value returned from the thread
     *               function by its 'return', or -1 if the thread has been
     *               detached or isn't valid, may be NULL.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_CreateThread
     * \sa SDL_DetachThread
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_WaitThread(SDL_Thread thread, int* status);

    /*
     * Get the current state of a thread.
     *
     * \param thread the thread to query.
     * \returns the current state of a thread, or SDL_THREAD_UNKNOWN if the thread
     *          isn't valid.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_ThreadState
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_ThreadState SDL_GetThreadState(SDL_Thread thread);

    /*
     * Let a thread clean up on exit without intervention.
     *
     * A thread may be "detached" to signify that it should not remain until
     * another thread has called SDL_WaitThread() on it. Detaching a thread is
     * useful for long-running threads that nothing needs to synchronize with or
     * further manage. When a detached thread is done, it simply goes away.
     *
     * There is no way to recover the return code of a detached thread. If you
     * need this, don't detach the thread and instead use SDL_WaitThread().
     *
     * Once a thread is detached, you should usually assume the SDL_Thread isn't
     * safe to reference again, as it will become invalid immediately upon the
     * detached thread's exit, instead of remaining until someone has called
     * SDL_WaitThread() to finally clean it up. As such, don't detach the same
     * thread more than once.
     *
     * If a thread has already exited when passed to SDL_DetachThread(), it will
     * stop waiting for a call to SDL_WaitThread() and clean up immediately. It is
     * not safe to detach a thread that might be used with SDL_WaitThread().
     *
     * You may not call SDL_WaitThread() on a thread that has been detached. Use
     * either that function or this one, but not both, or behavior is undefined.
     *
     * It is safe to pass NULL to this function; it is a no-op.
     *
     * \param thread the SDL_Thread pointer that was returned from the
     *               SDL_CreateThread() call that started this thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_CreateThread
     * \sa SDL_WaitThread
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_DetachThread(SDL_Thread thread);

    /*
     * Get the current thread's value associated with a thread local storage ID.
     *
     * \param id a pointer to the thread local storage ID, may not be NULL.
     * \returns the value associated with the ID for the current thread or NULL if
     *          no value has been set; call SDL_GetError() for more information.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_SetTLS
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void* SDL_GetTLS(SDL_TLSID* id);

    /*
     * Set the current thread's value associated with a thread local storage ID.
     *
     * If the thread local storage ID is not initialized (the value is 0), a new
     * ID will be created in a thread-safe way, so all calls using a pointer to
     * the same ID will refer to the same local storage.
     *
     * Note that replacing a value from a previous call to this function on the
     * same thread does _not_ call the previous value's destructor!
     *
     * `destructor` can be NULL; it is assumed that `value` does not need to be
     * cleaned up if so.
     *
     * \param id a pointer to the thread local storage ID, may not be NULL.
     * \param value the value to associate with the ID for the current thread.
     * \param destructor a function called when the thread exits, to free the
     *                   value, may be NULL.
     * \returns true on success or false on failure; call SDL_GetError() for more
     *          information.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetTLS
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_SetTLS(SDL_TLSID* id, void* value, delegate* unmanaged[Cdecl]<void*, void> destructor);

    /*
     * Cleanup all TLS data for this thread.
     *
     * If you are creating your threads outside of SDL and then calling SDL
     * functions, you should call this function before your thread exits, to
     * properly clean up SDL memory.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_CleanupTLS();
}
