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

public class BinarySerializerTests
{
    [Fact]
    public void ScalarsRoundTrip()
    {
        MemoryStream stream = new MemoryStream();

        int i = -7;
        ulong u = 0xFEEDFACEUL;
        float f = 0.25f;
        bool b = true;
        {
            BinarySerializer writer = new BinarySerializer(stream, SerializeMode.Write);
            Assert.Equal(SerializeMode.Write, writer.Mode);
            Assert.True(writer.IsWriting && !writer.IsReading);
            Serialize(writer, ref i);
            Serialize(writer, ref u);
            Serialize(writer, ref f);
            Serialize(writer, ref b);
            Assert.True(writer.IsOk);
        }

        Assert.Equal(0, stream.Seek(0, SeekOrigin.Begin));
        int i2 = 0;
        ulong u2 = 0;
        float f2 = 0;
        bool b2 = false;
        {
            BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
            Serialize(reader, ref i2);
            Serialize(reader, ref u2);
            Serialize(reader, ref f2);
            Serialize(reader, ref b2);
            Assert.True(reader.IsOk);
        }

        Assert.Equal(-7, i2);
        Assert.Equal(0xFEEDFACEUL, u2);
        Assert.Equal(0.25f, f2);
        Assert.True(b2);
    }

    /// nint is pointer sized, so it is stored at a fixed width. A file written by one target has
    /// to be readable by another, which a native-width store would break. (This is the Beef's
    /// `int`.)
    [Fact]
    public void PointerSizedIntegersAreStoredAtAFixedWidth()
    {
        MemoryStream stream = new MemoryStream();
        // `unchecked` because nint is 32 bits on a 32-bit target, where this value would not
        // fit; every target this engine builds for is 64-bit, and the point of the test is that
        // the STORED width is eight bytes whatever the target is.
        nint value = unchecked((nint)(-1234567890123L));
        {
            BinarySerializer writer = new BinarySerializer(stream, SerializeMode.Write);
            Serialize(writer, ref value);
        }

        Assert.Equal(8, stream.Size());

        Assert.Equal(0, stream.Seek(0, SeekOrigin.Begin));
        nint read = 0;
        {
            BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
            Serialize(reader, ref read);
        }

        Assert.Equal(unchecked((nint)(-1234567890123L)), read);
    }

    /// Names carry nothing in a positional format, so keying a field must not change a single
    /// byte. If it did, a body could not key uniformly for both backends.
    [Fact]
    public void KeysCostNothingInBinary()
    {
        MemoryStream bare = new MemoryStream();
        int a = 5;
        {
            BinarySerializer writer = new BinarySerializer(bare, SerializeMode.Write);
            Serialize(writer, ref a);
        }

        MemoryStream keyed = new MemoryStream();
        int b = 5;
        {
            BinarySerializer writer = new BinarySerializer(keyed, SerializeMode.Write);
            writer.BeginObject();
            writer.Key("value");
            Serialize(writer, ref b);
            writer.EndObject();
        }

        Assert.Equal(bare.Size(), keyed.Size());
        Assert.Equal(bare.Bytes[0], keyed.Bytes[0]);
    }

    [Fact]
    public void TextAndBlobRoundTrip()
    {
        MemoryStream stream = new MemoryStream();
        byte[] payload = [9, 8, 7, 6];
        {
            BinarySerializer writer = new BinarySerializer(stream, SerializeMode.Write);
            string hello = "hello";
            writer.Text(ref hello);
            writer.Blob(payload);
        }

        Assert.Equal(0, stream.Seek(0, SeekOrigin.Begin));
        string text = string.Empty;
        byte[] readBack = new byte[4];
        {
            BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
            reader.Text(ref text);
            reader.Blob(readBack);
            Assert.True(reader.IsOk);
        }

        Assert.Equal("hello", text);
        Assert.Equal(payload, readBack);
    }

    [Fact]
    public void ListsRoundTrip()
    {
        MemoryStream stream = new MemoryStream();
        List<int> source = [3, 1, 4, 1, 5];
        {
            BinarySerializer writer = new BinarySerializer(stream, SerializeMode.Write);
            SerializeList(writer, source);
        }

        Assert.Equal(0, stream.Seek(0, SeekOrigin.Begin));

        // Pre-populated, to prove reading replaces rather than appends.
        List<int> target = [99];
        {
            BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
            SerializeList(reader, target);
        }

        Assert.Equal(source, target);
    }

