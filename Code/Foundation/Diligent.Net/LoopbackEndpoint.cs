using System;
using System.Collections.Generic;

namespace Diligent.Net;

/// One side of an in memory connected pair.
///
/// Send hands the packet to the shared link, which applies the conditions when its clock advances;
/// Poll drains what the link has delivered to this side. OWNED by its link.
public sealed class LoopbackEndpoint : INetTransport
{
    private readonly LoopbackLink m_link;

    /// Nought or one. Which half of the pair this is.
    private readonly uint m_side;

    private readonly List<Queued> m_received = [];
    private int m_receivedHead;
    private TransportStats m_stats;

    public LoopbackEndpoint(LoopbackLink link, uint side)
    {
        m_link = link;
        m_side = side;
    }

    public void Send(uint peer, byte channel, ReadOnlySpan<byte> data, Reliability reliability) =>
        // A pair has exactly one remote, so which peer is asked for does not matter.
        m_link?.Submit(m_side, channel, data, reliability);

    public void Disconnect(uint peer)
    {
        if (m_link == null)
        {
            return;
        }

        uint other = (m_side == 0) ? 1u : 0u;
        m_link.DeliverControl(other, NetEventKind.Disconnected);
    }

    public bool Poll(NetEvent outEvent)
    {
        ArgumentNullException.ThrowIfNull(outEvent);

        if (m_receivedHead >= m_received.Count)
        {
            return false;
        }

        Queued entry = m_received[m_receivedHead];
        m_receivedHead++;
        outEvent.Set(entry.Kind, entry.PeerId, entry.Channel,
            System.Runtime.InteropServices.CollectionsMarshal.AsSpan(entry.Payload));

        if (m_receivedHead >= m_received.Count)
        {
            m_received.Clear();
            m_receivedHead = 0;
        }

        return true;
    }

    /// Delegates the clock to the shared link, so advancing either side advances the pair.
    public void Update(float deltaMs) => m_link?.Advance(deltaMs);

    public TransportStats Stats(uint peer)
    {
        TransportStats stats = m_stats;

        // A round trip is two one way latencies. The sim has no measurement to make, so this is
        // what the conditions say it is rather than an estimate.
        if (m_link != null)
        {
            stats.RttMs = 2.0f * m_link.Sim.LatencyMs;
        }

        return stats;
    }

    /// The link hands a delivered event over. The queue entry is built HERE, so the entry type
    /// stays this endpoint's business.
    ///
    /// Internal where the Beef reached in through its [Friend] escape: the link calls this and
    /// nothing else may.
    internal void Deliver(NetEventKind kind, uint peer, byte channel, ReadOnlySpan<byte> payload)
    {
        Queued entry = new Queued
        {
            Kind = kind,
            PeerId = peer,
            Channel = channel,
        };

        entry.Payload.AddRange(payload);
        m_received.Add(entry);
    }

    internal void AddSentBytes(int count) => m_stats.SentBytes += (uint)count;

    /// A delivered event waiting to be drained.
    private sealed class Queued
    {
        public NetEventKind Kind = NetEventKind.Received;
        public uint PeerId = Peer.Invalid;
        public byte Channel;
        public List<byte> Payload = [];
    }
}
