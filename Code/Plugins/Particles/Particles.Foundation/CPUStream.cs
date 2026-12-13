using System;

namespace Particles;

/// A stream in system memory: one flat array of `capacity` elements.
///
/// WHERE THE BEEF HANDED OUT A POINTER (`Ptr`) and made a span from it, the array's own span is
/// what callers take: `Data` for the whole of it, `Slice(count)` for the live prefix, and the
/// indexer by reference as before.
public sealed class CPUStream<T> : ParticleStream
    where T : struct
{
    private readonly T[] m_data;

    public CPUStream(ParticleStreamId id, StreamElementType elementType, int capacity)
        : base(id, elementType, capacity) => m_data = new T[capacity];

    public override bool IsCPU => true;

    /// The whole array, as the Beef's Ptr was used for.
    public Span<T> Data => m_data;

    public ref T this[int index] => ref m_data[index];

    /// The live prefix, which is what every behaviour walks.
    public Span<T> Slice(int count) => m_data.AsSpan(0, count);

    public override void SwapRemoveElement(int index, int aliveCount)
    {
        int last = aliveCount - 1;
        if (index < last)
        {
            m_data[index] = m_data[last];
        }
    }
}
