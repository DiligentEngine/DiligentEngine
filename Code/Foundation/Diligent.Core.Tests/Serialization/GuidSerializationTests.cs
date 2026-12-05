using System;
using Diligent.Core.Serialization;
using Xunit;
using BinaryReader = Diligent.Core.IO.BinaryReader;
using BinaryWriter = Diligent.Core.IO.BinaryWriter;
using MemoryStream = Diligent.Core.IO.MemoryStream;
using SeekOrigin = System.IO.SeekOrigin;
using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Core.Tests;

/// A guid moves as whatever primitive the backend prefers, rather than as a decomposed struct. It
/// is one value everywhere it is used, and it should read as one.
public class GuidSerializationTests
{
    private static readonly Guid Sample = Guid.Parse("2f1b8c74-9a3d-4e51-b6f0-1c2d3e4f5a6b");

    [Fact]
    public void BinaryStoresSixteenRawBytes()
    {
        MemoryStream stream = new MemoryStream();
        Guid value = Sample;
        {
            BinarySerializer writer = new BinarySerializer(stream, SerializeMode.Write);
            Serialize(writer, ref value);
        }

        Assert.Equal(16, stream.Size());

        Assert.Equal(0, stream.Seek(0, SeekOrigin.Begin));
        Guid read = default;
        {
            BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
            Serialize(reader, ref read);
            Assert.True(reader.IsOk);
        }

        Assert.Equal(Sample, read);
    }

    /// The default, which a text backend inherits: readable, and copyable as one value.
    [Fact]
    public void TheDefaultStoresTheCanonicalString()
    {
        MemoryStream stream = new MemoryStream();
        Guid value = Sample;
        {
            StringGuidSerializer writer = new StringGuidSerializer(stream, SerializeMode.Write);
            Serialize(writer, ref value);
        }

        // A uint length prefix and thirty six characters.
        Assert.Equal(4 + 36, stream.Size());

        Assert.Equal(0, stream.Seek(0, SeekOrigin.Begin));
        BinaryReader reader = new BinaryReader(stream);
        Assert.True(reader.ReadString(out string text));
        Assert.Equal("2f1b8c74-9a3d-4e51-b6f0-1c2d3e4f5a6b", text);
    }

    [Fact]
    public void TheDefaultRoundTrips()
    {
        MemoryStream stream = new MemoryStream();
        Guid value = Sample;
        {
            StringGuidSerializer writer = new StringGuidSerializer(stream, SerializeMode.Write);
            Serialize(writer, ref value);
        }

        Assert.Equal(0, stream.Seek(0, SeekOrigin.Begin));
        Guid read = default;
        {
            StringGuidSerializer reader = new StringGuidSerializer(stream, SerializeMode.Read);
            Serialize(reader, ref read);
            Assert.True(reader.IsOk);
        }

        Assert.Equal(Sample, read);
    }

    /// A guid that does not parse is corrupt data, not an empty guid. The value is left alone
    /// rather than zeroed, so a caller that ignores the status does not silently get Guid.Empty
    /// where a real one was meant to be.
    [Fact]
    public void AMalformedGuidFailsRatherThanReadingAsEmpty()
    {
        MemoryStream stream = new MemoryStream();
        {
            BinaryWriter writer = new BinaryWriter(stream);
            Assert.True(writer.WriteString("not-a-guid"));
        }

        Assert.Equal(0, stream.Seek(0, SeekOrigin.Begin));
        Guid value = Sample;
        {
            StringGuidSerializer reader = new StringGuidSerializer(stream, SerializeMode.Read);
            Serialize(reader, ref value);
            Assert.False(reader.IsOk);
            Assert.True(reader.Status.TryGetError(out ErrorCode error));
            Assert.Equal(ErrorCode.InvalidArgument, error);
        }

        Assert.Equal(Sample, value);
    }

    [Fact]
    public void AnEmptyGuidRoundTrips()
    {
        MemoryStream stream = new MemoryStream();
        Guid value = Guid.Empty;
        {
            BinarySerializer writer = new BinarySerializer(stream, SerializeMode.Write);
            Serialize(writer, ref value);
        }

        Assert.Equal(0, stream.Seek(0, SeekOrigin.Begin));
        Guid read = Sample;
        {
            BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
            Serialize(reader, ref read);
        }

        Assert.Equal(Guid.Empty, read);
    }
}
