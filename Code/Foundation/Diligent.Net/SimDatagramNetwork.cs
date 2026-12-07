using System;
using System.Collections.Generic;
using static Diligent.Core.Math;

namespace Diligent.Net;

/// A deterministic in memory datagram network: it hands out sockets with unique endpoints and
/// routes datagrams between them under injectable conditions.
///
/// LOSSY ON PURPOSE. This is the reliability layer's test harness, and a seeded generator plus a
/// manual clock is what turns "works most of the time" into a repeatable failure.
public sealed class SimDatagramNetwork
{
    /// Ordered by delivery time, then by order.
    private readonly List<InFlight> m_inFlight = [];

    private readonly List<SimDatagramSocket> m_sockets = [];

    private SimConditions m_sim;
    private Core.Random m_rng;
    private double m_nowMs;
    private ulong m_nextEndpoint = 1;
    private ulong m_orderCounter;

    public SimDatagramNetwork()
        : this(SimConditions.Create())
    {
    }

    public SimDatagramNetwork(SimConditions sim)
    {
        m_sim = sim;
        m_rng = new Core.Random(sim.Seed);
    }

    public SimConditions Sim => m_sim;

    /// Replaces the conditions. Datagrams already in flight keep the times they were given.
    public void SetSim(SimConditions sim) => m_sim = sim;

    /// A socket with a fresh endpoint. The network OWNS it; the caller borrows.
    public IDatagramSocket CreateSocket()
    {
        SimDatagramSocket socket = new SimDatagramSocket(this,
            new DatagramEndpoint(m_nextEndpoint));
        m_nextEndpoint++;
        m_sockets.Add(socket);
        return socket;
    }

    /// Advances the clock and delivers everything whose time has come, in delivery order.
    public void Advance(float deltaMs)
    {
        m_nowMs += deltaMs;
        while ((m_inFlight.Count > 0) && (m_inFlight[0].DeliverAt <= m_nowMs))
        {
            InFlight packet = m_inFlight[0];
            m_inFlight.RemoveAt(0);

            // A datagram to an endpoint nobody is listening on is simply lost, which is what a
            // real network does with it too.
            SimDatagramSocket? destination = Find(packet.To);
            destination?.Deliver(packet.From, packet.Data);
        }
    }

    /// Every datagram is subject to loss, reorder and duplication: this IS the unreliable layer,
    /// and nothing above it may assume otherwise.
    ///
    /// Internal where the Beef used its `[Friend]` escape: the socket calls this and nothing else
    /// may, which is what that attribute was expressing.
    internal void Route(DatagramEndpoint from, DatagramEndpoint to, ReadOnlySpan<byte> data)
    {
        if (Chance(m_sim.LossPct))
        {
            return;
        }

        double deliverAt = m_nowMs + Max(0.0f, m_sim.LatencyMs + Jitter());
        if (Chance(m_sim.ReorderPct))
        {
            // An extra delay of up to one latency, which is what lets this arrive after a datagram
            // sent later.
            deliverAt += m_rng.NextFloat() * Max(1.0f, m_sim.LatencyMs);
        }

        Enqueue(from, to, data, deliverAt);

        if (Chance(m_sim.DupPct))
        {
            Enqueue(from, to, data, deliverAt + m_rng.NextFloat());
        }
    }

    private SimDatagramSocket? Find(DatagramEndpoint endpoint)
    {
        foreach (SimDatagramSocket socket in m_sockets)
        {
            if (socket.LocalEndpoint == endpoint)
            {
                return socket;
            }
        }

        return null;
    }

    /// Inserts keeping the queue ordered by delivery time, then by order.
    private void Enqueue(DatagramEndpoint from, DatagramEndpoint to, ReadOnlySpan<byte> data,
        double deliverAt)
    {
        InFlight packet = new InFlight
        {
            From = from,
            To = to,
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

    /// A datagram waiting for its delivery time.
    private sealed class InFlight
    {
        public DatagramEndpoint From;
        public DatagramEndpoint To;
        public List<byte> Data = [];
        public double DeliverAt;

        /// Breaks a tie between two datagrams due at the same instant, so delivery stays first in
        /// first out rather than depending on the sort.
        public ulong Order;
    }
}
