using System;
using System.Collections.Generic;

namespace Diligent.Net;

/// What a drained transport event is.
public enum NetEventKind : byte
{
    Connected,
    Disconnected,
    Received,
}

/// What a session is in the topology.
public enum NetRole : byte
{
    None,

    /// One server, which this is not.
    Client,

    /// A server that is also a local player.
    ListenServer,

    /// A headless server with no local player.
    DedicatedServer,
}

/// Where one remote stands in the handshake.
public enum ConnectionState : byte
{
    Connecting,
    Connected,
    Disconnected,
}

/// What a Send promises. Channels are INDEPENDENT ordering domains, so a dropped cosmetic update
/// never delays a command.
public enum Reliability : byte
{
    /// May drop, reorder and duplicate. For continuous data where the next one supersedes this one
    /// anyway.
    Unreliable,

    /// May drop, but never arrives out of order: a stale one is discarded rather than applied
    /// after a newer one.
    UnreliableSequenced,

    /// Guaranteed, and in order. The commands and orders channel.
    ReliableOrdered,
}

/// A connected remote, as seen by one transport. NOT stable across processes: it is an index into
/// this side's connection table, not an identity the wire carries.
///
/// The Beef made this a `typealias` for uint32 with a loose InvalidPeer constant. C# has no
/// transparent alias, and a named struct would change every arithmetic use, so the alias stays a
/// plain uint and the constant lives on this static class.
public static class Peer
{
    /// No peer. Zero, so a default constructed handle is invalid rather than peer one.
    public const uint Invalid = 0;
}

/// Per peer link telemetry, for a net profiler and for budgeting replication bandwidth.
public struct TransportStats
{
    public float RttMs;
    public float LossPct;
    public uint SentBytes;
    public uint RecvBytes;
    public uint QueuedBytes;
}

/// A connected remote in a session.
public struct NetPeer
{
    public uint Id;
    public double ConnectedAtMs;

    public NetPeer(uint id, double connectedAtMs)
    {
        Id = id;
        ConnectedAtMs = connectedAtMs;
    }
}

/// One event drained from a transport.
///
/// The caller SUPPLIES one of these to Poll and reuses it across the drain loop, so a busy tick
/// does not allocate an event per packet. Payload is refilled on each Poll and is only meaningful
/// for Received.
public sealed class NetEvent
{
    public NetEventKind Kind = NetEventKind.Received;
    public uint PeerId = Peer.Invalid;
    public byte Channel;

    /// Owned by this event, and valid until the next Poll into it.
    public List<byte> Payload = [];

    /// Takes on another event's contents. The payload is COPIED, because the queue keeps owning
    /// its own.
    public void Set(NetEventKind kind, uint peer, byte channel, ReadOnlySpan<byte> payload)
    {
        Kind = kind;
        PeerId = peer;
        Channel = channel;
        Payload.Clear();
        Payload.AddRange(payload);
    }
}

/// Injectable network conditions. Probabilities run nought to one.
///
/// The seed is what makes a run REPRODUCIBLE: with a manual clock and a seeded generator, a
/// reliability or replication test is a deterministic headless unit test rather than a flaky one.
public struct SimConditions
{
    /// One way latency, before jitter.
    public float LatencyMs;

    /// Uniform, plus or minus, added to the latency.
    public float JitterMs;

    public float LossPct;
    public float DupPct;

    /// The chance of an extra random delay, which is what lets a packet arrive after a later one.
    public float ReorderPct;

    public ulong Seed;

    /// The Beef's `.()`: no impairment, and the seed it chose.
    ///
    /// `default` is NOT this: its seed is zero, and a zero seed is a different random sequence
    /// from the one every one of the Beef's tests was written against.
    public static SimConditions Create() => new SimConditions
    {
        Seed = 0x9E3779B97F4A7C15UL,
    };
}