    /// A short read sets the status and it stays set, so a caller checks once at the end rather
    /// than after every field.
    [Fact]
    public void AShortReadFailsTheSerializerAndSticks()
    {
        MemoryStream stream = new MemoryStream();
        int value = 1;
        {
            BinarySerializer writer = new BinarySerializer(stream, SerializeMode.Write);
            Serialize(writer, ref value);
        }

        Assert.Equal(0, stream.Seek(0, SeekOrigin.Begin));
        BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
        int first = 0;
        Serialize(reader, ref first);
        Assert.True(reader.IsOk);

        int second = 0;
        Serialize(reader, ref second);
        Assert.False(reader.IsOk, "nothing was left to read");
        Assert.True(reader.Status.TryGetError(out ErrorCode error));
        Assert.Equal(ErrorCode.Internal, error);

        // Rewinding does not clear it: the payload is already known to be bad.
        Assert.Equal(0, stream.Seek(0, SeekOrigin.Begin));
        int third = 0;
        Serialize(reader, ref third);
        Assert.False(reader.IsOk);
    }

    /// A record read in another layout than it was written in hands the reader a garbage count.
    /// It used to reserve it and read past the end once per element (a cooked script from before
    /// a field was added held the editor for minutes).
    [Fact]
    public void ACountLongerThanTheDataLeftFailsAtOnce()
    {
        MemoryStream stream = new MemoryStream();
        {
            BinaryWriter writer = new BinaryWriter(stream);
            _ = writer.Write(0x7FFFFFFFu);
            _ = writer.WriteString("abcdefgh");
        }

        Assert.Equal(0, stream.Seek(0, SeekOrigin.Begin));

        CountingStream counted = new CountingStream(stream);
        BinarySerializer loader = new BinarySerializer(counted, SerializeMode.Read);
        List<string> words = [];
        SerializeList(loader, words);
        Assert.False(loader.IsOk);
        Assert.Empty(words);
        Assert.Equal(1, counted.Reads);

        // A scalar list's bulk read is refused the same way, before it sizes anything.
        Assert.Equal(0, stream.Seek(0, SeekOrigin.Begin));
        BinarySerializer bulk = new BinarySerializer(stream, SerializeMode.Read);
        List<uint> values = [];
        SerializeList(bulk, values);
        Assert.False(bulk.IsOk);
        Assert.Empty(values);
    }

    [Fact]
    public void AStringLongerThanTheDataLeftFailsAtOnce()
    {
        MemoryStream stream = new MemoryStream();
        {
            BinaryWriter writer = new BinaryWriter(stream);
            _ = writer.Write(1000000u);
            _ = writer.WriteBytes([(byte)'a', (byte)'b', (byte)'c']);
        }

        Assert.Equal(0, stream.Seek(0, SeekOrigin.Begin));

        CountingStream counted = new CountingStream(stream);
        BinarySerializer loader = new BinarySerializer(counted, SerializeMode.Read);
        string text = string.Empty;
        Serialize(loader, ref text);
        Assert.False(loader.IsOk);
        Assert.Equal(string.Empty, text);
        Assert.Equal(1, counted.Reads);
    }

    [Fact]
    public void AListStopsAtItsFirstElementThatFailsToRead()
    {
        MemoryStream stream = new MemoryStream();
        {
            BinaryWriter writer = new BinaryWriter(stream);

            // Small enough to pass unasked; only one element follows.
            _ = writer.Write(4000u);
            _ = writer.WriteString("only");
        }

        Assert.Equal(0, stream.Seek(0, SeekOrigin.Begin));

        CountingStream counted = new CountingStream(stream);
        BinarySerializer loader = new BinarySerializer(counted, SerializeMode.Read);
        List<string> words = [];
        SerializeList(loader, words);
        Assert.False(loader.IsOk);
        Assert.Equal("only", Assert.Single(words));

        // A failed reader reads nothing more and hands back zero.
        int readsAtFailure = counted.Reads;
        uint after = 7;
        Serialize(loader, ref after);
        Assert.Equal(0u, after);
        Assert.Equal(readsAtFailure, counted.Reads);
        Assert.True(readsAtFailure < 16);
    }

    /// FailPayload is for the invariant a positional format cannot express, and it lands in the
    /// same status a short read does.
    [Fact]
    public void FailPayloadIsReportedLikeAnyOtherFailure()
    {
        MemoryStream stream = new MemoryStream();
        BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
        Assert.True(reader.IsPayloadOk);

        reader.FailPayload(ErrorCode.InvalidArgument);
        Assert.False(reader.IsPayloadOk);
        Assert.True(reader.Status.TryGetError(out ErrorCode first));
        Assert.Equal(ErrorCode.InvalidArgument, first);

        // First failure wins; a later one does not overwrite the cause.
        reader.FailPayload(ErrorCode.OutOfRange);
        Assert.True(reader.Status.TryGetError(out ErrorCode still));
        Assert.Equal(ErrorCode.InvalidArgument, still);
    }

