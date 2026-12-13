using Diligent.Core;

namespace Particles;

/// Runs ONCE, on one freshly spawned particle.
///
/// Concrete initializers carry [Serialized], which is what gives them a type id and lets a
/// cooked effect rebuild them without naming their types.
public abstract class ParticleInitializer
{
    /// Engine side: which pipelines run it, not a knob.
    [Hidden]
    public abstract BehaviorSupport Support { get; }

    /// Asks for the streams this module reads or writes. Idempotent, so several modules may
    /// want the same channel.
    public abstract void DeclareStreams(ParticleStreamContainer streams);

    public abstract void Initialize(ParticleStreamContainer streams, int index,
        ref ParticleUpdateContext context);
}
