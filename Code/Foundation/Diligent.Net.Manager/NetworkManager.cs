using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core.Logging;
using Diligent.Net.Replication;
using Diligent.Net.Tls;
using Diligent.Net.WebSocket;
using Diligent.Profiling;
using Diligent.Scenes;

namespace Diligent.Net.Manager;

/// A networked ENDPOINT: a live session and RPC table over a datagram socket, driven each
/// fixed step, with the replication of one scene attached.
///
/// Owned per running game rather than per application. There is no once per context
/// networking state, so an endpoint lives with the instance that runs it: N instances hold N
/// independent endpoints.
///
/// Scripts reach it as `Net` (the run's NetFacade), through the run's network controller, which
/// outlives every endpoint it opens.
public sealed class NetworkManager : IDisposable
{
    /// Reserved for replication deltas, alongside NetSession.ControlChannel at 255 and
    /// RpcTable.RpcChannel at 254.
    public const byte ReplicationChannel = 253;

    private readonly NetSession m_session;
    private readonly RpcTable m_rpc = new RpcTable();
    private readonly StateReplication m_replication = new StateReplication();

    /// Client side smoothing of received states.
    private readonly InterpolationBuffer m_interpolation = new InterpolationBuffer();

    /// Host: joined, not yet ready.
    private readonly HashSet<uint> m_held = [];

    /// Null when the socket is borrowed, which is the sim and test path.
    private readonly IDatagramSocket? m_ownedSocket;

    /// BORROWED. Null means no replication; the session and RPC still run.
    private Scene? m_scene;

    private double m_interpolationDelayMs = 100.0;

    private Action<bool, uint>? m_playerEvents;

    /// Client: the welcome has been reported.
    private bool m_welcomed;

    /// Host: joiners wait for their ready before any state.
    private bool m_waitForReady;

    /// Released inside its own pump: delivers nothing more (Close).
    private bool m_closed;

    private bool m_disposed;

    /// Sim and test: BORROWS an external socket, which must outlive this. The session is live
    /// immediately.
    public NetworkManager(IDatagramSocket socket)
        : this(socket, ReliableConfig.Create())
    {
    }

    /// Sim and test: BORROWS an external socket, which must outlive this.
    ///
    /// The Beef defaulted the config in the signature; a C# optional parameter can only default
    /// a struct to `default`, whose every field is nought, so the no-config form is an OVERLOAD
    /// that passes `ReliableConfig.Create()`. Everywhere else in the port does the same.
    public NetworkManager(IDatagramSocket socket, ReliableConfig config)
    {
        m_session = new NetSession(socket, config);
    }

    /// OWNS the socket. Used by the factories; a bare game never calls this.
    private NetworkManager(IDatagramSocket ownedSocket, ushort boundPort, ushort webSocketPort,
        ReliableConfig config)
    {
        m_ownedSocket = ownedSocket;
        BoundPort = boundPort;
        WebSocketBoundPort = webSocketPort;
        m_session = new NetSession(ownedSocket, config);
    }

    /// Whether THIS build can host a session at all. A browser cannot listen on any socket, so
    /// the web build's host paths refuse cleanly rather than hanging.
    public static bool CanHost => !OperatingSystem.IsBrowser();

    /// Whether the page a browser build is running on is served over https, which decides
    /// whether a bare host is joined over wss:// or ws:// (a browser refuses ws:// from an https
    /// page).
    ///
    /// THE BEEF READ `location.protocol` THROUGH `emscripten_run_script_int`. There is no
    /// counterpart here: calling into the page needs `JSImport`, which only compiles for the
    /// browser target framework, and this library is one assembly for every host. So the web
    /// shell SETS this when it starts, and until something does, a browser build assumes https,
    /// which is what a shipped game is served over. A plain http page sets it false.
    public static bool BrowserPageIsSecure { get; set; } = true;

