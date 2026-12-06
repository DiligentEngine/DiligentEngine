// Generated from SDL3's SDL_log.h by generate.py. Do not edit: edit the generator.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace SDL3;

/*
 * The predefined log categories
 *
 * By default the application and gpu categories are enabled at the INFO
 * level, the assert category is enabled at the WARN level, test is enabled at
 * the VERBOSE level and all other categories are enabled at the ERROR level.
 *
 * \since This enum is available since SDL 3.2.0.
 */
public enum SDL_LogCategory
{
    SDL_LOG_CATEGORY_APPLICATION = 0,
    SDL_LOG_CATEGORY_ERROR = 1,
    SDL_LOG_CATEGORY_ASSERT = 2,
    SDL_LOG_CATEGORY_SYSTEM = 3,
    SDL_LOG_CATEGORY_AUDIO = 4,
    SDL_LOG_CATEGORY_VIDEO = 5,
    SDL_LOG_CATEGORY_RENDER = 6,
    SDL_LOG_CATEGORY_INPUT = 7,
    SDL_LOG_CATEGORY_TEST = 8,
    SDL_LOG_CATEGORY_GPU = 9,
    SDL_LOG_CATEGORY_RESERVED2 = 10,
    SDL_LOG_CATEGORY_RESERVED3 = 11,
    SDL_LOG_CATEGORY_RESERVED4 = 12,
    SDL_LOG_CATEGORY_RESERVED5 = 13,
    SDL_LOG_CATEGORY_RESERVED6 = 14,
    SDL_LOG_CATEGORY_RESERVED7 = 15,
    SDL_LOG_CATEGORY_RESERVED8 = 16,
    SDL_LOG_CATEGORY_RESERVED9 = 17,
    SDL_LOG_CATEGORY_RESERVED10 = 18,
    SDL_LOG_CATEGORY_CUSTOM = 19,
}
/*
 * The predefined log priorities
 *
 * \since This enum is available since SDL 3.2.0.
 */
public enum SDL_LogPriority
{
    SDL_LOG_PRIORITY_INVALID = 0,
    SDL_LOG_PRIORITY_TRACE = 1,
    SDL_LOG_PRIORITY_VERBOSE = 2,
    SDL_LOG_PRIORITY_DEBUG = 3,
    SDL_LOG_PRIORITY_INFO = 4,
    SDL_LOG_PRIORITY_WARN = 5,
    SDL_LOG_PRIORITY_ERROR = 6,
    SDL_LOG_PRIORITY_CRITICAL = 7,
    SDL_LOG_PRIORITY_COUNT = 8,
}

public static unsafe partial class SDL
{
    /*
     * Set the priority of all log categories.
     *
     * \param priority the SDL_LogPriority to assign.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_ResetLogPriorities
     * \sa SDL_SetLogPriority
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_SetLogPriorities(SDL_LogPriority priority);

    /*
     * Set the priority of a particular log category.
     *
     * \param category the category to assign a priority to.
     * \param priority the SDL_LogPriority to assign.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetLogPriority
     * \sa SDL_ResetLogPriorities
     * \sa SDL_SetLogPriorities
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_SetLogPriority(int category, SDL_LogPriority priority);

    /*
     * Get the priority of a particular log category.
     *
     * \param category the category to query.
     * \returns the SDL_LogPriority for the requested category.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_SetLogPriority
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_LogPriority SDL_GetLogPriority(int category);

    /*
     * Reset all priorities to default.
     *
     * This is called by SDL_Quit().
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_SetLogPriorities
     * \sa SDL_SetLogPriority
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_ResetLogPriorities();

    /*
     * Set the text prepended to log messages of a given priority.
     *
     * By default SDL_LOG_PRIORITY_INFO and below have no prefix, and
     * SDL_LOG_PRIORITY_WARN and higher have a prefix showing their priority, e.g.
     * "WARNING: ".
     *
     * This function makes a copy of its string argument, **prefix**, so it is not
     * necessary to keep the value of **prefix** alive after the call returns.
     *
     * \param priority the SDL_LogPriority to modify.
     * \param prefix the prefix to use for that log priority, or NULL to use no
     *               prefix.
     * \returns true on success or false on failure; call SDL_GetError() for more
     *          information.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_SetLogPriorities
     * \sa SDL_SetLogPriority
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_SetLogPriorityPrefix(SDL_LogPriority priority, byte* prefix);

    /*
     * Log a message with SDL_LOG_CATEGORY_APPLICATION and SDL_LOG_PRIORITY_INFO.
     *
     * \param fmt a printf() style message format string.
     * \param ... additional parameters matching % tokens in the `fmt` string, if
     *            any.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_LogCritical
     * \sa SDL_LogDebug
     * \sa SDL_LogError
     * \sa SDL_LogInfo
     * \sa SDL_LogMessage
     * \sa SDL_LogMessageV
     * \sa SDL_LogTrace
     * \sa SDL_LogVerbose
     * \sa SDL_LogWarn
     */

