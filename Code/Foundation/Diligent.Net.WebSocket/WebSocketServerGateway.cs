using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Diligent.Http;
using Diligent.Net.Tls;

namespace Diligent.Net.WebSocket;

/// The pump model websocket server: accept, upgrade, decode frames, queue events.
///
/// A websocket connection BEGINS as an HTTP request, so the handshake is parsed with the HTTP
/// message parser rather than a second hand rolled one. After the 101 the connection speaks
/// binary frames, which are message oriented and so map one to one onto the datagram seam the
/// whole net stack rides.
///
/// TLS (wss://) is the gateway's when the host hands it a backend and a certificate
/// (WebSocketTls): each connection then runs a TLS session before the upgrade, through
/// Diligent.Net.Tls's streams. A proxy in front of a plain gateway stays the way for a host with
/// no certificate.
///
/// SINGLE THREADED, like the HTTP server.
public sealed class WebSocketServerGateway : IDisposable
{
    /// How long a connection may take to finish its upgrade, and how long an upgraded client may
    /// send nothing, before it is closed (SetDeadlines changes them).
    public const double DefaultHandshakeSeconds = 10.0;
    public const double DefaultIdleSeconds = 30.0;

    /// The handshake head cap. Far past a real upgrade request, and small enough that an
    /// unauthenticated peer cannot make the gateway buffer.
    private const int HandshakeCap = 4096;
    private const int ReadChunk = 4096;

    private readonly TcpListener m_listener;
    private readonly List<Client> m_clients = [];
    private readonly List<WsGatewayEvent> m_events = [];

    /// Scratch reused across a pump, so a busy tick does not allocate per read.
    private readonly List<byte> m_scratch = [];
    private readonly WsFrame m_scratchFrame = new WsFrame();

    /// BORROWED: the application's, outliving the gateway. Null for ws:// alone.
    private readonly ITlsBackend? m_tls;
    private readonly TlsServerConfig? m_tlsConfig;

    /// Most clients connected at once: past it a pending connection is dropped, which closes it.
    /// A host sets it to its session's ReliableConfig.MaxPeers (SetMaxClients), which it is by
    /// default, so browser peers count against the one limit the session holds.
    private int m_maxClients = (int)ReliableConfig.Create().MaxPeers;

    private readonly string m_failure = string.Empty;
    private int m_eventHead;
    private uint m_nextClientId = 1;
    private double m_handshakeSeconds = DefaultHandshakeSeconds;
    private double m_idleSeconds = DefaultIdleSeconds;
    private bool m_disposed;

    /// Binds the listener. Nought lets the operating system choose; read BoundPort after. With
    /// <paramref name="tls"/> every connection is TLS first (wss://); a certificate or key that
    /// does not load leaves the gateway closed, Failure saying why.
    public WebSocketServerGateway(ushort port, WebSocketTls? tls = null)
    {
        m_listener = new TcpListener(port);
        if (tls == null)
        {
            return;
        }

        m_tls = tls.Backend;
        m_tlsConfig = new TlsServerConfig
        {
            CertificateChainPem = tls.Config.CertificateChainPem,
            PrivateKeyPem = tls.Config.PrivateKeyPem,
            Minimum = tls.Config.Minimum,
            Maximum = tls.Config.Maximum,
        };
        foreach (string protocol in tls.Config.Alpn)
        {
            m_tlsConfig.Alpn.Add(protocol);
        }

        if (m_tls == null)
        {
            m_failure = "wss needs a TLS backend, and none was given";
            return;
        }

        // A certificate or key that does not load fails every connection: say so now, once.
        using ITlsSession probe = m_tls.CreateServer(m_tlsConfig);
        if (probe.State == TlsState.Failed)
        {
            m_failure = probe.Failure;
        }
    }

    public bool IsOpen => m_listener.IsOpen && (m_failure.Length == 0);

    public bool IsSecure => m_tlsConfig != null;

    /// Why the gateway is not open, when its TLS configuration is the reason.
    public string Failure => m_failure;

    public ushort BoundPort => m_listener.BoundPort;

    public int ClientCount => m_clients.Count;

    /// Sets the most clients connected at once (one at the least).
    public void SetMaxClients(uint count) => m_maxClients = Math.Max((int)count, 1);

    /// How long a connection may take to finish its upgrade, and how long an upgraded client may
    /// send nothing, before it is closed: a connection that never upgrades, or goes quiet, would
    /// otherwise hold one of the gateway's slots for good.
    public void SetDeadlines(double handshakeSeconds, double idleSeconds)
    {
        m_handshakeSeconds = handshakeSeconds;
        m_idleSeconds = idleSeconds;
    }