    /// The port this endpoint's OWNED socket is bound to; nought when the socket is borrowed.
    /// A host opened on port nought reports its assigned port here, so a client can reach it.
    public ushort BoundPort { get; }

    /// The web socket gateway's port. Nought means this endpoint accepts no browser clients.
    public ushort WebSocketBoundPort { get; }

    public NetSession Session => m_session;

    public RpcTable Rpc => m_rpc;

    public StateReplication Replication => m_replication;

    /// Host: whether a client that joins waits for its ready (SendReady) before it hears any
    /// state: a game whose joiner loads the host's map after connecting holds the state off
    /// until the map's networked entities are there to take it. Off by default (state flows at
    /// once). RPCs are never held: the host's welcome (naming its map, say) reaches a held
    /// joiner.
    public bool WaitsForReady => m_waitForReady;

    public bool IsClosed => m_closed;

    /// The scene this endpoint replicates; null is none.
    public Scene? ReplicatedScene => m_scene;

    /// Opens a real UDP socket and starts serving. Null when the socket cannot open, which the
    /// caller logs before running offline.
    ///
    /// A non zero webSocketPort ALSO accepts browser clients, so native and browser peers share
    /// one session behind one datagram socket; with webSocketTls, over wss:// instead of ws://.
    public static NetworkManager? HostServer(ushort port, bool dedicated = false,
        ReliableConfig? config = null, ushort webSocketPort = 0,
        WebSocketTls? webSocketTls = null)
    {
        if (!CanHost)
        {
            return null;
        }

        ReliableConfig reliable = config ?? ReliableConfig.Create();

        if (webSocketPort != 0)
        {
            WebSocketHybridSocket hybrid =
                new WebSocketHybridSocket(port, webSocketPort, webSocketTls);
            if (!hybrid.IsOpen)
            {
                if (hybrid.Gateway.Failure.Length != 0)
                {
                    GlobalLogger.Log(LogLevel.Error,
                        $"Net: the wss gateway did not open: {hybrid.Gateway.Failure}");
                }

                hybrid.Dispose();
                return null;
            }

            // Browser peers count against the session's limit.
            hybrid.Gateway.SetMaxClients(reliable.MaxPeers);
            NetworkManager hosted = new NetworkManager(hybrid, hybrid.BoundPort,
                hybrid.WebSocketBoundPort, reliable);
            hosted.StartServer(dedicated);
            return hosted;
        }

        UdpSocket socket = new UdpSocket(port);
        if (!socket.IsOpen)
        {
            socket.Dispose();
            return null;
        }

        NetworkManager manager = new NetworkManager(socket, socket.BoundPort, 0, reliable);
        manager.StartServer(dedicated);
        return manager;
    }

