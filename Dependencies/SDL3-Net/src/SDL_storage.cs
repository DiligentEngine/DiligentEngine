// Generated from SDL3's SDL_storage.h by generate.py. Do not edit: edit the generator.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace SDL3;

/*
 * An abstract interface for filesystem access.
 *
 * This is an opaque datatype. One can create this object using standard SDL
 * functions like SDL_OpenTitleStorage or SDL_OpenUserStorage, etc, or create
 * an object with a custom implementation using SDL_OpenStorage.
 *
 * \since This struct is available since SDL 3.2.0.
 */
/* An opaque SDL handle. A pointer in C, so a one field readonly struct here: the
   same thing to the ABI, and ordinary safe code to hold.

   CS0649 is off over the field because nothing in C# ever assigns it: the value
   comes back from the library through the ABI. */
#pragma warning disable CS0649
public readonly struct SDL_Storage : System.IEquatable<SDL_Storage>
{
    private readonly nint m_handle;
#pragma warning restore CS0649

    public bool IsNull => m_handle == 0;

    public bool Equals(SDL_Storage other) => m_handle == other.m_handle;
    public override bool Equals(object? obj) => obj is SDL_Storage other && Equals(other);
    public override int GetHashCode() => m_handle.GetHashCode();
    public static bool operator ==(SDL_Storage a, SDL_Storage b) => a.Equals(b);
    public static bool operator !=(SDL_Storage a, SDL_Storage b) => !a.Equals(b);
}
/*
 * Function interface for SDL_Storage.
 *
 * Apps that want to supply a custom implementation of SDL_Storage will fill
 * in all the functions in this struct, and then pass it to SDL_OpenStorage to
 * create a custom SDL_Storage object.
 *
 * It is not usually necessary to do this; SDL provides standard
 * implementations for many things you might expect to do with an SDL_Storage.
 *
 * This structure should be initialized using SDL_INIT_INTERFACE()
 *
 * \since This struct is available since SDL 3.2.0.
 *
 * \sa SDL_INIT_INTERFACE
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_StorageInterface
{
    public uint version;
    public delegate* unmanaged[Cdecl]<void*, byte> close;
    public delegate* unmanaged[Cdecl]<void*, byte> ready;
    public delegate* unmanaged[Cdecl]<void*, byte*, delegate* unmanaged[Cdecl]<void*, byte*, byte*, SDL_EnumerationResult>, void*, byte> enumerate;
    public delegate* unmanaged[Cdecl]<void*, byte*, SDL_PathInfo*, byte> info;
    public delegate* unmanaged[Cdecl]<void*, byte*, void*, ulong, byte> read_file;
    public delegate* unmanaged[Cdecl]<void*, byte*, void*, ulong, byte> write_file;
    public delegate* unmanaged[Cdecl]<void*, byte*, byte> mkdir;
    public delegate* unmanaged[Cdecl]<void*, byte*, byte> remove;
    public delegate* unmanaged[Cdecl]<void*, byte*, byte*, byte> rename;
    public delegate* unmanaged[Cdecl]<void*, byte*, byte*, byte> copy;
    public delegate* unmanaged[Cdecl]<void*, ulong> space_remaining;
}

public static unsafe partial class SDL
{
    /*
     * Opens up a read-only container for the application's filesystem.
     *
     * By default, SDL_OpenTitleStorage uses the generic storage implementation.
     * When the path override is not provided, the generic implementation will use
     * the output of SDL_GetBasePath as the base path.
     *
     * \param override a path to override the backend's default title root.
     * \param props a property list that may contain backend-specific information.
     * \returns a title storage container on success or NULL on failure; call
     *          SDL_GetError() for more information.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_CloseStorage
     * \sa SDL_GetStorageFileSize
     * \sa SDL_OpenUserStorage
     * \sa SDL_ReadStorageFile
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_Storage SDL_OpenTitleStorage(byte* @override, SDL_PropertiesID props);

    /*
     * Opens up a container for a user's unique read/write filesystem.
     *
     * While title storage can generally be kept open throughout runtime, user
     * storage should only be opened when the client is ready to read/write files.
     * This allows the backend to properly batch file operations and flush them
     * when the container has been closed; ensuring safe and optimal save I/O.
     *
     * \param org the name of your organization.
     * \param app the name of your application.
     * \param props a property list that may contain backend-specific information.
     * \returns a user storage container on success or NULL on failure; call
     *          SDL_GetError() for more information.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_CloseStorage
     * \sa SDL_GetStorageFileSize
     * \sa SDL_GetStorageSpaceRemaining
     * \sa SDL_OpenTitleStorage
     * \sa SDL_ReadStorageFile
     * \sa SDL_StorageReady
     * \sa SDL_WriteStorageFile
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_Storage SDL_OpenUserStorage(byte* org, byte* app, SDL_PropertiesID props);

    /*
     * Opens up a container for local filesystem storage.
     *
     * This is provided for development and tools. Portable applications should
     * use SDL_OpenTitleStorage() for access to game data and
     * SDL_OpenUserStorage() for access to user data.
     *
     * \param path the base path prepended to all storage paths, or NULL for no
     *             base path.
     * \returns a filesystem storage container on success or NULL on failure; call
     *          SDL_GetError() for more information.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_CloseStorage
     * \sa SDL_GetStorageFileSize
     * \sa SDL_GetStorageSpaceRemaining
     * \sa SDL_OpenTitleStorage
     * \sa SDL_OpenUserStorage
     * \sa SDL_ReadStorageFile
     * \sa SDL_WriteStorageFile
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_Storage SDL_OpenFileStorage(byte* path);

    /*
     * Opens up a container using a client-provided storage interface.
     *
     * Applications do not need to use this function unless they are providing
     * their own SDL_Storage implementation. If you just need an SDL_Storage, you
     * should use the built-in implementations in SDL, like SDL_OpenTitleStorage()
     * or SDL_OpenUserStorage().
     *
     * This function makes a copy of `iface` and the caller does not need to keep
     * it around after this call.
     *
     * \param iface the interface that implements this storage, initialized using
     *              SDL_INIT_INTERFACE().
     * \param userdata the pointer that will be passed to the interface functions.
     * \returns a storage container on success or NULL on failure; call
     *          SDL_GetError() for more information.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_CloseStorage
     * \sa SDL_GetStorageFileSize
     * \sa SDL_GetStorageSpaceRemaining
     * \sa SDL_INIT_INTERFACE
     * \sa SDL_ReadStorageFile
     * \sa SDL_StorageReady
     * \sa SDL_WriteStorageFile
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_Storage SDL_OpenStorage(SDL_StorageInterface* iface, void* userdata);

    /*
     * Closes and frees a storage container.
     *
     * \param storage a storage container to close.
     * \returns true if the container was freed with no errors, false otherwise;
     *          call SDL_GetError() for more information. Even if the function
     *          returns an error, the container data will be freed; the error is
     *          only for informational purposes.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_OpenFileStorage
     * \sa SDL_OpenStorage
     * \sa SDL_OpenTitleStorage
     * \sa SDL_OpenUserStorage
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_CloseStorage(SDL_Storage storage);

    /*
     * Checks if the storage container is ready to use.
     *
     * This function should be called in regular intervals until it returns true -
     * however, it is not recommended to spinwait on this call, as the backend may
     * depend on a synchronous message loop. You might instead poll this in your
     * game's main loop while processing events and drawing a loading screen.
     *
     * \param storage a storage container to query.
     * \returns true if the container is ready, false otherwise.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_StorageReady(SDL_Storage storage);

    /*
     * Query the size of a file within a storage container.
     *
     * \param storage a storage container to query.
     * \param path the relative path of the file to query.
     * \param length a pointer to be filled with the file's length.
     * \returns true if the file could be queried or false on failure; call
     *          SDL_GetError() for more information.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_ReadStorageFile
     * \sa SDL_StorageReady
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_GetStorageFileSize(SDL_Storage storage, byte* path, ulong* length);

    /*
     * Synchronously read a file from a storage container into a client-provided
     * buffer.
     *
     * The value of `length` must match the length of the file exactly; call
     * SDL_GetStorageFileSize() to get this value. This behavior may be relaxed in
     * a future release.
     *
     * \param storage a storage container to read from.
     * \param path the relative path of the file to read.
     * \param destination a client-provided buffer to read the file into.
     * \param length the length of the destination buffer.
     * \returns true if the file was read or false on failure; call SDL_GetError()
     *          for more information.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetStorageFileSize
     * \sa SDL_StorageReady
     * \sa SDL_WriteStorageFile
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_ReadStorageFile(SDL_Storage storage, byte* path, void* destination, ulong length);

    /*
     * Synchronously write a file from client memory into a storage container.
     *
     * \param storage a storage container to write to.
     * \param path the relative path of the file to write.
     * \param source a client-provided buffer to write from.
     * \param length the length of the source buffer.
     * \returns true if the file was written or false on failure; call
     *          SDL_GetError() for more information.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetStorageSpaceRemaining
     * \sa SDL_ReadStorageFile
     * \sa SDL_StorageReady
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_WriteStorageFile(SDL_Storage storage, byte* path, void* source, ulong length);

    /*
     * Create a directory in a writable storage container.
     *
     * \param storage a storage container.
     * \param path the path of the directory to create.
     * \returns true on success or false on failure; call SDL_GetError() for more
     *          information.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_StorageReady
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_CreateStorageDirectory(SDL_Storage storage, byte* path);

    /*
     * Enumerate a directory in a storage container through a callback function.
     *
     * This function provides every directory entry through an app-provided
     * callback, called once for each directory entry, until all results have been
     * provided or the callback returns either SDL_ENUM_SUCCESS or
     * SDL_ENUM_FAILURE.
     *
     * This will return false if there was a system problem in general, or if a
     * callback returns SDL_ENUM_FAILURE. A successful return means a callback
     * returned SDL_ENUM_SUCCESS to halt enumeration, or all directory entries
     * were enumerated.
     *
     * If `path` is NULL, this is treated as a request to enumerate the root of
     * the storage container's tree. An empty string also works for this.
     *
     * \param storage a storage container.
     * \param path the path of the directory to enumerate, or NULL for the root.
     * \param callback a function that is called for each entry in the directory.
     * \param userdata a pointer that is passed to `callback`.
     * \returns true on success or false on failure; call SDL_GetError() for more
     *          information.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_StorageReady
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_EnumerateStorageDirectory(SDL_Storage storage, byte* path, delegate* unmanaged[Cdecl]<void*, byte*, byte*, SDL_EnumerationResult> callback, void* userdata);

    /*
     * Remove a file or an empty directory in a writable storage container.
     *
     * \param storage a storage container.
     * \param path the path of the directory to enumerate.
     * \returns true on success or false on failure; call SDL_GetError() for more
     *          information.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_StorageReady
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_RemoveStoragePath(SDL_Storage storage, byte* path);

    /*
     * Rename a file or directory in a writable storage container.
     *
     * \param storage a storage container.
     * \param oldpath the old path.
     * \param newpath the new path.
     * \returns true on success or false on failure; call SDL_GetError() for more
     *          information.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_StorageReady
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_RenameStoragePath(SDL_Storage storage, byte* oldpath, byte* newpath);

    /*
     * Copy a file in a writable storage container.
     *
     * \param storage a storage container.
     * \param oldpath the old path.
     * \param newpath the new path.
     * \returns true on success or false on failure; call SDL_GetError() for more
     *          information.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_StorageReady
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_CopyStorageFile(SDL_Storage storage, byte* oldpath, byte* newpath);

    /*
     * Get information about a filesystem path in a storage container.
     *
     * \param storage a storage container.
     * \param path the path to query.
     * \param info a pointer filled in with information about the path, or NULL to
     *             check for the existence of a file.
     * \returns true on success or false if the file doesn't exist, or another
     *          failure; call SDL_GetError() for more information.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_StorageReady
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_GetStoragePathInfo(SDL_Storage storage, byte* path, SDL_PathInfo* info);

    /*
     * Queries the remaining space in a storage container.
     *
     * \param storage a storage container to query.
     * \returns the amount of remaining space, in bytes.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_StorageReady
     * \sa SDL_WriteStorageFile
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial ulong SDL_GetStorageSpaceRemaining(SDL_Storage storage);

    /*
     * Enumerate a directory tree, filtered by pattern, and return a list.
     *
     * Files are filtered out if they don't match the string in `pattern`, which
     * may contain wildcard characters `*` (match everything) and `?` (match one
     * character). If pattern is NULL, no filtering is done and all results are
     * returned. Subdirectories are permitted, and are specified with a path
     * separator of '/'. Wildcard characters `*` and `?` never match a path
     * separator.
     *
     * `flags` may be set to SDL_GLOB_CASEINSENSITIVE to make the pattern matching
     * case-insensitive.
     *
     * The returned array is always NULL-terminated, for your iterating
     * convenience, but if `count` is non-NULL, on return it will contain the
     * number of items in the array, not counting the NULL terminator.
     *
     * If `path` is NULL, this is treated as a request to enumerate the root of
     * the storage container's tree. An empty string also works for this.
     *
     * \param storage a storage container.
     * \param path the path of the directory to enumerate, or NULL for the root.
     * \param pattern the pattern that files in the directory must match. Can be
     *                NULL.
     * \param flags `SDL_GLOB_*` bitflags that affect this search.
     * \param count on return, will be set to the number of items in the returned
     *              array. Can be NULL.
     * \returns an array of strings on success or NULL on failure; call
     *          SDL_GetError() for more information. The caller should pass the
     *          returned pointer to SDL_free when done with it. This is a single
     *          allocation that should be freed with SDL_free() when it is no
     *          longer needed.
     *
     * \threadsafety It is safe to call this function from any thread, assuming
     *               the `storage` object is thread-safe.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial byte** SDL_GlobStorageDirectory(SDL_Storage storage, byte* path, byte* pattern, SDL_GlobFlags flags, int* count);
}
