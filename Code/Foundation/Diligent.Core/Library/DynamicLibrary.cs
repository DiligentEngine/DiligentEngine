using System;
using System.Runtime.InteropServices;

namespace Diligent.Core;

/// A native library this process has open, and the addresses of the functions in it.
///
/// The Beef has no counterpart, and the reason is decision 17: Beef links every native
/// dependency into its own binary, so there was never a library to open. CoreCLR cannot link
/// native code at all, so the managed host has to load it, and the two callers are the same two
/// Raptor has. A plugin is one. The other is an API whose entry points come from a driver rather
/// than from a link, which is Vulkan: `vkGetInstanceProcAddr` is the only symbol the loader
/// exports, and every call after it is a function pointer the driver handed back.
///
/// The shape is Raptor's `foundation::core::DynamicLibrary` member for member, with the two
/// differences the language forces noted on the members themselves.
[NoAlloc]
public sealed class DynamicLibrary : IDisposable
{
    private nint m_handle;

    /// Whether a library is open. A new one is not, and neither is one that has been unloaded or
    /// detached.
    public bool IsLoaded => m_handle != 0;

    /// Opens a library by path or by the name the platform loader will resolve, closing whatever
    /// this held first.
    ///
    /// There is no constructor that takes a path, which Raptor has: a constructor cannot return a
    /// <see cref="Result"/>, and `new DynamicLibrary(path)` would read as though it had worked.
    /// Failure stays in the signature, which is the engine's rule everywhere else.
    public Result Load(string path)
    {
        Unload();

        // wasm links everything into the module and has no dynamic loader, so there is nothing
        // to open; Raptor's own library tests sit out on web for the same reason. Said here
        // rather than left to the runtime, so the answer is a Result like every other one.
        if (OperatingSystem.IsBrowser())
        {
            return ErrorCode.NotSupported;
        }

        return NativeLibrary.TryLoad(path, out m_handle) ? Result.Ok : ErrorCode.NotFound;
    }

    /// Closes the library and forgets it. Safe to call on one that is not open, and safe to call
    /// twice, which is what makes <see cref="Dispose"/> nothing more than this.
    public void Unload()
    {
        if (m_handle != 0)
        {
            NativeLibrary.Free(m_handle);
            m_handle = 0;
        }
    }

    /// Forgets the handle without closing the library, which stays mapped for the life of the
    /// process.
    ///
    /// Hot reload leaks the old module on purpose: unreachable stale code is harmless, but
    /// freeing pages under any pointer the teardown missed is a crash. The rebuilt module loads
    /// from a fresh versioned copy, so the leaked mapping is never resolved again.
    public void Detach() => m_handle = 0;

    /// The address of a function or a variable in the library, or 0 when the library has no such
    /// name and when nothing is open.
    ///
    /// Raptor's `GetSymbol&lt;T&gt;` hands back the pointer already typed, because a C++ template
    /// argument may be a function pointer type. A C# type argument may not, so the cast stays at
    /// the call site and this returns the bare address:
    ///
    /// <code>
    /// delegate* unmanaged[Cdecl]&lt;int, int&gt; abs =
    ///     (delegate* unmanaged[Cdecl]&lt;int, int&gt;)library.GetSymbol("abs");
    /// </code>
    ///
    /// Which is also why there is no `Marshal.GetDelegateForFunctionPointer` here: a delegate per
    /// entry point allocates, and a dispatch table of them is a table of allocations on a path
    /// that may not have any.
    public nint GetSymbol(string name) =>
        m_handle != 0 && NativeLibrary.TryGetExport(m_handle, name, out nint address) ? address : 0;

    /// Closes the library, so `using` is how a caller that owns one for a scope says so.
    ///
    /// There is no finalizer, deliberately. A library the owner forgot stays mapped, which costs
    /// address space and nothing else, and a finalizer would be free to unmap it while a function
    /// pointer into it is still live on another thread. That is the same trade
    /// <see cref="Detach"/> makes on purpose.
    public void Dispose() => Unload();
}
