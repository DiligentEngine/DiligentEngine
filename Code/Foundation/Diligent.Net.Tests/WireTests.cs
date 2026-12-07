using Xunit;

namespace Diligent.Net.Tests;

/// The bit layer: widths, typed helpers, varints, quantisation and overflow safety.
public class WireTests
{
    [Fact]
    public void ArbitraryBitWidthsRoundTripInOrder()
    {
        BitWriter writer = new BitWriter();
        writer.WriteBits(1, 1);
        writer.WriteBits(5, 3);
        writer.WriteBits(0, 4);

        // Ten bits starting at bit eight, so this one spans a byte boundary.
        writer.WriteBits(0x2AA, 10);
        writer.WriteBits(0xFFFFFFFF, 32);

        BitReader reader = new BitReader(writer.Data.ToArray());
        Assert.Equal(1u, reader.ReadBits(1));
        Assert.Equal(5u, reader.ReadBits(3));
        Assert.Equal(0u, reader.ReadBits(4));
        Assert.Equal(0x2AAu, reader.ReadBits(10));
        Assert.Equal(0xFFFFFFFFu, reader.ReadBits(32));
        Assert.True(reader.Ok);
    }

    [Fact]
    public void TheTypedHelpersRoundTrip()
    {
        BitWriter writer = new BitWriter();
        writer.WriteBool(true);
        writer.WriteBool(false);
        writer.WriteU8(0xAB);
        writer.WriteU16(0x1234);
        writer.WriteU32(0xDEADBEEF);
        writer.WriteU64(0x1122334455667788);
        writer.WriteI32(-42);
        writer.WriteFloat(3.14159f);
        writer.WriteDouble(-2.5);

        BitReader reader = new BitReader(writer.Data.ToArray());
        Assert.True(reader.ReadBool());
        Assert.False(reader.ReadBool());
        Assert.Equal(0xAB, reader.ReadU8());
        Assert.Equal(0x1234, reader.ReadU16());
        Assert.Equal(0xDEADBEEFu, reader.ReadU32());
        Assert.Equal(0x1122334455667788ul, reader.ReadU64());
        Assert.Equal(-42, reader.ReadI32());
        Assert.True(Near(reader.ReadFloat(), 3.14159f));
        Assert.Equal(-2.5, reader.ReadDouble());
        Assert.True(reader.Ok);
    }

    [Fact]
    public void AVarintCostsOneByteForASmallValue()
    {
        BitWriter writer = new BitWriter();
        writer.WriteVarU32(0);
        writer.WriteVarU32(127);
        writer.WriteVarU32(128);
        writer.WriteVarU32(300);
        writer.WriteVarU32(0xFFFFFFFF);

        // One, one, two, two and five: the whole point is that a small id is cheap.
        Assert.Equal(11, writer.ByteCount);

        BitReader reader = new BitReader(writer.Data.ToArray());
        Assert.Equal(0u, reader.ReadVarU32());
        Assert.Equal(127u, reader.ReadVarU32());
        Assert.Equal(128u, reader.ReadVarU32());
        Assert.Equal(300u, reader.ReadVarU32());
        Assert.Equal(0xFFFFFFFFu, reader.ReadVarU32());
        Assert.True(reader.Ok);
    }

    [Fact]
    public void QuantisationStaysWithinItsResolutionAndClamps()
    {
        BitWriter writer = new BitWriter();
        writer.WriteFloatRanged(0.0f, -1.0f, 1.0f, 16);
        writer.WriteFloatRanged(0.5f, 0.0f, 1.0f, 16);
        writer.WriteFloatRanged(2.0f, 0.0f, 1.0f, 8);
        writer.WriteFloatRanged(-9.0f, 0.0f, 1.0f, 8);

        BitReader reader = new BitReader(writer.Data.ToArray());
        Assert.True(Near(reader.ReadFloatRanged(-1.0f, 1.0f, 16), 0.0f));
        Assert.True(Near(reader.ReadFloatRanged(0.0f, 1.0f, 16), 0.5f));

        // Out of range in either direction clamps rather than wrapping.
        Assert.True(Near(reader.ReadFloatRanged(0.0f, 1.0f, 8), 1.0f));
        Assert.True(Near(reader.ReadFloatRanged(0.0f, 1.0f, 8), 0.0f));
        Assert.True(reader.Ok);
    }

    [Fact]
    public void BytesRoundTripFromANonAlignedStart()
    {
        byte[] payload = [0x00, 0x7F, 0x80, 0xFF, 0x42, 0x13];

        BitWriter writer = new BitWriter();

        // One bit first, so the byte run is deliberately not byte aligned.
        writer.WriteBool(true);
        writer.WriteBytes(payload);

        BitReader reader = new BitReader(writer.Data.ToArray());
        Assert.True(reader.ReadBool());
        byte[] got = new byte[payload.Length];
        reader.ReadBytes(got);
        for (int i = 0; i < payload.Length; i++)
        {
            Assert.Equal(payload[i], got[i]);
        }

        Assert.True(reader.Ok);
    }

    [Fact]
    public void ReadingPastTheEndDegradesSafely()
    {
        BitWriter writer = new BitWriter();
        writer.WriteU16(0xBEEF);

        BitReader reader = new BitReader(writer.Data.ToArray());
        Assert.Equal(0xBEEF, reader.ReadU16());
        Assert.True(reader.Ok);
        Assert.True(reader.AtEnd);

        _ = reader.ReadU32();

        // Flagged rather than returning whatever was next in memory.
        Assert.False(reader.Ok);
    }

    /// A byte count past what the buffer holds fails the reader and reads as nought. A VarU32
    /// length was taken as is, and a few bytes could ask a peer to allocate 4 GB.
    [Fact]
    public void AByteCountPastTheBufferFailsTheReader()
    {
        BitWriter writer = new BitWriter();
        writer.WriteVarU32(3);
        writer.WriteU8(1);
        writer.WriteU8(2);
        writer.WriteU8(3);
        writer.WriteVarU32(0xFFFFFFF0);
        writer.WriteU8(9);

        BitReader reader = new BitReader(writer.Data.ToArray());

        // Exactly what follows.
        Assert.Equal(3u, reader.ReadByteCount());
        for (int i = 0; i < 3; i++)
        {
            _ = reader.ReadU8();
        }

        Assert.True(reader.Ok);

        // One byte left, not four billion.
        Assert.Equal(0u, reader.ReadByteCount());
        Assert.False(reader.Ok);
    }

    internal static bool Near(float a, float b, float epsilon = 0.001f) =>
        ((a - b) <= epsilon) && ((b - a) <= epsilon);
}
