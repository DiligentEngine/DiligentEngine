// Generated from SDL3's SDL_messagebox.h by generate.py. Do not edit: edit the generator.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace SDL3;

/*
 * An enumeration of indices inside the colors array of
 * SDL_MessageBoxColorScheme.
 */
public enum SDL_MessageBoxColorType
{
    SDL_MESSAGEBOX_COLOR_BACKGROUND = 0,
    SDL_MESSAGEBOX_COLOR_TEXT = 1,
    SDL_MESSAGEBOX_COLOR_BUTTON_BORDER = 2,
    SDL_MESSAGEBOX_COLOR_BUTTON_BACKGROUND = 3,
    SDL_MESSAGEBOX_COLOR_BUTTON_SELECTED = 4,
    SDL_MESSAGEBOX_COLOR_COUNT = 5,
}
/*
 * Individual button data.
 *
 * \since This struct is available since SDL 3.2.0.
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_MessageBoxButtonData
{
    public SDL_MessageBoxButtonFlags flags;
    public int buttonID;
    public byte* text;
}
/*
 * RGB value used in a message box color scheme
 *
 * \since This struct is available since SDL 3.2.0.
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_MessageBoxColor
{
    public byte r;
    public byte g;
    public byte b;
}
/* SDL_MessageBoxColor colors[5] in C: an inline array, since a C# `fixed` buffer only holds a
   primitive. */
[InlineArray(5)]
public struct SDL_MessageBoxColorArray5
{
    private SDL_MessageBoxColor m_element;
}
/*
 * A set of colors to use for message box dialogs
 *
 * \since This struct is available since SDL 3.2.0.
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_MessageBoxColorScheme
{
    public SDL_MessageBoxColorArray5 colors;
}
/*
 * MessageBox structure containing title, text, window, etc.
 *
 * \since This struct is available since SDL 3.2.0.
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_MessageBoxData
{
    public SDL_MessageBoxFlags flags;
    public SDL_Window window;
    public byte* title;
    public byte* message;
    public int numbuttons;
    public SDL_MessageBoxButtonData* buttons;
    public SDL_MessageBoxColorScheme* colorScheme;
}

public static unsafe partial class SDL
{
    public const uint SDL_MESSAGEBOX_ERROR = 0x10;  /* 0x00000010u */

    public const uint SDL_MESSAGEBOX_WARNING = 0x20;  /* 0x00000020u */

    public const uint SDL_MESSAGEBOX_INFORMATION = 0x40;  /* 0x00000040u */

    public const uint SDL_MESSAGEBOX_BUTTONS_LEFT_TO_RIGHT = 0x80;  /* 0x00000080u */

    public const uint SDL_MESSAGEBOX_BUTTONS_RIGHT_TO_LEFT = 0x100;  /* 0x00000100u */

    public const uint SDL_MESSAGEBOX_BUTTON_RETURNKEY_DEFAULT = 0x1;  /* 0x00000001u */

    public const uint SDL_MESSAGEBOX_BUTTON_ESCAPEKEY_DEFAULT = 0x2;  /* 0x00000002u */

    /*
     * Create a modal message box.
     *
     * If your needs aren't complex, it might be easier to use
     * SDL_ShowSimpleMessageBox.
     *
     * This function should be called on the thread that created the parent
     * window, or on the main thread if the messagebox has no parent. It will
     * block execution of that thread until the user clicks a button or closes the
     * messagebox.
     *
     * This function may be called at any time, even before SDL_Init(). This makes
     * it useful for reporting errors like a failure to create a renderer or
     * OpenGL context.
     *
     * On X11, SDL rolls its own dialog box with X11 primitives instead of a
     * formal toolkit like GTK+ or Qt.
     *
     * Note that if SDL_Init() would fail because there isn't any available video
     * target, this function is likely to fail for the same reasons. If this is a
     * concern, check the return value from this function and fall back to writing
     * to stderr if you can.
     *
     * \param messageboxdata the SDL_MessageBoxData structure with title, text and
     *                       other options.
     * \param buttonid the pointer to which user id of hit button should be
     *                 copied.
     * \returns true on success or false on failure; call SDL_GetError() for more
     *          information.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_ShowSimpleMessageBox
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_ShowMessageBox(SDL_MessageBoxData* messageboxdata, int* buttonid);

    /*
     * Display a simple modal message box.
     *
     * If your needs aren't complex, this function is preferred over
     * SDL_ShowMessageBox.
     *
     * `flags` may be any of the following:
     *
     * - `SDL_MESSAGEBOX_ERROR`: error dialog
     * - `SDL_MESSAGEBOX_WARNING`: warning dialog
     * - `SDL_MESSAGEBOX_INFORMATION`: informational dialog
     *
     * This function should be called on the thread that created the parent
     * window, or on the main thread if the messagebox has no parent. It will
     * block execution of that thread until the user clicks a button or closes the
     * messagebox.
     *
     * This function may be called at any time, even before SDL_Init(). This makes
     * it useful for reporting errors like a failure to create a renderer or
     * OpenGL context.
     *
     * On X11, SDL rolls its own dialog box with X11 primitives instead of a
     * formal toolkit like GTK+ or Qt.
     *
     * Note that if SDL_Init() would fail because there isn't any available video
     * target, this function is likely to fail for the same reasons. If this is a
     * concern, check the return value from this function and fall back to writing
     * to stderr if you can.
     *
     * \param flags an SDL_MessageBoxFlags value.
     * \param title UTF-8 title text.
     * \param message UTF-8 message text.
     * \param window the parent window, or NULL for no parent.
     * \returns true on success or false on failure; call SDL_GetError() for more
     *          information.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_ShowMessageBox
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_ShowSimpleMessageBox(SDL_MessageBoxFlags flags, byte* title, byte* message, SDL_Window window);
}
