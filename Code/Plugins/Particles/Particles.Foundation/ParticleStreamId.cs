namespace Particles;

/// The attribute channels a particle can carry.
///
/// Position, Age and Lifetime are always allocated; the rest appear only when a module asks
/// for them, so a system that never rotates pays nothing for a rotation stream. Custom up to
/// MaxStreams is reserved for callers.
public enum ParticleStreamId : byte
{
    Position = 0,
    Velocity = 1,
    StartVelocity = 2,
    Color = 3,
    Size = 4,
    Age = 5,
    Lifetime = 6,
    Rotation = 7,
    RotationSpeed = 8,
    Axis = 9,
    StartColor = 10,
    FlipbookStart = 11,
    Travelled = 12,
    Custom = 32,
    MaxStreams = 64,
}
