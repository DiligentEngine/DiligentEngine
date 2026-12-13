namespace Particles;

/// Where a behaviour CAN run, which is what an automatic choice is resolved against.
public enum BehaviorSupport : byte
{
    CPUOnly,
    GPUOnly,
    Both,
}
