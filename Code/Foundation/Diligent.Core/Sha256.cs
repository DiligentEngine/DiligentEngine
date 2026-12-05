using System;
using System.Security.Cryptography;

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
/// samples.json), hashing each piece as it arrives. Not for passwords or keys: the TLS backend
/// has the crypto for those.
///
/// The Beef implemented the compression function itself, because Beef has no crypto library. Here
/// it is the framework's, which is hardware accelerated and audited; the shape of the type is
/// kept so its callers read the same. The one change a caller sees is that this holds an
/// unmanaged hash object and so is disposable.
public sealed class Sha256 : IDisposable
{
    private readonly IncrementalHash m_hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

    public void Update(ReadOnlySpan<byte> bytes) => m_hash.AppendData(bytes);

    /// The digest of everything given. The hash is spent after this; make a new one to go on.
    public Sha256Digest Finish()
    {
        Span<byte> digest = stackalloc byte[Sha256Digest.Size];
        if (!m_hash.TryGetHashAndReset(digest, out int written) || written != Sha256Digest.Size)
        {
            throw new InvalidOperationException("SHA-256 produced the wrong number of bytes.");
        }

        return Sha256Digest.FromBytes(digest);
    }

    /// The digest of <paramref name="bytes"/> in one call.
    public static Sha256Digest Of(ReadOnlySpan<byte> bytes)
    {
        Span<byte> digest = stackalloc byte[Sha256Digest.Size];
        SHA256.HashData(bytes, digest);
        return Sha256Digest.FromBytes(digest);
    }

    public void Dispose() => m_hash.Dispose();
}
