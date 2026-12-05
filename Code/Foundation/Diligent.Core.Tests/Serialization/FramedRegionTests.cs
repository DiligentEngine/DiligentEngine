using System;
using System.Collections.Generic;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Xunit;
using BinaryWriter = Diligent.Core.IO.BinaryWriter;
using MemoryStream = Diligent.Core.IO.MemoryStream;
using SeekOrigin = System.IO.SeekOrigin;
using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Core.Tests;

/// Framed regions are what let a build read a file containing a payload whose type it does not
/// have: the region is length prefixed, so it can be skipped or captured whole without
/// understanding a byte of it.
public class FramedRegionTests
{
    [Fact]
    public void AFramedRegionIsLengthPrefixed()
    {
        MemoryStream stream = new MemoryStream();
        int inner = 0x11223344;
        {
            BinarySerializer writer = new BinarySerializer(stream, SerializeMode.Write);
            writer.BeginFramedRegion();
            Serialize(writer, ref inner);
            writer.EndFramedRegion();
        }

        // A uint length, then the four bytes it frames.
        Assert.Equal(4 + 4, stream.Size());
        Assert.Equal(0, stream.Seek(0, SeekOrigin.Begin));
        Assert.True(stream.ReadValue(out uint length));
        Assert.Equal(4u, length);
    }

    [Fact]
    public void AFramedRegionRoundTrips()
    {
        MemoryStream stream = new MemoryStream();
        int before = 1;
        int inside = 2;
        int after = 3;
        {
            BinarySerializer writer = new BinarySerializer(stream, SerializeMode.Write);
            Serialize(writer, ref before);
            writer.BeginFramedRegion();
            Serialize(writer, ref inside);
            writer.EndFramedRegion();
            Serialize(writer, ref after);
        }

        Assert.Equal(0, stream.Seek(0, SeekOrigin.Begin));
        int a = 0;
        int b = 0;
        int c = 0;
        {
            BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
            Serialize(reader, ref a);
            reader.BeginFramedRegion();
            Serialize(reader, ref b);
            reader.EndFramedRegion();
            Serialize(reader, ref c);
            Assert.True(reader.IsOk);
        }

        Assert.Equal(1, a);
        Assert.Equal(2, b);
        Assert.Equal(3, c);
    }

    /// The point of the frame: a reader that does not consume the region still lands on what
    /// follows it. Without the length prefix it would resume mid-payload.
    [Fact]
    public void AnUnreadRegionIsSkippedWhole()
    {
        MemoryStream stream = new MemoryStream();
        int after = 0x5A5A5A5A;
        {
            BinarySerializer writer = new BinarySerializer(stream, SerializeMode.Write);
            writer.BeginFramedRegion();
            for (int i = 0; i < 20; i++)
            {
                int value = i;
                Serialize(writer, ref value);
            }

            writer.EndFramedRegion();
            Serialize(writer, ref after);
        }

        Assert.Equal(0, stream.Seek(0, SeekOrigin.Begin));
        int read = 0;
        {
            BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
            reader.BeginFramedRegion();

            // Not one byte of the region is read.
            reader.EndFramedRegion();
            Serialize(reader, ref read);
            Assert.True(reader.IsOk);
        }

        Assert.Equal(0x5A5A5A5A, read);
    }

    /// Capturing an unknown region and writing it back must reproduce it byte for byte, or a build
    /// that does know the type would read something different than was stored.
    [Fact]
    public void RawRemainderRoundTripsAnUnknownRegionVerbatim()
    {
        MemoryStream original = new MemoryStream();
        int tail = 77;
        {
            BinarySerializer writer = new BinarySerializer(original, SerializeMode.Write);
            writer.BeginFramedRegion();
            for (int i = 0; i < 8; i++)
            {
                int value = i * 3;
                Serialize(writer, ref value);
            }

            writer.EndFramedRegion();
            Serialize(writer, ref tail);
        }

        // A build that cannot instantiate the type captures the region instead.
        List<byte> captured = [];
        Assert.Equal(0, original.Seek(0, SeekOrigin.Begin));
        int readTail = 0;
        {
            BinarySerializer reader = new BinarySerializer(original, SerializeMode.Read);
            reader.BeginFramedRegion();
            Assert.True(reader.RawRemainder(captured));
            reader.EndFramedRegion();
            Serialize(reader, ref readTail);
        }

        Assert.Equal(8 * 4, captured.Count);
        Assert.Equal(77, readTail);

        // Writing it back out reproduces the original bytes exactly.
        MemoryStream rewritten = new MemoryStream();
        {
            BinarySerializer writer = new BinarySerializer(rewritten, SerializeMode.Write);
            writer.BeginFramedRegion();
            Assert.True(writer.RawRemainder(captured));
            writer.EndFramedRegion();
            Serialize(writer, ref tail);
        }

        Assert.Equal(original.Size(), rewritten.Size());
        Assert.True(original.Bytes.SequenceEqual(rewritten.Bytes));
    }

