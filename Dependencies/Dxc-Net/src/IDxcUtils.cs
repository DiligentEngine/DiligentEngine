using System;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace Dxc;

/// The odds and ends: blobs, files, the default include handler, container parts.
///
/// Every method is declared, in dxcapi.h's order, including the ones nothing here calls.
/// That is not completeness for its own sake: a COM interface is a vtable and a method left
/// out moves every method after it up a slot, so a partial declaration does not fail to
/// compile, it calls the wrong function. Where a parameter is an interface this binding does
/// not declare (IMalloc, IStream, IDxcCompilerArgs, a reflection object), it is an nint and
/// says so, which keeps the slot without binding a type nothing uses.
[GeneratedComInterface]
[Guid("4605C4CB-2019-492A-ADA4-65F20BB7D67F")]
public partial interface IDxcUtils
{
    /// A sub-blob holding a reference to the outer blob and pointing into its memory.
    void CreateBlobFromBlob(IDxcBlob blob, uint offset, uint length, out IDxcBlob? result);

    /// A blob over memory that already exists, with no copy: the caller keeps that memory
    /// alive for as long as the blob. codePage is a DXC_CP value, or zero for raw bytes.
    void CreateBlobFromPinned(nint data, uint size, uint codePage,
        out IDxcBlobEncoding? blobEncoding);

    /// A blob taking ownership of memory allocated with the given allocator.
    /// malloc is an IMalloc*, which this binding does not declare.
    void MoveToBlob(nint data, nint malloc, uint size, uint codePage,
        out IDxcBlobEncoding? blobEncoding);

    /// A blob holding its own COPY of the given bytes, which is the one to use for text the
    /// caller is about to let go of. codePage is a DXC_CP value.
    void CreateBlob(nint data, uint size, uint codePage, out IDxcBlobEncoding? blobEncoding);

    /// Reads a file into a blob. codePage may be null, which asks DXC to work it out.
    unsafe void LoadFile([MarshalAs(UnmanagedType.LPWStr)] string fileName, uint* codePage,
        out IDxcBlobEncoding? blobEncoding);

    /// stream is an IStream**, which this binding does not declare.
    void CreateReadOnlyStreamFromBlob(IDxcBlob blob, out nint stream);

    /// The handler that reads an #include from the disk, which a handler of one's own can
    /// fall back to for anything it does not serve itself.
    void CreateDefaultIncludeHandler(out IDxcIncludeHandler? result);

    /// The same text as UTF-8, converting it if it is not already.
    void GetBlobAsUtf8(IDxcBlob blob, out IDxcBlobUtf8? blobEncoding);

    /// The same text as wide characters. Named GetBlobAsUtf16 in older headers.
    void GetBlobAsWide(IDxcBlob blob, out IDxcBlobWide? blobEncoding);

    unsafe void GetDxilContainerPart(DxcBuffer* shader, uint dxcPart, out nint partData,
        out uint partSizeInBytes);

    /// Builds a reflection object from a DXIL container or its reflection part.
    /// reflection is a void** the caller passes the address of its own pointer for.
    unsafe void CreateReflection(DxcBuffer* data, in Guid iid, nint reflection);

    /// Assembles a command line out of its pieces. args is an IDxcCompilerArgs**, which this
    /// binding does not declare: the engine builds its arguments itself.
    unsafe void BuildArguments([MarshalAs(UnmanagedType.LPWStr)] string? sourceName,
        [MarshalAs(UnmanagedType.LPWStr)] string? entryPoint,
        [MarshalAs(UnmanagedType.LPWStr)] string? targetProfile,
        nint arguments, uint argCount, DxcDefine* defines, uint defineCount, out nint args);

    /// Takes a shader PDB apart into its hash and the container inside it.
    void GetPDBContents(IDxcBlob pdbBlob, out IDxcBlob? hash, out IDxcBlob? container);
}