    /// Connects to host:port. Null when the socket cannot open.
    ///
    /// <paramref name="host"/> may be an address with a scheme: "ws://host[:port][/path]" or
    /// "wss://..." joins the host's WebSocket gateway (<paramref name="port"/> when the address
    /// names none), natively too, wss through <paramref name="tls"/> (BORROWED, outliving the
    /// manager) checked against <paramref name="trust"/> (Roots: <paramref name="trustedPem"/>
    /// alone). A bare host joins over UDP natively. A browser has no UDP, so the web build joins
    /// a bare host over a WEBSOCKET to the host's gateway, wss when the page is https, and
    /// <paramref name="port"/> there is the gateway's port rather than the UDP one.
    /// NetworkController does that translation, so the same game script joins with the same
    /// number everywhere.
    ///
    /// Nothing waits for the handshake. The websocket queues sends until it upgrades, which is
    /// what keeps the session's immediate connect packet from being dropped into it.
    public static NetworkManager? JoinServer(string host, ushort port,
        ReliableConfig? config = null, ITlsBackend? tls = null,
        TlsTrust trust = TlsTrust.System, string trustedPem = "")
    {
        ArgumentNullException.ThrowIfNull(host);

        ReliableConfig reliable = config ?? ReliableConfig.Create();
        WebSocketClientConfig webSocket = new WebSocketClientConfig();
        bool addressed = webSocket.ParseAddress(host, port);

        if (OperatingSystem.IsBrowser())
        {
            if (!addressed)
            {
                webSocket.Host = host;
                webSocket.Port = port;
                webSocket.Secure = BrowserPageIsSecure;
            }

            return JoinWebSocket(webSocket, reliable);
        }

        if (addressed)
        {
            webSocket.Tls = tls;
            webSocket.Trust = trust;
            webSocket.TrustedPem = trustedPem;
            return JoinWebSocket(webSocket, reliable);
        }

        // A host that does not resolve is no server to join: the session would send its connect
        // to an empty endpoint, and the caller would wait out a timeout for a join that never
        // began.
        DatagramEndpoint server = NetAddress.ResolveEndpoint(host, port);
        if (!server.IsValid)
        {
            GlobalLogger.Log(LogLevel.Error,
                $"Net: cannot join '{host}': the name does not resolve to an address");
            return null;
        }

        UdpSocket socket = new UdpSocket(0);
        if (!socket.IsOpen)
        {
            socket.Dispose();
            return null;
        }

        NetworkManager manager = new NetworkManager(socket, socket.BoundPort, 0, reliable);
        _ = manager.ConnectTo(server);
        return manager;
    }

    /// How far behind synced network time a client renders. About twice the server's send
    /// interval hides one lost or late update.
    public void SetInterpolationDelayMs(double milliseconds) =>
        m_interpolationDelayMs = milliseconds;

    public void StartServer(bool dedicated = false) => m_session.StartServer(dedicated);

    public uint ConnectTo(DatagramEndpoint server) => m_session.Connect(server);

    /// Who hears players join and leave. On the host: a client joined or left. On a client:
    /// it joined itself (its own id, once the server welcomed it), or the host left (nought).
    /// Null stops it.
    ///
    /// The Beef TOOK OWNERSHIP of the delegate and deleted the one it replaced. Nothing is owned
    /// here, so a caller may keep its handler and hand the same one to two endpoints.
    public void SetPlayerEvents(Action<bool, uint>? handler) => m_playerEvents = handler;

    /// Its owner released it from inside its pump (a message's handler stopped the networking):
    /// the pump delivers nothing more, and the owner disposes it once the pump has returned.
    public void Close() => m_closed = true;

    public void SetWaitForReady(bool wait) => m_waitForReady = wait;

    /// Host: whether a client is held (joined, not yet ready).
    public bool IsHeld(uint peer) => m_held.Contains(peer);

    /// Client: tells the host this end is ready for state (its scene loaded). The host forgets
    /// what it last sent it, so the state starts from a full snapshot. Harmless to a host that
    /// does not wait (its baseline restarts: one full snapshot more).
    public void SendReady()
    {
        if (!m_session.IsClient)
        {
            return;
        }

        byte[] ready = [1];
        foreach (NetPeer peer in m_session.Peers)
        {
            m_session.Send(peer.Id, ReplicationChannel, ready, Reliability.ReliableOrdered);
        }
    }

    /// The scene this endpoint replicates. Null turns replication off.
    ///
    /// On a SERVER the scene's authored networked entities are assigned NetworkIds here, so a
    /// designer marks an entity networked and it just replicates on host. On a client the same
    /// ids are DERIVED rather than received, so incoming state lands on the client's own
    /// authored entity instead of minting a duplicate beside it.
    public void SetReplicatedScene(Scene? scene)
    {
        if (!ReferenceEquals(scene, m_scene))
        {
            // Another scene: what replication knew of the last one goes (ids, baselines,
            // timelines), and the new one's authored entities are registered below.
            m_replication.ResetScene();
            m_interpolation.Clear();
        }

        m_scene = scene;
        if (scene == null)
        {
            return;
        }

        if (m_session.IsServer)
        {
            m_replication.AssignSceneNetworkIds(scene);
        }
        else
        {
            m_replication.RegisterAuthoredEntities(scene);
        }
    }

