using System;
using System.Threading;
using Xunit;

namespace Diligent.Net.Manager.Tests;

/// The endpoint's own mechanics: roles, RPC routing through the manager's pump, the owning
/// factories over real loopback, and startup from config.
public class NetworkManagerTests
{
    [Fact]
    public void AServerAndClientConnectAndAnRpcRoutesThroughTheManager()
    {
        SimConditions conditions = SimConditions.Create();
        conditions.LatencyMs = 20.0f;
        conditions.LossPct = 0.2f;
        conditions.Seed = 3;

        SimDatagramNetwork network = new SimDatagramNetwork(conditions);
        IDatagramSocket serverSocket = network.CreateSocket();
        using NetworkManager server = new NetworkManager(serverSocket);
        using NetworkManager client = new NetworkManager(network.CreateSocket());

        server.StartServer(true);
        uint serverPeer = client.ConnectTo(serverSocket.LocalEndpoint);
        Assert.True(server.Session.IsServer);
        Assert.True(client.Session.IsClient);

        // A server side handler, driven by the manager's OWN pump inside Update.
        bool received = false;
        double argument = 0.0;
        uint from = Peer.Invalid;
        server.Rpc.On("order", (sender, args) =>
        {
            argument = ReadDouble(args);
            from = sender;
            received = true;
        });

        for (int i = 0; i < 40; i++)
        {
            network.Advance(10.0f);
            server.Update(10.0f);
            client.Update(10.0f);
        }

        Assert.Equal(1, server.Session.PeerCount);

        client.Rpc.Call(client.Session, serverPeer, "order", args => WriteDouble(args, 42.5));

        for (int i = 0; (i < 200) && !received; i++)
        {
            network.Advance(10.0f);
            server.Update(10.0f);
            client.Update(10.0f);
        }

        Assert.True(received);
        Assert.Equal(42.5, argument);
        Assert.Equal(server.Session.Peers[0].Id, from);
    }

    /// A client that closes (a player leaving the game) says so: the host drops it within a few
    /// updates, not at its timeout, and a host that closes is gone for its client as soon.
    [Fact]
    public void AnEndpointThatClosesTellsItsPeersAtOnce()
    {
        SimDatagramNetwork network = new SimDatagramNetwork(SimConditions.Create());
        IDatagramSocket serverSocket = network.CreateSocket();
        using NetworkManager server = new NetworkManager(serverSocket);
        server.StartServer(true);

        using (NetworkManager client = new NetworkManager(network.CreateSocket()))
        {
            _ = client.ConnectTo(serverSocket.LocalEndpoint);
            for (int i = 0; (i < 40) && (server.Session.PeerCount == 0); i++)
            {
                network.Advance(10.0f);
                server.Update(10.0f);
                client.Update(10.0f);
            }

            Assert.Equal(1, server.Session.PeerCount);
        } // the client closes

        for (int i = 0; i < 10; i++) // 100 ms, far inside the timeout
        {
            network.Advance(10.0f);
            server.Update(10.0f);
        }

        Assert.Equal(0, server.Session.PeerCount);

        // The other way: the host closes, and its client knows within as long.
        IDatagramSocket hostSocket = network.CreateSocket();
        using NetworkManager lone = new NetworkManager(network.CreateSocket());
        using (NetworkManager host = new NetworkManager(hostSocket))
        {
            host.StartServer(true);
            _ = lone.ConnectTo(hostSocket.LocalEndpoint);
            for (int i = 0; (i < 40) && (lone.Session.PeerCount == 0); i++)
            {
                network.Advance(10.0f);
                host.Update(10.0f);
                lone.Update(10.0f);
            }

            Assert.Equal(1, lone.Session.PeerCount);
        }

        for (int i = 0; i < 10; i++)
        {
            network.Advance(10.0f);
            lone.Update(10.0f);
        }

        Assert.Equal(0, lone.Session.PeerCount);
    }

    [Fact]
    public void TheFactoriesOwnTheirSocketsAndExchangeAnRpcOverLoopback()
    {
        // The self contained runtime path: each endpoint opens its OWN real socket, with no
        // shared sim network and nothing borrowed. Two managers in one process over real
        // loopback, which is exactly the in editor server and client scenario.
        using NetworkManager? server = NetworkManager.HostServer(0, true);
        Assert.NotNull(server);
        Assert.True(server.Session.IsServer);

        // Assigned by the operating system, and surfaced so a client can reach it.
        Assert.NotEqual(0, server.BoundPort);

        using NetworkManager? client = NetworkManager.JoinServer("127.0.0.1", server.BoundPort);
        Assert.NotNull(client);
        Assert.True(client.Session.IsClient);
        Assert.NotEqual(server.BoundPort, client.BoundPort);

        bool received = false;
        double argument = 0.0;
        server.Rpc.On("order", (sender, args) =>
        {
            argument = ReadDouble(args);
            received = true;
        });

        for (int i = 0; (i < 400) && (server.Session.PeerCount == 0); i++)
        {
            server.Update(16.0f);
            client.Update(16.0f);
            Thread.Sleep(1);
        }

        Assert.Equal(1, server.Session.PeerCount);

        client.Rpc.Call(client.Session, client.Session.ServerPeer, "order",
            args => WriteDouble(args, 7.25));

        for (int i = 0; (i < 400) && !received; i++)
        {
            server.Update(16.0f);
            client.Update(16.0f);
            Thread.Sleep(1);
        }

        Assert.True(received);
        Assert.Equal(7.25, argument);
    }

    [Fact]
    public void ARoleOfNoneYieldsAnInactiveRuntime()
    {
        using NetworkRuntime runtime = NetworkRuntime.Start(NetworkStartup.Create());

        // Single player: nothing is opened at all, rather than an endpoint nobody talks to.
        Assert.False(runtime.IsActive);
        Assert.Null(runtime.Socket);
        Assert.Null(runtime.Manager);
    }

    [Fact]
    public void StartupTakesAServerAndClientFromConfigToAConnectionOverLoopback()
    {
        NetworkStartup serverConfig = NetworkStartup.Create();
        serverConfig.Role = NetworkRole.Server;
        serverConfig.Dedicated = true;
        serverConfig.ListenPort = 0;

        using NetworkRuntime server = NetworkRuntime.Start(serverConfig);
        Assert.True(server.IsActive);
        Assert.NotNull(server.Socket);
        Assert.True(server.Socket.IsOpen);
        Assert.NotNull(server.Manager);
        Assert.True(server.Manager.Session.IsServer);

        NetworkStartup clientConfig = NetworkStartup.Create();
        clientConfig.Role = NetworkRole.Client;
        clientConfig.ServerHost = "127.0.0.1";

        // The server's ACTUAL port, which only exists after the socket bound.
        clientConfig.ServerPort = server.Socket.BoundPort;

        using NetworkRuntime client = NetworkRuntime.Start(clientConfig);
        Assert.True(client.IsActive);
        Assert.NotNull(client.Manager);
        Assert.True(client.Manager.Session.IsClient);

        for (int i = 0; (i < 300) && (server.Manager.Session.PeerCount == 0); i++)
        {
            server.Manager.Update(16.0f);
            client.Manager.Update(16.0f);
        }

        Assert.Equal(1, server.Manager.Session.PeerCount);
    }

    private static double ReadDouble(BitReader reader) =>
        BitConverter.UInt64BitsToDouble(reader.ReadU64());

    private static void WriteDouble(BitWriter writer, double value) =>
        writer.WriteU64(BitConverter.DoubleToUInt64Bits(value));
}
