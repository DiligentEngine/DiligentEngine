// Generated from SDL3's SDL_atomic.h by generate.py. Do not edit: edit the generator.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace SDL3;

/*
 * A type representing an atomic integer value.
 *
 * This can be used to manage a value that is synchronized across multiple
 * CPUs without a race condition; when an app sets a value with
 * SDL_SetAtomicInt all other threads, regardless of the CPU it is running on,
 * will see that value when retrieved with SDL_GetAtomicInt, regardless of CPU
 * caches, etc.
 *
 * This is also useful for atomic compare-and-swap operations: a thread can
 * change the value as long as its current value matches expectations. When
 * done in a loop, one can guarantee data consistency across threads without a
 * lock (but the usual warnings apply: if you don't know what you're doing, or
 * you don't do it carefully, you can confidently cause any number of
 * disasters with this, so in most cases, you _should_ use a mutex instead of
 * this!).
 *
 * This is a struct so people don't accidentally use numeric operations on it
 * directly. You have to use SDL atomic functions.
 *
 * \since This struct is available since SDL 3.2.0.
 *
 * \sa SDL_CompareAndSwapAtomicInt
 * \sa SDL_GetAtomicInt
 * \sa SDL_SetAtomicInt
 * \sa SDL_AddAtomicInt
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_AtomicInt
{
    public int value;
}
/*
 * A type representing an atomic unsigned 32-bit value.
 *
 * This can be used to manage a value that is synchronized across multiple
 * CPUs without a race condition; when an app sets a value with
 * SDL_SetAtomicU32 all other threads, regardless of the CPU it is running on,
 * will see that value when retrieved with SDL_GetAtomicU32, regardless of CPU
 * caches, etc.
 *
 * This is also useful for atomic compare-and-swap operations: a thread can
 * change the value as long as its current value matches expectations. When
 * done in a loop, one can guarantee data consistency across threads without a
 * lock (but the usual warnings apply: if you don't know what you're doing, or
 * you don't do it carefully, you can confidently cause any number of
 * disasters with this, so in most cases, you _should_ use a mutex instead of
 * this!).
 *
 * This is a struct so people don't accidentally use numeric operations on it
 * directly. You have to use SDL atomic functions.
 *
 * \since This struct is available since SDL 3.2.0.
 *
 * \sa SDL_CompareAndSwapAtomicU32
 * \sa SDL_GetAtomicU32
 * \sa SDL_SetAtomicU32
 */
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SDL_AtomicU32
{
    public uint value;
}

