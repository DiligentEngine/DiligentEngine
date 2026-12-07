using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Core.Logging;

namespace Diligent.Net;

/// Reliable UDP over the unreliable datagram substrate.
///
/// Per remote it layers on: a packet header (protocol, type, sequence, ack, ack bits), ack-driven
/// round trip estimation, RELIABLE messages re-included in every packet until a packet carrying
/// them is acked and then released IN ORDER by message id, unreliable pass through (SEQUENCED ones
/// numbered per channel, a stale one dropped), a connect handshake whose challenge cookie keeps a
/// server from holding anything for a request until the client answers from its address, a session
/// token on every packet that tells a new session from the same address apart, and keepalive and
/// timeout.
///
/// The model is include-every-unacked-reliable-per-packet, which suits a low message rate: there
/// is no separate retransmit path to get wrong, and a lost packet costs one round trip rather than
/// a stall. CONGESTION CONTROL IS NOT IMPLEMENTED.
///
/// Tested headlessly against SimDatagramNetwork's loss and reorder, with no sockets.
public sealed class ReliableTransport : INetTransport
{
    /// A handshake packet's size: protocol, type, token and a cookie. A ConnectRequest is padded
    /// to it, so a challenge is never bigger than the request that drew it (no amplification
    /// toward a spoofed address).
    private const int HandshakeBytes = 2 + 1 + 4 + 8;

    /// A cookie is good for the window it was made in and the one after.
    private const double CookieWindowMs = 10000.0;

    /// Reliable message ids in flight at once: the sender sends none past its oldest unacked id
    /// plus this, and the receiver buffers none past its next expected id plus this. Every id
    /// below the sender's oldest unacked one has reached the receiver, so a sender inside its
    /// window is inside the receiver's. Both ends use it, so it is not a setting; it keeps ids
    /// well inside the sixteen bit half range, where SeqGreater stops telling older from newer.
    private const ushort ReliableWindow = 1024;

    /// The window of sent packets kept for acking. Thirty two would be the minimum the ack bits
    /// can describe; this is generous so a burst does not lose ack coverage.
    private const int SentWindowLimit = 256;

    /// Headroom for the packet header plus a message header carrying fragment fields.
    private const uint FragmentHeadroom = 64;

    /// What one reliable message costs on top of its bytes, when budgeting a packet.
    private const int ReliableOverhead = 24;

    private const int UnreliableOverhead = 12;

    private readonly IDatagramSocket m_socket;
    private readonly ReliableConfig m_config;
    private readonly List<Connection> m_connections = [];

    /// The live connections by remote and by peer: a received packet and a send find theirs
    /// without a search, so the cost per connection does not grow with their number.
    private readonly Dictionary<DatagramEndpoint, Connection> m_byRemote = [];

    private readonly Dictionary<uint, Connection> m_byPeer = [];
    private readonly List<QueuedEvent> m_events = [];

    /// Scratch reused across receives, so draining a tick does not allocate per datagram.
    private readonly List<byte> m_receiveBuffer = [];

    private Core.Random m_random = Core.Random.FromSystemEntropy();

    /// Keys the handshake cookies; drawn once, so a cookie made by another transport, or before a
    /// restart, is not this one's.
    private readonly ulong m_cookieSecret;

    private bool m_accepting;
    private double m_nowMs;
    private uint m_nextPeer = 1;
    private int m_eventHead;

    /// The first oversized reassembly is logged.
    private bool m_oversizedLogged;

    public ReliableTransport(IDatagramSocket socket)
        : this(socket, ReliableConfig.Create())
    {
    }

    public ReliableTransport(IDatagramSocket socket, ReliableConfig config)
    {
        ArgumentNullException.ThrowIfNull(socket);
        m_socket = socket;
        m_config = config;
        m_cookieSecret = ((ulong)m_random.NextU32() << 32) | m_random.NextU32();
    }

    private enum PacketType : byte
    {
        ConnectRequest = 0,
        ConnectAccept = 1,
        Data = 2,
        Disconnect = 3,

        /// Server: the cookie a ConnectResponse must echo.
        Challenge = 4,

        /// Client: the ConnectRequest again, with the challenge's cookie.
        ConnectResponse = 5,
    }

    /// The most payload one fragment may carry, leaving room for the packet and message headers.
    private int FragmentPayloadLimit =>
        (m_config.MaxPacketBytes > FragmentHeadroom)
            ? (int)(m_config.MaxPacketBytes - FragmentHeadroom)
            : 1;

    private ulong CookieWindowNow => (ulong)(m_nowMs / CookieWindowMs);

    // ---- Connection establishment ------------------------------------------------------------
    // Not part of INetTransport: the session layer above decides who connects to whom.

    /// Client: begin connecting. The returned peer is usable at once, but a Connected event only
    /// follows once the other side accepts.
    public uint Connect(DatagramEndpoint remote)
    {
        Connection connection = OpenConnection(remote);
        connection.State = ConnectionState.Connecting;
        connection.Token = NewToken();
        SendConnectRequest(connection);
        return connection.PeerId;
    }

    /// Server: accept incoming requests. OFF by default, so a client's socket does not quietly
    /// become a server.
    public void SetAccepting(bool accepting) => m_accepting = accepting;

