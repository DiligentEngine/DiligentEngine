using System;
using System.Numerics;

namespace Diligent.Core;

/// A SHA-256 digest: 32 bytes.
///
/// Held as four big endian words rather than a byte array, so the digest is a value that compares
/// in four instructions and carries no allocation.
public readonly struct Sha256Digest : IEquatable<Sha256Digest>, ISpanFormattable
{
    /// A digest is 32 bytes, and its hex form is 64 characters.
    public const int Size = 32;

    /// The length of <see cref="ToString()"/>, for a caller that wants a stack buffer.
    public const int HexLength = Size * 2;

    private readonly ulong m_word0;
    private readonly ulong m_word1;
    private readonly ulong m_word2;
    private readonly ulong m_word3;

    private Sha256Digest(ulong word0, ulong word1, ulong word2, ulong word3)
    {
        m_word0 = word0;
        m_word1 = word1;
        m_word2 = word2;
        m_word3 = word3;
    }

    /// Reads a digest from its 32 bytes, in the order a digest is published and stored.
    public static Sha256Digest FromBytes(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length != Size)
        {
            throw new ArgumentException($"A SHA-256 digest is {Size} bytes.", nameof(bytes));
        }

        return new Sha256Digest(
            System.Buffers.Binary.BinaryPrimitives.ReadUInt64BigEndian(bytes),
            System.Buffers.Binary.BinaryPrimitives.ReadUInt64BigEndian(bytes[8..]),
            System.Buffers.Binary.BinaryPrimitives.ReadUInt64BigEndian(bytes[16..]),
            System.Buffers.Binary.BinaryPrimitives.ReadUInt64BigEndian(bytes[24..]));
    }

    /// Writes the 32 bytes, in the same order <see cref="FromBytes"/> reads them.
    public void CopyTo(Span<byte> destination)
    {
        if (destination.Length < Size)
        {
            throw new ArgumentException($"A SHA-256 digest needs {Size} bytes.", nameof(destination));
        }

        System.Buffers.Binary.BinaryPrimitives.WriteUInt64BigEndian(destination, m_word0);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt64BigEndian(destination[8..], m_word1);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt64BigEndian(destination[16..], m_word2);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt64BigEndian(destination[24..], m_word3);
    }

    public byte this[int index]
    {
        get
        {
            if ((uint)index >= Size)
            {
                throw new ArgumentOutOfRangeException(nameof(index));
            }

            ulong word = (index >> 3) switch
            {
                0 => m_word0,
                1 => m_word1,
                2 => m_word2,
                _ => m_word3,
            };

            return (byte)(word >> (56 - (8 * (index & 7))));
        }
    }

    /// Its 64 lowercase hex digits, as published digests are written.
    ///
    /// The Beef appended into a caller's String. This is a formattable value instead, so an
    /// interpolated string handler writes it straight into a caller's buffer.
    public bool TryFormat(
        Span<char> destination,
        out int charsWritten,
        ReadOnlySpan<char> format = default,
        IFormatProvider? provider = null)
    {
        const string Digits = "0123456789abcdef";

        if (destination.Length < HexLength)
        {
            charsWritten = 0;
            return false;
        }

        for (int i = 0; i < Size; i++)
        {
            byte b = this[i];
            destination[i * 2] = Digits[b >> 4];
            destination[(i * 2) + 1] = Digits[b & 0x0F];
        }

        charsWritten = HexLength;
        return true;
    }

    public string ToString(string? format, IFormatProvider? formatProvider)
    {
        Span<char> hex = stackalloc char[HexLength];
        bool formatted = TryFormat(hex, out int written, format, formatProvider);
        System.Diagnostics.Debug.Assert(formatted && written == HexLength, "HexLength is wrong.");
        return new string(hex);
    }

    public override string ToString() => ToString(null, null);

    public bool Equals(Sha256Digest other) =>
        m_word0 == other.m_word0
        && m_word1 == other.m_word1
        && m_word2 == other.m_word2
        && m_word3 == other.m_word3;

    public override bool Equals(object? obj) => obj is Sha256Digest other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(m_word0, m_word1, m_word2, m_word3);

    public static bool operator ==(Sha256Digest a, Sha256Digest b) => a.Equals(b);

    public static bool operator !=(Sha256Digest a, Sha256Digest b) => !a.Equals(b);
}

