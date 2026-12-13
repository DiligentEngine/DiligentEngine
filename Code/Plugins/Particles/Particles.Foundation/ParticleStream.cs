namespace Particles;

/// A stream's identity, element type and capacity, plus a type erased swap remove so the
/// container can compact without knowing what it holds.
public abstract class ParticleStream
{
    protected ParticleStream(ParticleStreamId id, StreamElementType elementType, int capacity)
    {
        Id = id;
        ElementType = elementType;
        Capacity = capacity;
    }

    public ParticleStreamId Id { get; }

    public StreamElementType ElementType { get; }

    public int Capacity { get; }

    public abstract bool IsCPU { get; }

    public bool IsGPU => !IsCPU;

    /// Moves the last live element over `index`. The CALLER shrinks the alive count.
    public abstract void SwapRemoveElement(int index, int aliveCount);
}
