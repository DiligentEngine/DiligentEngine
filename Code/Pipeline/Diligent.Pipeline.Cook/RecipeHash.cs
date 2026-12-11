using System;
using Diligent.Core;
using Diligent.Core.IO;

namespace Diligent.Pipeline.Cook;

/// Folding a recipe's parts into one number.
public static class RecipeHash
{
    private const int ChunkSize = 64 * 1024;

    /// An ORDERED fold: every field is tagged, so two of them swapping places, or one moving by an
    /// offset, cannot cancel out. A commutative sum over the same parts would call two different
    /// recipes equal and never re-cook the second one.
    public static ulong Fold(ulong seed, ulong tag, ulong value)
    {
        Span<byte> bytes = stackalloc byte[sizeof(ulong)];
        ulong h = seed;
        System.Buffers.Binary.BinaryPrimitives.WriteUInt64LittleEndian(bytes, tag);
        h = Hashing.HashBytes(bytes, h);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt64LittleEndian(bytes, value);
        return Hashing.HashBytes(bytes, h);
    }

    /// Every byte of a stream, in sixty four kilobyte bites.
    public static ulong HashStream(IStream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);

        byte[] chunk = new byte[ChunkSize];
        ulong h = Hashing.HashBytes(default);
        while (true)
        {
            int read = stream.Read(chunk);
            if (read <= 0)
            {
                break;
            }

            h = Hashing.HashBytes(chunk.AsSpan(0, read), h);
        }

        return h;
    }
}