    /// One pump: accept, move each stream on, read, decode, and drop what died.
    public void Pump()
    {
        if (m_failure.Length != 0)
        {
            return;
        }

        AcceptPending();

        foreach (Client client in m_clients)
        {
            if (!client.Dead)
            {
                PumpClient(client);
            }
        }

        for (int i = m_clients.Count - 1; i >= 0; i--)
        {
            if (m_clients[i].Dead)
            {
                // What is still held goes (a close frame, close_notify).
                m_clients[i].Close();
                m_clients.RemoveAt(i);
            }
        }
    }

    /// Fills <paramref name="outEvent"/> with one queued event. False when none remain.
    public bool Poll(WsGatewayEvent outEvent)
    {
        ArgumentNullException.ThrowIfNull(outEvent);

        if (m_eventHead >= m_events.Count)
        {
            return false;
        }

        WsGatewayEvent entry = m_events[m_eventHead];
        m_eventHead++;
        outEvent.Set(entry.Kind, entry.Client, CollectionsMarshal.AsSpan(entry.Payload));

        if (m_eventHead >= m_events.Count)
        {
            m_events.Clear();
            m_eventHead = 0;
        }

        return true;
    }

    /// One binary frame to an upgraded client. An unknown or closed id is a no-op, because a
    /// caller holding a stale id is ordinary rather than exceptional.
    public void SendBinary(uint client, ReadOnlySpan<byte> data)
    {
        foreach (Client entry in m_clients)
        {
            if ((entry.Id != client) || !entry.Upgraded || entry.Dead)
            {
                continue;
            }

            List<byte> frame = [];

            // A SERVER frame is never masked, which is the RFC's asymmetry.
            WebSocketFrame.Encode(WsOpcode.Binary, data, false, 0, frame);
            SendRaw(entry, frame);
            return;
        }
    }

    public void DisconnectClient(uint client)
    {
        foreach (Client entry in m_clients)
        {
            if (entry.Id != client)
            {
                continue;
            }

            List<byte> frame = [];
            WebSocketFrame.Encode(WsOpcode.Close, default, false, 0, frame);
            SendRaw(entry, frame);

            // Closed by its owner, who needs no Disconnected for it.
            entry.Dead = true;
            return;
        }
    }

    /// Closes every connection and the listener.
    ///
    /// The Beef closed each client's stream in a destructor and let the listener's own run. Both
    /// hold a socket, so both need an explicit end here.
    public void Dispose()
    {
        if (m_disposed)
        {
            return;
        }

        m_disposed = true;
        foreach (Client client in m_clients)
        {
            client.Close();
        }

        m_clients.Clear();
        m_listener.Dispose();
    }

    private void AcceptPending()
    {
        while (true)
        {
            TcpSocket? accepted = m_listener.Accept();
            if (accepted == null)
            {
                break;
            }

            if (m_clients.Count >= m_maxClients)
            {
                accepted.Dispose();
                continue;
            }

            Client client = new Client
            {
                Id = m_nextClientId,
                Stream = (m_tlsConfig != null)
                    ? new TlsStream(accepted, m_tls!.CreateServer(m_tlsConfig))
                    : new PlainStream(accepted),
                Handshake = new HttpMessageParser(HttpMessageMode.Request, HandshakeCap),
            };
            m_nextClientId++;
            m_clients.Add(client);
        }
    }

    private void PushEvent(WsGatewayEventKind kind, uint client, ReadOnlySpan<byte> payload)
    {
        WsGatewayEvent entry = new WsGatewayEvent();
        entry.Set(kind, client, payload);
        m_events.Add(entry);
    }

    /// Every way a client ends goes through here: it is closed once, and an upgraded one's owner
    /// hears Disconnected once. Only an UPGRADED client was ever announced, so only that one is
    /// mourned.
    private void Drop(Client client)
    {
        if (client.Dead)
        {
            return;
        }

        client.Dead = true;
        if (client.Upgraded)
        {
            PushEvent(WsGatewayEventKind.Disconnected, client.Id, default);
        }
    }

    /// The stream takes all of it, holding what the socket would not take yet. A send that fails
    /// ends the client.
    private void SendRaw(Client client, List<byte> bytes)
    {
        if (client.Stream!.Send(CollectionsMarshal.AsSpan(bytes)) < 0)
        {
            Drop(client);
        }
    }

    /// Moves the stream's bytes (and a TLS handshake) on; what it already holds is still read
    /// before a closed stream counts. A connection that has not upgraded by the handshake
    /// deadline, or an upgraded one that has sent nothing for the idle deadline, is closed.
    private void PumpClient(Client client)
    {
        bool alive = client.Stream!.Pump();
        ReadClient(client);
        if (!alive)
        {
            Drop(client);
        }
        else if (!client.Upgraded
            && (client.SinceAccept.Elapsed.TotalSeconds > m_handshakeSeconds))
        {
            Drop(client);
        }
        else if (client.Upgraded
            && (client.SinceHeard.Elapsed.TotalSeconds > m_idleSeconds))
        {
            Drop(client);
        }
    }

