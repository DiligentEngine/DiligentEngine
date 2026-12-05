using System;
using System.Buffers.Binary;

namespace Diligent.Core;

/// PCG32: a seedable generator with a reproducible stream.
///
/// Deterministic on purpose. A replay, a seeded test, and a procedural level all need the same
/// seed to give the same sequence on every platform and every run, which a system generator does
/// not promise. The constants are PCG's and the stream must not be changed: content generated
/// from a seed today has to come out the same next year.
///
/// This shadows System.Random, keeping the Beef's name. Inside the engine that is free: name
/// lookup searches the enclosing namespaces before any using directive, so a bare Random anywhere
/// under Diligent resolves to this one.
///
/// OUTSIDE the engine's namespaces it does not. A file that is not under Diligent and writes both
/// `using System;` and `using Diligent.Core;` gets CS0104, ambiguous reference, because then both
/// names arrive by directive and neither wins. Game code and samples are exactly that case, and
/// they need `using Random = Diligent.Core.Random;` or the full name. Measured with a NativeAOT
/// probe, not assumed.
[NoAlloc]
public struct Random
{
    private ulong m_state;
    private readonly ulong m_inc;

    public Random()
        : this(0x853c49e6748fea9bUL, 0xda3e39cb94b95bdbUL)
    {
    }

    /// The sequence selects one of PCG's independent streams, so two generators seeded the same
    /// but sequenced differently do not walk in step.
    public Random(ulong seed, ulong sequence = 0xda3e39cb94b95bdbUL)
    {
        m_state = 0;

        // Always odd, which is what makes the increment coprime with the modulus and gives the
        // stream its full period.
        m_inc = (sequence << 1) | 1;
        NextU32();
        unchecked
        {
            m_state += seed;
        }

        NextU32();
    }

    /// A generator no other shares: its seed and its stream drawn from the system's entropy. For
    /// ids that must not collide with ones minted elsewhere (another session, another branch),
    /// never for a sequence that has to repeat.
    ///
    /// The Beef read the bytes of a freshly created Guid, and its own SystemEntropy comment warns
    /// that Beef's Guid.Create is too weak for anything unpredictable. Guid.NewGuid here is
    /// backed by the OS generator, so it is drawn the same way SystemEntropy draws, but this asks
    /// for the entropy directly and says so.
    public static Random FromSystemEntropy()
    {
        Span<byte> words = stackalloc byte[16];
        if (!SystemEntropy.Fill(words))
        {
            // Nothing sensible to fall back to: a predictable "unpredictable" generator is worse
            // than a failure, because the caller cannot tell.
            throw new InvalidOperationException("The operating system refused entropy.");
        }

        return new Random(
            BinaryPrimitives.ReadUInt64LittleEndian(words),
            BinaryPrimitives.ReadUInt64LittleEndian(words[8..]));
    }

    /// The whole generator: a wrapping multiply and add for the state, then a shift and rotate of
    /// the OLD state to produce the output. The output function is why PCG passes tests that a
    /// plain congruential generator fails.
    public uint NextU32()
    {
        ulong old = m_state;

        // unchecked because the arithmetic is modulo 2^64 by definition, and saying so keeps it
        // independent of CheckForOverflowUnderflow.
        unchecked
        {
            m_state = (old * 6364136223846793005UL) + m_inc;
        }

        uint xorshifted = (uint)(((old >> 18) ^ old) >> 27);
        int rot = (int)(old >> 59);

        // The mask keeps the second shift from being a full width shift when rot is zero. C#
        // masks a uint shift count to five bits, so 32 would silently become 0; the mask makes
        // the intent explicit rather than relying on that.
        return (xorshifted >> rot) | (xorshifted << ((32 - rot) & 31));
    }

    public ulong NextU64()
    {
        ulong high = NextU32();
        ulong low = NextU32();
        return (high << 32) | low;
    }

    /// Uniform in [0, 1).
    ///
    /// Twenty four bits over two to the twenty four: exactly the float mantissa, so every value
    /// is representable and none is favoured by rounding.
    public float NextFloat() => (NextU32() >> 8) * (1.0f / 16777216.0f);

    public float NextFloat(float min, float max) => min + (NextFloat() * (max - min));

    /// Uniform in [min, max], INCLUSIVE of both.
    public int NextInt(int min, int max)
    {
        // In unsigned arithmetic: max - min overflows int for a wide range, and the whole int
        // range is 2^32 values, one more than a uint holds (any uint is then in range).
        uint span;
        unchecked
        {
            span = (uint)max - (uint)min;
        }

        uint offset = span == uint.MaxValue ? NextU32() : NextU32() % (span + 1);
        unchecked
        {
            return (int)((uint)min + offset);
        }
    }

    public bool NextBool() => (NextU32() & 1) != 0;
}
