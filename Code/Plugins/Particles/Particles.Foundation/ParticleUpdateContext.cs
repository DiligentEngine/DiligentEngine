using System.Runtime.CompilerServices;
using Diligent.Core;

namespace Particles;

/// What every module is handed: an initializer once per spawned particle, a behaviour once
/// per frame.
///
/// The generator is BORROWED from the system, so every module in one update draws from one
/// sequence: a system with a seed replays exactly.
///
/// The emitter's own position and velocity ride here rather than being pushed onto the
/// modules before a burst. A module that reads the emitter then holds no state of its own,
/// so nothing transient ends up in its stored record.
///
/// A REF STRUCT WITH A REF FIELD, where the Beef held a `Random*`: the generator stays the
/// system's one object and no module copies it. The context is made per update and passed down,
/// never stored, which is what lets it be a ref struct at all. A context made without a
/// generator (the parameterless form) has none to draw from, as the Beef's null pointer had
/// none, and HasRng says so.
public ref struct ParticleUpdateContext
{
    public float TotalTime;
    public float DeltaTime;
    public Float3 EmitterPosition;
    public Float3 EmitterVelocity;

    /// The emitter's orientation a spawn is authored in: shapes, start velocities and a fixed
    /// mesh axis turn by it. Identity for a local-space system, which its draw turns instead.
    public Quaternion EmitterRotation;

    /// The system's generator, borrowed.
    public ref Random Rng;

    public ParticleUpdateContext()
    {
        EmitterPosition = new Float3(0, 0, 0);
        EmitterVelocity = new Float3(0, 0, 0);
        EmitterRotation = Quaternion.Identity;
    }

    public ParticleUpdateContext(ref Random rng)
        : this() => Rng = ref rng;

    /// Whether it has a generator to draw from.
    public bool HasRng => !Unsafe.IsNullRef(ref Rng);
}
