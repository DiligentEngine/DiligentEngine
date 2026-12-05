using System;
using System.Text;

namespace Diligent.Core;

/// The engine's hashes.
///
/// The framework's own GetHashCode is fine for a dictionary within one run, and is randomised
/// per process on purpose. These are for values that OUTLIVE a run: a type id in a saved file,
/// a string identity compared across a network. They are fixed algorithms with fixed constants,
/// and changing either is a format change.
[NoAlloc]
public static class Hashing
{
    public const ulong FnvOffsetBasis = 14695981039346656037UL;
    public const ulong FnvPrime = 1099511628211UL;

    /// FNV-1a over raw bytes.
    ///
    /// The seed is exposed so a caller can chain: hashing part two with part one's result gives
    /// the same answer as hashing the whole.
    public static ulong HashBytes(ReadOnlySpan<byte> data, ulong seed = FnvOffsetBasis)
    {
        ulong hash = seed;
        for (int i = 0; i < data.Length; i++)
        {
            hash ^= data[i];

            // unchecked because FNV RELIES on the multiply wrapping. The default in C# is
            // unchecked, but saying so here keeps the hash independent of
            // CheckForOverflowUnderflow: otherwise a build property would silently take every
            // hash in the process down.
            unchecked
            {
                hash *= FnvPrime;
            }
        }

        return hash;
    }

    /// FNV-1a over text's UTF-8 bytes. The same function as <see cref="HashBytes"/> over the same
    /// bytes, so a text hash and a byte hash of the same content agree.
    ///
    /// The transcode is the whole point, and it is where the Beef does not translate directly.
    /// Beef's String is UTF-8, so its loop could hash each char8 as a byte. C# strings are
    /// UTF-16, so hashing each char's low byte would agree with the Beef for ASCII and silently
    /// disagree for everything else, which would change saved type ids rather than fail a test.
    /// Runes are decoded and encoded one at a time: exact, and it allocates nothing.
    public static ulong HashText(ReadOnlySpan<char> text, ulong seed = FnvOffsetBasis)
    {
        ulong hash = seed;
        Span<byte> utf8 = stackalloc byte[4];
        ReadOnlySpan<char> remaining = text;

        while (!remaining.IsEmpty)
        {
            // Invalid UTF-16 (a lone surrogate) decodes to the replacement character, which is
            // what encoding the whole string would also produce.
            System.Buffers.OperationStatus status =
                Rune.DecodeFromUtf16(remaining, out Rune rune, out int charsConsumed);
            if (status != System.Buffers.OperationStatus.Done)
            {
                rune = Rune.ReplacementChar;
            }

            int written = rune.EncodeToUtf8(utf8);
            hash = HashBytes(utf8[..written], hash);
            remaining = remaining[charsConsumed..];
        }

        return hash;
    }

    /// The splitmix64 finaliser.
    ///
    /// For keys that are already integers. Sequential ids hash to sequential buckets without it,
    /// which turns a hash table into a linked list exactly when it is fullest.
    public static ulong HashInteger(ulong value)
    {
        unchecked
        {
            ulong x = value;
            x ^= x >> 33;
            x *= 0xff51afd7ed558ccdUL;
            x ^= x >> 33;
            x *= 0xc4ceb9fe1a85ec53UL;
            x ^= x >> 33;
            return x;
        }
    }
}
