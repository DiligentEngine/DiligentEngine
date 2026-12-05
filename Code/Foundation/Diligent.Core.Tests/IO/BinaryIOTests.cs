using System;
using Diligent.Core.IO;
using Xunit;
using BinaryReader = Diligent.Core.IO.BinaryReader;
using BinaryWriter = Diligent.Core.IO.BinaryWriter;
using MemoryStream = Diligent.Core.IO.MemoryStream;
using SeekOrigin = System.IO.SeekOrigin;

namespace Diligent.Core.Tests;

public class BinaryIOTests
{
    [Fact]
    public void ValuesAndStringsRoundTrip()
    {
        MemoryStream stream = new MemoryStream();
        {
            BinaryWriter writer = new BinaryWriter(stream);
            Assert.True(writer.Write(-42));
            Assert.True(writer.Write(0xDEADBEEFCAFEUL));
            Assert.True(writer.Write(1.5f));
            Assert.True(writer.Write(true));
            Assert.True(writer.WriteString("hello"));
            Assert.True(writer.WriteString(""));
            Assert.True(writer.IsOk);
        }

        Assert.Equal(0, stream.Seek(0, SeekOrigin.Begin));
        BinaryReader reader = new BinaryReader(stream);

        Assert.True(reader.Read(out int i));
        Assert.True(reader.Read(out ulong u));
        Assert.True(reader.Read(out float f));
        Assert.True(reader.Read(out bool b));
        Assert.True(reader.ReadString(out string text));
        Assert.True(reader.ReadString(out string empty));

        Assert.Equal(-42, i);
        Assert.Equal(0xDEADBEEFCAFEUL, u);
        Assert.Equal(1.5f, f);
        Assert.True(b);
        Assert.Equal("hello", text);
        Assert.Equal("", empty);
        Assert.True(reader.IsOk);
    }

    /// The flag is sticky: once a transfer comes up short it stays not-ok, so a caller can read a
    /// whole record and test once at the end rather than at every field.
    [Fact]
    public void AShortReadSticks()
    {
        MemoryStream stream = new MemoryStream();
        {
            BinaryWriter writer = new BinaryWriter(stream);
            Assert.True(writer.Write(7));
        }

        Assert.Equal(0, stream.Seek(0, SeekOrigin.Begin));
        BinaryReader reader = new BinaryReader(stream);

        Assert.True(reader.Read(out int first));
        Assert.Equal(7, first);
        Assert.True(reader.IsOk);

        // Nothing left, so this comes up short.
        Assert.False(reader.Read(out int second));
        Assert.Equal(0, second);
        Assert.False(reader.IsOk);

        // And it stays not-ok even for a read that could otherwise have succeeded.
        Assert.Equal(0, stream.Seek(0, SeekOrigin.Begin));
        Assert.False(reader.Read(out int third));
        Assert.False(reader.IsOk, "the flag never recovers");
        Assert.Equal(0, third);
    }

    /// The writer's flag sticks the same way. A stream that refuses the write is the only way to
    /// provoke it, since a MemoryStream always accepts.
    [Fact]
    public void AShortWriteSticks()
    {
        RefusingStream stream = new RefusingStream();
        BinaryWriter writer = new BinaryWriter(stream);

        Assert.False(writer.Write(1));
        Assert.False(writer.IsOk);
        Assert.False(writer.Write(2), "still not ok on the next call");
    }

    /// A zero length transfer is not a failure, and must not set the flag.
    [Fact]
    public void EmptyTransfersDoNotSetTheFlag()
    {
        MemoryStream stream = new MemoryStream();
        BinaryWriter writer = new BinaryWriter(stream);
        Assert.True(writer.WriteBytes(ReadOnlySpan<byte>.Empty));
        Assert.True(writer.IsOk);

        BinaryReader reader = new BinaryReader(stream);
        Assert.True(reader.ReadBytes(Span<byte>.Empty));
        Assert.True(reader.IsOk);
    }

