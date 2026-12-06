// Generated from SDL3's SDL_cpuinfo.h by generate.py. Do not edit: edit the generator.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace SDL3;


public static unsafe partial class SDL
{
    public const int SDL_CACHELINE_SIZE = 128;  /* 128 */

    /*
     * Get the number of logical CPU cores available.
     *
     * \returns the total number of logical CPU cores. On CPUs that include
     *          technologies such as hyperthreading, the number of logical cores
     *          may be more than the number of physical cores.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial int SDL_GetNumLogicalCPUCores();

    /*
     * Determine the L1 cache line size of the CPU.
     *
     * This is useful for determining multi-threaded structure padding or SIMD
     * prefetch sizes.
     *
     * \returns the L1 cache line size of the CPU, in bytes.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial int SDL_GetCPUCacheLineSize();

    /*
     * Determine whether the CPU has AltiVec features.
     *
     * This always returns false on CPUs that aren't using PowerPC instruction
     * sets.
     *
     * \returns true if the CPU has AltiVec features or false if not.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_HasAltiVec();

    /*
     * Determine whether the CPU has MMX features.
     *
     * This always returns false on CPUs that aren't using Intel instruction sets.
     *
     * \returns true if the CPU has MMX features or false if not.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_HasMMX();

    /*
     * Determine whether the CPU has SSE features.
     *
     * This always returns false on CPUs that aren't using Intel instruction sets.
     *
     * \returns true if the CPU has SSE features or false if not.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_HasSSE2
     * \sa SDL_HasSSE3
     * \sa SDL_HasSSE41
     * \sa SDL_HasSSE42
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_HasSSE();

    /*
     * Determine whether the CPU has SSE2 features.
     *
     * This always returns false on CPUs that aren't using Intel instruction sets.
     *
     * \returns true if the CPU has SSE2 features or false if not.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_HasSSE
     * \sa SDL_HasSSE3
     * \sa SDL_HasSSE41
     * \sa SDL_HasSSE42
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_HasSSE2();

    /*
     * Determine whether the CPU has SSE3 features.
     *
     * This always returns false on CPUs that aren't using Intel instruction sets.
     *
     * \returns true if the CPU has SSE3 features or false if not.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_HasSSE
     * \sa SDL_HasSSE2
     * \sa SDL_HasSSE41
     * \sa SDL_HasSSE42
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_HasSSE3();

    /*
     * Determine whether the CPU has SSE4.1 features.
     *
     * This always returns false on CPUs that aren't using Intel instruction sets.
     *
     * \returns true if the CPU has SSE4.1 features or false if not.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_HasSSE
     * \sa SDL_HasSSE2
     * \sa SDL_HasSSE3
     * \sa SDL_HasSSE42
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_HasSSE41();

    /*
     * Determine whether the CPU has SSE4.2 features.
     *
     * This always returns false on CPUs that aren't using Intel instruction sets.
     *
     * \returns true if the CPU has SSE4.2 features or false if not.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_HasSSE
     * \sa SDL_HasSSE2
     * \sa SDL_HasSSE3
     * \sa SDL_HasSSE41
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_HasSSE42();

    /*
     * Determine whether the CPU has AVX features.
     *
     * This always returns false on CPUs that aren't using Intel instruction sets.
     *
     * \returns true if the CPU has AVX features or false if not.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_HasAVX2
     * \sa SDL_HasAVX512F
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_HasAVX();

    /*
     * Determine whether the CPU has AVX2 features.
     *
     * This always returns false on CPUs that aren't using Intel instruction sets.
     *
     * \returns true if the CPU has AVX2 features or false if not.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_HasAVX
     * \sa SDL_HasAVX512F
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_HasAVX2();

    /*
     * Determine whether the CPU has AVX-512F (foundation) features.
     *
     * This always returns false on CPUs that aren't using Intel instruction sets.
     *
     * \returns true if the CPU has AVX-512F features or false if not.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_HasAVX
     * \sa SDL_HasAVX2
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_HasAVX512F();

    /*
     * Determine whether the CPU has ARM SIMD (ARMv6) features.
     *
     * This is different from ARM NEON, which is a different instruction set.
     *
     * This always returns false on CPUs that aren't using ARM instruction sets.
     *
     * \returns true if the CPU has ARM SIMD features or false if not.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_HasNEON
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_HasARMSIMD();

    /*
     * Determine whether the CPU has NEON (ARM SIMD) features.
     *
     * This always returns false on CPUs that aren't using ARM instruction sets.
     *
     * \returns true if the CPU has ARM NEON features or false if not.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_HasNEON();

    /*
     * Determine whether the CPU has LSX (LOONGARCH SIMD) features.
     *
     * This always returns false on CPUs that aren't using LOONGARCH instruction
     * sets.
     *
     * \returns true if the CPU has LOONGARCH LSX features or false if not.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_HasLSX();

    /*
     * Determine whether the CPU has LASX (LOONGARCH SIMD) features.
     *
     * This always returns false on CPUs that aren't using LOONGARCH instruction
     * sets.
     *
     * \returns true if the CPU has LOONGARCH LASX features or false if not.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_HasLASX();

    /*
     * Get the amount of RAM configured in the system.
     *
     * \returns the amount of RAM configured in the system in MiB.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial int SDL_GetSystemRAM();

    /*
     * Report the alignment this system needs for SIMD allocations.
     *
     * This will return the minimum number of bytes to which a pointer must be
     * aligned to be compatible with SIMD instructions on the current machine. For
     * example, if the machine supports SSE only, it will return 16, but if it
     * supports AVX-512F, it'll return 64 (etc). This only reports values for
     * instruction sets SDL knows about, so if your SDL build doesn't have
     * SDL_HasAVX512F(), then it might return 16 for the SSE support it sees and
     * not 64 for the AVX-512 instructions that exist but SDL doesn't know about.
     * Plan accordingly.
     *
     * \returns the alignment in bytes needed for available, known SIMD
     *          instructions.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_aligned_alloc
     * \sa SDL_aligned_free
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial nuint SDL_GetSIMDAlignment();

    /*
     * Report the size of a page of memory.
     *
     * Different platforms might have different memory page sizes. In current
     * times, 4 kilobytes is not unusual, but newer systems are moving to larger
     * page sizes, and esoteric platforms might have any unexpected size.
     *
     * Note that this function can return 0, which means SDL can't determine the
     * page size on this platform. It will _not_ set an error string to be
     * retrieved with SDL_GetError() in this case! In this case, defaulting to
     * 4096 is often a reasonable option.
     *
     * \returns the size of a single page of memory, in bytes, or 0 if SDL can't
     *          determine this information.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.4.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial int SDL_GetSystemPageSize();
}
