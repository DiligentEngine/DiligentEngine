// Generated from SDL3's SDL_tray.h by generate.py. Do not edit: edit the generator.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace SDL3;

/*
 * An opaque handle representing a toplevel system tray object.
 *
 * \since This struct is available since SDL 3.2.0.
 */
/* An opaque SDL handle. A pointer in C, so a one field readonly struct here: the
   same thing to the ABI, and ordinary safe code to hold.

   CS0649 is off over the field because nothing in C# ever assigns it: the value
   comes back from the library through the ABI. */
#pragma warning disable CS0649
public readonly struct SDL_Tray : System.IEquatable<SDL_Tray>
{
    private readonly nint m_handle;
#pragma warning restore CS0649

    public bool IsNull => m_handle == 0;

    public bool Equals(SDL_Tray other) => m_handle == other.m_handle;
    public override bool Equals(object? obj) => obj is SDL_Tray other && Equals(other);
    public override int GetHashCode() => m_handle.GetHashCode();
    public static bool operator ==(SDL_Tray a, SDL_Tray b) => a.Equals(b);
    public static bool operator !=(SDL_Tray a, SDL_Tray b) => !a.Equals(b);
}
/*
 * An opaque handle representing a menu/submenu on a system tray object.
 *
 * \since This struct is available since SDL 3.2.0.
 */
/* An opaque SDL handle. A pointer in C, so a one field readonly struct here: the
   same thing to the ABI, and ordinary safe code to hold.

   CS0649 is off over the field because nothing in C# ever assigns it: the value
   comes back from the library through the ABI. */
#pragma warning disable CS0649
public readonly struct SDL_TrayMenu : System.IEquatable<SDL_TrayMenu>
{
    private readonly nint m_handle;
#pragma warning restore CS0649

    public bool IsNull => m_handle == 0;

    public bool Equals(SDL_TrayMenu other) => m_handle == other.m_handle;
    public override bool Equals(object? obj) => obj is SDL_TrayMenu other && Equals(other);
    public override int GetHashCode() => m_handle.GetHashCode();
    public static bool operator ==(SDL_TrayMenu a, SDL_TrayMenu b) => a.Equals(b);
    public static bool operator !=(SDL_TrayMenu a, SDL_TrayMenu b) => !a.Equals(b);
}
/*
 * An opaque handle representing an entry on a system tray object.
 *
 * \since This struct is available since SDL 3.2.0.
 */
/* An opaque SDL handle. A pointer in C, so a one field readonly struct here: the
   same thing to the ABI, and ordinary safe code to hold.

   CS0649 is off over the field because nothing in C# ever assigns it: the value
   comes back from the library through the ABI. */
#pragma warning disable CS0649
public readonly struct SDL_TrayEntry : System.IEquatable<SDL_TrayEntry>
{
    private readonly nint m_handle;
#pragma warning restore CS0649

    public bool IsNull => m_handle == 0;

    public bool Equals(SDL_TrayEntry other) => m_handle == other.m_handle;
    public override bool Equals(object? obj) => obj is SDL_TrayEntry other && Equals(other);
    public override int GetHashCode() => m_handle.GetHashCode();
    public static bool operator ==(SDL_TrayEntry a, SDL_TrayEntry b) => a.Equals(b);
    public static bool operator !=(SDL_TrayEntry a, SDL_TrayEntry b) => !a.Equals(b);
}

public static unsafe partial class SDL
{
    public const uint SDL_TRAYENTRY_BUTTON = 0x1;  /* 0x00000001u */

    public const uint SDL_TRAYENTRY_CHECKBOX = 0x2;  /* 0x00000002u */

    public const uint SDL_TRAYENTRY_SUBMENU = 0x4;  /* 0x00000004u */

    public const uint SDL_TRAYENTRY_DISABLED = 0x80000000;  /* 0x80000000u */

    public const uint SDL_TRAYENTRY_CHECKED = 0x40000000;  /* 0x40000000u */

