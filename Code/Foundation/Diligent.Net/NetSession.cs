using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Diligent.Net;

/// Roles, a peer registry and the connect and disconnect lifecycle over the reliable transport.
///
/// This is what a game talks to: the server tracks its clients, the client tracks its one server,
/// and Broadcast fans a message out. RPC and replication build on it rather than on the transport.
///
/// The session OWNS its transport but BORROWS the socket underneath.
public sealed class NetSession
{
    /// Reserved for session-internal control. It never surfaces as a user event, so games use
    /// nought to two hundred and fifty three (RPC takes two hundred and fifty four).
    public const byte ControlChannel = 255;

    private readonly ReliableTransport m_transport;
    private readonly List<NetPeer> m_peers = [];

    /// Events held for the caller's own drain, after the session has taken its cut.
    private readonly List<NetEvent> m_events = [];

    /// Reused across the transport drain, so a busy tick does not allocate per packet.
    private readonly NetEvent m_scratchEvent = new NetEvent();

    private NetRole m_role = NetRole.None;
    private uint m_serverPeer = Peer.Invalid;

    /// Client: its id on the server, from the welcome.
    private uint m_localPeer = Peer.Invalid;

    private double m_nowMs;
    private int m_eventHead;

    // Clock sync.

    /// Twenty hertz, which is a turn-based-appropriate network tick.
    private float m_fixedStepMs = 50.0f;

    private float m_syncIntervalMs = 250.0f;
    private double m_lastSyncSendMs = -1.0e9;

    /// Client only: network time is local time plus this.
    private double m_timeOffsetMs;

    private bool m_hasSync;

    public NetSession(IDatagramSocket socket)
        : this(socket, ReliableConfig.Create())
    {
    }

    public NetSession(IDatagramSocket socket, ReliableConfig config) =>
        m_transport = new ReliableTransport(socket, config);

    private enum ControlType : byte
    {
        TimeSync = 0,

        /// Server to a new client: the peer id the server knows it by.
        Welcome = 1,
    }

    public NetRole Role => m_role;

    public bool IsServer =>
        (m_role == NetRole.ListenServer) || (m_role == NetRole.DedicatedServer);

    public bool IsClient => m_role == NetRole.Client;

    public ReadOnlySpan<NetPeer> Peers => CollectionsMarshal.AsSpan(m_peers);

    public int PeerCount => m_peers.Count;

    /// Client side: the server's peer.
    public uint ServerPeer => m_serverPeer;

    /// Client: the id the server gave this client (its peer id on the server), from the welcome
    /// the server sends when it accepts the connection; invalid until then, and on a server. A
    /// client names what it owns by this.
    public uint LocalPeer => m_localPeer;

    public ReliableTransport Transport => m_transport;

    /// The server's authoritative time. On the server it IS the local time; on a client it is the
    /// local time plus the offset estimated from the server's syncs.
    public double NetworkTimeMs => IsServer ? m_nowMs : (m_nowMs + m_timeOffsetMs);

    /// The synced tick number, which is what puts clients in the server's lane.
    public ulong NetworkTick
    {
        get
        {
            double time = NetworkTimeMs;
            return (time > 0.0) ? (ulong)(time / m_fixedStepMs) : 0;
        }
    }

    /// Client: whether any server sync has landed. Until then the network time is local only.
    public bool HasClockSync => m_hasSync;

    /// Server: begin accepting. Dedicated means headless, with no local player.
    public void StartServer(bool dedicated = false)
    {
        m_role = dedicated ? NetRole.DedicatedServer : NetRole.ListenServer;
        m_transport.SetAccepting(true);
    }

    /// Client: connect. The returned peer is the server's; a Connected event confirms it.
    public uint Connect(DatagramEndpoint server)
    {
        m_role = NetRole.Client;
        m_serverPeer = m_transport.Connect(server);
        return m_serverPeer;
    }

    // ---- Messaging ----------------------------------------------------------------------------

    public void Send(uint peer, byte channel, ReadOnlySpan<byte> data,
        Reliability reliability) => m_transport.Send(peer, channel, data, reliability);

    /// Server: to every connected peer.
    public void Broadcast(byte channel, ReadOnlySpan<byte> data, Reliability reliability)
    {
        foreach (NetPeer peer in m_peers)
        {
            m_transport.Send(peer.Id, channel, data, reliability);
        }
    }

    /// Server: to everyone but one, which is how an order is echoed to the other clients without
    /// bouncing back to its author.
    public void BroadcastExcept(uint except, byte channel, ReadOnlySpan<byte> data,
        Reliability reliability)
    {
        foreach (NetPeer peer in m_peers)
        {
            if (peer.Id != except)
            {
                m_transport.Send(peer.Id, channel, data, reliability);
            }
        }
    }

    public void Disconnect(uint peer) => m_transport.Disconnect(peer);

