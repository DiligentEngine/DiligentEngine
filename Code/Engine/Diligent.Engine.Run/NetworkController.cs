using System;
using System.Collections.Generic;
using Diligent.Core.Logging;
using Diligent.Engine.Net;
using Diligent.Net.Manager;
using Diligent.Net.Replication;
using Diligent.Net.Tls;
using Diligent.Net.WebSocket;
using Diligent.Run;
using Diligent.Scenes;

namespace Diligent.Engine.Run;

/// A running game's networking, held OFF the run rather than inherited by it.
///
/// It owns the endpoint, the role lifecycle, and which scene is replicated. The controller outlives
/// every endpoint it opens, so anything holding the controller never reads a dead one; the endpoint
/// inside it comes and goes.
public sealed partial class NetworkController : INetworkController, IDisposable
{
    /// Endpoints released inside their own pump, disposed at the run's flush.
    private readonly List<NetworkManager> m_closedEndpoints = [];

    /// This run's endpoint. Null is offline.
    private NetworkManager? m_net;

    /// Makes a fresh spawn resolver for EVERY endpoint the controller opens, so a reconnect keeps
    /// it. A factory rather than a resolver because the handler belongs to the endpoint it is
    /// installed on.
    private Func<Func<Scene, Guid, NetworkId, EntityHandle>>? m_spawnResolverFactory;

    /// BORROWED: the scene a fresh endpoint replicates.
    private Scene? m_scene;

    /// BORROWED: the run's mutations (SetMutations); null outside a run.
    private RunMutations? m_mutations;

    /// Who hears an endpoint opened (hosting or joining), before any traffic. The controller
    /// installs the GAME's half itself (the message handlers, the player events and the relevance
    /// radius, which the Beef's `NetFacade` listened for this event to do); this is for anything
    /// else that wants to know, a host wiring its own diagnostics.
    ///
    /// The Beef's event of a delegate is a C# event, which is the same thing: several listeners,
    /// each added and removed by itself.
    public event Action<NetworkManager>? EndpointOpened;

    /// Where a wss join's TLS backend comes from: the run's, made on first use.
    public Func<ITlsBackend?>? TlsBackendSource { get; set; }

    /// This run's endpoint, or null offline.
    public NetworkManager? NetEndpoint => m_net;

    /// The run's mutations: an endpoint released while they defer (a message's handler stopped or
    /// replaced the networking, inside the endpoint's own pump) is disposed at their flush.
    public void SetMutations(RunMutations? mutations) => m_mutations = mutations;

    /// The scene this run replicates.
    ///
    /// Cached, so opening an endpoint can set it straight away, and applied live when one already
    /// exists. EDGE DRIVEN: the old scene's network system is detached and the new one attached, so
    /// only the replicated scene's fixed lane ever drives this endpoint.
    public void SetReplicatedScene(Scene? scene)
    {
        // Unchanged, so both the endpoint and the scene system are already wired correctly.
        if (ReferenceEquals(scene, m_scene))
        {
            return;
        }

        // Detach the OLD scene's system, which reads the current field.
        WireSceneSystem(null);
        m_scene = scene;

        m_net?.SetReplicatedScene(scene);

        // And attach the NEW one's, to the live endpoint or to nothing.
        WireSceneSystem(m_net);
    }

    /// Injects the prefab spawn resolver factory, which is the app's to supply: it needs the
    /// content database.
    public void SetSpawnResolverFactory(
        Func<Func<Scene, Guid, NetworkId, EntityHandle>>? factory) =>
        m_spawnResolverFactory = factory;

    /// Opens a listening socket and takes the server role.
    ///
    /// A fixed port host ALSO opens the browser gateway one port up by convention, so a web client
    /// joins without the game knowing which platform it is on. A host on an operating system
    /// assigned port, which a test is, stays plain.
    public bool StartServer(ushort port, bool dedicated)
    {
        ushort webSocketPort = ((port != 0) && (port != 0xFFFF)) ? (ushort)(port + 1) : (ushort)0;

        ReleaseEndpoint();
        // NULL is "the transport's own defaults", which is what the Beef's default constructed
        // config was: `new ReliableConfig()` here is all zeros, and a zero timeout and a zero
        // packet budget mean no handshake ever completes. `ReliableConfig`'s own comment says so.
        m_net = NetworkManager.HostServer(port, dedicated, null, webSocketPort);
        if (m_net == null)
        {
            GlobalLogger.Log(LogLevel.Error,
                $"NetworkController: failed to open a server socket on port {port}");
            return false;
        }

        m_net.SetReplicatedScene(m_scene);

        // The replicated scene's fixed lane now drives this endpoint.
        WireSceneSystem(m_net);

        if (m_spawnResolverFactory != null)
        {
            m_net.Replication?.SetSpawnHandler(m_spawnResolverFactory());
        }

        InstallGameState(m_net);
        EndpointOpened?.Invoke(m_net);

        if (m_net.WebSocketBoundPort != 0)
        {
            GlobalLogger.Log(LogLevel.Information,
                $"NetworkController: server listening on port {m_net.BoundPort}, browser gateway ws://:{m_net.WebSocketBoundPort}");
        }
        else
        {
            GlobalLogger.Log(LogLevel.Information,
                $"NetworkController: server listening on port {m_net.BoundPort}");
        }

        return true;
    }