public static unsafe partial class SDL
{
    /*
     * Try to lock a spin lock by setting it to a non-zero value.
     *
     * ***Please note that spinlocks are dangerous if you don't know what you're
     * doing. Please be careful using any sort of spinlock!***
     *
     * \param lock a pointer to a lock variable.
     * \returns true if the lock succeeded, false if the lock is already held.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_LockSpinlock
     * \sa SDL_UnlockSpinlock
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_TryLockSpinlock(SDL_SpinLock* @lock);

    /*
     * Lock a spin lock by setting it to a non-zero value.
     *
     * ***Please note that spinlocks are dangerous if you don't know what you're
     * doing. Please be careful using any sort of spinlock!***
     *
     * \param lock a pointer to a lock variable.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_TryLockSpinlock
     * \sa SDL_UnlockSpinlock
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_LockSpinlock(SDL_SpinLock* @lock);

    /*
     * Unlock a spin lock by setting it to 0.
     *
     * Always returns immediately.
     *
     * ***Please note that spinlocks are dangerous if you don't know what you're
     * doing. Please be careful using any sort of spinlock!***
     *
     * \param lock a pointer to a lock variable.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_LockSpinlock
     * \sa SDL_TryLockSpinlock
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_UnlockSpinlock(SDL_SpinLock* @lock);

    /*
     * Insert a memory release barrier (function version).
     *
     * Please refer to SDL_MemoryBarrierRelease for details. This is a function
     * version, which might be useful if you need to use this functionality from a
     * scripting language, etc. Also, some of the macro versions call this
     * function behind the scenes, where more heavy lifting can happen inside of
     * SDL. Generally, though, an app written in C/C++/etc should use the macro
     * version, as it will be more efficient.
     *
     * \threadsafety Obviously this function is safe to use from any thread at any
     *               time, but if you find yourself needing this, you are probably
     *               dealing with some very sensitive code; be careful!
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_MemoryBarrierRelease
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_MemoryBarrierReleaseFunction();

    /*
     * Insert a memory acquire barrier (function version).
     *
     * Please refer to SDL_MemoryBarrierRelease for details. This is a function
     * version, which might be useful if you need to use this functionality from a
     * scripting language, etc. Also, some of the macro versions call this
     * function behind the scenes, where more heavy lifting can happen inside of
     * SDL. Generally, though, an app written in C/C++/etc should use the macro
     * version, as it will be more efficient.
     *
     * \threadsafety Obviously this function is safe to use from any thread at any
     *               time, but if you find yourself needing this, you are probably
     *               dealing with some very sensitive code; be careful!
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_MemoryBarrierAcquire
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_MemoryBarrierAcquireFunction();

    /*
     * Set an atomic variable to a new value if it is currently an old value.
     *
     * ***Note: If you don't know what this function is for, you shouldn't use
     * it!***
     *
     * \param a a pointer to an SDL_AtomicInt variable to be modified.
     * \param oldval the old value.
     * \param newval the new value.
     * \returns true if the atomic variable was set, false otherwise.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetAtomicInt
     * \sa SDL_SetAtomicInt
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_CompareAndSwapAtomicInt(SDL_AtomicInt* a, int oldval, int newval);

    /*
     * Set an atomic variable to a value.
     *
     * This function also acts as a full memory barrier.
     *
     * ***Note: If you don't know what this function is for, you shouldn't use
     * it!***
     *
     * \param a a pointer to an SDL_AtomicInt variable to be modified.
     * \param v the desired value.
     * \returns the previous value of the atomic variable.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetAtomicInt
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial int SDL_SetAtomicInt(SDL_AtomicInt* a, int v);

    /*
     * Get the value of an atomic variable.
     *
     * ***Note: If you don't know what this function is for, you shouldn't use
     * it!***
     *
     * \param a a pointer to an SDL_AtomicInt variable.
     * \returns the current value of an atomic variable.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_SetAtomicInt
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial int SDL_GetAtomicInt(SDL_AtomicInt* a);

    /*
     * Add to an atomic variable.
     *
     * This function also acts as a full memory barrier.
     *
     * ***Note: If you don't know what this function is for, you shouldn't use
     * it!***
     *
     * \param a a pointer to an SDL_AtomicInt variable to be modified.
     * \param v the desired value to add.
     * \returns the previous value of the atomic variable.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_AtomicDecRef
     * \sa SDL_AtomicIncRef
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial int SDL_AddAtomicInt(SDL_AtomicInt* a, int v);

    /*
     * Set an atomic variable to a new value if it is currently an old value.
     *
     * ***Note: If you don't know what this function is for, you shouldn't use
     * it!***
     *
     * \param a a pointer to an SDL_AtomicU32 variable to be modified.
     * \param oldval the old value.
     * \param newval the new value.
     * \returns true if the atomic variable was set, false otherwise.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetAtomicU32
     * \sa SDL_SetAtomicU32
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_CompareAndSwapAtomicU32(SDL_AtomicU32* a, uint oldval, uint newval);

    /*
     * Set an atomic variable to a value.
     *
     * This function also acts as a full memory barrier.
     *
     * ***Note: If you don't know what this function is for, you shouldn't use
     * it!***
     *
     * \param a a pointer to an SDL_AtomicU32 variable to be modified.
     * \param v the desired value.
     * \returns the previous value of the atomic variable.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetAtomicU32
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial uint SDL_SetAtomicU32(SDL_AtomicU32* a, uint v);

    /*
     * Get the value of an atomic variable.
     *
     * ***Note: If you don't know what this function is for, you shouldn't use
     * it!***
     *
     * \param a a pointer to an SDL_AtomicU32 variable.
     * \returns the current value of an atomic variable.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_SetAtomicU32
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial uint SDL_GetAtomicU32(SDL_AtomicU32* a);

    /*
     * Add to an atomic variable.
     *
     * This function also acts as a full memory barrier.
     *
     * ***Note: If you don't know what this function is for, you shouldn't use
     * it!***
     *
     * \param a a pointer to an SDL_AtomicU32 variable to be modified.
     * \param v the desired value to add or subtract.
     * \returns the previous value of the atomic variable.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.4.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial uint SDL_AddAtomicU32(SDL_AtomicU32* a, int v);

    /*
     * Set a pointer to a new value if it is currently an old value.
     *
     * ***Note: If you don't know what this function is for, you shouldn't use
     * it!***
     *
     * \param a a pointer to a pointer.
     * \param oldval the old pointer value.
     * \param newval the new pointer value.
     * \returns true if the pointer was set, false otherwise.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_CompareAndSwapAtomicInt
     * \sa SDL_GetAtomicPointer
     * \sa SDL_SetAtomicPointer
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_CompareAndSwapAtomicPointer(void** a, void* oldval, void* newval);

    /*
     * Set a pointer to a value atomically.
     *
     * ***Note: If you don't know what this function is for, you shouldn't use
     * it!***
     *
     * \param a a pointer to a pointer.
     * \param v the desired pointer value.
     * \returns the previous value of the pointer.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_CompareAndSwapAtomicPointer
     * \sa SDL_GetAtomicPointer
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void* SDL_SetAtomicPointer(void** a, void* v);

    /*
     * Get the value of a pointer atomically.
     *
     * ***Note: If you don't know what this function is for, you shouldn't use
     * it!***
     *
     * \param a a pointer to a pointer.
     * \returns the current value of a pointer.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_CompareAndSwapAtomicPointer
     * \sa SDL_SetAtomicPointer
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void* SDL_GetAtomicPointer(void** a);
}