    /// A truncated string must not leave half of it in the output: the count says five characters
    /// and only two follow.
    [Fact]
    public void ATruncatedStringLeavesTheOutputEmpty()
    {
        MemoryStream stream = new MemoryStream();
        Assert.True(stream.WriteValue(5u));
        Assert.True(stream.WriteValue((byte)'h'));
        Assert.True(stream.WriteValue((byte)'i'));
        Assert.Equal(0, stream.Seek(0, SeekOrigin.Begin));

        BinaryReader reader = new BinaryReader(stream);
        Assert.False(reader.ReadString(out string text));
        Assert.Equal("", text);
        Assert.False(reader.IsOk);
    }

    /// A count longer than the stream is corrupt, and must be doubted before it is allocated. A
    /// large enough garbage count would otherwise take the process down before the short read was
    /// ever reported.
    [Fact]
    public void AnImpossibleStringLengthIsRefusedBeforeAllocating()
    {
        MemoryStream stream = new MemoryStream();
        Assert.True(stream.WriteValue(0xFFFFFFF0u));
        Assert.True(stream.WriteValue((byte)'x'));
        Assert.Equal(0, stream.Seek(0, SeekOrigin.Begin));

        BinaryReader reader = new BinaryReader(stream);
        Assert.False(reader.ReadString(out string text));
        Assert.False(reader.IsOk);
        Assert.Equal("", text);
    }

    /// Both sides agree on the string encoding: a uint count of bytes, then the bytes. Anything
    /// else and a file written by one would not be readable by the other.
    [Fact]
    public void StringsAreLengthPrefixedInBytes()
    {
        MemoryStream stream = new MemoryStream();
        {
            BinaryWriter writer = new BinaryWriter(stream);
            Assert.True(writer.WriteString("abc"));
        }

        Assert.Equal(4 + 3, stream.Size());
        Assert.Equal(0, stream.Seek(0, SeekOrigin.Begin));

        Assert.True(stream.ReadValue(out uint length));
        Assert.Equal(3u, length);
    }

    /// The count is of UTF-8 BYTES, not of chars, which is the one place a C# string differs from
    /// the Beef's: its own storage is UTF-16, so the writer encodes on the way out and the reader
    /// decodes on the way in, and the bytes on the wire are the same either way.
    [Fact]
    public void AStringPastTheAsciiRangeKeepsItsBytesAndItsCharacters()
    {
        // Three chars: one ASCII byte, two bytes for the e with an acute, three for the CJK one.
        const string Text = "aé中";

        MemoryStream stream = new MemoryStream();
        {
            BinaryWriter writer = new BinaryWriter(stream);
            Assert.True(writer.WriteString(Text));
        }

        Assert.Equal(4 + 6, stream.Size());
        Assert.Equal(0, stream.Seek(0, SeekOrigin.Begin));
        Assert.True(stream.ReadValue(out uint byteCount));
        Assert.Equal(6u, byteCount);

        Assert.Equal(0, stream.Seek(0, SeekOrigin.Begin));
        BinaryReader reader = new BinaryReader(stream);
        Assert.True(reader.ReadString(out string read));
        Assert.Equal(Text, read);
        Assert.Equal(3, read.Length);
    }

    /// A string longer than the encoding buffer that is kept on the stack goes through the rented
    /// one, in both directions, and comes back the same.
    [Fact]
    public void AStringLongerThanTheStackBufferRoundTrips()
    {
        string text = new string('x', 1000) + "é";

        MemoryStream stream = new MemoryStream();
        {
            BinaryWriter writer = new BinaryWriter(stream);
            Assert.True(writer.WriteString(text));
        }

        Assert.Equal(4 + 1002, stream.Size());
        Assert.Equal(0, stream.Seek(0, SeekOrigin.Begin));
        BinaryReader reader = new BinaryReader(stream);
        Assert.True(reader.ReadString(out string read));
        Assert.Equal(text, read);
    }
}