    /* Variadic in C. The arguments after the format string cannot be declared in
       C#, so the caller formats the text first and passes it as the format. */
    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_Log(byte* fmt);

    /*
     * Log a message with SDL_LOG_PRIORITY_TRACE.
     *
     * \param category the category of the message.
     * \param fmt a printf() style message format string.
     * \param ... additional parameters matching % tokens in the **fmt** string,
     *            if any.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_Log
     * \sa SDL_LogCritical
     * \sa SDL_LogDebug
     * \sa SDL_LogError
     * \sa SDL_LogInfo
     * \sa SDL_LogMessage
     * \sa SDL_LogMessageV
     * \sa SDL_LogVerbose
     * \sa SDL_LogWarn
     */

    /* Variadic in C. The arguments after the format string cannot be declared in
       C#, so the caller formats the text first and passes it as the format. */
    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_LogTrace(int category, byte* fmt);

    /*
     * Log a message with SDL_LOG_PRIORITY_VERBOSE.
     *
     * \param category the category of the message.
     * \param fmt a printf() style message format string.
     * \param ... additional parameters matching % tokens in the **fmt** string,
     *            if any.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_Log
     * \sa SDL_LogCritical
     * \sa SDL_LogDebug
     * \sa SDL_LogError
     * \sa SDL_LogInfo
     * \sa SDL_LogMessage
     * \sa SDL_LogMessageV
     * \sa SDL_LogWarn
     */

    /* Variadic in C. The arguments after the format string cannot be declared in
       C#, so the caller formats the text first and passes it as the format. */
    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_LogVerbose(int category, byte* fmt);

    /*
     * Log a message with SDL_LOG_PRIORITY_DEBUG.
     *
     * \param category the category of the message.
     * \param fmt a printf() style message format string.
     * \param ... additional parameters matching % tokens in the **fmt** string,
     *            if any.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_Log
     * \sa SDL_LogCritical
     * \sa SDL_LogError
     * \sa SDL_LogInfo
     * \sa SDL_LogMessage
     * \sa SDL_LogMessageV
     * \sa SDL_LogTrace
     * \sa SDL_LogVerbose
     * \sa SDL_LogWarn
     */

    /* Variadic in C. The arguments after the format string cannot be declared in
       C#, so the caller formats the text first and passes it as the format. */
    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_LogDebug(int category, byte* fmt);

    /*
     * Log a message with SDL_LOG_PRIORITY_INFO.
     *
     * \param category the category of the message.
     * \param fmt a printf() style message format string.
     * \param ... additional parameters matching % tokens in the **fmt** string,
     *            if any.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_Log
     * \sa SDL_LogCritical
     * \sa SDL_LogDebug
     * \sa SDL_LogError
     * \sa SDL_LogMessage
     * \sa SDL_LogMessageV
     * \sa SDL_LogTrace
     * \sa SDL_LogVerbose
     * \sa SDL_LogWarn
     */

    /* Variadic in C. The arguments after the format string cannot be declared in
       C#, so the caller formats the text first and passes it as the format. */
    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_LogInfo(int category, byte* fmt);

    /*
     * Log a message with SDL_LOG_PRIORITY_WARN.
     *
     * \param category the category of the message.
     * \param fmt a printf() style message format string.
     * \param ... additional parameters matching % tokens in the **fmt** string,
     *            if any.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_Log
     * \sa SDL_LogCritical
     * \sa SDL_LogDebug
     * \sa SDL_LogError
     * \sa SDL_LogInfo
     * \sa SDL_LogMessage
     * \sa SDL_LogMessageV
     * \sa SDL_LogTrace
     * \sa SDL_LogVerbose
     */