    /*
     * Create an icon to be placed in the operating system's tray, or equivalent.
     *
     * Many platforms advise not using a system tray unless persistence is a
     * necessary feature. Avoid needlessly creating a tray icon, as the user may
     * feel like it clutters their interface.
     *
     * Using tray icons require the video subsystem.
     *
     * \param icon a surface to be used as icon. May be NULL.
     * \param tooltip a tooltip to be displayed when the mouse hovers the icon in
     *                UTF-8 encoding. Not supported on all platforms. May be NULL.
     * \returns The newly created system tray icon.
     *
     * \threadsafety This function should only be called on the main thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_CreateTrayMenu
     * \sa SDL_GetTrayMenu
     * \sa SDL_DestroyTray
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_Tray SDL_CreateTray(SDL_Surface* icon, byte* tooltip);

    /*
     * Updates the system tray icon's icon.
     *
     * \param tray the tray icon to be updated.
     * \param icon the new icon. May be NULL.
     *
     * \threadsafety This function should be called on the thread that created the
     *               tray.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_CreateTray
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_SetTrayIcon(SDL_Tray tray, SDL_Surface* icon);

    /*
     * Updates the system tray icon's tooltip.
     *
     * \param tray the tray icon to be updated.
     * \param tooltip the new tooltip in UTF-8 encoding. May be NULL.
     *
     * \threadsafety This function should be called on the thread that created the
     *               tray.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_CreateTray
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_SetTrayTooltip(SDL_Tray tray, byte* tooltip);

    /*
     * Create a menu for a system tray.
     *
     * This should be called at most once per tray icon.
     *
     * This function does the same thing as SDL_CreateTraySubmenu(), except that
     * it takes a SDL_Tray instead of a SDL_TrayEntry.
     *
     * A menu does not need to be destroyed; it will be destroyed with the tray.
     *
     * \param tray the tray to bind the menu to.
     * \returns the newly created menu.
     *
     * \threadsafety This function should be called on the thread that created the
     *               tray.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_CreateTray
     * \sa SDL_GetTrayMenu
     * \sa SDL_GetTrayMenuParentTray
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_TrayMenu SDL_CreateTrayMenu(SDL_Tray tray);

    /*
     * Create a submenu for a system tray entry.
     *
     * This should be called at most once per tray entry.
     *
     * This function does the same thing as SDL_CreateTrayMenu, except that it
     * takes a SDL_TrayEntry instead of a SDL_Tray.
     *
     * A menu does not need to be destroyed; it will be destroyed with the tray.
     *
     * \param entry the tray entry to bind the menu to.
     * \returns the newly created menu.
     *
     * \threadsafety This function should be called on the thread that created the
     *               tray.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_InsertTrayEntryAt
     * \sa SDL_GetTraySubmenu
     * \sa SDL_GetTrayMenuParentEntry
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_TrayMenu SDL_CreateTraySubmenu(SDL_TrayEntry entry);

    /*
     * Gets a previously created tray menu.
     *
     * You should have called SDL_CreateTrayMenu() on the tray object. This
     * function allows you to fetch it again later.
     *
     * This function does the same thing as SDL_GetTraySubmenu(), except that it
     * takes a SDL_Tray instead of a SDL_TrayEntry.
     *
     * A menu does not need to be destroyed; it will be destroyed with the tray.
     *
     * \param tray the tray entry to bind the menu to.
     * \returns the newly created menu.
     *
     * \threadsafety This function should be called on the thread that created the
     *               tray.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_CreateTray
     * \sa SDL_CreateTrayMenu
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_TrayMenu SDL_GetTrayMenu(SDL_Tray tray);

    /*
     * Gets a previously created tray entry submenu.
     *
     * You should have called SDL_CreateTraySubmenu() on the entry object. This
     * function allows you to fetch it again later.
     *
     * This function does the same thing as SDL_GetTrayMenu(), except that it
     * takes a SDL_TrayEntry instead of a SDL_Tray.
     *
     * A menu does not need to be destroyed; it will be destroyed with the tray.
     *
     * \param entry the tray entry to bind the menu to.
     * \returns the newly created menu.
     *
     * \threadsafety This function should be called on the thread that created the
     *               tray.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_InsertTrayEntryAt
     * \sa SDL_CreateTraySubmenu
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_TrayMenu SDL_GetTraySubmenu(SDL_TrayEntry entry);

    /*
     * Returns a list of entries in the menu, in order.
     *
     * \param menu The menu to get entries from.
     * \param count An optional pointer to obtain the number of entries in the
     *              menu.
     * \returns a NULL-terminated list of entries within the given menu. The
     *          pointer becomes invalid when any function that inserts or deletes
     *          entries in the menu is called.
     *
     * \threadsafety This function should be called on the thread that created the
     *               tray.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_RemoveTrayEntry
     * \sa SDL_InsertTrayEntryAt
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_TrayEntry* SDL_GetTrayEntries(SDL_TrayMenu menu, int* count);

    /*
     * Removes a tray entry.
     *
     * \param entry The entry to be deleted.
     *
     * \threadsafety This function should be called on the thread that created the
     *               tray.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetTrayEntries
     * \sa SDL_InsertTrayEntryAt
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_RemoveTrayEntry(SDL_TrayEntry entry);

    /*
     * Insert a tray entry at a given position.
     *
     * If label is NULL, the entry will be a separator. Many functions won't work
     * for an entry that is a separator.
     *
     * An entry does not need to be destroyed; it will be destroyed with the tray.
     *
     * \param menu the menu to append the entry to.
     * \param pos the desired position for the new entry. Entries at or following
     *            this place will be moved. If pos is -1, the entry is appended.
     * \param label the text to be displayed on the entry, in UTF-8 encoding, or
     *              NULL for a separator.
     * \param flags a combination of flags, some of which are mandatory.
     * \returns the newly created entry, or NULL if pos is out of bounds.
     *
     * \threadsafety This function should be called on the thread that created the
     *               tray.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_TrayEntryFlags
     * \sa SDL_GetTrayEntries
     * \sa SDL_RemoveTrayEntry
     * \sa SDL_GetTrayEntryParent
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_TrayEntry SDL_InsertTrayEntryAt(SDL_TrayMenu menu, int pos, byte* label, SDL_TrayEntryFlags flags);

    /*
     * Sets the label of an entry.
     *
     * An entry cannot change between a separator and an ordinary entry; that is,
     * it is not possible to set a non-NULL label on an entry that has a NULL
     * label (separators), or to set a NULL label to an entry that has a non-NULL
     * label. The function will silently fail if that happens.
     *
     * \param entry the entry to be updated.
     * \param label the new label for the entry in UTF-8 encoding.
     *
     * \threadsafety This function should be called on the thread that created the
     *               tray.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetTrayEntries
     * \sa SDL_InsertTrayEntryAt
     * \sa SDL_GetTrayEntryLabel
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_SetTrayEntryLabel(SDL_TrayEntry entry, byte* label);

    /*
     * Gets the label of an entry.
     *
     * If the returned value is NULL, the entry is a separator.
     *
     * \param entry the entry to be read.
     * \returns the label of the entry in UTF-8 encoding.
     *
     * \threadsafety This function should be called on the thread that created the
     *               tray.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetTrayEntries
     * \sa SDL_InsertTrayEntryAt
     * \sa SDL_SetTrayEntryLabel
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial byte* SDL_GetTrayEntryLabel(SDL_TrayEntry entry);

    /*
     * Sets whether or not an entry is checked.
     *
     * The entry must have been created with the SDL_TRAYENTRY_CHECKBOX flag.
     *
     * \param entry the entry to be updated.
     * \param checked true if the entry should be checked; false otherwise.
     *
     * \threadsafety This function should be called on the thread that created the
     *               tray.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetTrayEntries
     * \sa SDL_InsertTrayEntryAt
     * \sa SDL_GetTrayEntryChecked
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_SetTrayEntryChecked(SDL_TrayEntry entry, [MarshalAs(UnmanagedType.U1)] bool @checked);

    /*
     * Gets whether or not an entry is checked.
     *
     * The entry must have been created with the SDL_TRAYENTRY_CHECKBOX flag.
     *
     * \param entry the entry to be read.
     * \returns true if the entry is checked; false otherwise.
     *
     * \threadsafety This function should be called on the thread that created the
     *               tray.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetTrayEntries
     * \sa SDL_InsertTrayEntryAt
     * \sa SDL_SetTrayEntryChecked
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_GetTrayEntryChecked(SDL_TrayEntry entry);

    /*
     * Sets whether or not an entry is enabled.
     *
     * \param entry the entry to be updated.
     * \param enabled true if the entry should be enabled; false otherwise.
     *
     * \threadsafety This function should be called on the thread that created the
     *               tray.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetTrayEntries
     * \sa SDL_InsertTrayEntryAt
     * \sa SDL_GetTrayEntryEnabled
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_SetTrayEntryEnabled(SDL_TrayEntry entry, [MarshalAs(UnmanagedType.U1)] bool enabled);

    /*
     * Gets whether or not an entry is enabled.
     *
     * \param entry the entry to be read.
     * \returns true if the entry is enabled; false otherwise.
     *
     * \threadsafety This function should be called on the thread that created the
     *               tray.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetTrayEntries
     * \sa SDL_InsertTrayEntryAt
     * \sa SDL_SetTrayEntryEnabled
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_GetTrayEntryEnabled(SDL_TrayEntry entry);

    /*
     * Sets a callback to be invoked when the entry is selected.
     *
     * \param entry the entry to be updated.
     * \param callback a callback to be invoked when the entry is selected.
     * \param userdata an optional pointer to pass extra data to the callback when
     *                 it will be invoked.
     *
     * \threadsafety This function should be called on the thread that created the
     *               tray.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetTrayEntries
     * \sa SDL_InsertTrayEntryAt
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_SetTrayEntryCallback(SDL_TrayEntry entry, delegate* unmanaged[Cdecl]<void*, SDL_TrayEntry, void> callback, void* userdata);

    /*
     * Simulate a click on a tray entry.
     *
     * \param entry The entry to activate.
     *
     * \threadsafety This function should be called on the thread that created the
     *               tray.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_ClickTrayEntry(SDL_TrayEntry entry);

    /*
     * Destroys a tray object.
     *
     * This also destroys all associated menus and entries.
     *
     * \param tray the tray icon to be destroyed.
     *
     * \threadsafety This function should be called on the thread that created the
     *               tray.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_CreateTray
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_DestroyTray(SDL_Tray tray);

    /*
     * Gets the menu containing a certain tray entry.
     *
     * \param entry the entry for which to get the parent menu.
     * \returns the parent menu.
     *
     * \threadsafety This function should be called on the thread that created the
     *               tray.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_InsertTrayEntryAt
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_TrayMenu SDL_GetTrayEntryParent(SDL_TrayEntry entry);

    /*
     * Gets the entry for which the menu is a submenu, if the current menu is a
     * submenu.
     *
     * Either this function or SDL_GetTrayMenuParentTray() will return non-NULL
     * for any given menu.
     *
     * \param menu the menu for which to get the parent entry.
     * \returns the parent entry, or NULL if this menu is not a submenu.
     *
     * \threadsafety This function should be called on the thread that created the
     *               tray.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_CreateTraySubmenu
     * \sa SDL_GetTrayMenuParentTray
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_TrayEntry SDL_GetTrayMenuParentEntry(SDL_TrayMenu menu);

    /*
     * Gets the tray for which this menu is the first-level menu, if the current
     * menu isn't a submenu.
     *
     * Either this function or SDL_GetTrayMenuParentEntry() will return non-NULL
     * for any given menu.
     *
     * \param menu the menu for which to get the parent enttrayry.
     * \returns the parent tray, or NULL if this menu is a submenu.
     *
     * \threadsafety This function should be called on the thread that created the
     *               tray.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_CreateTrayMenu
     * \sa SDL_GetTrayMenuParentEntry
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_Tray SDL_GetTrayMenuParentTray(SDL_TrayMenu menu);

    /*
     * Update the trays.
     *
     * This is called automatically by the event loop and is only needed if you're
     * using trays but aren't handling SDL events.
     *
     * \threadsafety This function should only be called on the main thread.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_UpdateTrays();
}
