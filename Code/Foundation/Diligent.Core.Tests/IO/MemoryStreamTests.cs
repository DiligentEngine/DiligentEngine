using System;
using Diligent.Core.IO;
using Xunit;
using MemoryStream = Diligent.Core.IO.MemoryStream;
using SeekOrigin = System.IO.SeekOrigin;

namespace Diligent.Core.Tests;

public class MemoryStreamTests
{
    [Fact]
    public void WriteReadRoundTrip()
    {
        MemoryStream stream = new MemoryStream();
        Assert.True(stream.IsValid);
        Assert.Equal(0, stream.Size());

        Assert.True(stream.WriteValue(0x11223344));
        Assert.True(stream.WriteValue(2.5f));
        ReadOnlySpan<byte> text = [(byte)'h', (byte)'i'];
        Assert.Equal(2, stream.Write(text));

        Assert.Equal(sizeof(int) + sizeof(float) + 2, stream.Size());
        Assert.Equal(stream.Size(), stream.Tell());

        Assert.Equal(0, stream.Seek(0, SeekOrigin.Begin));
        Assert.True(stream.ReadValue(out int a));
        Assert.True(stream.ReadValue(out float b));
        Span<byte> c = stackalloc byte[2];
        Assert.Equal(2, stream.Read(c));

        Assert.Equal(0x11223344, a);
        Assert.Equal(2.5f, b);
        Assert.Equal((byte)'h', c[0]);
        Assert.Equal((byte)'i', c[1]);
    }

    [Fact]
    public void SeekBoundsAndOverwrite()
    {
        MemoryStream stream = new MemoryStream();
        Assert.True(stream.WriteValue(10));
        Assert.True(stream.WriteValue(20));

        // Out of range either way.
        Assert.Equal(-1, stream.Seek(-1, SeekOrigin.Begin));
        Assert.Equal(-1, stream.Seek(100, SeekOrigin.Begin));

        // Overwriting in place does not grow the stream.
        Assert.Equal(0, stream.Seek(0, SeekOrigin.Begin));
        Assert.True(stream.WriteValue(99));
        Assert.Equal(8, stream.Size());

        Assert.Equal(0, stream.Seek(0, SeekOrigin.Begin));
        Assert.True(stream.ReadValue(out int first));
        Assert.True(stream.ReadValue(out int second));
        Assert.Equal(99, first);
        Assert.Equal(20, second);
    }

    /// Seeking to the very end is in range, and reading there yields nothing rather than failing.
    /// An off by one in the bounds check shows up as one or the other.
    [Fact]
    public void SeekToTheEndIsValidAndReadsNothing()
    {
        MemoryStream stream = new MemoryStream();
        Assert.True(stream.WriteValue(7));

        Assert.Equal(4, stream.Seek(0, SeekOrigin.End));
        Assert.Equal(4, stream.Tell());

        Span<byte> scratch = stackalloc byte[4];
        Assert.Equal(0, stream.Read(scratch));

        // A short read reports false. The Beef left the value alone where this zeroes it, because
        // an `out` parameter has to be assigned before the body can fail.
        Assert.False(stream.ReadValue(out int value));
        Assert.Equal(0, value);
    }

    [Fact]
    public void SeekOriginsAgree()
    {
        MemoryStream stream = new MemoryStream();
        for (int i = 0; i < 10; i++)
        {
            Assert.True(stream.WriteValue((byte)i));
        }

        Assert.Equal(3, stream.Seek(3, SeekOrigin.Begin));
        Assert.Equal(5, stream.Seek(2, SeekOrigin.Current));
        Assert.Equal(3, stream.Seek(-2, SeekOrigin.Current));
        Assert.Equal(9, stream.Seek(-1, SeekOrigin.End));
        Assert.Equal(10, stream.Seek(0, SeekOrigin.End));

        // Past either end, from any origin.
        Assert.Equal(-1, stream.Seek(1, SeekOrigin.End));
        Assert.Equal(-1, stream.Seek(-11, SeekOrigin.End));
        Assert.Equal(10, stream.Tell());
    }

    /// A run of one byte writes must not reallocate on every one of them. Capacity growing
    /// geometrically is what keeps byte at a time serialization from being quadratic, and
    /// exact-sizing on each write is the easy mistake.
    [Fact]
    public void GrowsCapacityGeometrically()
    {
        MemoryStream stream = new MemoryStream();
        for (int i = 0; i < 1000; i++)
        {
            Assert.True(stream.WriteValue((byte)i));
        }

        Assert.Equal(1000, stream.Size());
        // 64 doubling to 1024 covers 1000; an exact-growth policy would land on 1000.
        Assert.Equal(1000, stream.Bytes.Length);

        Assert.Equal(0, stream.Seek(0, SeekOrigin.Begin));
        for (int i = 0; i < 1000; i++)
        {
            Assert.True(stream.ReadValue(out byte value));
            Assert.Equal((byte)i, value);
        }
    }

    [Fact]
    public void BytesViewsWhatWasWritten()
    {
        MemoryStream stream = new MemoryStream();
        Assert.Equal(0, stream.Bytes.Length);

        Assert.True(stream.WriteValue((byte)0xAB));
        Assert.True(stream.WriteValue((byte)0xCD));

        Span<byte> bytes = stream.Bytes;
        Assert.Equal(2, bytes.Length);
        Assert.Equal(0xAB, bytes[0]);
        Assert.Equal(0xCD, bytes[1]);

        // The view reflects the whole buffer, not the position.
        Assert.Equal(0, stream.Seek(0, SeekOrigin.Begin));
        Assert.Equal(2, stream.Bytes.Length);
    }

    [Fact]
    public void ClearEmptiesAndRewinds()
    {
        MemoryStream stream = new MemoryStream();
        Assert.True(stream.WriteValue(1));
        Assert.True(stream.WriteValue(2));

        stream.Clear();
        Assert.Equal(0, stream.Size());
        Assert.Equal(0, stream.Tell());
        Assert.Equal(0, stream.Bytes.Length);

        // Still usable afterwards.
        Assert.True(stream.WriteValue(3));
        Assert.Equal(4, stream.Size());
    }

    /// A zero length transfer is a no-op on both sides rather than an error, which the
    /// serializers rely on when a collection turns out to be empty.
    [Fact]
    public void EmptyTransfersAreNoOps()
    {
        MemoryStream stream = new MemoryStream();
        Assert.Equal(0, stream.Write(ReadOnlySpan<byte>.Empty));
        Assert.Equal(0, stream.Read(Span<byte>.Empty));
        Assert.Equal(0, stream.Size());
    }

    /// Past 1 GiB the doubling is counted in `long`: in `int` it wrapped to a negative and then to
    /// zero, and a write that grew the buffer past that spun forever.
    [Fact]
    public void GrowthPastOneGibibyteReachesTheEndOrRefuses()
    {
        const int oneGibibyte = 1 << 30;
        Assert.Equal(128, MemoryStream.GrownCapacity(64, 65));
        Assert.Equal(64, MemoryStream.GrownCapacity(0, 1));
        Assert.Equal(Array.MaxLength, MemoryStream.GrownCapacity(oneGibibyte, oneGibibyte + 1L));
        Assert.Equal(Array.MaxLength, MemoryStream.GrownCapacity(oneGibibyte, Array.MaxLength));
        Assert.Equal(-1, MemoryStream.GrownCapacity(oneGibibyte, Array.MaxLength + 1L));
        Assert.Equal(-1, MemoryStream.GrownCapacity(Array.MaxLength, int.MaxValue + 10L));
    }
}
