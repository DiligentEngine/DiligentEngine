using System;

namespace Diligent.Net;

/// The swappable transport backend everything above it rides on.
///
/// Multiple backends are MANDATORY rather than a nicety: a browser cannot open a raw UDP socket,
/// so the same session, reliability and replication code has to run over reliable UDP, over an in
/// memory sim, and over websocket or webrtc.
///
/// Time is driven by Update rather than read from a clock, which is what lets the sim be
/// deterministic and lets a test advance a connection without waiting for one.
public interface INetTransport
{
    void Send(uint peer, byte channel, ReadOnlySpan<byte> data, Reliability reliability);

    void Disconnect(uint peer);

    /// Fills outEvent with one queued event. False when none remain this tick, so this is called
    /// in a loop.
    bool Poll(NetEvent outEvent);

    /// Advances internal time: deliver what is due, run timeouts and resends.
    void Update(float deltaMs);

    TransportStats Stats(uint peer);
}

/// Tunables for a ReliableTransport. Every time is in milliseconds.
///
/// `default` is NOT this: every field here is load bearing, and a defaulted config asks for
/// protocol id nought, a zero timeout and a zero byte packet budget. Create is where the defaults
/// live.
public struct ReliableConfig
{
    /// Stamped on every packet, so a foreign or mismatched-version sender is rejected before its
    /// bytes are interpreted as a header. Bumped with the wire format.
    public ushort ProtocolId;

    /// Send an ack-only packet after this long idle, which is what keeps acks flowing when neither
    /// side has anything to say.
    public float KeepAliveMs;

    public float ConnectResendMs;

    /// Nothing received for this long means the peer is gone.
    public float TimeoutMs;

    /// A reliable message resends no faster than this, whatever the round trip says.
    public float MinResendMs;

    /// The ceiling on the round-trip-scaled backoff.
    public float MaxResendMs;

    /// Before the first round trip is measured: a reliable message's first resend waits this, and
    /// each one after twice the last, up to MaxResendMs.
    public float InitialResendMs;

    /// The largest message, reassembled. Bigger is refused rather than fragmented forever.
    public uint MaxMessageBytes;

    /// The per datagram budget, kept under a typical path MTU so a packet is not fragmented by the
    /// network underneath us. A large reliable message is split into pieces this size and
    /// reassembled by the receiver.
    public uint MaxPacketBytes;

    /// The most Data packets one update sends a connection: a burst's cap.
    public uint MaxPacketsPerUpdate;

    /// The live connections a server holds; a handshake past them is refused.
    public uint MaxPeers;

    /// Reliable messages queued to one peer and not yet acked. A peer that stays connected but
    /// stops acking past this is disconnected, rather than the queue growing without end.
    public uint MaxQueuedReliable;

    public static ReliableConfig Create() => new ReliableConfig
    {
        ProtocolId = 0xDCE8,
        KeepAliveMs = 100.0f,
        ConnectResendMs = 100.0f,
        TimeoutMs = 5000.0f,
        MinResendMs = 20.0f,
        MaxResendMs = 1000.0f,
        InitialResendMs = 200.0f,
        MaxMessageBytes = 256 * 1024,
        MaxPacketBytes = 1200,
        MaxPacketsPerUpdate = 64,
        MaxPeers = 64,
        MaxQueuedReliable = 16384,
    };
}