    /* Variadic in C. The arguments after the format string cannot be declared in
       C#, so the caller formats the text first and passes it as the format. */
    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_LogWarn(int category, byte* fmt);

    /*
     * Log a message with SDL_LOG_PRIORITY_ERROR.
     *
     * \param category the category of the message.
     * \param fmt a printf() style message format string.
     * \param ... additional parameters matching % tokens in the **fmt** string,
     *            if any.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_Log
     * \sa SDL_LogCritical
     * \sa SDL_LogDebug
     * \sa SDL_LogInfo
     * \sa SDL_LogMessage
     * \sa SDL_LogMessageV
     * \sa SDL_LogTrace
     * \sa SDL_LogVerbose
     * \sa SDL_LogWarn
     */

    /* Variadic in C. The arguments after the format string cannot be declared in
       C#, so the caller formats the text first and passes it as the format. */
    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_LogError(int category, byte* fmt);

    /*
     * Log a message with SDL_LOG_PRIORITY_CRITICAL.
     *
     * \param category the category of the message.
     * \param fmt a printf() style message format string.
     * \param ... additional parameters matching % tokens in the **fmt** string,
     *            if any.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_Log
     * \sa SDL_LogDebug
     * \sa SDL_LogError
     * \sa SDL_LogInfo
     * \sa SDL_LogMessage
     * \sa SDL_LogMessageV
     * \sa SDL_LogTrace
     * \sa SDL_LogVerbose
     * \sa SDL_LogWarn
     */

    /* Variadic in C. The arguments after the format string cannot be declared in
       C#, so the caller formats the text first and passes it as the format. */
    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_LogCritical(int category, byte* fmt);

    /*
     * Log a message with the specified category and priority.
     *
     * \param category the category of the message.
     * \param priority the priority of the message.
     * \param fmt a printf() style message format string.
     * \param ... additional parameters matching % tokens in the **fmt** string,
     *            if any.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_Log
     * \sa SDL_LogCritical
     * \sa SDL_LogDebug
     * \sa SDL_LogError
     * \sa SDL_LogInfo
     * \sa SDL_LogMessageV
     * \sa SDL_LogTrace
     * \sa SDL_LogVerbose
     * \sa SDL_LogWarn
     */

    /* Variadic in C. The arguments after the format string cannot be declared in
       C#, so the caller formats the text first and passes it as the format. */
    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_LogMessage(int category, SDL_LogPriority priority, byte* fmt);

    /*
     * Log a message with the specified category and priority.
     *
     * \param category the category of the message.
     * \param priority the priority of the message.
     * \param fmt a printf() style message format string.
     * \param ap a variable argument list.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_Log
     * \sa SDL_LogCritical
     * \sa SDL_LogDebug
     * \sa SDL_LogError
     * \sa SDL_LogInfo
     * \sa SDL_LogMessage
     * \sa SDL_LogTrace
     * \sa SDL_LogVerbose
     * \sa SDL_LogWarn
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_LogMessageV(int category, SDL_LogPriority priority, byte* fmt, nint ap);

    /*
     * Get the default log output function.
     *
     * \returns the default log output callback.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_SetLogOutputFunction
     * \sa SDL_GetLogOutputFunction
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial delegate* unmanaged[Cdecl]<void*, int, SDL_LogPriority, byte*, void> SDL_GetDefaultLogOutputFunction();

    /*
     * Get the current log output function.
     *
     * \param callback an SDL_LogOutputFunction filled in with the current log
     *                 callback.
     * \param userdata a pointer filled in with the pointer that is passed to
     *                 `callback`.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetDefaultLogOutputFunction
     * \sa SDL_SetLogOutputFunction
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_GetLogOutputFunction(delegate* unmanaged[Cdecl]<void*, int, SDL_LogPriority, byte*, void>* callback, void** userdata);

    /*
     * Replace the default log output function with one of your own.
     *
     * \param callback an SDL_LogOutputFunction to call instead of the default.
     * \param userdata a pointer that is passed to `callback`.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetDefaultLogOutputFunction
     * \sa SDL_GetLogOutputFunction
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_SetLogOutputFunction(delegate* unmanaged[Cdecl]<void*, int, SDL_LogPriority, byte*, void> callback, void* userdata);
}
