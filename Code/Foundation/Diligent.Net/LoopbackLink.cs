using System;
using System.Collections.Generic;
using static Diligent.Core.Math;

namespace Diligent.Net;

/// A deterministic in memory link joining two endpoints, with injectable conditions.
///
/// This is what makes rolling our own transport safe: latency, jitter, loss, reorder and
/// duplication under a SEEDED generator and a MANUAL clock, so the reliability and replication
/// layers above become headless unit tests with no sockets and no flake.
///
/// The link OWNS both endpoints.
public sealed class LoopbackLink
{
    /// The remote peer id each side sees. A pair has exactly one remote, so it is always one.
    public const uint RemotePeer = 1;

    private readonly List<InFlight> m_inFlight = [];
    private readonly LoopbackEndpoint m_a;
    private readonly LoopbackEndpoint m_b;

    private SimConditions m_sim;
    private Core.Random m_rng;
    private double m_nowMs;
    private ulong m_orderCounter;

    public LoopbackLink()
        : this(SimConditions.Create())
    {
    }

    public LoopbackLink(SimConditions sim)
    {
        m_sim = sim;
        m_rng = new Core.Random(sim.Seed);
        m_a = new LoopbackEndpoint(this, 0);
        m_b = new LoopbackEndpoint(this, 1);

        // Both sides see the connection at once. A real handshake belongs to the session layer; a
        // pair that exists is already connected.
        DeliverControl(0, NetEventKind.Connected);
        DeliverControl(1, NetEventKind.Connected);
    }

    public INetTransport A => m_a;

    public INetTransport B => m_b;

    public SimConditions Sim => m_sim;

    public void SetSim(SimConditions sim) => m_sim = sim;

    /// Advances the clock and delivers everything whose time has come, in delivery order.
    public void Advance(float deltaMs)
    {
        m_nowMs += deltaMs;
        while ((m_inFlight.Count > 0) && (m_inFlight[0].DeliverAt <= m_nowMs))
        {
            InFlight packet = m_inFlight[0];
            m_inFlight.RemoveAt(0);

            Side(packet.DestinationSide).Deliver(NetEventKind.Received, RemotePeer,
                packet.Channel,
                System.Runtime.InteropServices.CollectionsMarshal.AsSpan(packet.Data));
        }
    }

    /// The heart of the sim: apply loss, duplication and reorder, then latency and jitter, and
    /// queue.
    ///
    /// The impairments apply to UNRELIABLE channels only. A reliable channel is a
    /// guaranteed-delivery abstraction at this level; the real ack and resend behaviour lives in
    /// ReliableTransport, which is tested over the lossy datagram sim instead.
    ///
    /// Internal where the Beef reached in through its [Friend] escape: an endpoint calls this and
    /// nothing else may.
    internal void Submit(uint sourceSide, byte channel, ReadOnlySpan<byte> data,
        Reliability reliability)
    {
        uint destinationSide = (sourceSide == 0) ? 1u : 0u;
        Side(sourceSide).AddSentBytes(data.Length);

        bool unreliable = reliability != Reliability.ReliableOrdered;
        if (unreliable && Chance(m_sim.LossPct))
        {
            return;
        }

        double deliverAt = m_nowMs + Max(0.0f, m_sim.LatencyMs + Jitter());
        if (unreliable && Chance(m_sim.ReorderPct))
        {
            deliverAt += m_rng.NextFloat() * Max(1.0f, m_sim.LatencyMs);
        }

        Enqueue(destinationSide, channel, data, deliverAt);

        if (unreliable && Chance(m_sim.DupPct))
        {
            Enqueue(destinationSide, channel, data, deliverAt + m_rng.NextFloat());
        }
    }

    internal void DeliverControl(uint side, NetEventKind kind) =>
        Side(side).Deliver(kind, RemotePeer, 0, default);

    private LoopbackEndpoint Side(uint side) => (side == 0) ? m_a : m_b;

    /// Inserts keeping the queue ordered by delivery time, then by order.
    private void Enqueue(uint destinationSide, byte channel, ReadOnlySpan<byte> data,
        double deliverAt)
    {
        InFlight packet = new InFlight
        {
            DestinationSide = destinationSide,
            Channel = channel,
            DeliverAt = deliverAt,
            Order = m_orderCounter,
        };

        packet.Data.AddRange(data);
        m_orderCounter++;

        int index = m_inFlight.Count;
        while (index > 0)
        {
            InFlight previous = m_inFlight[index - 1];
            if ((previous.DeliverAt < deliverAt)
                || ((previous.DeliverAt == deliverAt) && (previous.Order < packet.Order)))
            {
                break;
            }

            index--;
        }

        m_inFlight.Insert(index, packet);
    }

    private bool Chance(float pct) => (pct > 0.0f) && (m_rng.NextFloat() < pct);

    private float Jitter() =>
        (m_sim.JitterMs > 0.0f) ? (((m_rng.NextFloat() * 2.0f) - 1.0f) * m_sim.JitterMs) : 0.0f;

    /// A packet waiting for its delivery time.
    private sealed class InFlight
    {
        public uint DestinationSide;
        public byte Channel;
        public List<byte> Data = [];
        public double DeliverAt;

        /// Breaks a tie between two packets due at the same instant, keeping delivery first in
        /// first out.
        public ulong Order;
    }
}