    [Fact]
    public void BinaryIsNotSelfDescribing()
    {
        MemoryStream stream = new MemoryStream();
        BinarySerializer writer = new BinarySerializer(stream, SerializeMode.Write);
        Assert.False(writer.IsSelfDescribing, "a positional format needs explicit framing");
    }

    /// A list of scalars moves as ONE blob, and the bytes are exactly what the per element loop
    /// wrote: the count, then the elements packed.
    ///
    /// The size assertion is what makes this a format test rather than a round trip: if the bulk
    /// path ever wrote a length prefix of its own, or padded, the stream would grow.
    [Fact]
    public void AScalarListMovesAsOneBlobAndKeepsItsBytes()
    {
        List<float> values = [];
        for (int i = 0; i < 64; i++)
        {
            values.Add(i * 1.5f);
        }

        MemoryStream stream = new MemoryStream();
        {
            BinarySerializer writer = new BinarySerializer(stream, SerializeMode.Write);
            Assert.True(writer.BulkScalarArrays, "the binary backend takes the bulk path");
            writer.Key("values");
            SerializeList(writer, values);
            Assert.True(writer.IsOk);
        }

        // The count, then 64 floats, and nothing else.
        Assert.Equal(sizeof(uint) + (64 * sizeof(float)), stream.Size());

        _ = stream.Seek(0, SeekOrigin.Begin);
        List<float> back = [];
        BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
        reader.Key("values");
        SerializeList(reader, back);
        Assert.True(reader.IsOk);
        Assert.Equal(values, back);
    }

    /// A byte read straight into a bool is not a bool's value past 0 and 1, and a matrix stored
    /// with more than 16 elements was read 16 in, leaving the rest to be misread as what came
    /// after.
    [Fact]
    public void ABoolByteOtherThan0Or1AndAMatrixOfAnotherCountAreRefused()
    {
        {
            MemoryStream stream = new MemoryStream();
            _ = stream.Write([(byte)7]);
            _ = stream.Seek(0, SeekOrigin.Begin);
            BinarySerializer loader = new BinarySerializer(stream, SerializeMode.Read);
            bool flag = true;
            Serialize(loader, ref flag);
            Assert.False(loader.IsOk);
            Assert.False(flag);
        }

        {
            MemoryStream stream = new MemoryStream();
            {
                BinarySerializer saver = new BinarySerializer(stream, SerializeMode.Write);
                List<float> eighteen = [];
                for (int i = 0; i < 18; i++)
                {
                    eighteen.Add(i);
                }

                // A count and 18 floats, as a matrix would be framed.
                SerializeList(saver, eighteen);
            }

            _ = stream.Seek(0, SeekOrigin.Begin);
            BinarySerializer loader = new BinarySerializer(stream, SerializeMode.Read);
            Float4x4 m = Float4x4.Identity();
            Serialize(loader, ref m);
            Assert.False(loader.IsOk);
        }

        {
            // And a real matrix still round-trips.
            MemoryStream stream = new MemoryStream();
            Float4x4 original = Float4x4.Identity();
            original.M[3][0] = 5.0f;
            {
                BinarySerializer saver = new BinarySerializer(stream, SerializeMode.Write);
                Serialize(saver, ref original);
            }

            _ = stream.Seek(0, SeekOrigin.Begin);
            BinarySerializer loader = new BinarySerializer(stream, SerializeMode.Read);
            Float4x4 read = Float4x4.Identity();
            Serialize(loader, ref read);
            Assert.True(loader.IsOk);
            Assert.Equal(5.0f, read.M[3][0]);
        }
    }

    /// The count is bounded by the bytes left, an element taking at least one, but the reserve
    /// took count times the element's size: 200,000 bytes left let a count of 200,000 matrices ask
    /// for 12.8 MB before the first element failed to read.
    [Fact]
    public void AMisreadCountDoesNotReserveThatManyLargeElements()
    {
        const uint Count = 200000;
        MemoryStream stream = new MemoryStream();
        {
            BinaryWriter writer = new BinaryWriter(stream);
            _ = writer.Write(Count);
            _ = writer.WriteBytes(new byte[Count]);
        }

        Assert.Equal(0, stream.Seek(0, SeekOrigin.Begin));
        BinarySerializer loader = new BinarySerializer(stream, SerializeMode.Read);
        List<Float4x4> matrices = [];
        SerializeList(loader, matrices);
        Assert.False(loader.IsOk, "200,000 bytes do not hold 200,000 matrices");
        Assert.True(matrices.Capacity < (int)Count / 4, $"reserved {matrices.Capacity}");
    }
}
