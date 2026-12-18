using System;
using Xunit;

namespace Diligent.Core.Tests;

/// DynamicLibrary: opening a native library and calling into it through function pointers.
///
/// Raptor's cases load a tiny TestPlugin that CMake builds beside the suite, exporting a TestAdd
/// and a TestAnswer with known answers. A C# test run has no CMake step and no native build of
/// its own, so these load a library the platform already has, and the answers are checked against
/// something the runtime knows independently: the process id the library reports has to be the
/// process id the runtime reports, which it can only be if the call really reached the function.
public unsafe class DynamicLibraryTests
{
    /// The library these cases open, or null on a platform with no dynamic loader at all. The
    /// names in it are below; Windows and the Unixes agree on neither the file nor the symbols.
    private static string? SystemLibrary
    {
        get
        {
            if (OperatingSystem.IsWindows())
            {
                return "kernel32.dll";
            }

            // Android is Linux as far as OperatingSystem is concerned (on a phone's runtime it
            // says Linux outright), and its libc is unversioned, so it has to be asked about first.
            if (RunningSystem.IsAndroid)
            {
                return "libc.so";
            }

            if (OperatingSystem.IsLinux())
            {
                return "libc.so.6";
            }

            return OperatingSystem.IsMacOS() ? "libSystem.dylib" : null;
        }
    }

    private static string ProcessIdSymbol =>
        OperatingSystem.IsWindows() ? "GetCurrentProcessId" : "getpid";

    private static string LengthSymbol => OperatingSystem.IsWindows() ? "lstrlenA" : "strlen";

    /// Nine bytes, the last of them the terminator the C function stops at, so the answer it
    /// gives back is 8 and not 9.
    private static ReadOnlySpan<byte> Text => "diligent\0"u8;

    /// The calling conventions differ and the return types differ: a Win32 entry point is stdcall
    /// and hands back a DWORD, a libc one is cdecl and hands back pid_t or size_t. On x64 the two
    /// conventions lower to the same ABI, but the declaration is what the engine will be read as
    /// meaning on arm64 and x86, where they do not.
    private static int CallProcessId(nint address) =>
        OperatingSystem.IsWindows()
            ? (int)((delegate* unmanaged[Stdcall]<uint>)address)()
            : ((delegate* unmanaged[Cdecl]<int>)address)();

    private static int CallLength(nint address, byte* text) =>
        OperatingSystem.IsWindows()
            ? ((delegate* unmanaged[Stdcall]<byte*, int>)address)(text)
            : (int)((delegate* unmanaged[Cdecl]<byte*, nuint>)address)(text);

    /// Raptor's case, and the one that runs on every platform including the ones with no loader.
    [Fact]
    public void LoadingAMissingFileFailsCleanly()
    {
        using DynamicLibrary library = new DynamicLibrary();

        Result status = library.Load("scratch_definitely_not_a_library.so");

        Assert.True(status.IsError);
        Assert.False(library.IsLoaded);
        Assert.Equal(
            OperatingSystem.IsBrowser() ? ErrorCode.NotSupported : ErrorCode.NotFound,
            status.Error);
    }

    [Fact]
    public void ALoadedLibraryResolvesAndCallsItsSymbols()
    {
        string? name = SystemLibrary;
        if (name is null)
        {
            Assert.Skip("this platform links everything in and has no dynamic loader");
            return;
        }

        using DynamicLibrary library = new DynamicLibrary();
        Assert.False(library.IsLoaded);

        Assert.True(library.Load(name).IsOk);
        Assert.True(library.IsLoaded);

        nint processId = library.GetSymbol(ProcessIdSymbol);
        Assert.NotEqual(0, processId);
        Assert.Equal(Environment.ProcessId, CallProcessId(processId));

        nint length = library.GetSymbol(LengthSymbol);
        Assert.NotEqual(0, length);

        fixed (byte* text = Text)
        {
            Assert.Equal(8, CallLength(length, text));
        }
    }

    [Fact]
    public void AMissingSymbolResolvesToNothing()
    {
        string? name = SystemLibrary;
        if (name is null)
        {
            Assert.Skip("this platform links everything in and has no dynamic loader");
            return;
        }

        using DynamicLibrary library = new DynamicLibrary();
        Assert.True(library.Load(name).IsOk);

        Assert.Equal(0, library.GetSymbol("NoSuchSymbol"));
    }

