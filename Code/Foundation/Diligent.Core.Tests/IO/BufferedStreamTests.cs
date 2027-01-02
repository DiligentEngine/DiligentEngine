namespace Diligent.Core.Tests;

using System;
using Diligent.Core.IO;
using Xunit;
using BufferedStream = Diligent.Core.IO.BufferedStream;
using MemoryStream = Diligent.Core.IO.MemoryStream;
using SeekOrigin = System.IO.SeekOrigin;
using Math = Diligent.Core.Math;

/// The buffer is deliberately smaller than the payload in every case, so each one crosses the
/// boundary several times. A buffer bigger than the data would never exercise a refill or a
/// flush.
///
/// Where the Beef let a `scope` stream flush itself at the end of a block, these use `using`:
/// the flush is Dispose's here, because nothing else runs at a known time.
public class BufferedStreamTests
{
    [Fact]
    public void WriteThenReadRoundTrip()
    {
        MemoryStream backing = new MemoryStream();
        using (BufferedStream buffered = new BufferedStream(backing, 8))
        {
            for (int i = 0; i < 20; i++)
            {
                Assert.True(buffered.WriteValue(i + 100));
            }
        }

        // The buffered stream flushed what it held when it was disposed.
        Assert.Equal(20 * 4, backing.Size());

        Assert.Equal(0, backing.Seek(0, SeekOrigin.Begin));
        for (int i = 0; i < 20; i++)
        {
            Assert.True(backing.ReadValue(out int value));
            Assert.Equal(i + 100, value);
        }
    }

    [Fact]
    public void ReadRefillsAcrossTheBufferBoundary()
    {
        MemoryStream backing = new MemoryStream();
        for (int i = 0; i < 100; i++)
        {
            Assert.True(backing.WriteValue((byte)i));
        }

        Assert.Equal(0, backing.Seek(0, SeekOrigin.Begin));

        using BufferedStream buffered = new BufferedStream(backing, 7);
        for (int i = 0; i < 100; i++)
        {
            Assert.True(buffered.ReadValue(out byte value));
            Assert.Equal((byte)i, value);
        }

        // Past the end it stops rather than looping or repeating the last buffer.
        Assert.False(buffered.ReadValue(out byte _));
    }

    [Fact]
    public void WriteThenSeekThenReadOnOneStream()
    {
        MemoryStream backing = new MemoryStream();
        using BufferedStream buffered = new BufferedStream(backing, 16);

        for (int i = 0; i < 20; i++)
        {
            Assert.True(buffered.WriteValue(i + 100));
        }

        // Seeking flushes what is pending, so the read sees all of it.
        Assert.Equal(0, buffered.Seek(0, SeekOrigin.Begin));
        for (int i = 0; i < 20; i++)
        {
            Assert.True(buffered.ReadValue(out int value));
            Assert.Equal(i + 100, value);
        }
    }

    /// Switching from reading to writing has to hand back the bytes that were prefetched but
    /// never read. Without that the write lands wherever the prefetch happened to stop, which is
    /// up to the buffer size away from where the caller believes it is.
    [Fact]
    public void SwitchingFromReadToWriteRewindsTheUnreadPrefetch()
    {
        MemoryStream backing = new MemoryStream();
        for (int i = 0; i < 40; i++)
        {
            Assert.True(backing.WriteValue((byte)i));
        }

        Assert.Equal(0, backing.Seek(0, SeekOrigin.Begin));

        using (BufferedStream buffered = new BufferedStream(backing, 16))
        {
            // Read four bytes. The buffer prefetched sixteen.
            for (int i = 0; i < 4; i++)
            {
                Assert.True(buffered.ReadValue(out byte value));
                Assert.Equal((byte)i, value);
            }

            Assert.Equal(4, buffered.Tell());

            // Writing here must land at offset 4, not at 16.
            Assert.True(buffered.WriteValue((byte)0xFF));
        }

        Assert.Equal(0, backing.Seek(0, SeekOrigin.Begin));
        Span<byte> bytes = stackalloc byte[40];
        Assert.Equal(40, backing.Read(bytes));
        Assert.Equal(3, bytes[3]);
        Assert.Equal(0xFF, bytes[4]);
        Assert.Equal(5, bytes[5]);
    }

