using System;
using System.Diagnostics;

namespace Diligent.Net;

/// Reads back what BitWriter wrote.
///
/// A read past the end sets an OVERFLOW flag and returns zeros rather than reading whatever is
/// next in memory, so a truncated or hostile packet degrades into a value the caller can reject
/// rather than into garbage it cannot tell from data. Check Ok before acting on anything a packet
/// decoded to.
///
/// The buffer is BORROWED and must outlive the reader. The Beef held a span FIELD, which a C#
/// class cannot do (a ref struct has no place on the heap), so it holds a ReadOnlyMemory over the
/// same bytes: the borrow and its lifetime rule are unchanged.
public sealed class BitReader
{
    private readonly ReadOnlyMemory<byte> m_data;
    private int m_bytePosition;
    private ulong m_scratch;
    private uint m_scratchBits;
    private bool m_overflow;

    public BitReader(ReadOnlyMemory<byte> data) => m_data = data;

    /// Whole bytes left to read.
    public int BytesLeft => (m_data.Length - m_bytePosition) + (int)(m_scratchBits / 8);

    /// False once ANY read ran past the end. Sticky, so one check after decoding a whole packet is
    /// enough.
    public bool Ok => !m_overflow;

    /// Nothing left to read, and nothing overflowed.
    public bool AtEnd => (m_bytePosition >= m_data.Length) && (m_scratchBits == 0);

    public uint ReadBits(uint bits)
    {
        Debug.Assert(bits <= 32);
        if (bits == 0)
        {
            return 0;
        }

        ReadOnlySpan<byte> data = m_data.Span;
        uint result = 0;
        uint got = 0;
        while (got < bits)
        {
            if (m_scratchBits == 0)
            {
                if (m_bytePosition >= data.Length)
                {
                    // Whatever was decoded so far is returned, but Ok is false from here on and
                    // the caller is expected to stop.
                    m_overflow = true;
                    return result;
                }

                m_scratch = data[m_bytePosition];
                m_bytePosition++;
                m_scratchBits = 8;
            }

            uint take = uint.Min(bits - got, m_scratchBits);

            // The mask is built at sixty four bits because the scratch is, and because shifting
            // by a full width is undefined.
            ulong mask = (1ul << (int)take) - 1ul;
            uint chunk = (uint)(m_scratch & mask);
            result |= chunk << (int)got;
            m_scratch >>= (int)take;
            m_scratchBits -= take;
            got += take;
        }

        return result;
    }

    public bool ReadBool() => ReadBits(1) != 0;

    public byte ReadU8() => (byte)ReadBits(8);

    public ushort ReadU16() => (ushort)ReadBits(16);

    public uint ReadU32() => ReadBits(32);

    public ulong ReadU64()
    {
        ulong low = ReadBits(32);
        return low | ((ulong)ReadBits(32) << 32);
    }

    public int ReadI32() => (int)ReadU32();

    public float ReadFloat() => BitConverter.UInt32BitsToSingle(ReadU32());

    public double ReadDouble() => BitConverter.UInt64BitsToDouble(ReadU64());

    public uint ReadVarU32()
    {
        uint value = 0;
        uint shift = 0;
        while (true)
        {
            uint b = ReadBits(8);
            value |= (b & 0x7F) << (int)shift;

            // The shift bound stops a malformed run of continuation bytes from looping forever on
            // a value that cannot fit anyway.
            if (((b & 0x80) == 0) || (shift >= 28))
            {
                break;
            }

            shift += 7;
        }

        return value;
    }

    /// A VarU32 count of the bytes that follow. A count past what the buffer holds fails the
    /// reader (Ok false) and reads as nought, so no caller sizes a buffer from a length the packet
    /// does not carry (a 4 GB one from a few bytes).
    public uint ReadByteCount()
    {
        uint count = ReadVarU32();
        if (!m_overflow && (count > (ulong)BytesLeft))
        {
            m_overflow = true;
        }

        return m_overflow ? 0 : count;
    }

    public float ReadFloatRanged(float min, float max, uint bits)
    {
        Debug.Assert((bits >= 1) && (bits <= 32));
        uint maxQuantised = (bits >= 32) ? 0xFFFFFFFF : ((1u << (int)bits) - 1);
        uint q = ReadBits(bits);
        float t = (maxQuantised > 0) ? ((float)q / maxQuantised) : 0.0f;
        return min + (t * (max - min));
    }

    public void ReadBytes(Span<byte> outData)
    {
        for (int i = 0; i < outData.Length; i++)
        {
            outData[i] = ReadU8();
        }
    }
}