    // ---- INetTransport -----------------------------------------------------------------------

    public void Send(uint peer, byte channel, ReadOnlySpan<byte> data, Reliability reliability)
    {
        Connection? connection = FindByPeer(peer);
        if ((connection == null) || (connection.State == ConnectionState.Disconnected))
        {
            return;
        }

        if ((uint)data.Length > m_config.MaxMessageBytes)
        {
            GlobalLogger.Log(LogLevel.Warning,
                $"Net: message {data.Length} B exceeds maxMessageBytes {m_config.MaxMessageBytes}, dropped");
            return;
        }

        int limit = FragmentPayloadLimit;
        if (reliability != Reliability.ReliableOrdered)
        {
            // Unreliable messages are single datagram on purpose: fragmenting fire and forget
            // data makes no sense, because one lost piece orphans the rest with nothing to ask
            // for it again.
            if (data.Length > limit)
            {
                GlobalLogger.Log(LogLevel.Warning,
                    $"Net: unreliable message {data.Length} B exceeds one datagram ({limit} B), dropped");
                return;
            }

            OutMessage message = new OutMessage
            {
                Channel = channel,
                Reliable = false,
            };

            if (reliability == Reliability.UnreliableSequenced)
            {
                message.Sequenced = true;
                _ = connection.NextOutSequenced.TryGetValue(channel, out ushort next);
                message.Id = next;
                connection.NextOutSequenced[channel] = (ushort)(next + 1);
            }

            message.Data.AddRange(data);
            connection.PendingUnreliable.Add(message);
            return;
        }

        // A peer that stays connected but stops acking would grow the queue without end.
        int pieces = int.Max((data.Length + limit - 1) / limit, 1);
        if ((connection.UnackedReliable.Count + pieces) > (int)m_config.MaxQueuedReliable)
        {
            GlobalLogger.Log(LogLevel.Warning,
                $"Net: peer {connection.PeerId}: {connection.UnackedReliable.Count} reliable messages unacked, over MaxQueuedReliable {m_config.MaxQueuedReliable}, disconnecting");
            SendControl(connection, PacketType.Disconnect);
            connection.State = ConnectionState.Disconnected;
            PushEvent(NetEventKind.Disconnected, connection.PeerId, 0, default);
            return;
        }

        if (data.Length <= limit)
        {
            OutMessage message = new OutMessage
            {
                Channel = channel,
                Reliable = true,
                Id = connection.NextOutReliableId,
            };

            connection.NextOutReliableId++;
            message.Data.AddRange(data);
            connection.UnackedReliable.Add(message);
            return;
        }

        uint fragmentCount = (uint)((data.Length + limit - 1) / limit);
        uint group = connection.NextFragGroup;
        connection.NextFragGroup++;
        for (uint i = 0; i < fragmentCount; i++)
        {
            int offset = (int)i * limit;
            int length = int.Min(limit, data.Length - offset);
            OutMessage message = new OutMessage
            {
                Channel = channel,
                Reliable = true,
                Id = connection.NextOutReliableId,
                Fragmented = true,
                FragGroup = group,
                FragIndex = i,
                FragCount = fragmentCount,
            };

            connection.NextOutReliableId++;
            message.Data.AddRange(data.Slice(offset, length));
            connection.UnackedReliable.Add(message);
        }
    }

    public void Disconnect(uint peer)
    {
        Connection? connection = FindByPeer(peer);
        if ((connection == null) || (connection.State == ConnectionState.Disconnected))
        {
            return;
        }

        SendControl(connection, PacketType.Disconnect);
        connection.State = ConnectionState.Disconnected;
    }

    /// Says goodbye to every connection, connected or still connecting, as Disconnect does to
    /// one: the other ends hear it at once instead of waiting out their timeout.
    public void DisconnectAll()
    {
        foreach (Connection connection in m_connections)
        {
            if (connection.State == ConnectionState.Disconnected)
            {
                continue;
            }

            SendControl(connection, PacketType.Disconnect);
            connection.State = ConnectionState.Disconnected;
        }
    }

