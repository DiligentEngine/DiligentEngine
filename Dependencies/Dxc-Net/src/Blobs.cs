using System;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace Dxc;

/// A block of memory DXC owns.
///
/// Both accessors are PreserveSig because neither returns an HRESULT: they are the raw
/// pointer and the raw length, exactly as dxcapi.h declares them.
[GeneratedComInterface]
[Guid("8BA5FB08-5195-40e2-AC58-0D989C3A0102")]
public partial interface IDxcBlob
{
    [PreserveSig]
    unsafe void* GetBufferPointer();

    [PreserveSig]
    nuint GetBufferSize();
}

/// A blob that knows what code page its bytes are in.
[GeneratedComInterface]
[Guid("7241d424-2646-4191-97c0-98e96e42fc68")]
public partial interface IDxcBlobEncoding : IDxcBlob
{
    /// known is a Win32 BOOL, which is four bytes, so it is an int here rather than a bool:
    /// a C# bool is one byte and would leave three of them unwritten.
    void GetEncoding(out int known, out uint codePage);
}

/// A blob holding UTF-8 text, null terminated beyond the length it reports.
[GeneratedComInterface]
[Guid("3DA636C9-BA71-4024-A301-30CBF125305B")]
public partial interface IDxcBlobUtf8 : IDxcBlobEncoding
{
    [PreserveSig]
    unsafe byte* GetStringPointer();

    [PreserveSig]
    nuint GetStringLength();
}

/// A blob holding wide text. dxcapi.h called this IDxcBlobUtf16 before it was renamed, and
/// still defines that name as an alias on Windows.
[GeneratedComInterface]
[Guid("A3F84EAB-0FAA-497E-A39C-EE6ED60B2D84")]
public partial interface IDxcBlobWide : IDxcBlobEncoding
{
    [PreserveSig]
    unsafe char* GetStringPointer();

    [PreserveSig]
    nuint GetStringLength();
}

/// Reads a blob's bytes without copying them.
public static class Blob
{
    /// The blob's bytes as a span over DXC's own memory, valid while the blob is.
    public static unsafe ReadOnlySpan<byte> AsSpan(IDxcBlob blob)
    {
        ArgumentNullException.ThrowIfNull(blob);
        void* pointer = blob.GetBufferPointer();
        if (pointer == null)
        {
            return default;
        }

        return new ReadOnlySpan<byte>(pointer, checked((int)blob.GetBufferSize()));
    }

    /// A UTF-8 blob's text, or null where it has none. The length is asked for rather than
    /// trusting the terminator, since DXC documents both.
    public static unsafe string? AsString(IDxcBlobUtf8? blob)
    {
        if (blob == null)
        {
            return null;
        }

        byte* pointer = blob.GetStringPointer();
        if (pointer == null)
        {
            return null;
        }

        return Marshal.PtrToStringUTF8((nint)pointer, checked((int)blob.GetStringLength()));
    }

    /// A wide blob's text, which is what DXC names an output with.
    public static unsafe string? AsString(IDxcBlobWide? blob)
    {
        if (blob == null)
        {
            return null;
        }

        char* pointer = blob.GetStringPointer();
        if (pointer == null)
        {
            return null;
        }

        // The length is in CHARACTERS, and a character is DXC's wchar_t: 16 bits on Windows,
        // 32 on Linux (see DxcWide), where reading it as UTF-16 gave every other unit a null.
        int length = checked((int)blob.GetStringLength());
        return DxcWide.CharSize == 2
            ? new string(pointer, 0, length)
            : System.Text.Encoding.UTF32.GetString((byte*)pointer, checked(length * 4));
    }
}
