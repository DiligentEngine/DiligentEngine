using System;

namespace Diligent.Net;

/// An opaque datagram address.
///
/// Real UDP packs an IPv4 address and a port; the sim uses a socket index. Comparable and hashable,
/// so a transport can key per remote connection state off one.
public readonly struct DatagramEndpoint : IEquatable<DatagramEndpoint>
{
    public readonly ulong Value;

    public DatagramEndpoint(ulong value) => Value = value;

    /// Zero is no endpoint, so a default constructed one is invalid rather than a real address.
    public bool IsValid => Value != 0;

    public static bool operator ==(DatagramEndpoint a, DatagramEndpoint b) => a.Value == b.Value;

    public static bool operator !=(DatagramEndpoint a, DatagramEndpoint b) => a.Value != b.Value;

    public bool Equals(DatagramEndpoint other) => Value == other.Value;

    public override bool Equals(object? obj) => obj is DatagramEndpoint other && Equals(other);

    public override int GetHashCode() => (int)(Value ^ (Value >> 32));
}