    /// Opens a client socket and connects. `host` may be a ws:// or wss:// address, which joins the
    /// host's websocket gateway on every platform (wss through the run's TLS backend).
    public bool Connect(string host, ushort port)
    {
        // The SAME game joins with the UDP port on every platform. A browser cannot speak UDP, so
        // it always joins the host's websocket gateway, and so does a ws:// or wss:// address
        // anywhere: StartServer opens the gateway one above the UDP port by the convention above,
        // unless the address names a port of its own. Nought and 0xFFFF are left alone: an
        // operating system assigned host has no gateway to redirect to, and 0xFFFF has nowhere
        // above it to go.
        bool gateway = new WebSocketClientConfig().ParseAddress(host, 0);
        if (gateway && (port != 0) && (port != 0xFFFF))
        {
            port = (ushort)(port + 1);
        }

        ReleaseEndpoint();
        m_net = NetworkManager.JoinServer(host, port, null, TlsBackendSource?.Invoke());
        if (m_net == null)
        {
            GlobalLogger.Log(LogLevel.Error,
                $"NetworkController: failed to open a client socket");
            return false;
        }

        m_net.SetReplicatedScene(m_scene);
        WireSceneSystem(m_net);

        if (m_spawnResolverFactory != null)
        {
            m_net.Replication?.SetSpawnHandler(m_spawnResolverFactory());
        }

        InstallGameState(m_net);
        EndpointOpened?.Invoke(m_net);

        GlobalLogger.Log(LogLevel.Information,
            $"NetworkController: connecting to {host}:{port}");
        return true;
    }

    /// Drops the endpoint, which closes the session and its socket.
    public void StopNetworking()
    {
        if (m_net != null)
        {
            GlobalLogger.Log(LogLevel.Information, $"NetworkController: networking stopped");
        }

        ReleaseEndpoint();
    }

    /// The flush that would dispose the closed endpoints reaches this controller: it goes with it,
    /// so they are disposed here.
    public void Dispose()
    {
        if ((m_closedEndpoints.Count != 0) && (m_mutations != null))
        {
            m_mutations.Cancel(this);
        }

        foreach (NetworkManager closed in m_closedEndpoints)
        {
            closed.Dispose();
        }

        m_closedEndpoints.Clear();
        m_net?.Dispose();
        m_net = null;
    }

    /// Releases the endpoint (StopNetworking, or a new role replacing it): detached at once, so the
    /// run is offline from here and a new role may open straight away. Disposed now, or, while the
    /// run's mutations defer (this may be inside its own pump, from a message's handler), closed,
    /// so its pump delivers nothing more, and disposed at their flush.
    private void ReleaseEndpoint()
    {
        // The scene system is detached BEFORE the endpoint goes, so nothing is left driving a dead
        // one.
        WireSceneSystem(null);
        if (m_net == null)
        {
            return;
        }

        if ((m_mutations == null) || !m_mutations.IsDeferring)
        {
            m_net.Dispose();
            m_net = null;
            return;
        }

        m_net.Close();
        m_closedEndpoints.Add(m_net);
        m_net = null;
        if (m_closedEndpoints.Count == 1)
        {
            m_mutations.Enqueue(this, () =>
            {
                foreach (NetworkManager closed in m_closedEndpoints)
                {
                    closed.Dispose();
                }

                m_closedEndpoints.Clear();
            });
        }
    }

    /// Points the CURRENT replicated scene's network system at `endpoint`, which is the live one
    /// when attaching and null when detaching.
    ///
    /// Nothing to do with no scene, or with a scene built without the net module. The system goes
    /// with its scene, and the controller clears the scene before one goes, so this only ever runs
    /// while the scene is alive.
    private void WireSceneSystem(NetworkManager? endpoint)
    {
        if (m_scene == null)
        {
            return;
        }

        NetworkSceneSystem? system = m_scene.GetSystem<NetworkSceneSystem>();
        if (system != null)
        {
            system.Endpoint = endpoint;
        }
    }
}