/// SHA-256 (FIPS 180-4) over bytes given in any number of pieces: Update with each, then Finish
/// once. For checking a download against the digest its publisher gives (a release's
/// samples.json), hashing each piece as it arrives, and the networking's handshake. Not for
/// passwords or keys: the TLS backend has the crypto for those.
///
/// The compression function is this type's own, not the framework's: the framework's is the
/// platform's cryptography, which on a phone's runtime (linux-bionic) is an OpenSSL the phone does
/// not have, so a hash there would abort.
public sealed class Sha256
{
    private static readonly uint[] s_rounds =
    [
        0x428a2f98, 0x71374491, 0xb5c0fbcf, 0xe9b5dba5, 0x3956c25b, 0x59f111f1, 0x923f82a4, 0xab1c5ed5,
        0xd807aa98, 0x12835b01, 0x243185be, 0x550c7dc3, 0x72be5d74, 0x80deb1fe, 0x9bdc06a7, 0xc19bf174,
        0xe49b69c1, 0xefbe4786, 0x0fc19dc6, 0x240ca1cc, 0x2de92c6f, 0x4a7484aa, 0x5cb0a9dc, 0x76f988da,
        0x983e5152, 0xa831c66d, 0xb00327c8, 0xbf597fc7, 0xc6e00bf3, 0xd5a79147, 0x06ca6351, 0x14292967,
        0x27b70a85, 0x2e1b2138, 0x4d2c6dfc, 0x53380d13, 0x650a7354, 0x766a0abb, 0x81c2c92e, 0x92722c85,
        0xa2bfe8a1, 0xa81a664b, 0xc24b8b70, 0xc76c51a3, 0xd192e819, 0xd6990624, 0xf40e3585, 0x106aa070,
        0x19a4c116, 0x1e376c08, 0x2748774c, 0x34b0bcb5, 0x391c0cb3, 0x4ed8aa4a, 0x5b9cca4f, 0x682e6ff3,
        0x748f82ee, 0x78a5636f, 0x84c87814, 0x8cc70208, 0x90befffa, 0xa4506ceb, 0xbef9a3f7, 0xc67178f2,
    ];

    private readonly uint[] m_state =
    [
        0x6a09e667, 0xbb67ae85, 0x3c6ef372, 0xa54ff53a, 0x510e527f, 0x9b05688c, 0x1f83d9ab, 0x5be0cd19,
    ];

    private readonly byte[] m_block = new byte[64];

    /// Bytes waiting in m_block.
    private int m_used;

    /// Bytes given in all.
    private ulong m_length;

    public void Update(ReadOnlySpan<byte> bytes)
    {
        m_length += (ulong)bytes.Length;
        while (bytes.Length > 0)
        {
            int take = Math.Min(64 - m_used, bytes.Length);
            bytes[..take].CopyTo(m_block.AsSpan(m_used));
            m_used += take;
            bytes = bytes[take..];
            if (m_used == 64)
            {
                Compress();
                m_used = 0;
            }
        }
    }

    /// The digest of everything given. The hash is spent after this; make a new one to go on.
    public Sha256Digest Finish()
    {
        ulong bits = m_length * 8;
        m_block[m_used++] = 0x80;
        if (m_used > 56)
        {
            m_block.AsSpan(m_used).Clear();
            Compress();
            m_used = 0;
        }

        m_block.AsSpan(m_used, 56 - m_used).Clear();
        System.Buffers.Binary.BinaryPrimitives.WriteUInt64BigEndian(m_block.AsSpan(56), bits);
        Compress();

        Span<byte> digest = stackalloc byte[Sha256Digest.Size];
        for (int i = 0; i < 8; i++)
        {
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(digest[(i * 4)..], m_state[i]);
        }

        return Sha256Digest.FromBytes(digest);
    }

    /// The digest of <paramref name="bytes"/> in one call.
    public static Sha256Digest Of(ReadOnlySpan<byte> bytes)
    {
        Sha256 hash = new Sha256();
        hash.Update(bytes);
        return hash.Finish();
    }

    private void Compress()
    {
        Span<uint> w = stackalloc uint[64];
        for (int i = 0; i < 16; i++)
        {
            w[i] = System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(m_block.AsSpan(i * 4));
        }

        for (int i = 16; i < 64; i++)
        {
            uint s0 = BitOperations.RotateRight(w[i - 15], 7) ^ BitOperations.RotateRight(w[i - 15], 18)
                ^ (w[i - 15] >> 3);
            uint s1 = BitOperations.RotateRight(w[i - 2], 17) ^ BitOperations.RotateRight(w[i - 2], 19)
                ^ (w[i - 2] >> 10);
            w[i] = w[i - 16] + s0 + w[i - 7] + s1;
        }

        uint a = m_state[0];
        uint b = m_state[1];
        uint c = m_state[2];
        uint d = m_state[3];
        uint e = m_state[4];
        uint f = m_state[5];
        uint g = m_state[6];
        uint h = m_state[7];
        for (int i = 0; i < 64; i++)
        {
            uint s1 = BitOperations.RotateRight(e, 6) ^ BitOperations.RotateRight(e, 11)
                ^ BitOperations.RotateRight(e, 25);
            uint choose = (e & f) ^ (~e & g);
            uint t1 = h + s1 + choose + s_rounds[i] + w[i];
            uint s0 = BitOperations.RotateRight(a, 2) ^ BitOperations.RotateRight(a, 13)
                ^ BitOperations.RotateRight(a, 22);
            uint majority = (a & b) ^ (a & c) ^ (b & c);
            uint t2 = s0 + majority;
            h = g;
            g = f;
            f = e;
            e = d + t1;
            d = c;
            c = b;
            b = a;
            a = t1 + t2;
        }

        m_state[0] += a;
        m_state[1] += b;
        m_state[2] += c;
        m_state[3] += d;
        m_state[4] += e;
        m_state[5] += f;
        m_state[6] += g;
        m_state[7] += h;
    }
}