    /// The TRANSPORT half, driven per frame: pump the session and route what arrives by
    /// reserved channel. Nothing is captured or sent here; that is the replication half.
    ///
    /// Pumped regardless of scene time, so connections stay alive while a scene is paused.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "Applies replication deltas, which write components by reflection; see open question 6.")]
    public void UpdateTransport(float deltaMs, Action<NetEvent>? onEvent = null)
    {
        using (GlobalProfiler.ProfileScope("Net.Transport"))
        {
            m_session.Update(deltaMs);

            // One event, refilled: the same shape RpcTable.Pump uses.
            NetEvent netEvent = new NetEvent();
            while (!m_closed && m_session.PollEvent(netEvent))
            {
                if ((netEvent.Kind == NetEventKind.Received)
                    && (netEvent.Channel == RpcTable.RpcChannel))
                {
                    m_rpc.Dispatch(netEvent.PeerId,
                        CollectionsMarshal.AsSpan(netEvent.Payload).ToArray());
                    continue;
                }

                if ((netEvent.Kind == NetEventKind.Received)
                    && (netEvent.Channel == ReplicationChannel) && m_session.IsServer)
                {
                    // The one message a client sends on this channel: it is ready (its scene is
                    // the host's, loaded). Its state starts now, from a full snapshot.
                    ReleasePeer(netEvent.PeerId);
                    continue;
                }

                if ((netEvent.Kind == NetEventKind.Received)
                    && (netEvent.Channel == ReplicationChannel))
                {
                    if (m_scene == null)
                    {
                        continue;
                    }

                    // The packet is the server's capture time, for interpolation, then the
                    // delta.
                    BitReader reader = new BitReader(netEvent.Payload.ToArray());
                    double serverTimeMs = BitConverter.UInt64BitsToDouble(reader.ReadU64());
                    m_replication.ApplyDelta(m_scene, reader, m_interpolation, serverTimeMs);
                    continue;
                }

                if (netEvent.Kind == NetEventKind.Disconnected)
                {
                    m_replication.ForgetPeer(netEvent.PeerId);
                    _ = m_held.Remove(netEvent.PeerId);
                }
                else if ((netEvent.Kind == NetEventKind.Connected) && m_session.IsServer
                    && m_waitForReady)
                {
                    // No state until it says it is ready.
                    _ = m_held.Add(netEvent.PeerId);
                }

                if ((netEvent.Kind == NetEventKind.Connected)
                    || (netEvent.Kind == NetEventKind.Disconnected))
                {
                    ReportPlayer(netEvent);
                }

                onEvent?.Invoke(netEvent);
            }

            // A client has joined once the server has said who it is (the session's welcome).
            if (!m_closed && m_session.IsClient && !m_welcomed
                && (m_session.LocalPeer != Peer.Invalid))
            {
                m_welcomed = true;
                m_playerEvents?.Invoke(true, m_session.LocalPeer);
            }
        }
    }

