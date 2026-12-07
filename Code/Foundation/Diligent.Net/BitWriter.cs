using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using static Diligent.Core.Math;

namespace Diligent.Net;

/// Packs values to the BIT rather than the byte.
///
/// Bandwidth is the scarce resource in a game protocol, so the reliability layer, RPC and
/// replication all encode through this rather than through a byte serializer: a bool costs one
/// bit, a length costs one byte, and a position costs whatever precision it actually needs.
///
/// LSB FIRST within a byte: a value's low bit goes to the byte's bit zero. The reader is
/// symmetric, and the only contract between them is the same call sequence.
public sealed class BitWriter
{
    private readonly List<byte> m_bytes = [];

    /// Bits written but not yet whole enough to flush. Fewer than eight between calls.
    private ulong m_scratch;

    private uint m_scratchBits;

    /// The finished buffer, flushing a partial trailing byte with zero padding. Idempotent, so
    /// asking twice does not pad twice.
    public ReadOnlySpan<byte> Data
    {
        get
        {
            Flush();
            return CollectionsMarshal.AsSpan(m_bytes);
        }
    }

    public int ByteCount
    {
        get
        {
            Flush();
            return m_bytes.Count;
        }
    }

    /// Bits written so far, BEFORE any flush padding.
    public int BitCount => (m_bytes.Count * 8) + (int)m_scratchBits;

    /// The low bits of value, up to thirty two.
    public void WriteBits(uint value, uint bits)
    {
        Debug.Assert(bits <= 32);
        if (bits == 0)
        {
            return;
        }

        // A thirty two bit shift is undefined rather than a no-op, so the full width case skips
        // the mask instead of building it.
        uint masked = (bits >= 32) ? value : (value & ((1u << (int)bits) - 1));
        m_scratch |= (ulong)masked << (int)m_scratchBits;
        m_scratchBits += bits;

        while (m_scratchBits >= 8)
        {
            m_bytes.Add((byte)(m_scratch & 0xFF));
            m_scratch >>= 8;
            m_scratchBits -= 8;
        }
    }

    public void WriteBool(bool value) => WriteBits(value ? 1u : 0u, 1);

    public void WriteU8(byte value) => WriteBits(value, 8);

    public void WriteU16(ushort value) => WriteBits(value, 16);

    public void WriteU32(uint value) => WriteBits(value, 32);

    public void WriteU64(ulong value)
    {
        WriteBits((uint)(value & 0xFFFFFFFF), 32);
        WriteBits((uint)(value >> 32), 32);
    }

    public void WriteI32(int value) => WriteU32((uint)value);

    /// The Beef took the float's address and read it as a uint32. BitConverter's reinterpret is
    /// the same operation without the pointer.
    public void WriteFloat(float value) => WriteU32(BitConverter.SingleToUInt32Bits(value));

    public void WriteDouble(double value) => WriteU64(BitConverter.DoubleToUInt64Bits(value));

    /// A variable length unsigned, seven bits to a byte. A small value costs ONE byte, which is
    /// what makes lengths and ids cheap.
    public void WriteVarU32(uint value)
    {
        while (value >= 0x80)
        {
            WriteBits((value & 0x7F) | 0x80, 8);
            value >>= 7;
        }

        WriteBits(value, 8);
    }

    /// Quantises into bits over [min, max], CLAMPED. Lossy on purpose: a position or a rotation
    /// rarely needs a whole float, and this is where most of the bandwidth saving comes from.
    /// Symmetric with ReadFloatRanged of the same three arguments.
    public void WriteFloatRanged(float value, float min, float max, uint bits)
    {
        Debug.Assert((bits >= 1) && (bits <= 32));
        float span = max - min;
        float t = (span > 0.0f) ? Clamp((value - min) / span, 0.0f, 1.0f) : 0.0f;
        uint maxQuantised = (bits >= 32) ? 0xFFFFFFFF : ((1u << (int)bits) - 1);

        // The half rounds to nearest rather than truncating, which halves the worst case error.
        WriteBits((uint)((t * maxQuantised) + 0.5f), bits);
    }

    public void WriteBytes(ReadOnlySpan<byte> data)
    {
        foreach (byte b in data)
        {
            WriteBits(b, 8);
        }
    }

    public void Reset()
    {
        m_bytes.Clear();
        m_scratch = 0;
        m_scratchBits = 0;
    }

    private void Flush()
    {
        if (m_scratchBits > 0)
        {
            m_bytes.Add((byte)(m_scratch & 0xFF));
            m_scratch = 0;
            m_scratchBits = 0;
        }
    }
}
