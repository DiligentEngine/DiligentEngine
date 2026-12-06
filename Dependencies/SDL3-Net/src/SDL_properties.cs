// Generated from SDL3's SDL_properties.h by generate.py. Do not edit: edit the generator.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace SDL3;

/*
 * SDL property type
 *
 * \since This enum is available since SDL 3.2.0.
 */
public enum SDL_PropertyType
{
    SDL_PROPERTY_TYPE_INVALID = 0,
    SDL_PROPERTY_TYPE_POINTER = 1,
    SDL_PROPERTY_TYPE_STRING = 2,
    SDL_PROPERTY_TYPE_NUMBER = 3,
    SDL_PROPERTY_TYPE_FLOAT = 4,
    SDL_PROPERTY_TYPE_BOOLEAN = 5,
}

public static unsafe partial class SDL
{
    public const string SDL_PROP_NAME_STRING = "SDL.name";

    /*
     * Get the global SDL properties.
     *
     * \returns a valid property ID on success or 0 on failure; call
     *          SDL_GetError() for more information.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_PropertiesID SDL_GetGlobalProperties();

    /*
     * Create a group of properties.
     *
     * All properties are automatically destroyed when SDL_Quit() is called.
     *
     * \returns an ID for a new group of properties, or 0 on failure; call
     *          SDL_GetError() for more information.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_DestroyProperties
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_PropertiesID SDL_CreateProperties();

    /*
     * Copy a group of properties.
     *
     * Copy all the properties from one group of properties to another, with the
     * exception of properties requiring cleanup (set using
     * SDL_SetPointerPropertyWithCleanup()), which will not be copied. Any
     * property that already exists on `dst` will be overwritten.
     *
     * \param src the properties to copy.
     * \param dst the destination properties.
     * \returns true on success or false on failure; call SDL_GetError() for more
     *          information.
     *
     * \threadsafety It is safe to call this function from any thread. This
     *               function acquires simultaneous mutex locks on both the source
     *               and destination property sets.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_CopyProperties(SDL_PropertiesID src, SDL_PropertiesID dst);

    /*
     * Lock a group of properties.
     *
     * Obtain a multi-threaded lock for these properties. Other threads will wait
     * while trying to lock these properties until they are unlocked. Properties
     * must be unlocked before they are destroyed.
     *
     * The lock is automatically taken when setting individual properties, this
     * function is only needed when you want to set several properties atomically
     * or want to guarantee that properties being queried aren't freed in another
     * thread.
     *
     * \param props the properties to lock.
     * \returns true on success or false on failure; call SDL_GetError() for more
     *          information.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_UnlockProperties
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_LockProperties(SDL_PropertiesID props);

    /*
     * Unlock a group of properties.
     *
     * \param props the properties to unlock.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_LockProperties
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_UnlockProperties(SDL_PropertiesID props);

    /*
     * Set a pointer property in a group of properties with a cleanup function
     * that is called when the property is deleted.
     *
     * The cleanup function is also called if setting the property fails for any
     * reason.
     *
     * For simply setting basic data types, like numbers, bools, or strings, use
     * SDL_SetNumberProperty, SDL_SetBooleanProperty, or SDL_SetStringProperty
     * instead, as those functions will handle cleanup on your behalf. This
     * function is only for more complex, custom data.
     *
     * \param props the properties to modify.
     * \param name the name of the property to modify.
     * \param value the new value of the property, or NULL to delete the property.
     * \param cleanup the function to call when this property is deleted, or NULL
     *                if no cleanup is necessary.
     * \param userdata a pointer that is passed to the cleanup function.
     * \returns true on success or false on failure; call SDL_GetError() for more
     *          information.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetPointerProperty
     * \sa SDL_SetPointerProperty
     * \sa SDL_CleanupPropertyCallback
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_SetPointerPropertyWithCleanup(SDL_PropertiesID props, byte* name, void* value, delegate* unmanaged[Cdecl]<void*, void*, void> cleanup, void* userdata);

    /*
     * Set a pointer property in a group of properties.
     *
     * \param props the properties to modify.
     * \param name the name of the property to modify.
     * \param value the new value of the property, or NULL to delete the property.
     * \returns true on success or false on failure; call SDL_GetError() for more
     *          information.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetPointerProperty
     * \sa SDL_HasProperty
     * \sa SDL_SetBooleanProperty
     * \sa SDL_SetFloatProperty
     * \sa SDL_SetNumberProperty
     * \sa SDL_SetPointerPropertyWithCleanup
     * \sa SDL_SetStringProperty
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_SetPointerProperty(SDL_PropertiesID props, byte* name, void* value);

    /*
     * Set a string property in a group of properties.
     *
     * This function makes a copy of the string; the caller does not have to
     * preserve the data after this call completes.
     *
     * \param props the properties to modify.
     * \param name the name of the property to modify.
     * \param value the new value of the property, or NULL to delete the property.
     * \returns true on success or false on failure; call SDL_GetError() for more
     *          information.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetStringProperty
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_SetStringProperty(SDL_PropertiesID props, byte* name, byte* value);

    /*
     * Set an integer property in a group of properties.
     *
     * \param props the properties to modify.
     * \param name the name of the property to modify.
     * \param value the new value of the property.
     * \returns true on success or false on failure; call SDL_GetError() for more
     *          information.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetNumberProperty
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_SetNumberProperty(SDL_PropertiesID props, byte* name, long value);

    /*
     * Set a floating point property in a group of properties.
     *
     * \param props the properties to modify.
     * \param name the name of the property to modify.
     * \param value the new value of the property.
     * \returns true on success or false on failure; call SDL_GetError() for more
     *          information.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetFloatProperty
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_SetFloatProperty(SDL_PropertiesID props, byte* name, float value);

    /*
     * Set a boolean property in a group of properties.
     *
     * \param props the properties to modify.
     * \param name the name of the property to modify.
     * \param value the new value of the property.
     * \returns true on success or false on failure; call SDL_GetError() for more
     *          information.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetBooleanProperty
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_SetBooleanProperty(SDL_PropertiesID props, byte* name, [MarshalAs(UnmanagedType.U1)] bool value);

    /*
     * Return whether a property exists in a group of properties.
     *
     * \param props the properties to query.
     * \param name the name of the property to query.
     * \returns true if the property exists, or false if it doesn't.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetPropertyType
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_HasProperty(SDL_PropertiesID props, byte* name);

    /*
     * Get the type of a property in a group of properties.
     *
     * \param props the properties to query.
     * \param name the name of the property to query.
     * \returns the type of the property, or SDL_PROPERTY_TYPE_INVALID if it is
     *          not set.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_HasProperty
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_PropertyType SDL_GetPropertyType(SDL_PropertiesID props, byte* name);

    /*
     * Get a pointer property from a group of properties.
     *
     * By convention, the names of properties that SDL exposes on objects will
     * start with "SDL.", and properties that SDL uses internally will start with
     * "SDL.internal.". These should be considered read-only and should not be
     * modified by applications.
     *
     * \param props the properties to query.
     * \param name the name of the property to query.
     * \param default_value the default value of the property.
     * \returns the value of the property, or `default_value` if it is not set or
     *          not a pointer property.
     *
     * \threadsafety It is safe to call this function from any thread, although
     *               the data returned is not protected and could potentially be
     *               freed if you call SDL_SetPointerProperty() or
     *               SDL_ClearProperty() on these properties from another thread.
     *               If you need to avoid this, use SDL_LockProperties() and
     *               SDL_UnlockProperties().
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetBooleanProperty
     * \sa SDL_GetFloatProperty
     * \sa SDL_GetNumberProperty
     * \sa SDL_GetPropertyType
     * \sa SDL_GetStringProperty
     * \sa SDL_HasProperty
     * \sa SDL_SetPointerProperty
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void* SDL_GetPointerProperty(SDL_PropertiesID props, byte* name, void* default_value);

    /*
     * Get a string property from a group of properties.
     *
     * \param props the properties to query.
     * \param name the name of the property to query.
     * \param default_value the default value of the property.
     * \returns the value of the property, or `default_value` if it is not set or
     *          not a string property.
     *
     * \threadsafety It is safe to call this function from any thread, although
     *               the data returned is not protected and could potentially be
     *               freed if you call SDL_SetStringProperty() or
     *               SDL_ClearProperty() on these properties from another thread.
     *               If you need to avoid this, use SDL_LockProperties() and
     *               SDL_UnlockProperties().
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetPropertyType
     * \sa SDL_HasProperty
     * \sa SDL_SetStringProperty
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial byte* SDL_GetStringProperty(SDL_PropertiesID props, byte* name, byte* default_value);

    /*
     * Get a number property from a group of properties.
     *
     * You can use SDL_GetPropertyType() to query whether the property exists and
     * is a number property.
     *
     * \param props the properties to query.
     * \param name the name of the property to query.
     * \param default_value the default value of the property.
     * \returns the value of the property, or `default_value` if it is not set or
     *          not a number property.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetPropertyType
     * \sa SDL_HasProperty
     * \sa SDL_SetNumberProperty
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial long SDL_GetNumberProperty(SDL_PropertiesID props, byte* name, long default_value);

    /*
     * Get a floating point property from a group of properties.
     *
     * You can use SDL_GetPropertyType() to query whether the property exists and
     * is a floating point property.
     *
     * \param props the properties to query.
     * \param name the name of the property to query.
     * \param default_value the default value of the property.
     * \returns the value of the property, or `default_value` if it is not set or
     *          not a float property.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetPropertyType
     * \sa SDL_HasProperty
     * \sa SDL_SetFloatProperty
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial float SDL_GetFloatProperty(SDL_PropertiesID props, byte* name, float default_value);

    /*
     * Get a boolean property from a group of properties.
     *
     * You can use SDL_GetPropertyType() to query whether the property exists and
     * is a boolean property.
     *
     * \param props the properties to query.
     * \param name the name of the property to query.
     * \param default_value the default value of the property.
     * \returns the value of the property, or `default_value` if it is not set or
     *          not a boolean property.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetPropertyType
     * \sa SDL_HasProperty
     * \sa SDL_SetBooleanProperty
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_GetBooleanProperty(SDL_PropertiesID props, byte* name, [MarshalAs(UnmanagedType.U1)] bool default_value);

    /*
     * Clear a property from a group of properties.
     *
     * \param props the properties to modify.
     * \param name the name of the property to clear.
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
    public static partial bool SDL_ClearProperty(SDL_PropertiesID props, byte* name);

    /*
     * Enumerate the properties contained in a group of properties.
     *
     * The callback function is called for each property in the group of
     * properties. The properties are locked during enumeration.
     *
     * \param props the properties to query.
     * \param callback the function to call for each property.
     * \param userdata a pointer that is passed to `callback`.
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
    public static partial bool SDL_EnumerateProperties(SDL_PropertiesID props, delegate* unmanaged[Cdecl]<void*, SDL_PropertiesID, byte*, void> callback, void* userdata);

    /*
     * Destroy a group of properties.
     *
     * All properties are deleted and their cleanup functions will be called, if
     * any.
     *
     * \param props the properties to destroy.
     *
     * \threadsafety This function should not be called while these properties are
     *               locked or other threads might be setting or getting values
     *               from these properties.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_CreateProperties
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_DestroyProperties(SDL_PropertiesID props);
}
