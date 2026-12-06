using System;
using System.Runtime.InteropServices;

namespace Zlib;

/*
 * zlib - deflate and inflate.
 *
 * Source: https://github.com/madler/zlib (release v1.3.2, https://zlib.net)
 * License: zlib (see zlib/LICENSE).
 *
 * Built with Z_PREFIX, so every symbol is z_-prefixed: a library loaded beside the engine that
 * carries a zlib of its own cannot be confused with this one. zlib's stream is bound as it is,
 * since its layout is zlib's ABI and no configuration changes it; uLong is C's unsigned long,
 * 64 bits on Linux64 and 32 on Windows and wasm, which is what CULong is for. The surface grows
 * with what the engine needs.
 */

/// zlib's z_stream.
///
/// The Beef said `c_ulong` for uLong; the counterpart is CULong, whose width really is C's
/// unsigned long rather than a pointer's (4 bytes on Windows x64, where nuint is 8), so one
/// declaration has the right layout on every target and nothing is conditionally compiled.
[StructLayout(LayoutKind.Sequential)]
public unsafe struct ZStream
{
    public byte* NextIn;
    public uint AvailIn;
    public CULong TotalIn;

    public byte* NextOut;
    public uint AvailOut;
    public CULong TotalOut;

    /// The last error's message, null when none.
    public byte* Msg;
    public void* State;

    /// Null for zlib's own malloc and free.
    public void* ZAlloc;
    public void* ZFree;
    public void* Opaque;

    public int DataType;
    public CULong Adler;
    public CULong Reserved;
}

public static unsafe partial class Zlib
{
    public const string ZLIB_VERSION = "1.3.2";

    public const int Z_NO_FLUSH = 0;
    public const int Z_FINISH = 4;

    public const int Z_OK = 0;
    public const int Z_STREAM_END = 1;
    public const int Z_NEED_DICT = 2;
    public const int Z_STREAM_ERROR = -2;
    public const int Z_DATA_ERROR = -3;
    public const int Z_MEM_ERROR = -4;
    public const int Z_BUF_ERROR = -5;

    /// The largest window: 32 KB. Negated for inflateInit2, raw deflate (no zlib header).
    public const int MAX_WBITS = 15;

    private const string LibraryName = "zlib-c";

    /// The library's version, "1.3.2". Static storage.
    [LibraryImport(LibraryName)]
    public static partial byte* z_zlibVersion();

    /// inflateInit2's function: inflateInit2 is a macro over it, passing the version and the
    /// stream's size, which z_inflateInit2 below does.
    [LibraryImport(LibraryName)]
    public static partial int z_inflateInit2_(ZStream* strm, int windowBits, byte* version,
        int streamSize);

    [LibraryImport(LibraryName)]
    public static partial int z_inflate(ZStream* strm, int flush);

    [LibraryImport(LibraryName)]
    public static partial int z_inflateEnd(ZStream* strm);

    /// The CRC-32 of len bytes, continuing from crc (0 to start).
    [LibraryImport(LibraryName)]
    public static partial CULong z_crc32(CULong crc, byte* buf, uint len);

    /// zlib.h's inflateInit2 macro.
    ///
    /// The version string is a UTF-8 literal rather than a managed string: zlib only compares it,
    /// and a literal needs no marshalling or pinning.
    public static int z_inflateInit2(ZStream* strm, int windowBits)
    {
        ReadOnlySpan<byte> version = "1.3.2\0"u8;
        fixed (byte* text = version)
        {
            return z_inflateInit2_(strm, windowBits, text, sizeof(ZStream));
        }
    }
}