    /// Says goodbye to every peer at once (see ReliableTransport.DisconnectAll).
    public void DisconnectAll() => m_transport.DisconnectAll();

    public TransportStats Stats(uint peer) => m_transport.Stats(peer);

    // ---- Pump ---------------------------------------------------------------------------------

    public void Update(float deltaMs)
    {
        m_nowMs += deltaMs;
        m_transport.Update(deltaMs);

        while (m_transport.Poll(m_scratchEvent))
        {
            if (m_scratchEvent.Kind == NetEventKind.Connected)
            {
                AddPeer(m_scratchEvent.PeerId);
            }
            else if (m_scratchEvent.Kind == NetEventKind.Disconnected)
            {
                RemovePeer(m_scratchEvent.PeerId);
            }
            else if ((m_scratchEvent.Kind == NetEventKind.Received)
                && (m_scratchEvent.Channel == ControlChannel))
            {
                // Consumed here: control is the session's own traffic and never reaches the game.
                HandleControl(m_scratchEvent);
                continue;
            }

            NetEvent queued = new NetEvent();
            queued.Set(m_scratchEvent.Kind, m_scratchEvent.PeerId, m_scratchEvent.Channel,
                CollectionsMarshal.AsSpan(m_scratchEvent.Payload));
            m_events.Add(queued);
        }

        // Server: broadcast the authoritative clock so clients can align their tick to it.
        if (IsServer && (m_peers.Count > 0)
            && ((m_nowMs - m_lastSyncSendMs) >= m_syncIntervalMs))
        {
            m_lastSyncSendMs = m_nowMs;
            BitWriter writer = new BitWriter();
            writer.WriteU8((byte)ControlType.TimeSync);
            writer.WriteDouble(m_nowMs);

            // Unreliable, because the next sync supersedes this one: a resent stale clock is worse
            // than a missed one.
            Broadcast(ControlChannel, writer.Data, Reliability.Unreliable);
        }
    }

    /// Fills outEvent with one session event. False when none remain.
    public bool PollEvent(NetEvent outEvent)
    {
        ArgumentNullException.ThrowIfNull(outEvent);

        if (m_eventHead >= m_events.Count)
        {
            return false;
        }

        NetEvent entry = m_events[m_eventHead];
        m_eventHead++;
        outEvent.Set(entry.Kind, entry.PeerId, entry.Channel,
            CollectionsMarshal.AsSpan(entry.Payload));

        if (m_eventHead >= m_events.Count)
        {
            m_events.Clear();
            m_eventHead = 0;
        }

        return true;
    }

    // ---- Clock --------------------------------------------------------------------------------

    public void SetFixedStepMs(float stepMs) => m_fixedStepMs = (stepMs > 0.0f) ? stepMs : 1.0f;

    public void SetTimeSyncIntervalMs(float ms) => m_syncIntervalMs = ms;

    // ---- Internals ----------------------------------------------------------------------------

    private void AddPeer(uint id)
    {
        foreach (NetPeer peer in m_peers)
        {
            if (peer.Id == id)
            {
                return;
            }
        }

        m_peers.Add(new NetPeer(id, m_nowMs));
        if (IsServer)
        {
            // Tells the client who it is here: it names its own entities (an owner) by this id.
            BitWriter writer = new BitWriter();
            writer.WriteU8((byte)ControlType.Welcome);
            writer.WriteU32(id);
            m_transport.Send(id, ControlChannel, writer.Data, Reliability.ReliableOrdered);
        }
    }

    private void RemovePeer(uint id)
    {
        for (int i = 0; i < m_peers.Count; i++)
        {
            if (m_peers[i].Id == id)
            {
                m_peers.RemoveAt(i);
                return;
            }
        }
    }

    private void HandleControl(NetEvent netEvent)
    {
        BitReader reader = new BitReader(netEvent.Payload.ToArray());
        byte type = reader.ReadU8();
        if (!reader.Ok)
        {
            return;
        }

        if (((ControlType)type == ControlType.Welcome) && !IsServer)
        {
            uint self = reader.ReadU32();
            if (reader.Ok)
            {
                m_localPeer = self;
            }

            return;
        }

        if (((ControlType)type != ControlType.TimeSync) || IsServer)
        {
            return;
        }

        double serverTime = reader.ReadDouble();
        if (!reader.Ok)
        {
            return;
        }

        // The sync took about half a round trip to arrive, so the server's clock has moved on by
        // that much since it was stamped.
        double rtt = m_transport.Stats(netEvent.PeerId).RttMs;
        double estimatedServerNow = serverTime + (rtt * 0.5);
        double sample = estimatedServerNow - m_nowMs;

        // Smoothed after the first, so jitter on one sync does not jump the clock.
        m_timeOffsetMs = m_hasSync ? ((m_timeOffsetMs * 0.9) + (sample * 0.1)) : sample;
        m_hasSync = true;
    }
}