    /// Tell has to answer for the caller's position, not the underlying stream's, in both
    /// directions: ahead of it while writing, behind it while reading.
    [Fact]
    public void TellAccountsForTheBufferInBothDirections()
    {
        MemoryStream backing = new MemoryStream();
        for (int i = 0; i < 64; i++)
        {
            Assert.True(backing.WriteValue((byte)i));
        }

        Assert.Equal(0, backing.Seek(0, SeekOrigin.Begin));

        using BufferedStream buffered = new BufferedStream(backing, 16);
        Assert.Equal(0, buffered.Tell());

        Assert.True(buffered.ReadValue(out byte _));
        Assert.Equal(1, buffered.Tell());
        Assert.Equal(16, backing.Tell());

        Assert.Equal(0, buffered.Seek(0, SeekOrigin.Begin));
        Assert.True(buffered.WriteValue((byte)1));
        Assert.True(buffered.WriteValue((byte)2));
        Assert.Equal(2, buffered.Tell());
        Assert.Equal(0, backing.Tell());

        Assert.True(buffered.Flush());
        Assert.Equal(2, buffered.Tell());
    }

    /// A write longer than the buffer has to spill through it rather than overrun it.
    [Fact]
    public void WritesLongerThanTheBufferSpillThrough()
    {
        MemoryStream backing = new MemoryStream();
        Span<byte> payload = stackalloc byte[100];
        for (int i = 0; i < 100; i++)
        {
            payload[i] = (byte)(i * 3);
        }

        using (BufferedStream buffered = new BufferedStream(backing, 8))
        {
            Assert.Equal(100, buffered.Write(payload));
        }

        Assert.Equal(100, backing.Size());
        Assert.Equal(0, backing.Seek(0, SeekOrigin.Begin));
        Span<byte> readBack = stackalloc byte[100];
        Assert.Equal(100, backing.Read(readBack));
        for (int i = 0; i < 100; i++)
        {
            Assert.Equal((byte)(i * 3), readBack[i]);
        }
    }

    /// A buffer size of zero would divide the write loop by nothing to copy into, so it is
    /// clamped rather than trusted.
    [Fact]
    public void AZeroBufferSizeIsClamped()
    {
        MemoryStream backing = new MemoryStream();
        using (BufferedStream buffered = new BufferedStream(backing, 0))
        {
            for (int i = 0; i < 10; i++)
            {
                Assert.True(buffered.WriteValue((byte)i));
            }
        }

        Assert.Equal(10, backing.Size());
    }

    [Fact]
    public void ValidityFollowsTheUnderlyingStream()
    {
        MemoryStream backing = new MemoryStream();
        using BufferedStream buffered = new BufferedStream(backing, 8);
        Assert.True(buffered.IsValid);
        Assert.Equal(backing.Size(), buffered.Size());
    }

    /// The stream under it taking less than it is given is said: a short flush fails the write
    /// that made it, and Flush and Failed report it; a stream with room never is.
    [Fact]
    public void ItSaysSoWhenTheStreamUnderItTakesLessThanItIsGiven()
    {
        Span<byte> bytes = stackalloc byte[100];

        // A write that fills the buffer flushes it: a short flush fails that write.
        {
            ShortStream full = new ShortStream { Room = 4 };
            using BufferedStream buffered = new BufferedStream(full, 8);
            Assert.True(buffered.Write(bytes[..16]) < 16);
            Assert.True(buffered.Failed);
            Assert.False(buffered.Flush());
        }

        // A short final flush is reported by Flush, and the writes before it were accepted.
        {
            ShortStream full = new ShortStream { Room = 2 };
            using BufferedStream buffered = new BufferedStream(full, 64);
            Assert.Equal(5, buffered.Write(bytes[..5]));
            Assert.False(buffered.Flush());
            Assert.True(buffered.Failed);
        }

        // A stream with room is never reported.
        {
            ShortStream roomy = new ShortStream { Room = 1000 };
            using BufferedStream buffered = new BufferedStream(roomy, 8);
            Assert.Equal(100, buffered.Write(bytes));
            Assert.True(buffered.Flush());
            Assert.Equal(100, roomy.Taken);
        }
    }

    /// A stream that takes only <see cref="Room"/> bytes in all, as a full disk does.
    private sealed class ShortStream : IStream
    {
        public int Room { get; init; }

        public int Taken { get; private set; }

        public bool IsValid => true;

        public int Read(Span<byte> destination) => 0;

        public int Write(ReadOnlySpan<byte> source)
        {
            int n = Math.Min(source.Length, Room - Taken);
            Taken += n;
            return n;
        }

        public long Seek(long offset, SeekOrigin origin) => Taken;

        public long Tell() => Taken;

        public long Size() => Taken;
    }
}
