// Generated from SDL3's SDL_loadso.h by generate.py. Do not edit: edit the generator.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace SDL3;

/*
 * An opaque datatype that represents a loaded shared object.
 *
 * \since This datatype is available since SDL 3.2.0.
 *
 * \sa SDL_LoadObject
 * \sa SDL_LoadFunction
 * \sa SDL_UnloadObject
 */
/* An opaque SDL handle. A pointer in C, so a one field readonly struct here: the
   same thing to the ABI, and ordinary safe code to hold.

   CS0649 is off over the field because nothing in C# ever assigns it: the value
   comes back from the library through the ABI. */
#pragma warning disable CS0649
public readonly struct SDL_SharedObject : System.IEquatable<SDL_SharedObject>
{
    private readonly nint m_handle;
#pragma warning restore CS0649

    public bool IsNull => m_handle == 0;

    public bool Equals(SDL_SharedObject other) => m_handle == other.m_handle;
    public override bool Equals(object? obj) => obj is SDL_SharedObject other && Equals(other);
    public override int GetHashCode() => m_handle.GetHashCode();
    public static bool operator ==(SDL_SharedObject a, SDL_SharedObject b) => a.Equals(b);
    public static bool operator !=(SDL_SharedObject a, SDL_SharedObject b) => !a.Equals(b);
}

public static unsafe partial class SDL
{
    /*
     * Dynamically load a shared object.
     *
     * \param sofile a system-dependent name of the object file.
     * \returns an opaque pointer to the object handle or NULL on failure; call
     *          SDL_GetError() for more information.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_LoadFunction
     * \sa SDL_UnloadObject
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_SharedObject SDL_LoadObject(byte* sofile);

    /*
     * Look up the address of the named function in a shared object.
     *
     * This function pointer is no longer valid after calling SDL_UnloadObject().
     *
     * This function can only look up C function names. Other languages may have
     * name mangling and intrinsic language support that varies from compiler to
     * compiler.
     *
     * Make sure you declare your function pointers with the same calling
     * convention as the actual library function. Your code will crash
     * mysteriously if you do not do this.
     *
     * If the requested function doesn't exist, NULL is returned.
     *
     * \param handle a valid shared object handle returned by SDL_LoadObject().
     * \param name the name of the function to look up.
     * \returns a pointer to the function or NULL on failure; call SDL_GetError()
     *          for more information.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_LoadObject
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_FunctionPointer SDL_LoadFunction(SDL_SharedObject handle, byte* name);

    /*
     * Unload a shared object from memory.
     *
     * Note that any pointers from this object looked up through
     * SDL_LoadFunction() will no longer be valid.
     *
     * \param handle a valid shared object handle returned by SDL_LoadObject().
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_LoadObject
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_UnloadObject(SDL_SharedObject handle);
}
