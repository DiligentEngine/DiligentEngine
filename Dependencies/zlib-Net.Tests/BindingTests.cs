using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using Xunit;

namespace Zlib.Tests;

/// The binding against the real zlib-c.
///
/// The point of these is the ABI rather than zlib's behaviour, which is not ours to test: a wrong
/// uLong width moves every ZStream field after it and the failure is silent, so the layout and one
/// real inflate are both pinned here.
public unsafe class BindingTests
{
    /// The library loads, and it is the version the binding's inflateInit2 macro passes.
    ///
    /// If these disagree zlib refuses every stream with Z_VERSION_ERROR, so the two being equal is
    /// what makes the rest of the surface reachable at all.
    [Fact]
    public void TheLibraryLoadsAndIsTheVersionTheMacroPasses()
    {
        byte* version = Zlib.z_zlibVersion();
        Assert.True(version != null);
        Assert.Equal(Zlib.ZLIB_VERSION, Marshal.PtrToStringUTF8((nint)version));
    }

    /// uLong is C's unsigned long: 32 bits on Windows and wasm, 64 on Linux64. CULong carries that
    /// width, which is NOT a pointer's, although its Value property is typed nuint.
    ///
    /// Pinned because a hand-rolled uint or nuint field would be wrong on one platform each, and
    /// wrong quietly: the stream would still initialise and then inflate into the wrong offsets.
    [Fact]
    public void ZStreamLayoutIsZlibs()
    {
        int expectedULong = OperatingSystem.IsWindows() ? 4 : sizeof(nuint);
        Assert.Equal(expectedULong, Unsafe.SizeOf<CULong>());

        // Six pointers, two uints, one int and four uLongs, with the padding the ABI puts between
        // them: computed from the parts rather than written as a number, so the reason a change
        // moved it is visible.
        int pointers = 6 * sizeof(nint);
        int ints = (2 * sizeof(uint)) + sizeof(int);
        int uLongs = 4 * expectedULong;
        Assert.True(Unsafe.SizeOf<ZStream>() >= pointers + ints + uLongs);

        // And the offsets the engine actually writes through.
        ZStream stream = default;
        Assert.Equal(0, (int)((byte*)&stream.NextIn - (byte*)&stream));
        Assert.Equal(sizeof(nint), (int)((byte*)&stream.AvailIn - (byte*)&stream));
    }

    /// A raw deflate stream inflates, and TotalOut reads back through CULong.
    ///
    /// The payload is a stored-block raw deflate, which is the format a zip entry carries (no zlib
    /// header), built by hand so the test needs no compressor: one final block, type 00, with LEN
    /// and its complement, then the bytes.
    [Fact]
    public void ARawDeflateStreamInflates()
    {
        byte[] payload = Encoding.UTF8.GetBytes("the quick brown fox");
        byte[] packed = new byte[5 + payload.Length];

        // BFINAL = 1, BTYPE = 00 (stored); the rest of the byte is padding to the byte boundary.
        packed[0] = 0x01;
        packed[1] = (byte)(payload.Length & 0xFF);
        packed[2] = (byte)((payload.Length >> 8) & 0xFF);
        packed[3] = (byte)(~payload.Length & 0xFF);
        packed[4] = (byte)((~payload.Length >> 8) & 0xFF);
        payload.CopyTo(packed, 5);

        byte[] inflated = new byte[payload.Length];
        int result;
        ulong totalOut;
        fixed (byte* input = packed)
        fixed (byte* output = inflated)
        {
            ZStream z = default;
            z.NextIn = input;
            z.AvailIn = (uint)packed.Length;
            z.NextOut = output;
            z.AvailOut = (uint)inflated.Length;

            Assert.Equal(Zlib.Z_OK, Zlib.z_inflateInit2(&z, -Zlib.MAX_WBITS));
            result = Zlib.z_inflate(&z, Zlib.Z_FINISH);
            totalOut = (ulong)z.TotalOut.Value;
            _ = Zlib.z_inflateEnd(&z);
        }

        Assert.Equal(Zlib.Z_STREAM_END, result);
        Assert.Equal((ulong)payload.Length, totalOut);
        Assert.Equal(payload, inflated);
    }

    /// CRC-32 against a value anyone can check: zlib's own, of "123456789", is 0xCBF43926. It is
    /// the IEEE 802.3 CRC that zip stores, so a wrong answer here would fail every entry.
    [Fact]
    public void TheCrcOfAKnownStringIsZlibs()
    {
        byte[] digits = "123456789"u8.ToArray();
        CULong crc;
        fixed (byte* bytes = digits)
        {
            crc = Zlib.z_crc32(new CULong(0), bytes, (uint)digits.Length);
        }

        Assert.Equal(0xCBF43926u, (uint)crc.Value);
    }

    /// A CRC continues from the one before it, which is what lets a large buffer be fed in pieces
    /// that zlib's 32-bit count holds.
    [Fact]
    public void ACrcContinuesFromThePreviousPiece()
    {
        byte[] digits = "123456789"u8.ToArray();
        CULong whole;
        CULong pieces;
        fixed (byte* bytes = digits)
        {
            whole = Zlib.z_crc32(new CULong(0), bytes, (uint)digits.Length);
            pieces = Zlib.z_crc32(new CULong(0), bytes, 4);
            pieces = Zlib.z_crc32(pieces, bytes + 4, (uint)digits.Length - 4);
        }

        Assert.Equal((uint)whole.Value, (uint)pieces.Value);
    }
}
