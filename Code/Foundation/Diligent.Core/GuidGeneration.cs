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