    /// The REPLICATION half, driven on the scene's fixed lane: a server captures the scene's
    /// networked state and pushes a per peer delta; a client samples its buffered
    /// interpolation into the scene.
    ///
    /// Gated on the fixed lane, so a paused or slowed scene replicates at its scaled rate and a
    /// paused simulation produces no deltas at all. Touches no socket: transport keeps that.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "Captures replication deltas, which read components by reflection; see open question 6.")]
    public void UpdateReplication()
    {
        using (GlobalProfiler.ProfileScope("Net.Replication"))
        {
            if (m_session.IsServer && (m_scene != null))
            {
                // Pull each entity's authoritative LOCAL transform into its NetworkedTransform,
                // so the capture below sends the current pose.
                ReplicationScene.CaptureEntityTransforms(m_scene);

                ulong bits = BitConverter.DoubleToUInt64Bits(m_session.NetworkTimeMs);
                foreach (NetPeer peer in m_session.Peers)
                {
                    if (m_held.Contains(peer.Id))
                    {
                        continue; // joined, not ready: its scene is not the host's yet
                    }

                    BitWriter writer = new BitWriter();

                    // The server's capture time rides AHEAD of the delta.
                    writer.WriteU64(bits);
                    if (m_replication.CaptureDelta(m_scene, peer.Id, writer) > 0)
                    {
                        m_session.Send(peer.Id, ReplicationChannel, writer.Data,
                            Reliability.ReliableOrdered);
                    }
                }
            }

            if (m_session.IsClient && (m_scene != null))
            {
                // Render each interpolatable component at synced network time minus the delay,
                // playing the buffered states back smoothly between low rate updates, then push
                // the result onto the entities' local transforms.
                StateReplication.SampleInterpolation(m_scene, m_interpolation,
                    m_session.NetworkTimeMs - m_interpolationDelayMs);
                ReplicationScene.ApplyEntityTransforms(m_scene);
            }
        }
    }

    /// Both halves together, transport then replication. For tests and any single lane
    /// consumer; production drives the two on their own lanes.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "Drives both halves, which reflect over components; see open question 6.")]
    public void Update(float deltaMs, Action<NetEvent>? onEvent = null)
    {
        UpdateTransport(deltaMs, onEvent);
        UpdateReplication();
    }

    /// Tells every peer this endpoint is going, then releases what it owns.
    ///
    /// Closing an endpoint (a game leaving, a host stopping) tells every peer, so a host frees a
    /// leaver's seat at once and a client sees its host go, instead of each waiting out the
    /// transport's timeout. The socket is still open for that: an owned one goes after the
    /// session, and a borrowed one outlives the manager.
    public void Dispose()
    {
        if (m_disposed)
        {
            return;
        }

        m_disposed = true;
        m_session.DisconnectAll();

        // The Beef deleted the session, the interpolation, the replication and the RPC table
        // here, and the order mattered because the session BORROWED the socket. Only the socket
        // holds anything the collector cannot take back, so only it is released, and it goes
        // last for the same reason the Beef's did.
        (m_ownedSocket as IDisposable)?.Dispose();
    }

    /// Joins a host's gateway over a websocket. A join that cannot start says why in the log.
    private static NetworkManager? JoinWebSocket(WebSocketClientConfig webSocket,
        ReliableConfig config)
    {
        WebSocketClientSocket socket = new WebSocketClientSocket(webSocket);
        if (!socket.IsOpen)
        {
            GlobalLogger.Log(LogLevel.Error,
                $"Net: could not join {webSocket.Host}: {socket.Failure}");
            socket.Dispose();
            return null;
        }

        NetworkManager manager = new NetworkManager(socket, 0, webSocket.Port, config);
        _ = manager.ConnectTo(WebSocketClientSocket.ServerEndpoint);
        return manager;
    }

    /// The player a session event is about, to the player events (see SetPlayerEvents).
    private void ReportPlayer(NetEvent netEvent)
    {
        if (m_playerEvents == null)
        {
            return;
        }

        if (m_session.IsServer && (netEvent.Kind == NetEventKind.Connected))
        {
            m_playerEvents(true, netEvent.PeerId);
        }
        else if (m_session.IsServer && (netEvent.Kind == NetEventKind.Disconnected))
        {
            m_playerEvents(false, netEvent.PeerId);
        }
        else if (m_session.IsClient && (netEvent.Kind == NetEventKind.Disconnected))
        {
            m_playerEvents(false, 0); // the host went
        }
    }

    /// A held client said it is ready: its baseline goes, so its first delta is everything.
    private void ReleasePeer(uint peer)
    {
        _ = m_held.Remove(peer);
        m_replication.ForgetPeer(peer);
    }
}