    /// Raptor returns nullptr for a symbol asked of a library that is not open, rather than
    /// treating it as the caller's defect, and so does this.
    [Fact]
    public void AClosedLibraryResolvesNothing()
    {
        string? name = SystemLibrary;
        if (name is null)
        {
            Assert.Skip("this platform links everything in and has no dynamic loader");
            return;
        }

        DynamicLibrary library = new DynamicLibrary();
        Assert.Equal(0, library.GetSymbol(ProcessIdSymbol));

        Assert.True(library.Load(name).IsOk);
        Assert.NotEqual(0, library.GetSymbol(ProcessIdSymbol));

        library.Unload();
        Assert.False(library.IsLoaded);
        Assert.Equal(0, library.GetSymbol(ProcessIdSymbol));

        // Twice, because Dispose is nothing but this and a using over an unloaded handle is
        // ordinary.
        library.Unload();
        Assert.False(library.IsLoaded);
    }

    [Fact]
    public void LoadingAgainReplacesWhatWasOpen()
    {
        string? name = SystemLibrary;
        if (name is null)
        {
            Assert.Skip("this platform links everything in and has no dynamic loader");
            return;
        }

        using DynamicLibrary library = new DynamicLibrary();
        Assert.True(library.Load(name).IsOk);
        Assert.True(library.Load(name).IsOk);
        Assert.True(library.IsLoaded);
        Assert.Equal(Environment.ProcessId, CallProcessId(library.GetSymbol(ProcessIdSymbol)));

        // A failed load leaves nothing open, because Load unloads before it tries.
        Assert.True(library.Load("scratch_definitely_not_a_library.so").IsError);
        Assert.False(library.IsLoaded);
    }

    /// Detach is for hot reload, and what it promises is that the mapping outlives the handle: a
    /// pointer taken before it still calls afterwards.
    [Fact]
    public void ADetachedLibraryIsForgottenAndStaysMapped()
    {
        string? name = SystemLibrary;
        if (name is null)
        {
            Assert.Skip("this platform links everything in and has no dynamic loader");
            return;
        }

        DynamicLibrary library = new DynamicLibrary();
        Assert.True(library.Load(name).IsOk);

        nint processId = library.GetSymbol(ProcessIdSymbol);
        Assert.NotEqual(0, processId);

        library.Detach();
        Assert.False(library.IsLoaded);
        Assert.Equal(0, library.GetSymbol(ProcessIdSymbol));

        Assert.Equal(Environment.ProcessId, CallProcessId(processId));
    }

    /// The shape the Vulkan binding will have: one structure of function pointer fields, filled
    /// once from a library's exports and called through for the rest of the process. This is the
    /// whole of what the stage 0 item asks be proved, and the published AOT probe runs the same
    /// three calls.
    private struct Win32Calls
    {
        public delegate* unmanaged[Stdcall]<uint> GetCurrentProcessId;
        public delegate* unmanaged[Stdcall]<byte*, int> LstrlenA;
    }

    private struct PosixCalls
    {
        public delegate* unmanaged[Cdecl]<int> GetPid;
        public delegate* unmanaged[Cdecl]<byte*, nuint> Strlen;
    }

    [Fact]
    public void ADispatchTableIsFilledFromTheExports()
    {
        string? name = SystemLibrary;
        if (name is null)
        {
            Assert.Skip("this platform links everything in and has no dynamic loader");
            return;
        }

        using DynamicLibrary library = new DynamicLibrary();
        Assert.True(library.Load(name).IsOk);

        if (OperatingSystem.IsWindows())
        {
            Win32Calls calls = default;
            calls.GetCurrentProcessId =
                (delegate* unmanaged[Stdcall]<uint>)library.GetSymbol("GetCurrentProcessId");
            calls.LstrlenA =
                (delegate* unmanaged[Stdcall]<byte*, int>)library.GetSymbol("lstrlenA");

            Assert.True(calls.GetCurrentProcessId != null);
            Assert.True(calls.LstrlenA != null);
            Assert.Equal(Environment.ProcessId, (int)calls.GetCurrentProcessId());

            fixed (byte* text = Text)
            {
                Assert.Equal(8, calls.LstrlenA(text));
            }
        }
        else
        {
            PosixCalls calls = default;
            calls.GetPid = (delegate* unmanaged[Cdecl]<int>)library.GetSymbol("getpid");
            calls.Strlen = (delegate* unmanaged[Cdecl]<byte*, nuint>)library.GetSymbol("strlen");

            Assert.True(calls.GetPid != null);
            Assert.True(calls.Strlen != null);
            Assert.Equal(Environment.ProcessId, calls.GetPid());

            fixed (byte* text = Text)
            {
                Assert.Equal(8u, (uint)calls.Strlen(text));
            }
        }
    }
}
