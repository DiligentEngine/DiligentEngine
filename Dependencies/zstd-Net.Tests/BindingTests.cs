namespace Zstd.Tests;

using System.Runtime.InteropServices;
using Xunit;

/// The binding against the real zstd-c.
///
/// zstd's behaviour is not ours to test; what is pinned is that the declarations reach the library
/// they claim to, with the widths they claim, and that a block survives the trip.
public unsafe class BindingTests
{
    /// The library loads and is the version the binding was written against.
    [Fact]
    public void TheLibraryLoadsAndIsTheVersionTheBindingNames()
    {
        Assert.Equal(Zstd.ZSTD_VERSION_NUMBER, Zstd.ZSTD_versionNumber());
        Assert.True(Zstd.ZSTD_maxCLevel() >= 19);
        Assert.True(Zstd.ZSTD_minCLevel() < 0);
    }

    /// A block compresses smaller than it is and decompresses to exactly what it was.
    [Fact]
    public void ABlockRoundTrips()
    {
        byte[] source = new byte[64 * 1024];
        for (int i = 0; i < source.Length; ++i)
        {
            source[i] = (byte)("the quick brown fox "[i % 20] + ((i / 4096) % 7));
        }

        nuint bound = Zstd.ZSTD_compressBound((nuint)source.Length);
        Assert.True(bound >= (nuint)source.Length);
        byte[] packed = new byte[(int)bound];
        byte[] back = new byte[source.Length];

        void* cctx = Zstd.ZSTD_createCCtx();
        void* dctx = Zstd.ZSTD_createDCtx();
        try
        {
            nuint packedSize;
            fixed (byte* src = source)
            fixed (byte* dst = packed)
            {
                packedSize = Zstd.ZSTD_compressCCtx(cctx, dst, bound, src, (nuint)source.Length, 9);
            }
            Assert.Equal(0u, Zstd.ZSTD_isError(packedSize));
            Assert.True(packedSize < (nuint)source.Length / 4);

            nuint got;
            fixed (byte* src = packed)
            fixed (byte* dst = back)
            {
                got = Zstd.ZSTD_decompressDCtx(dctx, dst, (nuint)back.Length, src, packedSize);
            }
            Assert.Equal(0u, Zstd.ZSTD_isError(got));
            Assert.Equal((nuint)source.Length, got);
            Assert.Equal(source, back);
        }
        finally
        {
            Zstd.ZSTD_freeCCtx(cctx);
            Zstd.ZSTD_freeDCtx(dctx);
        }
    }

    /// A frame that would write past the destination is an error with a message, not a
    /// truncation: the pak reader relies on that to refuse a block that claims more than it holds.
    [Fact]
    public void AFrameLargerThanItsDestinationIsAnError()
    {
        byte[] source = new byte[4096];
        byte[] packed = new byte[(int)Zstd.ZSTD_compressBound((nuint)source.Length)];
        byte[] small = new byte[100];
        void* cctx = Zstd.ZSTD_createCCtx();
        void* dctx = Zstd.ZSTD_createDCtx();
        try
        {
            nuint packedSize;
            fixed (byte* src = source)
            fixed (byte* dst = packed)
            {
                packedSize = Zstd.ZSTD_compressCCtx(cctx, dst, (nuint)packed.Length, src, (nuint)source.Length,
                    Zstd.ZSTD_CLEVEL_DEFAULT);
            }
            Assert.Equal(0u, Zstd.ZSTD_isError(packedSize));

            nuint got;
            fixed (byte* src = packed)
            fixed (byte* dst = small)
            {
                got = Zstd.ZSTD_decompressDCtx(dctx, dst, (nuint)small.Length, src, packedSize);
            }
            Assert.NotEqual(0u, Zstd.ZSTD_isError(got));
            Assert.False(string.IsNullOrEmpty(Marshal.PtrToStringUTF8((nint)Zstd.ZSTD_getErrorName(got))));
        }
        finally
        {
            Zstd.ZSTD_freeCCtx(cctx);
            Zstd.ZSTD_freeDCtx(dctx);
        }
    }
}
