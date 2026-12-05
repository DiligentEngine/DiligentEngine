using System;
using Diligent.Core;
using Xunit;

namespace Diligent.Core.Tests;

/// ByteSize: a size for a person, in KB below a megabyte and MB to a tenth above.
public class ByteSizeTests
{
    [Fact]
    public void ASizeIsKilobytesBelowAMegabyteAndMegabytesToATenthAbove()
    {
        Assert.Equal("1 KB", new ByteSize(0).ToString());
        Assert.Equal("113 KB", new ByteSize(115461).ToString());
        Assert.Equal("412 KB", new ByteSize(421504).ToString());
        Assert.Equal("1.0 MB", new ByteSize(1024 * 1024).ToString());
        Assert.Equal("7.2 MB", new ByteSize(7549747).ToString());
    }

    /// The Beef appended to a caller's String. Here the equivalent is writing into a caller's
    /// buffer through an interpolated string handler, which is the whole reason this is a
    /// formattable value and not a method returning a string.
    [Fact]
    public void ItWritesIntoACallersBufferWithoutAllocating()
    {
        Span<char> line = stackalloc char[32];
        bool written = line.TryWrite($"Downloading {new ByteSize(2048)}", out int length);

        Assert.True(written);
        Assert.Equal("Downloading 2 KB", new string(line[..length]));
    }

    [Fact]
    public void TryFormatReportsAnInsufficientBuffer()
    {
        Span<char> tooSmall = stackalloc char[3];
        Assert.False(new ByteSize(7549747).TryFormat(tooSmall, out int written));
        Assert.Equal(0, written);
    }

    /// Not ulong.MaxValue: the formula both source trees use multiplies by ten first, so it
    /// wraps above 1.8 exabytes. The largest size this is asked to show is a file on a disk.
    [Fact]
    public void MaxFormattedLengthHoldsTheLargestRealisticSize()
    {
        Span<char> buffer = stackalloc char[ByteSize.MaxFormattedLength];

        Assert.True(new ByteSize(ulong.MaxValue / 10).TryFormat(buffer, out int written));
        Assert.True(written <= ByteSize.MaxFormattedLength, $"{written} characters");

        Assert.True(new ByteSize(1024UL * 1024 * 1024 * 1024 * 1024).TryFormat(buffer, out written));
        Assert.True(written <= ByteSize.MaxFormattedLength, $"{written} characters");
    }
}
