using System;

namespace Diligent.Physics;

/// A handle to a body the world made. Opaque: only the backend that made it reads its bits (Jolt
/// keeps its index and sequence number in the low 32, so a stale handle does not address whatever
/// took the slot: the sequence half moves on).
public readonly struct BodyId : IEquatable<BodyId>
{
    public const ulong Invalid = ulong.MaxValue;

    public BodyId() => Value = Invalid;

    public BodyId(ulong value) => Value = value;

    public ulong Value { get; }

    public bool IsValid => Value != Invalid;

    public static bool operator ==(BodyId a, BodyId b) => a.Value == b.Value;

    public static bool operator !=(BodyId a, BodyId b) => a.Value != b.Value;

    public bool Equals(BodyId other) => Value == other.Value;

    public override bool Equals(object? obj) => obj is BodyId other && Equals(other);

    public override int GetHashCode() => Value.GetHashCode();
}