    private void ReadClient(Client client)
    {
        byte[] chunk = new byte[ReadChunk];
        while (true)
        {
            long got = client.Stream!.Receive(chunk);
            if (got < 0)
            {
                Drop(client);
                return;
            }

            // Would block: nothing more this pump.
            if (got == 0)
            {
                return;
            }

            client.SinceHeard.Restart();

            int offset = 0;
            if (!client.Upgraded)
            {
                if (!AdvanceHandshake(client, chunk, (int)got, ref offset))
                {
                    return;
                }

                // Still mid handshake: read more rather than feeding the frame parser.
                if (!client.Upgraded)
                {
                    continue;
                }
            }

            client.Frames.Push(chunk.AsSpan(offset, (int)got - offset));
            if (client.Frames.Failed)
            {
                Drop(client);
                return;
            }

            if (!DrainFrames(client))
            {
                return;
            }
        }
    }

    /// Feeds handshake bytes and, on completion, answers. False when the client is finished
    /// with, either way.
    ///
    /// The whole read at once: the parser says how much was the request's, and what follows its
    /// head (an eager client's first frame in the same segment) goes to the frame parser.
    private bool AdvanceHandshake(Client client, byte[] chunk, int got, ref int offset)
    {
        while (offset < got)
        {
            // A request starts with its method's letters: anything else (a TLS hello at a ws://
            // gateway) is refused at once, rather than waiting on a head that never ends.
            if (!client.Started)
            {
                byte first = chunk[offset];
                if ((first < (byte)'A') || (first > (byte)'Z'))
                {
                    Drop(client);
                    return false;
                }

                client.Started = true;
            }

            HttpParseState state = client.Handshake!.Push(chunk.AsSpan(offset, got - offset));
            offset += client.Handshake.Consumed;

            if (state == HttpParseState.Failed)
            {
                Reject(client);
                return false;
            }

            if (state != HttpParseState.Complete)
            {
                continue;
            }

            if (!WebSocketHandshake.Validate(client.Handshake, out string key))
            {
                Reject(client);
                return false;
            }

            List<byte> response = [];
            WebSocketHandshake.BuildUpgradeResponse(key, response);
            SendRaw(client, response);

            // A connection the answer could not reach was never announced, so it is not now.
            if (client.Dead)
            {
                return false;
            }

            client.Upgraded = true;
            client.Handshake = null;
            PushEvent(WsGatewayEventKind.Connected, client.Id, default);
            return true;
        }

        return true;
    }

    private void Reject(Client client)
    {
        List<byte> response = [];
        WebSocketHandshake.BuildRejectResponse(response);
        SendRaw(client, response);
        Drop(client);
    }

    /// Handles every decoded frame. False when the client is finished with.
    private bool DrainFrames(Client client)
    {
        while (client.Frames.Next(m_scratchFrame))
        {
            switch (m_scratchFrame.Opcode)
            {
                case WsOpcode.Binary:
                    PushEvent(WsGatewayEventKind.Message, client.Id,
                        CollectionsMarshal.AsSpan(m_scratchFrame.Payload));
                    break;

                case WsOpcode.Ping:
                    // Answered here rather than surfaced: keep-alive is the transport's business.
                    m_scratch.Clear();
                    WebSocketFrame.Encode(WsOpcode.Pong,
                        CollectionsMarshal.AsSpan(m_scratchFrame.Payload), false, 0, m_scratch);
                    SendRaw(client, m_scratch);
                    break;

                case WsOpcode.Pong:
                    // The answer to our own keep-alive. Nothing to do.
                    break;

                case WsOpcode.Close:
                    m_scratch.Clear();
                    WebSocketFrame.Encode(WsOpcode.Close, default, false, 0, m_scratch);
                    SendRaw(client, m_scratch);
                    Drop(client);
                    return false;

                case WsOpcode.Continuation:
                case WsOpcode.Text:
                default:
                    // Text and Continuation are not this wire's protocol: it is binary, and it
                    // does not fragment.
                    Drop(client);
                    return false;
            }
        }

        return true;
    }

    /// One accepted connection, before or after its upgrade.
    private sealed class Client
    {
        public uint Id;

        /// Plain, or TLS (wss://); it buffers what the socket would not take.
        public INetByteStream? Stream;

        public bool Upgraded;

        /// The request's first byte has arrived.
        public bool Started;

        /// Live until the upgrade completes, then dropped.
        public HttpMessageParser? Handshake;

        public bool Dead;

        public WebSocketFrameParser Frames { get; } = new WebSocketFrameParser();

        /// The handshake deadline's clock, from the accept.
        public Stopwatch SinceAccept { get; } = Stopwatch.StartNew();

        /// The idle deadline's clock, restarted on each read.
        public Stopwatch SinceHeard { get; } = Stopwatch.StartNew();

        public void Close()
        {
            Stream?.Close();
            (Stream as IDisposable)?.Dispose();
            Stream = null;
        }
    }
}
