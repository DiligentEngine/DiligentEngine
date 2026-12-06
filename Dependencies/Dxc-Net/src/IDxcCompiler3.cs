using System;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace Dxc;

/// The compiler.
///
/// Both calls are PreserveSig: a compile that fails to RUN is a different thing from a
/// compile that ran and rejected the shader, and the caller wants to tell them apart. A
/// shader with an error in it still returns S_OK here, with the failure in the result's own
/// status, so throwing on this HRESULT would turn a reportable diagnostic into an exception
/// and a genuine failure to run into the same exception.
[GeneratedComInterface]
[Guid("228B4687-5A6A-4730-900C-9702B2203F54")]
public partial interface IDxcCompiler3
{
    /// Compiles one entry point to a target shader model, a library to a library target
    /// (-T lib_*), a root signature (-T rootsig_*), or preprocesses the source (-P).
    ///
    /// arguments is an array of wide string pointers, which the caller owns and keeps alive
    /// across the call; DxcArguments builds one. The include handler may be null, in which
    /// case an #include is an error.
    [PreserveSig]
    unsafe int Compile(DxcBuffer* source, nint arguments, uint argCount,
        IDxcIncludeHandler? includeHandler, in Guid riid, out nint result);

    /// Disassembles a program: a DXIL container or bare bitcode.
    [PreserveSig]
    unsafe int Disassemble(DxcBuffer* obj, in Guid riid, out nint result);
}
