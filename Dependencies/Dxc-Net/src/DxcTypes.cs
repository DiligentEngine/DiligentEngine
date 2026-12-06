using System;
using System.Runtime.InteropServices;

namespace Dxc;

/// A buffer handed to or taken from DXC, with the code page its bytes are in.
///
/// dxcapi.h calls the same shape DxcText when it holds text; it is one struct.
[StructLayout(LayoutKind.Sequential)]
public struct DxcBuffer
{
    public nint Ptr;
    public nuint Size;

    /// A DXC_CP value. Zero (ACP) means raw binary.
    public uint Encoding;
}

/// One preprocessor definition for BuildArguments.
///
/// Both are POINTERS to wide strings the caller owns, not managed strings: a struct holding
/// a marshalled string is a managed type, and a managed type has no address, so an array of
/// them could not be passed at all. Marshal.StringToCoTaskMemUni makes one; the caller frees
/// them after the call.
[StructLayout(LayoutKind.Sequential)]
public struct DxcDefine
{
    public nint Name;

    public nint Value;
}

/// The code pages DXC understands for a buffer's text.
public static class DXC_CP
{
    /// Byte order mark, or ANSI if there is none.
    public const uint DXC_CP_ACP = 0;

    public const uint DXC_CP_UTF16 = 1200;

    public const uint DXC_CP_UTF8 = 65001;

    /// What dxcapi.h calls DXC_CP_WIDE on a platform whose wchar_t is 32 bits.
    public const uint DXC_CP_UTF32 = 12000;
}

/// Which of a result's outputs to ask for.
///
/// The numbering is load bearing and easy to get backwards: OBJECT is 1 and ERRORS is 2.
/// Asking for the wrong one does not fail loudly, it hands back an empty blob of the kind
/// that happens to be there, or E_NOINTERFACE when the IID does not fit what it found.
public enum DXC_OUT_KIND : uint
{
    DXC_OUT_NONE = 0,

    /// IDxcBlob: the shader or library object.
    DXC_OUT_OBJECT = 1,

    /// IDxcBlobUtf8 or IDxcBlobWide.
    DXC_OUT_ERRORS = 2,

    /// IDxcBlob.
    DXC_OUT_PDB = 3,

    /// IDxcBlob: the DxcShaderHash of the shader, or of the shader with source info
    /// (-Zsb, -Zss).
    DXC_OUT_SHADER_HASH = 4,

    /// IDxcBlobUtf8 or IDxcBlobWide, from Disassemble.
    DXC_OUT_DISASSEMBLY = 5,

    /// IDxcBlobUtf8 or IDxcBlobWide, from the preprocessor or the rewriter.
    DXC_OUT_HLSL = 6,

    /// IDxcBlobUtf8 or IDxcBlobWide: other text, such as -ast-dump or -Odump.
    DXC_OUT_TEXT = 7,

    /// IDxcBlob: the RDAT part, which holds the reflection data.
    DXC_OUT_REFLECTION = 8,

    /// IDxcBlob: the serialized root signature.
    DXC_OUT_ROOT_SIGNATURE = 9,

    /// IDxcExtraOutputs.
    DXC_OUT_EXTRA_OUTPUTS = 10,

    /// IDxcBlobUtf8 or IDxcBlobWide: text directed at stdout.
    DXC_OUT_REMARKS = 11,

    /// IDxcBlobUtf8 or IDxcBlobWide.
    DXC_OUT_TIME_REPORT = 12,

    /// IDxcBlobUtf8 or IDxcBlobWide.
    DXC_OUT_TIME_TRACE = 13,

    DXC_OUT_FORCE_DWORD = 0xFFFFFFFF,
}

/// The HRESULTs this binding hands back, named so a caller does not have to recognise the
/// hexadecimal.
public static class Hresult
{
    public const int S_OK = 0;

    public const int E_FAIL = unchecked((int)0x80004005);

    public const int E_NOINTERFACE = unchecked((int)0x80004002);

    public const int E_INVALIDARG = unchecked((int)0x80070057);

    public const int E_OUTOFMEMORY = unchecked((int)0x8007000E);

    /// What an include handler returns for a file it cannot find, which is the HRESULT DXC
    /// turns into its own "file not found" diagnostic.
    public const int ErrorFileNotFound = unchecked((int)0x80070002);

    public static bool Failed(int hr) => hr < 0;

    public static bool Succeeded(int hr) => hr >= 0;
}