    /// A body holding only the interface frames what it keeps unread: through binary, the frame
    /// says where the unread bytes end, and what follows reads after them.
    [Fact]
    public void ABodyHoldingOnlyTheInterfaceFramesWhatItKeepsUnread()
    {
        List<byte> unread = [7, 8, 9];
        uint after = 999;
        MemoryStream stream = new MemoryStream();
        {
            BinarySerializer writer = new BinarySerializer(stream, SerializeMode.Write);
            KeepUnread(writer, unread, ref after);
            Assert.True(writer.IsOk);
        }

        Assert.Equal(0, stream.Seek(0, SeekOrigin.Begin));
        List<byte> read = [];
        uint readAfter = 0;
        {
            BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
            KeepUnread(reader, read, ref readAfter);
            Assert.True(reader.IsOk);
        }

        Assert.Equal(3, read.Count);
        Assert.Equal((byte)7, read[0]);
        Assert.Equal((byte)9, read[2]);
        Assert.Equal(999u, readAfter);
    }

    /// Binary needs an active frame to know where an unknown region ends, so outside one it says
    /// so rather than guessing.
    [Fact]
    public void RawRemainderNeedsAnActiveFrame()
    {
        MemoryStream stream = new MemoryStream();
        BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
        List<byte> blob = [];
        Assert.False(reader.RawRemainder(blob));
    }

    [Fact]
    public void FramedRegionsNest()
    {
        MemoryStream stream = new MemoryStream();
        int inner = 42;
        int outerTail = 7;
        {
            BinarySerializer writer = new BinarySerializer(stream, SerializeMode.Write);
            writer.BeginFramedRegion();
            writer.BeginFramedRegion();
            Serialize(writer, ref inner);
            writer.EndFramedRegion();
            Serialize(writer, ref outerTail);
            writer.EndFramedRegion();
        }

        Assert.Equal(0, stream.Seek(0, SeekOrigin.Begin));
        int a = 0;
        int b = 0;
        {
            BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
            reader.BeginFramedRegion();
            reader.BeginFramedRegion();
            Serialize(reader, ref a);
            reader.EndFramedRegion();
            Serialize(reader, ref b);
            reader.EndFramedRegion();
            Assert.True(reader.IsOk);
        }

        Assert.Equal(42, a);
        Assert.Equal(7, b);
    }

    /// A frame length read out of another layout is garbage: it used to be allocated whole (up to
    /// 4 GB) before the short read failed.
    [Fact]
    public void AFrameLongerThanTheDataLeftFailsWithoutReadingIt()
    {
        MemoryStream stream = new MemoryStream();
        {
            BinaryWriter writer = new BinaryWriter(stream);
            _ = writer.Write(0x7FFFFFF0u);
            _ = writer.Write(123u);
        }

        Assert.Equal(0, stream.Seek(0, SeekOrigin.Begin));

        BinarySerializer ar = new BinarySerializer(stream, SerializeMode.Read);
        ar.BeginFramedRegion();
        Assert.False(ar.IsOk);
        Assert.Equal(4, stream.Tell());
        ar.EndFramedRegion();
    }

    /// A Serialize body as every one is written: it holds the interface alone.
    private static void KeepUnread(ISerializer ar, List<byte> unread, ref uint after)
    {
        ar.BeginFramedRegion();
        _ = ar.RawRemainder(unread);
        ar.EndFramedRegion();
        Serialize(ar, ref after);
    }
}
