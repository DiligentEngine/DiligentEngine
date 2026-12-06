using System;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace Dxc;

/// Creating DXC's objects, and the CLSIDs to create them from.
///
/// dxcompiler exposes COM interfaces without COM: there is no registry, no apartment and no
/// CoCreateInstance, only one exported function that hands out an object for a CLSID. That
/// is why this works the same on Linux, where the library is an ordinary .so.
///
/// The library is resolved on the FIRST CALL, not at load: a build that never compiles a
/// shader, which is every cooked game, never looks for dxcompiler and does not need one
/// beside it. That is the whole of what the Beef needed a hand written dlopen path for.
public static unsafe partial class Dxc
{
    /// The compiler, the linker and the rest, by the CLSIDs dxcapi.h declares.
    public static readonly Guid CLSID_DxcCompiler =
        new Guid(0x73e22d93, 0xe6ce, 0x47f3, 0xb5, 0xbf, 0xf0, 0x66, 0x4f, 0x39, 0xc1, 0xb0);

    public static readonly Guid CLSID_DxcLinker =
        new Guid(0xef6a8087, 0xb0ea, 0x4d56, 0x9e, 0x45, 0xd0, 0x7e, 0x1a, 0x8b, 0x78, 0x06);

    public static readonly Guid CLSID_DxcCompilerArgs =
        new Guid(0x3e56ae82, 0x224d, 0x470f, 0xa1, 0xa1, 0xfe, 0x30, 0x16, 0xee, 0x9f, 0x9d);

    /// IDxcUtils is created from the library's CLSID: utils is what the old IDxcLibrary
    /// became, and it kept the identifier.
    public static readonly Guid CLSID_DxcLibrary =
        new Guid(0x6245d6af, 0x66e0, 0x48fd, 0x80, 0xb4, 0x4d, 0x27, 0x17, 0x96, 0x74, 0x8c);

    public static readonly Guid CLSID_DxcUtils = CLSID_DxcLibrary;

    public static readonly Guid CLSID_DxcValidator =
        new Guid(0x8ca3e215, 0xf728, 0x4cf3, 0x8c, 0xdd, 0x88, 0xaf, 0x91, 0x75, 0x87, 0xa1);

    public static readonly Guid CLSID_DxcAssembler =
        new Guid(0xd728db68, 0xf903, 0x4f80, 0x94, 0xcd, 0xdc, 0xcf, 0x76, 0xec, 0x71, 0x51);

    public static readonly Guid CLSID_DxcContainerReflection =
        new Guid(0xb9f54489, 0x55b8, 0x400c, 0xba, 0x3a, 0x16, 0x75, 0xe4, 0x72, 0x8b, 0x91);

    public static readonly Guid CLSID_DxcOptimizer =
        new Guid(0xae2cd79f, 0xcc22, 0x453f, 0x9b, 0x6b, 0xb1, 0x24, 0xe7, 0xa5, 0x20, 0x4c);

    public static readonly Guid CLSID_DxcContainerBuilder =
        new Guid(0x94134294, 0x411f, 0x4574, 0xb4, 0xd0, 0x87, 0x41, 0xe2, 0x52, 0x40, 0xd2);

    public static readonly Guid CLSID_DxcPdbUtils =
        new Guid(0x54621dfb, 0xf2ce, 0x457e, 0xae, 0x8c, 0xec, 0x35, 0x5f, 0xae, 0xec, 0x7c);

    private static readonly StrategyBasedComWrappers Wrappers = new StrategyBasedComWrappers();

    /// Creates one uninitialized object of the class a CLSID names, and hands back the
    /// interface the IID asks for.
    ///
    /// Similar to CoCreateInstance, with no COM involved.
    [LibraryImport("dxcompiler")]
    [UnmanagedCallConv(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvStdcall)])]
    public static partial int DxcCreateInstance(in Guid rclsid, in Guid riid, out nint ppv);

    /// The same, through a caller supplied IMalloc, which this binding does not declare: the
    /// allocator is an nint, and null asks for DXC's own.
    [LibraryImport("dxcompiler")]
    [UnmanagedCallConv(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvStdcall)])]
    public static partial int DxcCreateInstance2(nint malloc, in Guid rclsid, in Guid riid,
        out nint ppv);

    /// Creates an object and wraps it as the interface asked for, or null when there is no
    /// dxcompiler on this machine or it refused.
    ///
    /// The HRESULT is handed back rather than thrown, because "this machine has no shader
    /// compiler" is a thing a host reports and carries on from: a cooked game never compiles
    /// a shader, so a missing dxcompiler is only an error for whoever asked for one.
    public static int CreateInstance<T>(in Guid clsid, out T? instance)
        where T : class
    {
        instance = null;

        Guid iid = typeof(T).GUID;
        int hr;
        try
        {
            hr = DxcCreateInstance(clsid, iid, out nint raw);
            if (Hresult.Failed(hr) || (raw == 0))
            {
                return Hresult.Failed(hr) ? hr : Hresult.E_FAIL;
            }

            instance = Wrap<T>(raw);
            return hr;
        }
        catch (DllNotFoundException)
        {
            // Resolved on first call, so this is where a machine with no dxcompiler says so.
            return Hresult.E_FAIL;
        }
        catch (EntryPointNotFoundException)
        {
            // A dxcompiler that is not one: an unrelated library of the same name.
            return Hresult.E_FAIL;
        }
    }

    /// The compiler, by its own CLSID.
    public static int CreateCompiler(out IDxcCompiler3? compiler) =>
        CreateInstance(CLSID_DxcCompiler, out compiler);

    /// Utils, which is created from the library's CLSID rather than one of its own.
    public static int CreateUtils(out IDxcUtils? utils) =>
        CreateInstance(CLSID_DxcUtils, out utils);

    /// Wraps a raw interface pointer, TAKING the reference it carries: an out pointer from
    /// GetOutput or CreateReflection is already AddRef'd, and the wrapper releases it when
    /// it is collected. A pointer wrapped twice is released twice, so wrap it once.
    public static T Wrap<T>(nint pointer)
        where T : class
    {
        ArgumentOutOfRangeException.ThrowIfZero(pointer);
        return (T)Wrappers.GetOrCreateObjectForComInstance(pointer, CreateObjectFlags.None);
    }

    /// Wraps a raw pointer that may be null, which is what a checked GetOutput hands back.
    public static T? WrapOrNull<T>(nint pointer)
        where T : class => pointer == 0 ? null : Wrap<T>(pointer);
}
