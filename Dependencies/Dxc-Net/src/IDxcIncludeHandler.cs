using System;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace Dxc;

/// What DXC calls for every #include it meets.
///
/// This is the one interface the engine is on BOTH sides of: it consumes DXC's own default
/// handler and it implements one of its own, which is what lets a shader include a file the
/// engine serves from a pack rather than from the disk. A managed implementation is an
/// ordinary class marked [GeneratedComClass]; nothing hand builds a vtable.
///
/// LoadSource is PreserveSig because its HRESULT is the answer, not an error: a handler
/// that does not know a file returns a failing one and DXC turns that into its own
/// "file not found" diagnostic pointing at the #include line. A consumer therefore has to
/// read the HRESULT rather than assume a blob came back.
///
/// The file name is a POINTER, not a marshalled string: DXC's LPCWSTR is 16 bits wide on
/// Windows and 32 on Linux, so a MarshalAs would be right on one platform only. DxcWide.Read
/// turns it into a string, and DxcWide.Allocate makes one to pass.
[GeneratedComInterface]
[Guid("7f61fc7d-950d-467f-b3e3-3c02fb49187c")]
public partial interface IDxcIncludeHandler
{
    [PreserveSig]
    int LoadSource(nint filename, out IDxcBlob? source);
}