    public bool Poll(NetEvent outEvent)
    {
        ArgumentNullException.ThrowIfNull(outEvent);

        if (m_eventHead >= m_events.Count)
        {
            return false;
        }

        QueuedEvent entry = m_events[m_eventHead];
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

    public void Update(float deltaMs)
    {
        m_nowMs += deltaMs;
        ReceiveAll();
        foreach (Connection connection in m_connections)
        {
            UpdateConnection(connection);
        }

        RemoveDisconnected();
    }

    public TransportStats Stats(uint peer)
    {
        TransportStats stats = default;
        Connection? connection = FindByPeer(peer);
        if (connection != null)
        {
            stats.RttMs = (float)connection.RttMs;
            stats.SentBytes = connection.SentBytes;
            stats.RecvBytes = connection.RecvBytes;
        }

        return stats;
    }

    // ---- Connection table --------------------------------------------------------------------

    /// True when seq1 is strictly newer than seq2, accounting for the sixteen bit wrap. Half the
    /// space is the boundary: past that a "newer" value is really an older one that wrapped.
    private static bool SeqGreater(ushort seq1, ushort seq2) =>
        ((seq1 > seq2) && ((uint)(seq1 - seq2) <= 0x8000))
        || ((seq1 < seq2) && ((uint)(seq2 - seq1) > 0x8000));

    /// Whether a message is inside the send window. UnackedReliable is in id order, oldest first.
    private static bool InSendWindow(Connection connection, OutMessage message) =>
        (ushort)(message.Id - connection.UnackedReliable[0].Id) < ReliableWindow;

    /// The live connection to remote, or a new one. One that has disconnected is let go first, so
    /// connecting again starts a session from nothing rather than carrying the old one's sequences
    /// and message ids.
    private Connection OpenConnection(DatagramEndpoint remote)
    {
        Connection? existing = FindByRemote(remote);
        if (existing != null)
        {
            if (existing.State != ConnectionState.Disconnected)
            {
                return existing;
            }

            Forget(existing);
        }

        Connection connection = new Connection
        {
            PeerId = m_nextPeer,
            Remote = remote,
            LastRecvMs = m_nowMs,
        };

        m_nextPeer++;
        m_connections.Add(connection);
        m_byRemote[remote] = connection;
        m_byPeer[connection.PeerId] = connection;
        return connection;
    }

    /// Takes a connection out of the lookups, so its address is free for a new one. It stays in
    /// the list (its peer finds nothing) until RemoveDisconnected drops it.
    private void Forget(Connection connection)
    {
        if (m_byRemote.TryGetValue(connection.Remote, out Connection? byRemote)
            && ReferenceEquals(byRemote, connection))
        {
            _ = m_byRemote.Remove(connection.Remote);
        }

        if (m_byPeer.TryGetValue(connection.PeerId, out Connection? byPeer)
            && ReferenceEquals(byPeer, connection))
        {
            _ = m_byPeer.Remove(connection.PeerId);
        }
    }

    /// Drops the connections that have disconnected. Their Disconnected events are queued
    /// already, and nothing is said on the wire for them any more. The socket lets go of an
    /// address no session uses any more (a WebSocket client's connection); one a new session took
    /// over stays open.
    private void RemoveDisconnected()
    {
        for (int i = m_connections.Count - 1; i >= 0; i--)
        {
            Connection connection = m_connections[i];
            if (connection.State != ConnectionState.Disconnected)
            {
                continue;
            }

            Forget(connection);
            DatagramEndpoint remote = connection.Remote;
            m_connections.RemoveAt(i);
            if (!m_byRemote.ContainsKey(remote))
            {
                m_socket.CloseRemote(remote);
            }
        }
    }

    private Connection? FindByPeer(uint peer) =>
        m_byPeer.TryGetValue(peer, out Connection? connection) ? connection : null;

    private Connection? FindByRemote(DatagramEndpoint remote) =>
        m_byRemote.TryGetValue(remote, out Connection? connection) ? connection : null;

    /// A session token: nonzero, and, drawn from the system's entropy, unlikely to repeat across
    /// a client's restarts.
    private uint NewToken()
    {
        uint token = m_random.NextU32();
        return (token == 0) ? 1 : token;
    }

    private void PushEvent(NetEventKind kind, uint peer, byte channel, ReadOnlySpan<byte> payload)
    {
        QueuedEvent entry = new QueuedEvent
        {
            Kind = kind,
            PeerId = peer,
            Channel = channel,
        };

        entry.Payload.AddRange(payload);
        m_events.Add(entry);
    }

    // ---- Sending ------------------------------------------------------------------------------

    private void RawSend(Connection connection, BitWriter writer)
    {
        ReadOnlySpan<byte> bytes = writer.Data;
        connection.SentBytes += (uint)bytes.Length;
        m_socket.Send(connection.Remote, bytes);
        connection.LastSendMs = m_nowMs;
    }

    /// Client: the request, or once challenged, the response with the server's cookie.
    private void SendConnectRequest(Connection connection)
    {
        BitWriter writer = new BitWriter();
        writer.WriteU16(m_config.ProtocolId);
        writer.WriteU8((byte)(connection.HaveCookie
            ? PacketType.ConnectResponse
            : PacketType.ConnectRequest));
        writer.WriteU32(connection.Token);

        // The request's is padding, to HandshakeBytes.
        writer.WriteU64(connection.HaveCookie ? connection.Cookie : 0);
        RawSend(connection, writer);
        connection.LastConnectSendMs = m_nowMs;
    }

    /// Server: a packet to an address it holds no connection for (a challenge, a refusal).
    private void SendStateless(DatagramEndpoint to, PacketType type, uint token, bool withCookie,
        ulong cookie = 0)
    {
        BitWriter writer = new BitWriter();
        writer.WriteU16(m_config.ProtocolId);
        writer.WriteU8((byte)type);
        writer.WriteU32(token);
        if (withCookie)
        {
            writer.WriteU64(cookie);
        }

        m_socket.Send(to, writer.Data);
    }

    /// The cookie for a handshake from remote with token in cookie window window: a hash keyed by
    /// this transport's secret, so only an address that received the challenge can answer it.
    private ulong Cookie(DatagramEndpoint remote, uint token, ulong window)
    {
        Span<byte> input = stackalloc byte[28];
        BitConverter.TryWriteBytes(input, m_cookieSecret);
        BitConverter.TryWriteBytes(input[8..], remote.Value);
        BitConverter.TryWriteBytes(input[16..], token);
        BitConverter.TryWriteBytes(input[20..], window);

        Sha256Digest digest = Sha256.Of(input);
        Span<byte> bytes = stackalloc byte[Sha256Digest.Size];
        digest.CopyTo(bytes);
        return BitConverter.ToUInt64(bytes);
    }

    private bool CookieValid(DatagramEndpoint remote, uint token, ulong cookie)
    {
        ulong window = CookieWindowNow;
        return (cookie == Cookie(remote, token, window))
            || ((window > 0) && (cookie == Cookie(remote, token, window - 1)));
    }

    private int LiveConnections()
    {
        int live = 0;
        foreach (Connection connection in m_connections)
        {
            if (connection.State != ConnectionState.Disconnected)
            {
                live++;
            }
        }

        return live;
    }

    /// A control packet, carrying the session's token so the far end can tell this session from an
    /// earlier one at the same address.
    private void SendControl(Connection connection, PacketType type)
    {
        BitWriter writer = new BitWriter();
        writer.WriteU16(m_config.ProtocolId);
        writer.WriteU8((byte)type);
        writer.WriteU32(connection.Token);
        RawSend(connection, writer);
    }

    /// How long to wait before resending an unacked reliable: scaled to the round trip so a slow
    /// link is not flooded, and clamped so a fast one still backs off. Before a round trip is
    /// measured, InitialResendMs doubled per resend: the floor alone resent every message every
    /// 20 ms on a link whose acks had not come back yet.
    private double ResendTimeout(Connection connection, OutMessage message)
    {
        double timeout = connection.RttMs * 1.5;
        if (!connection.RttSampled)
        {
            timeout = m_config.InitialResendMs;
            for (uint i = 1; (i < message.SendCount) && (timeout < m_config.MaxResendMs); i++)
            {
                timeout *= 2.0;
            }
        }

        return double.Clamp(timeout, m_config.MinResendMs, m_config.MaxResendMs);
    }

    private bool AnyReliableDue(Connection connection)
    {
        foreach (OutMessage message in connection.UnackedReliable)
        {
            if (!InSendWindow(connection, message))
            {
                break;
            }

            if ((m_nowMs - message.LastSentMs) >= ResendTimeout(connection, message))
            {
                return true;
            }
        }

        return false;
    }

    /// Builds and sends one Data packet: the header, then as many DUE reliable messages and then
    /// pending unreliable ones as the byte budget allows.
    private void SendDataPacket(Connection connection)
    {
        BitWriter writer = new BitWriter();
        writer.WriteU16(m_config.ProtocolId);
        writer.WriteU8((byte)PacketType.Data);

        // The session's: a packet of another session at this address is dropped.
        writer.WriteU32(connection.Token);

        ushort seq = connection.LocalSeq;
        connection.LocalSeq++;
        writer.WriteU16(seq);

        // Nothing received yet, nothing acked: an ack of the default sequence would retire the far
        // end's first packet, lost or not, and with it the reliable messages it carried.
        writer.WriteBool(connection.AnyReceived);
        if (connection.AnyReceived)
        {
            writer.WriteU16(connection.RemoteSeq);
            writer.WriteU32(connection.ReceivedBits);
        }

        SentPacket record = new SentPacket
        {
            Seq = seq,
            SendTimeMs = m_nowMs,
        };

        List<OutMessage> chosen = [];
        int budget = (int)m_config.MaxPacketBytes;

        foreach (OutMessage message in connection.UnackedReliable)
        {
            // Past the window: it waits for the window to move.
            if (!InSendWindow(connection, message))
            {
                break;
            }

            // Not due yet: the round-trip-timed resend is what stops every packet from carrying
            // every outstanding message on a slow link.
            if ((m_nowMs - message.LastSentMs) < ResendTimeout(connection, message))
            {
                continue;
            }

            if ((message.Data.Count + ReliableOverhead) > budget)
            {
                break;
            }

            chosen.Add(message);
            budget -= message.Data.Count + ReliableOverhead;
            record.ReliableIds.Add(message.Id);
            message.LastSentMs = m_nowMs;
            message.SendCount++;
        }

        int unreliableTaken = 0;
        foreach (OutMessage message in connection.PendingUnreliable)
        {
            if ((message.Data.Count + UnreliableOverhead) > budget)
            {
                break;
            }

            chosen.Add(message);
            budget -= message.Data.Count + UnreliableOverhead;
            unreliableTaken++;
        }

        // One that fits no packet at all (unreliable messages are not fragmented) goes, rather
        // than holding the queue up for ever.
        if ((unreliableTaken == 0) && (connection.PendingUnreliable.Count > 0)
            && ((connection.PendingUnreliable[0].Data.Count + UnreliableOverhead)
                > (int)m_config.MaxPacketBytes))
        {
            unreliableTaken = 1;
        }

        writer.WriteVarU32((uint)chosen.Count);
        foreach (OutMessage message in chosen)
        {
            writer.WriteU8(message.Channel);
            writer.WriteBool(message.Reliable);
            if (!message.Reliable)
            {
                writer.WriteBool(message.Sequenced);
                if (message.Sequenced)
                {
                    writer.WriteU16(message.Id);
                }
            }
            else
            {
                writer.WriteU16(message.Id);
                writer.WriteBool(message.Fragmented);
                if (message.Fragmented)
                {
                    writer.WriteVarU32(message.FragGroup);
                    writer.WriteVarU32(message.FragIndex);
                    writer.WriteVarU32(message.FragCount);
                }
            }

            writer.WriteVarU32((uint)message.Data.Count);
            writer.WriteBytes(CollectionsMarshal.AsSpan(message.Data));
        }

        // Unreliable is sent once. Only those this packet carried leave the queue (they were
        // written above, so they may go now); the rest go in the next packet. Dropping the rest,
        // as this once did, lost every unreliable message past the first packet's worth.
        if (unreliableTaken > 0)
        {
            connection.PendingUnreliable.RemoveRange(0, unreliableTaken);
        }

        RecordSent(connection, record);
        RawSend(connection, writer);
    }

    private static void RecordSent(Connection connection, SentPacket record) =>
        connection.SentWindow[record.Seq % SentWindowLimit] = record;

    private void UpdateConnection(Connection connection)
    {
        if (connection.State == ConnectionState.Disconnected)
        {
            return;
        }

        if ((m_nowMs - connection.LastRecvMs) > m_config.TimeoutMs)
        {
            connection.State = ConnectionState.Disconnected;
            PushEvent(NetEventKind.Disconnected, connection.PeerId, 0, default);
            return;
        }

        if (connection.State == ConnectionState.Connecting)
        {
            if ((m_nowMs - connection.LastConnectSendMs) >= m_config.ConnectResendMs)
            {
                SendConnectRequest(connection);
            }

            return;
        }

        // Connected: send when a reliable is due, an unreliable is queued, an ack is owed, or a
        // keepalive is due. The resend being round-trip-timed is what keeps this from flooding
        // once per tick.
        bool haveWork = AnyReliableDue(connection) || (connection.PendingUnreliable.Count > 0);
        bool keepAliveDue = (m_nowMs - connection.LastSendMs) >= m_config.KeepAliveMs;
        if (haveWork || connection.AckPending || keepAliveDue)
        {
            connection.AckPending = false;
            SendDataPacket(connection);

            // As many packets as the due work fills (a delta bigger than a packet, a burst), up to
            // a cap: one an update drained a big delta over several updates while the next ones
            // queued behind it, and the lag grew without end. Each reliable sent is stamped, so
            // the loop ends.
            for (uint more = 1; (more < m_config.MaxPacketsPerUpdate)
                && (AnyReliableDue(connection) || (connection.PendingUnreliable.Count > 0));
                more++)
            {
                SendDataPacket(connection);
            }
        }
    }

    // ---- Receiving ----------------------------------------------------------------------------

    private void ReceiveAll()
    {
        while (m_socket.Receive(out DatagramEndpoint from, m_receiveBuffer))
        {
            HandlePacket(from, m_receiveBuffer.ToArray());
        }
    }

    private void HandlePacket(DatagramEndpoint from, byte[] bytes)
    {
        BitReader reader = new BitReader(bytes);
        ushort protocol = reader.ReadU16();
        byte typeRaw = reader.ReadU8();

        // A foreign or corrupt packet, or a type this version does not know, is dropped before
        // anything else is read from it.
        if (!reader.Ok || (protocol != m_config.ProtocolId)
            || (typeRaw > (byte)PacketType.ConnectResponse))
        {
            return;
        }

        PacketType type = (PacketType)typeRaw;
        Connection? connection = FindByRemote(from);

        // Every packet carries its session's token, Data included.
        uint token = reader.ReadU32();
        if (!reader.Ok)
        {
            return;
        }

        switch (type)
        {
            case PacketType.ConnectRequest:
                // Nothing is kept for a request: it is answered with a challenge, which only the
                // address that sent it receives, so a spoofed request costs one packet and no
                // peer.
                if (!m_accepting || (bytes.Length < HandshakeBytes))
                {
                    return;
                }

                if ((connection != null) && (connection.Token == token)
                    && (connection.State != ConnectionState.Disconnected))
                {
                    // Re-accept: our accept was lost, and the client is still asking.
                    connection.LastRecvMs = m_nowMs;
                    SendControl(connection, PacketType.ConnectAccept);
                    return;
                }

                SendStateless(from, PacketType.Challenge, token, true,
                    Cookie(from, token, CookieWindowNow));
                return;

            case PacketType.Challenge:
            {
                ulong challengeCookie = reader.ReadU64();
                if (!reader.Ok || (connection == null) || (connection.Token != token)
                    || (connection.State != ConnectionState.Connecting))
                {
                    return;
                }

                connection.Cookie = challengeCookie;
                connection.HaveCookie = true;

                // The response, now.
                SendConnectRequest(connection);
                return;
            }

            case PacketType.ConnectResponse:
            {
                ulong responseCookie = reader.ReadU64();
                if (!m_accepting || !reader.Ok || !CookieValid(from, token, responseCookie))
                {
                    return;
                }

                if ((connection != null) && (connection.Token == token)
                    && (connection.State != ConnectionState.Disconnected))
                {
                    // Re-accept: our first accept was lost, and the client is still asking.
                    connection.LastRecvMs = m_nowMs;
                    SendControl(connection, PacketType.ConnectAccept);
                    return;
                }

                bool replaces = (connection != null)
                    && (connection.State != ConnectionState.Disconnected);
                if (!replaces && (LiveConnections() >= (int)m_config.MaxPeers))
                {
                    // Full: the client hears it and stops trying.
                    SendStateless(from, PacketType.Disconnect, token, false);
                    return;
                }

                if (replaces)
                {
                    // Another session from the same address (the client restarted, or connected
                    // again): the old one is over, and its state must not carry into the new one.
                    connection!.State = ConnectionState.Disconnected;
                    PushEvent(NetEventKind.Disconnected, connection.PeerId, 0, default);
                }

                Connection opened = OpenConnection(from);
                opened.State = ConnectionState.Connected;
                opened.Token = token;
                opened.LastRecvMs = m_nowMs;
                SendControl(opened, PacketType.ConnectAccept);
                PushEvent(NetEventKind.Connected, opened.PeerId, 0, default);
                return;
            }

            case PacketType.ConnectAccept:
                // An accept for an earlier session (a late one, or a resend) is not this one's.
                if ((connection == null) || (connection.Token != token))
                {
                    return;
                }

                connection.LastRecvMs = m_nowMs;
                if (connection.State == ConnectionState.Connecting)
                {
                    connection.State = ConnectionState.Connected;
                    PushEvent(NetEventKind.Connected, connection.PeerId, 0, default);
                }

                return;

            case PacketType.Disconnect:
                if ((connection != null) && (connection.Token == token)
                    && (connection.State != ConnectionState.Disconnected))
                {
                    connection.State = ConnectionState.Disconnected;
                    PushEvent(NetEventKind.Disconnected, connection.PeerId, 0, default);
                }

                return;

            case PacketType.Data:
            default:
                break;
        }

        if ((connection == null) || (connection.State == ConnectionState.Disconnected)
            || (connection.Token != token))
        {
            return;
        }

        connection.RecvBytes += (uint)bytes.Length;
        connection.LastRecvMs = m_nowMs;
        connection.AckPending = true;

        ushort seq = reader.ReadU16();
        bool hasAck = reader.ReadBool();
        ushort ack = 0;
        uint ackBits = 0;
        if (hasAck)
        {
            ack = reader.ReadU16();
            ackBits = reader.ReadU32();
        }

        if (!reader.Ok)
        {
            return;
        }

        if (hasAck)
        {
            ProcessAcks(connection, ack, ackBits);
        }

        UpdateReceivedHistory(connection, seq);

        uint count = reader.ReadVarU32();
        for (uint i = 0; (i < count) && reader.Ok; i++)
        {
            byte channel = reader.ReadU8();
            bool reliable = reader.ReadBool();
            ushort id = 0;
            bool sequenced = false;
            bool fragmented = false;
            uint fragGroup = 0;
            uint fragIndex = 0;
            uint fragCount = 1;
            if (!reliable)
            {
                sequenced = reader.ReadBool();
                if (sequenced)
                {
                    id = reader.ReadU16();
                }
            }
            else
            {
                id = reader.ReadU16();
                fragmented = reader.ReadBool();
                if (fragmented)
                {
                    fragGroup = reader.ReadVarU32();
                    fragIndex = reader.ReadVarU32();
                    fragCount = reader.ReadVarU32();
                }
            }

            uint length = reader.ReadByteCount();

            // One message fits one datagram by construction, so a longer claim is a corrupt or
            // hostile packet and the rest of it is not worth reading.
            if (!reader.Ok || (length > m_config.MaxPacketBytes))
            {
                return;
            }

            byte[] payload = new byte[(int)length];
            if (length > 0)
            {
                reader.ReadBytes(payload);
            }

            if (!reader.Ok)
            {
                return;
            }

            if (reliable)
            {
                DeliverReliable(connection, id, channel, fragmented, fragGroup, fragIndex,
                    fragCount, payload);
            }
            else if (!sequenced || TakeSequenced(connection, channel, id))
            {
                PushEvent(NetEventKind.Received, connection.PeerId, channel, payload);
            }
        }
    }

    /// Retires sent packets named by the ack and its history, acks their reliable messages and
    /// samples the round trip.
    private void ProcessAcks(Connection connection, ushort ack, uint ackBits)
    {
        AckOne(connection, ack);
        for (int bit = 0; bit < 32; bit++)
        {
            if ((ackBits & (1u << bit)) != 0)
            {
                AckOne(connection, (ushort)(ack - (bit + 1)));
            }
        }
    }

    private void AckOne(Connection connection, ushort seq)
    {
        SentPacket? packet = connection.SentWindow[seq % SentWindowLimit];
        if ((packet == null) || (packet.Seq != seq) || packet.Acked)
        {
            return;
        }

        packet.Acked = true;
        double sample = m_nowMs - packet.SendTimeMs;

        // A running average rather than the latest sample, so one delayed ack does not swing the
        // resend timing.
        connection.RttMs = !connection.RttSampled
            ? sample
            : ((connection.RttMs * 0.9) + (sample * 0.1));
        connection.RttSampled = true;
        foreach (ushort messageId in packet.ReliableIds)
        {
            AckReliableMessage(connection, messageId);
        }
    }

    /// Whether a sequenced message numbered id is newer than the last delivered on its channel,
    /// noting it if so. A stale one (reordered behind a newer one, or duplicated) is dropped.
    private static bool TakeSequenced(Connection connection, byte channel, ushort id)
    {
        if (connection.LastInSequenced.TryGetValue(channel, out ushort last)
            && !SeqGreater(id, last))
        {
            return false;
        }

        connection.LastInSequenced[channel] = id;
        return true;
    }

    private static void AckReliableMessage(Connection connection, ushort id)
    {
        for (int i = 0; i < connection.UnackedReliable.Count; i++)
        {
            if (connection.UnackedReliable[i].Id == id)
            {
                connection.UnackedReliable.RemoveAt(i);
                return;
            }
        }
    }

    /// Folds one received sequence into the ack history the next outgoing packet reports.
    private static void UpdateReceivedHistory(Connection connection, ushort seq)
    {
        if (!connection.AnyReceived)
        {
            connection.AnyReceived = true;
            connection.RemoteSeq = seq;
            connection.ReceivedBits = 0;
            return;
        }

        if (SeqGreater(seq, connection.RemoteSeq))
        {
            ushort shift = (ushort)(seq - connection.RemoteSeq);

            // A jump of thirty two or more leaves nothing of the old history to keep.
            connection.ReceivedBits = (shift >= 32)
                ? 0
                : ((connection.ReceivedBits << shift) | (1u << (shift - 1)));
            connection.RemoteSeq = seq;
        }
        else
        {
            ushort difference = (ushort)(connection.RemoteSeq - seq);
            if ((difference >= 1) && (difference <= 32))
            {
                connection.ReceivedBits |= 1u << (difference - 1);
            }
        }
    }

    // ---- Ordered reliable delivery ------------------------------------------------------------

    /// Releases in id order, buffering what arrives early and dropping what arrives twice.
    private void DeliverReliable(Connection connection, ushort id, byte channel, bool fragmented,
        uint fragGroup, uint fragIndex, uint fragCount, ReadOnlySpan<byte> payload)
    {
        // Already delivered: a resend that crossed with our ack.
        if (SeqGreater(connection.NextInReliableId, id)
            || (id == (ushort)(connection.NextInReliableId - 1)))
        {
            return;
        }

        if (id != connection.NextInReliableId)
        {
            // Early: buffer it unless it is already buffered, or past the window, which a sender
            // keeping to it never sends (the buffer is bounded by the window, not by the peer).
            if ((ushort)(id - connection.NextInReliableId) >= ReliableWindow)
            {
                return;
            }

            foreach (BufferedIn buffered in connection.ReorderBuffer)
            {
                if (buffered.Id == id)
                {
                    return;
                }
            }

            BufferedIn entry = new BufferedIn
            {
                Id = id,
                Channel = channel,
                Fragmented = fragmented,
                FragGroup = fragGroup,
                FragIndex = fragIndex,
                FragCount = fragCount,
            };

            entry.Data.AddRange(payload);
            connection.ReorderBuffer.Add(entry);
            return;
        }

        ReleaseMessage(connection, channel, fragmented, fragGroup, fragIndex, fragCount, payload);
        connection.NextInReliableId++;

        // Whatever was waiting on this one can now go too.
        while (true)
        {
            bool released = false;
            for (int i = 0; i < connection.ReorderBuffer.Count; i++)
            {
                BufferedIn buffered = connection.ReorderBuffer[i];
                if (buffered.Id != connection.NextInReliableId)
                {
                    continue;
                }

                connection.ReorderBuffer.RemoveAt(i);
                ReleaseMessage(connection, buffered.Channel, buffered.Fragmented,
                    buffered.FragGroup, buffered.FragIndex, buffered.FragCount,
                    CollectionsMarshal.AsSpan(buffered.Data));
                connection.NextInReliableId++;
                released = true;
                break;
            }

            if (!released)
            {
                break;
            }
        }
    }

    private void LogOversizedMessage(Connection connection)
    {
        if (!m_oversizedLogged)
        {
            GlobalLogger.Log(LogLevel.Warning,
                $"Net: peer {connection.PeerId}: a fragmented message over MaxMessageBytes {m_config.MaxMessageBytes}, dropped");
            m_oversizedLogged = true;
        }
    }

    /// One reliable message, in order. A whole message is delivered as it is; a fragment is
    /// appended to the reassembly and the whole goes up when the last one lands.
    private void ReleaseMessage(Connection connection, byte channel, bool fragmented,
        uint fragGroup, uint fragIndex, uint fragCount, ReadOnlySpan<byte> payload)
    {
        if (!fragmented)
        {
            PushEvent(NetEventKind.Received, connection.PeerId, channel, payload);
            return;
        }

        Reassembly reassembly = connection.Reassembly;
        if (fragIndex == 0)
        {
            // Every fragment carries at least a byte, so more fragments than MaxMessageBytes
            // cannot make a message this end takes.
            if ((fragCount == 0) || (fragCount > m_config.MaxMessageBytes))
            {
                reassembly.Reset();
                LogOversizedMessage(connection);
                return;
            }

            reassembly.Reset();
            reassembly.Active = true;
            reassembly.Group = fragGroup;
            reassembly.Count = fragCount;
            reassembly.Channel = channel;
        }

        // Out of sequence, which ordered delivery should have made impossible. Dropped rather than
        // stitched into the wrong message.
        if (!reassembly.Active || (reassembly.Group != fragGroup)
            || (reassembly.NextIndex != fragIndex))
        {
            reassembly.Active = false;
            return;
        }

        if ((reassembly.Data.Count + payload.Length) > (int)m_config.MaxMessageBytes)
        {
            // Bigger than a message may be: the sender's limit is this end's, so this is a peer
            // not keeping to it. What it sent so far is let go, and the rest is dropped.
            reassembly.Reset();
            LogOversizedMessage(connection);
            return;
        }

        reassembly.Data.AddRange(payload);
        reassembly.NextIndex++;
        if (reassembly.NextIndex >= reassembly.Count)
        {
            PushEvent(NetEventKind.Received, connection.PeerId, reassembly.Channel,
                CollectionsMarshal.AsSpan(reassembly.Data));
            reassembly.Reset();
        }
    }

    /// A message queued to go out. A reliable one lives here until it is acked.
    private sealed class OutMessage
    {
        public byte Channel;
        public bool Reliable;

        /// Reliable: its message id. Sequenced: its number on its channel.
        public ushort Id;

        /// Unreliable, but a stale one is dropped at the far end (UnreliableSequenced).
        public bool Sequenced;

        // A large reliable message is split into pieces with CONSECUTIVE ids and a shared group,
        // so ordered delivery hands them to the receiver in order and reassembly is a running
        // append rather than a sparse buffer.
        public bool Fragmented;
        public uint FragGroup;
        public uint FragIndex;
        public uint FragCount = 1;

        /// Far in the past, so the first send is always due.
        public double LastSentMs = -1.0e9;

        /// Times sent. Before a round trip is measured, each resend waits twice the last.
        public uint SendCount;

        public List<byte> Data = [];
    }

    /// A Data packet we sent, kept until it is acked so the ack can retire its messages and sample
    /// the round trip.
    private sealed class SentPacket
    {
        public ushort Seq;
        public double SendTimeMs;
        public bool Acked;
        public List<ushort> ReliableIds = [];
    }

    /// A reliable message that arrived ahead of its turn.
    private sealed class BufferedIn
    {
        public ushort Id;
        public byte Channel;
        public bool Fragmented;
        public uint FragGroup;
        public uint FragIndex;
        public uint FragCount = 1;
        public List<byte> Data = [];
    }

    /// The fragments of one large reliable message, accumulating. Ordered delivery means they
    /// arrive one at a time and in sequence, so one of these per connection is enough.
    private sealed class Reassembly
    {
        public bool Active;
        public uint Group;
        public uint NextIndex;
        public uint Count;
        public byte Channel;
        public List<byte> Data = [];

        public void Reset()
        {
            Active = false;
            Group = 0;
            NextIndex = 0;
            Count = 0;
            Channel = 0;
            Data.Clear();
        }
    }

    /// One queued event waiting to be drained by Poll.
    private sealed class QueuedEvent
    {
        public NetEventKind Kind = NetEventKind.Received;
        public uint PeerId = Peer.Invalid;
        public byte Channel;
        public List<byte> Payload = [];
    }

    /// Everything known about one remote.
    private sealed class Connection
    {
        public uint PeerId = Peer.Invalid;
        public DatagramEndpoint Remote;
        public ConnectionState State = ConnectionState.Connecting;

        /// The session's token, which the client picks and the server echoes: a request with
        /// another one from the same address is a new session (a client that restarted), not a
        /// resend of this one's.
        public uint Token;

        // Outgoing sequencing and ack tracking.
        public ushort LocalSeq;

        /// The highest Data sequence received.
        public ushort RemoteSeq;

        /// Which of the thirty two packets before RemoteSeq arrived.
        public uint ReceivedBits;

        public bool AnyReceived;

        /// The sent packets kept for acking, by sequence modulo the window: a slot holds the
        /// newest packet with that remainder, so an ack finds its packet without a search.
        public SentPacket?[] SentWindow = new SentPacket?[SentWindowLimit];

        // Reliable messages.
        public ushort NextOutReliableId;
        public uint NextFragGroup;
        public List<OutMessage> UnackedReliable = [];
        public List<OutMessage> PendingUnreliable = [];

        /// The next id to release upward.
        public ushort NextInReliableId;

        public List<BufferedIn> ReorderBuffer = [];
        public Reassembly Reassembly = new Reassembly();

        // Sequenced unreliable messages, per channel.
        public Dictionary<byte, ushort> NextOutSequenced = [];

        /// The newest number delivered on each channel; one at or before it is stale.
        public Dictionary<byte, ushort> LastInSequenced = [];

        // Timing.
        public double RttMs;

        /// An ack has measured a round trip (a 0 ms one counts).
        public bool RttSampled;

        public double LastRecvMs;
        public double LastSendMs = -1000.0;
        public double LastConnectSendMs = -1000.0;

        /// Client: the server's challenge, echoed until accepted.
        public ulong Cookie;

        public bool HaveCookie;

        /// Data arrived since our last send, so an ack is owed promptly.
        public bool AckPending;

        public uint SentBytes;
        public uint RecvBytes;
    }
}
