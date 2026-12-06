// Generated from SDL3's SDL_dialog.h by generate.py. Do not edit: edit the generator.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace SDL3;

/*
 * Various types of file dialogs.
 *
 * This is used by SDL_ShowFileDialogWithProperties() to decide what kind of
 * dialog to present to the user.
 *
 * \since This enum is available since SDL 3.2.0.
 *
 * \sa SDL_ShowFileDialogWithProperties
 */
public enum SDL_FileDialogType
{
    SDL_FILEDIALOG_OPENFILE = 0,
    SDL_FILEDIALOG_SAVEFILE = 1,
    SDL_FILEDIALOG_OPENFOLDER = 2,
}
/*
 * An entry for filters for file dialogs.
 *
 * `name` is a user-readable label for the filter (for example, "Office
 * document").
 *
 * `pattern` is a semicolon-separated list of file extensions (for example,
 * "doc;docx"). File extensions may only contain alphanumeric characters,
 * hyphens, underscores and periods. Alternatively, the whole string can be a
 * single asterisk ("*"), which serves as an "All files" filter.
 *
 * \since This struct is available since SDL 3.2.0.
 *
 * \sa SDL_DialogFileCallback
 * \sa SDL_ShowOpenFileDialog
 * \sa SDL_ShowSaveFileDialog
 * \sa SDL_ShowOpenFolderDialog
 * \sa SDL_ShowFileDialogWithProperties
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_DialogFileFilter
{
    public byte* name;
    public byte* pattern;
}

public static unsafe partial class SDL
{
    public const string SDL_PROP_FILE_DIALOG_FILTERS_POINTER = "SDL.filedialog.filters";

    public const string SDL_PROP_FILE_DIALOG_NFILTERS_NUMBER = "SDL.filedialog.nfilters";

    public const string SDL_PROP_FILE_DIALOG_WINDOW_POINTER = "SDL.filedialog.window";

    public const string SDL_PROP_FILE_DIALOG_LOCATION_STRING = "SDL.filedialog.location";

    public const string SDL_PROP_FILE_DIALOG_MANY_BOOLEAN = "SDL.filedialog.many";

    public const string SDL_PROP_FILE_DIALOG_TITLE_STRING = "SDL.filedialog.title";

    public const string SDL_PROP_FILE_DIALOG_ACCEPT_STRING = "SDL.filedialog.accept";

    public const string SDL_PROP_FILE_DIALOG_CANCEL_STRING = "SDL.filedialog.cancel";

    /*
     * Displays a dialog that lets the user select a file on their filesystem.
     *
     * This is an asynchronous function; it will return immediately, and the
     * result will be passed to the callback.
     *
     * The callback will be invoked with a null-terminated list of files the user
     * chose. The list will be empty if the user canceled the dialog, and it will
     * be NULL if an error occurred.
     *
     * Note that the callback may be called from a different thread than the one
     * the function was invoked on.
     *
     * Depending on the platform, the user may be allowed to input paths that
     * don't yet exist.
     *
     * On Linux, dialogs may require XDG Portals, which requires DBus, which
     * requires an event-handling loop. Apps that do not use SDL to handle events
     * should add a call to SDL_PumpEvents in their main loop.
     *
     * \param callback a function pointer to be invoked when the user selects a
     *                 file and accepts, or cancels the dialog, or an error
     *                 occurs.
     * \param userdata an optional pointer to pass extra data to the callback when
     *                 it will be invoked.
     * \param window the window that the dialog should be modal for, may be NULL.
     *               Not all platforms support this option.
     * \param filters a list of filters, may be NULL. See the
     *                [`SDL_DialogFileFilter`](SDL_DialogFileFilter#code-examples)
     *                documentation for examples]. Not all platforms support this
     *                option, and platforms that do support it may allow the user
     *                to ignore the filters. If non-NULL, it must remain valid at
     *                least until the callback is invoked.
     * \param nfilters the number of filters. Ignored if filters is NULL.
     * \param default_location the default folder or file to start the dialog at,
     *                         may be NULL. Not all platforms support this option.
     * \param allow_many if non-zero, the user will be allowed to select multiple
     *                   entries. Not all platforms support this option.
     *
     * \threadsafety This function should be called only from the main thread. The
     *               callback may be invoked from the same thread or from a
     *               different one, depending on the OS's constraints.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_DialogFileCallback
     * \sa SDL_DialogFileFilter
     * \sa SDL_ShowSaveFileDialog
     * \sa SDL_ShowOpenFolderDialog
     * \sa SDL_ShowFileDialogWithProperties
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_ShowOpenFileDialog(delegate* unmanaged[Cdecl]<void*, byte**, int, void> callback, void* userdata, SDL_Window window, SDL_DialogFileFilter* filters, int nfilters, byte* default_location, [MarshalAs(UnmanagedType.U1)] bool allow_many);

    /*
     * Displays a dialog that lets the user choose a new or existing file on their
     * filesystem.
     *
     * This is an asynchronous function; it will return immediately, and the
     * result will be passed to the callback.
     *
     * The callback will be invoked with a null-terminated list of files the user
     * chose. The list will be empty if the user canceled the dialog, and it will
     * be NULL if an error occurred.
     *
     * Note that the callback may be called from a different thread than the one
     * the function was invoked on.
     *
     * The chosen file may or may not already exist.
     *
     * On Linux, dialogs may require XDG Portals, which requires DBus, which
     * requires an event-handling loop. Apps that do not use SDL to handle events
     * should add a call to SDL_PumpEvents in their main loop.
     *
     * \param callback a function pointer to be invoked when the user selects a
     *                 file and accepts, or cancels the dialog, or an error
     *                 occurs.
     * \param userdata an optional pointer to pass extra data to the callback when
     *                 it will be invoked.
     * \param window the window that the dialog should be modal for, may be NULL.
     *               Not all platforms support this option.
     * \param filters a list of filters, may be NULL. Not all platforms support
     *                this option, and platforms that do support it may allow the
     *                user to ignore the filters. If non-NULL, it must remain
     *                valid at least until the callback is invoked.
     * \param nfilters the number of filters. Ignored if filters is NULL.
     * \param default_location the default folder or file to start the dialog at,
     *                         may be NULL. Not all platforms support this option.
     *
     * \threadsafety This function should be called only from the main thread. The
     *               callback may be invoked from the same thread or from a
     *               different one, depending on the OS's constraints.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_DialogFileCallback
     * \sa SDL_DialogFileFilter
     * \sa SDL_ShowOpenFileDialog
     * \sa SDL_ShowOpenFolderDialog
     * \sa SDL_ShowFileDialogWithProperties
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_ShowSaveFileDialog(delegate* unmanaged[Cdecl]<void*, byte**, int, void> callback, void* userdata, SDL_Window window, SDL_DialogFileFilter* filters, int nfilters, byte* default_location);

    /*
     * Displays a dialog that lets the user select a folder on their filesystem.
     *
     * This is an asynchronous function; it will return immediately, and the
     * result will be passed to the callback.
     *
     * The callback will be invoked with a null-terminated list of files the user
     * chose. The list will be empty if the user canceled the dialog, and it will
     * be NULL if an error occurred.
     *
     * Note that the callback may be called from a different thread than the one
     * the function was invoked on.
     *
     * Depending on the platform, the user may be allowed to input paths that
     * don't yet exist.
     *
     * On Linux, dialogs may require XDG Portals, which requires DBus, which
     * requires an event-handling loop. Apps that do not use SDL to handle events
     * should add a call to SDL_PumpEvents in their main loop.
     *
     * \param callback a function pointer to be invoked when the user selects a
     *                 file and accepts, or cancels the dialog, or an error
     *                 occurs.
     * \param userdata an optional pointer to pass extra data to the callback when
     *                 it will be invoked.
     * \param window the window that the dialog should be modal for, may be NULL.
     *               Not all platforms support this option.
     * \param default_location the default folder or file to start the dialog at,
     *                         may be NULL. Not all platforms support this option.
     * \param allow_many if non-zero, the user will be allowed to select multiple
     *                   entries. Not all platforms support this option.
     *
     * \threadsafety This function should be called only from the main thread. The
     *               callback may be invoked from the same thread or from a
     *               different one, depending on the OS's constraints.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_DialogFileCallback
     * \sa SDL_ShowOpenFileDialog
     * \sa SDL_ShowSaveFileDialog
     * \sa SDL_ShowFileDialogWithProperties
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_ShowOpenFolderDialog(delegate* unmanaged[Cdecl]<void*, byte**, int, void> callback, void* userdata, SDL_Window window, byte* default_location, [MarshalAs(UnmanagedType.U1)] bool allow_many);

    /*
     * Create and launch a file dialog with the specified properties.
     *
     * These are the supported properties:
     *
     * - `SDL_PROP_FILE_DIALOG_FILTERS_POINTER`: a pointer to a list of
     *   SDL_DialogFileFilter structs, which will be used as filters for
     *   file-based selections. Ignored if the dialog is an "Open Folder" dialog.
     *   If non-NULL, the array of filters must remain valid at least until the
     *   callback is invoked.
     * - `SDL_PROP_FILE_DIALOG_NFILTERS_NUMBER`: the number of filters in the
     *   array of filters, if it exists.
     * - `SDL_PROP_FILE_DIALOG_WINDOW_POINTER`: the window that the dialog should
     *   be modal for.
     * - `SDL_PROP_FILE_DIALOG_LOCATION_STRING`: the default folder or file to
     *   start the dialog at.
     * - `SDL_PROP_FILE_DIALOG_MANY_BOOLEAN`: true to allow the user to select
     *   more than one entry.
     * - `SDL_PROP_FILE_DIALOG_TITLE_STRING`: the title for the dialog.
     * - `SDL_PROP_FILE_DIALOG_ACCEPT_STRING`: the label that the accept button
     *   should have.
     * - `SDL_PROP_FILE_DIALOG_CANCEL_STRING`: the label that the cancel button
     *   should have.
     *
     * Note that each platform may or may not support any of the properties.
     *
     * \param type the type of file dialog.
     * \param callback a function pointer to be invoked when the user selects a
     *                 file and accepts, or cancels the dialog, or an error
     *                 occurs.
     * \param userdata an optional pointer to pass extra data to the callback when
     *                 it will be invoked.
     * \param props the properties to use.
     *
     * \threadsafety This function should be called only from the main thread. The
     *               callback may be invoked from the same thread or from a
     *               different one, depending on the OS's constraints.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_FileDialogType
     * \sa SDL_DialogFileCallback
     * \sa SDL_DialogFileFilter
     * \sa SDL_ShowOpenFileDialog
     * \sa SDL_ShowSaveFileDialog
     * \sa SDL_ShowOpenFolderDialog
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_ShowFileDialogWithProperties(SDL_FileDialogType type, delegate* unmanaged[Cdecl]<void*, byte**, int, void> callback, void* userdata, SDL_PropertiesID props);
}
