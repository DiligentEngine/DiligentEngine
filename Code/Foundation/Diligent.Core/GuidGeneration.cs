using System;
using System.Buffers.Binary;

namespace Diligent.Core;

/// Generating a Guid from a CALLER OWNED random source, or from the OS.
///
/// A scene owns its generator so a run that starts from the same seed produces the same ids,
/// which is what makes a generated world reproducible and a test repeatable. A secret (a token)
/// is the opposite case: nobody may predict or replay it, so it comes from the OS.
///
/// The Beef was an `extension Guid`, so these read as Guid.Generate at the call site. C# cannot
/// add a static member to another type, so they are named here instead. C# 14's extension members
/// could restore the original call shape; this does not depend on them.
public static class GuidGeneration
{
    /// An RFC 4122 version 4 Guid drawn from <paramref name="rng"/>.
    public static Guid Generate(ref Random rng) => Tagged(rng.NextU64(), rng.NextU64());

    /// An RFC 4122 version 4 Guid from OS entropy: one nobody can predict or replay (a secret, a
    /// token), never for an id that must reproduce from a seed. False when the OS refused
    /// entropy; <paramref name="generated"/> is default then.
    public static bool TryGenerateFromSystemEntropy(out Guid generated)
    {
        generated = default;

        Span<byte> words = stackalloc byte[16];
        if (!SystemEntropy.Fill(words))
        {
            return false;
        }

        generated = Tagged(
            BinaryPrimitives.ReadUInt64LittleEndian(words),
            BinaryPrimitives.ReadUInt64LittleEndian(words[8..]));
        return true;
    }

    /// A name's Guid within <paramref name="space"/> (RFC 9562's name-based form over SHA-256,
    /// version 8): the same space and name give the same id on every machine and in either engine,
    /// so a thing named by another id (a prefab member within its instance) has an id without
    /// anyone storing one.
    public static Guid FromName(Guid space, ReadOnlySpan<byte> name)
    {
        Span<byte> prefix = stackalloc byte[16];
        _ = space.TryWriteBytes(prefix, bigEndian: true, out _);
        Sha256 hash = new Sha256();
        hash.Update(prefix);
        hash.Update(name);
        Sha256Digest digest = hash.Finish();
        Span<byte> bytes = stackalloc byte[16];
        for (int i = 0; i < 16; i++)
        {
            bytes[i] = digest[i];
        }

        bytes[6] = (byte)((bytes[6] & 0x0F) | 0x80);
        bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80);
        return new Guid(bytes, bigEndian: true);
    }

    /// The Guid of <paramref name="name"/>, itself a Guid, within <paramref name="space"/>: its 16
    /// bytes in RFC order are the name.
    public static Guid FromName(Guid space, Guid name)
    {
        Span<byte> bytes = stackalloc byte[16];
        _ = name.TryWriteBytes(bytes, bigEndian: true, out _);
        return FromName(space, bytes);
    }

    /// The version (4) and variant (RFC 4122, 10xx) bits over 128 random bits.
    ///
    /// Written big endian and read back big endian, which is the byte order RFC 4122 numbers its
    /// fields in. The Beef reached the same layout through Guid's field-wise constructor; going
    /// through bytes says where the version nibble lands without the reader having to work out
    /// how the fields are stored.
    private static Guid Tagged(ulong highBits, ulong lowBits)
    {
        ulong high = (highBits & 0xFFFFFFFFFFFF0FFFUL) | 0x0000000000004000UL;
        ulong low = (lowBits & 0x3FFFFFFFFFFFFFFFUL) | 0x8000000000000000UL;

        Span<byte> bytes = stackalloc byte[16];
        BinaryPrimitives.WriteUInt64BigEndian(bytes, high);
        BinaryPrimitives.WriteUInt64BigEndian(bytes[8..], low);
        return new Guid(bytes, bigEndian: true);
    }
}
