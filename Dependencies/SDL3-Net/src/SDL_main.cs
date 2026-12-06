// Generated from SDL3's SDL_main.h by generate.py. Do not edit: edit the generator.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace SDL3;


public static unsafe partial class SDL
{
    public const int SDL_MAIN_HANDLED = 1;  /* 1 */

    public const int SDL_MAIN_USE_CALLBACKS = 1;  /* 1 */

    /*
     * Circumvent failure of SDL_Init() when not using SDL_main() as an entry
     * point.
     *
     * This function is defined in SDL_main.h, along with the preprocessor rule to
     * redefine main() as SDL_main(). Thus to ensure that your main() function
     * will not be changed it is necessary to define SDL_MAIN_HANDLED before
     * including SDL.h.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_Init
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_SetMainReady();

    /*
     * Initializes and launches an SDL application, by doing platform-specific
     * initialization before calling your mainFunction and cleanups after it
     * returns, if that is needed for a specific platform, otherwise it just calls
     * mainFunction.
     *
     * You can use this if you want to use your own main() implementation without
     * using SDL_main (like when using SDL_MAIN_HANDLED). When using this, you do
     * *not* need SDL_SetMainReady().
     *
     * If `argv` is NULL, SDL will provide command line arguments, either by
     * querying the OS for them if possible, or supplying a filler array if not.
     *
     * \param argc the argc parameter from the application's main() function, or 0
     *             if the platform's main-equivalent has no argc.
     * \param argv the argv parameter from the application's main() function, or
     *             NULL if the platform's main-equivalent has no argv.
     * \param mainFunction your SDL app's C-style main(). NOT the function you're
     *                     calling this from! Its name doesn't matter; it doesn't
     *                     literally have to be `main`.
     * \param reserved should be NULL (reserved for future use, will probably be
     *                 platform-specific then).
     * \returns the return value from mainFunction: 0 on success, otherwise
     *          failure; SDL_GetError() might have more information on the
     *          failure.
     *
     * \threadsafety Generally this is called once, near startup, from the
     *               process's initial thread.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial int SDL_RunApp(int argc, byte** argv, delegate* unmanaged[Cdecl]<int, byte**, int> mainFunction, void* reserved);

    /*
     * An entry point for SDL's use in SDL_MAIN_USE_CALLBACKS.
     *
     * Generally, you should not call this function directly. This only exists to
     * hand off work into SDL as soon as possible, where it has a lot more control
     * and functionality available, and make the inline code in SDL_main.h as
     * small as possible.
     *
     * Not all platforms use this, it's actual use is hidden in a magic
     * header-only library, and you should not call this directly unless you
     * _really_ know what you're doing.
     *
     * \param argc standard Unix main argc.
     * \param argv standard Unix main argv.
     * \param appinit the application's SDL_AppInit function.
     * \param appiter the application's SDL_AppIterate function.
     * \param appevent the application's SDL_AppEvent function.
     * \param appquit the application's SDL_AppQuit function.
     * \returns standard Unix main return value.
     *
     * \threadsafety It is not safe to call this anywhere except as the only
     *               function call in SDL_main.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial int SDL_EnterAppMainCallbacks(int argc, byte** argv, delegate* unmanaged[Cdecl]<void**, int, byte**, SDL_AppResult> appinit, delegate* unmanaged[Cdecl]<void*, SDL_AppResult> appiter, delegate* unmanaged[Cdecl]<void*, SDL_Event*, SDL_AppResult> appevent, delegate* unmanaged[Cdecl]<void*, SDL_AppResult, void> appquit);

    /*
     * Register a win32 window class for SDL's use.
     *
     * This can be called to set the application window class at startup. It is
     * safe to call this multiple times, as long as every call is eventually
     * paired with a call to SDL_UnregisterApp, but a second registration attempt
     * while a previous registration is still active will be ignored, other than
     * to increment a counter.
     *
     * Most applications do not need to, and should not, call this directly; SDL
     * will call it when initializing the video subsystem.
     *
     * If `name` is NULL, SDL currently uses `(CS_BYTEALIGNCLIENT | CS_OWNDC)` for
     * the style, regardless of what is specified here.
     *
     * \param name the window class name, in UTF-8 encoding. If NULL, SDL
     *             currently uses "SDL_app" but this isn't guaranteed.
     * \param style the value to use in WNDCLASSEX::style.
     * \param hInst the HINSTANCE to use in WNDCLASSEX::hInstance. If zero, SDL
     *              will use `GetModuleHandle(NULL)` instead.
     * \returns true on success or false on failure; call SDL_GetError() for more
     *          information.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_RegisterApp(byte* name, uint style, void* hInst);

    /*
     * Deregister the win32 window class from an SDL_RegisterApp call.
     *
     * This can be called to undo the effects of SDL_RegisterApp.
     *
     * Most applications do not need to, and should not, call this directly; SDL
     * will call it when deinitializing the video subsystem.
     *
     * It is safe to call this multiple times, as long as every call is eventually
     * paired with a prior call to SDL_RegisterApp. The window class will only be
     * deregistered when the registration counter in SDL_RegisterApp decrements to
     * zero through calls to this function.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_UnregisterApp();

    /*
     * Callback from the application to let the suspend continue.
     *
     * This function is only needed for Xbox GDK support; all other platforms will
     * do nothing and set an "unsupported" error message.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_GDKSuspendComplete();
}
