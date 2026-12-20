using Diligent.Core;
using static Diligent.Core.Math;

namespace Particles;

/// Particle state held structure of arrays: one typed stream per attribute in a fixed slot
/// table indexed by ParticleStreamId, with ONE alive count shared across all of them.
///
/// Death is an O(1) swap remove, so particle ORDER IS NOT PRESERVED. Nothing may hold an
/// index across an update.
public sealed class ParticleStreamContainer
{
    private const int SlotCount = (int)ParticleStreamId.MaxStreams;

    private readonly ParticleStream?[] m_streams = new ParticleStream?[SlotCount];

    /// Indices in [0, AliveCount) are live.
    public int AliveCount;

    public ParticleStreamContainer(int capacity)
    {
        Capacity = capacity;

        // The three every system has.
        EnsureStream(ParticleStreamId.Position, StreamElementType.Float3);
        EnsureStream(ParticleStreamId.Age, StreamElementType.Float);
        EnsureStream(ParticleStreamId.Lifetime, StreamElementType.Float);
    }

    public int Capacity { get; }

    // The standard channels, null when not allocated.
    public CPUStream<Float3>? Positions => GetCPUStream<Float3>(ParticleStreamId.Position);

    public CPUStream<float>? Ages => GetCPUStream<float>(ParticleStreamId.Age);

    public CPUStream<float>? Lifetimes => GetCPUStream<float>(ParticleStreamId.Lifetime);

    public CPUStream<Float3>? Velocities => GetCPUStream<Float3>(ParticleStreamId.Velocity);

    public CPUStream<Float3>? StartVelocities =>
        GetCPUStream<Float3>(ParticleStreamId.StartVelocity);

    public CPUStream<Float4>? Colors => GetCPUStream<Float4>(ParticleStreamId.Color);

    /// The colour a particle was born with, kept for the lifetime curves to scale: the system
    /// sets Colors back to it before its behaviours run each step.
    public CPUStream<Float4>? StartColors => GetCPUStream<Float4>(ParticleStreamId.StartColor);

    /// Where on its flipbook a particle starts, as a share of the sheet in [0, 1): drawn at
    /// birth when the flipbook starts each particle at random.
    public CPUStream<float>? FlipbookStarts => GetCPUStream<float>(ParticleStreamId.FlipbookStart);

    /// How far a particle has moved since its birth, kept while a sub-emitter fires by distance.
    public CPUStream<float>? Travelled => GetCPUStream<float>(ParticleStreamId.Travelled);

    public CPUStream<Float2>? Sizes => GetCPUStream<Float2>(ParticleStreamId.Size);

    public CPUStream<float>? Rotations => GetCPUStream<float>(ParticleStreamId.Rotation);

    public CPUStream<float>? RotationSpeeds =>
        GetCPUStream<float>(ParticleStreamId.RotationSpeed);

    public CPUStream<Float3>? Axes => GetCPUStream<Float3>(ParticleStreamId.Axis);

    public ParticleStream? GetStream(ParticleStreamId id) => m_streams[(int)id];

    /// Typed access. Null when the stream is not allocated OR its element type is not T, so a
    /// mismatched id reads nothing rather than reinterpreting someone else's bytes.
    public CPUStream<T>? GetCPUStream<T>(ParticleStreamId id)
        where T : struct
    {
        ParticleStream? stream = m_streams[(int)id];
        if ((stream == null) || !stream.IsCPU || (stream.ElementType != StreamElement.Of<T>()))
        {
            return null;
        }

        return stream as CPUStream<T>;
    }

    /// Allocates a stream into its slot if absent. Idempotent, so every module that wants a
    /// channel may declare it without knowing who else did.
    public void EnsureStream(ParticleStreamId id, StreamElementType elementType)
    {
        int slot = (int)id;
        if (m_streams[slot] != null)
        {
            return;
        }

        m_streams[slot] = elementType switch
        {
            StreamElementType.Float => new CPUStream<float>(id, elementType, Capacity),
            StreamElementType.Float2 => new CPUStream<Float2>(id, elementType, Capacity),
            StreamElementType.Float3 => new CPUStream<Float3>(id, elementType, Capacity),
            StreamElementType.Float4 => new CPUStream<Float4>(id, elementType, Capacity),
            StreamElementType.Int32 => new CPUStream<int>(id, elementType, Capacity),
            _ => null,
        };
    }

    /// Normalised life in [0, 1]. One for a particle with no lifetime, so a curve reads its
    /// end rather than dividing by zero.
    public float GetLifeRatio(int index)
    {
        CPUStream<float>? ages = Ages;
        CPUStream<float>? lifetimes = Lifetimes;
        if ((ages == null) || (lifetimes == null))
        {
            return 1.0f;
        }

        float life = lifetimes[index];
        if (life <= 0.0f)
        {
            return 1.0f;
        }

        return Min(ages[index] / life, 1.0f);
    }

    /// Swap removes one particle from EVERY allocated stream, then shrinks the alive count.
    public void SwapRemove(int index)
    {
        foreach (ParticleStream? stream in m_streams)
        {
            stream?.SwapRemoveElement(index, AliveCount);
        }

        AliveCount--;
    }

    /// Removes every particle whose age has reached its lifetime, and returns how many went.
    ///
    /// The scan runs BACKWARD because a swap remove pulls the tail into `index`: walking down
    /// means the element swapped in has already been tested.
    public int CompactDead()
    {
        CPUStream<float>? ages = Ages;
        CPUStream<float>? lifetimes = Lifetimes;
        if ((ages == null) || (lifetimes == null))
        {
            return 0;
        }

        int removed = 0;
        for (int i = AliveCount - 1; i >= 0; i--)
        {
            if (ages[i] >= lifetimes[i])
            {
                SwapRemove(i);
                removed++;
            }
        }

        return removed;
    }
}
