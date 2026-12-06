using System;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace Dxc;

/// The older shape of a compile's answer, which IDxcResult still carries.
[GeneratedComInterface]
[Guid("CEDB484A-D4E9-445A-B991-CA21CA157DC2")]
public partial interface IDxcOperationResult
{
    /// The status is the OUT parameter: the HRESULT this call itself returns says only
    /// whether the status could be read.
    void GetStatus(out int status);

    /// The operation's main output: DXC_OUT_OBJECT for a shader or library compile,
    /// DXC_OUT_DISASSEMBLY from Disassemble, DXC_OUT_HLSL from -P, DXC_OUT_ROOT_SIGNATURE
    /// from a rootsig target.
    void GetResult(out IDxcBlob? result);

    /// DXC_OUT_ERRORS, as a blob whose encoding has to be asked for.
    void GetErrorBuffer(out IDxcBlobEncoding? errors);
}

/// A compile's answer, output by output.
[GeneratedComInterface]
[Guid("58346CDA-DDE7-4497-9461-6F87AF5E0659")]
public partial interface IDxcResult : IDxcOperationResult
{
    [PreserveSig]
    [return: MarshalAs(UnmanagedType.U1)]
    bool HasOutput(DXC_OUT_KIND kind);

    /// PreserveSig, because a failing HRESULT here is an ordinary answer: asking for an
    /// output that is not there, or asking for one through an interface it does not
    /// implement, returns E_NOINTERFACE and must be checked rather than thrown. The object
    /// comes back as a raw pointer so the caller picks the interface by IID; the reference
    /// is the caller's to release, which is what Dxc.Wrap does.
    [PreserveSig]
    int GetOutput(DXC_OUT_KIND kind, in Guid iid, out nint obj, out nint outputName);

    [PreserveSig]
    uint GetNumOutputs();

    [PreserveSig]
    DXC_OUT_KIND GetOutputByIndex(uint index);

    [PreserveSig]
    DXC_OUT_KIND PrimaryOutput();
}
