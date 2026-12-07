using System.Collections.Generic;
using Xunit;

namespace Diligent.Net.Tests;

/// Roles, the peer registry, broadcast and the server-authoritative clock.
public class SessionTests
{
    [Fact]
    public void RolesAreSetByStartServerAndConnect()
    {
        Fixture fixture = new Fixture();
        Assert.Equal(NetRole.None, fixture.Server.Role);

        fixture.Server.StartServer();
        Assert.Equal(NetRole.ListenServer, fixture.Server.Role);
        Assert.True(fixture.Server.IsServer);
        Assert.False(fixture.Server.IsClient);

        _ = fixture.ClientOne.Connect(fixture.ServerSocket.LocalEndpoint);
        Assert.Equal(NetRole.Client, fixture.ClientOne.Role);
        Assert.True(fixture.ClientOne.IsClient);
    }

    [Fact]
    public void ADedicatedServerIsStillAServer()
    {
        Fixture fixture = new Fixture();
        fixture.Server.StartServer(true);
        Assert.Equal(NetRole.DedicatedServer, fixture.Server.Role);
        Assert.True(fixture.Server.IsServer);
    }

    [Fact]
    public void TheServerTracksItsClients()
    {
        Fixture fixture = new Fixture();
        fixture.StartAndConnect();
        Drain(fixture.Server);

        Assert.Equal(2, fixture.Server.PeerCount);

        // One leaves, and the registry follows.
        fixture.ClientOne.Disconnect(fixture.ClientOneServerPeer);
        fixture.Pump(20);
        Drain(fixture.Server);
        Assert.Equal(1, fixture.Server.PeerCount);
    }

    [Fact]
    public void BroadcastReachesEveryClientAndBroadcastExceptSkipsOne()
    {
        Fixture fixture = new Fixture();
        fixture.StartAndConnect();
        Drain(fixture.ClientOne);
        Drain(fixture.ClientTwo);

        fixture.Server.Broadcast(0, [0x42], Reliability.ReliableOrdered);
        fixture.Pump(30);

        List<byte> one = [];
        List<byte> two = [];
        Drain(fixture.ClientOne, one);
        Drain(fixture.ClientTwo, two);
        Assert.Single(one);
        Assert.Single(two);

        // Now skip whichever peer the first client is on the server.
        uint skipped = fixture.Server.Peers[0].Id;
        fixture.Server.BroadcastExcept(skipped, 0, [0x43], Reliability.ReliableOrdered);
        fixture.Pump(30);

        one.Clear();
        two.Clear();
        Drain(fixture.ClientOne, one);
        Drain(fixture.ClientTwo, two);

        // Exactly one of the two got it.
        Assert.Equal(1, one.Count + two.Count);
    }

    [Fact]
    public void ControlTrafficNeverSurfacesAsAUserEvent()
    {
        Fixture fixture = new Fixture();
        fixture.StartAndConnect();
        Drain(fixture.ClientOne);

        // Long enough for several clock syncs, which ride the control channel.
        fixture.Pump(200);

        NetEvent netEvent = new NetEvent();
        while (fixture.ClientOne.PollEvent(netEvent))
        {
            Assert.NotEqual(NetSession.ControlChannel, netEvent.Channel);
        }
    }

    /// The server tells each client the id it knows it by, reliably (some packets are lost here);
    /// the welcome is the session's own business and never reaches the game.
    [Fact]
    public void TheServerWelcomesEachClientWithTheIdItKnowsItBy()
    {
        SimConditions sim = SimConditions.Create();
        sim.LatencyMs = 20.0f;
        sim.LossPct = 0.2f;
        sim.Seed = 5;
        SimDatagramNetwork network = new SimDatagramNetwork(sim);
        IDatagramSocket serverSocket = network.CreateSocket();
        NetSession server = new NetSession(serverSocket);
        NetSession clientA = new NetSession(network.CreateSocket());
        NetSession clientB = new NetSession(network.CreateSocket());
        server.StartServer();

        // Not welcomed yet.
        Assert.Equal(Peer.Invalid, clientA.LocalPeer);
        _ = clientA.Connect(serverSocket.LocalEndpoint);
        _ = clientB.Connect(serverSocket.LocalEndpoint);
        for (int i = 0; i < 60; i++)
        {
            network.Advance(10.0f);
            server.Update(10.0f);
            clientA.Update(10.0f);
            clientB.Update(10.0f);
        }

        Assert.Equal(2, server.PeerCount);
        Assert.NotEqual(Peer.Invalid, clientA.LocalPeer);
        Assert.NotEqual(Peer.Invalid, clientB.LocalPeer);
        Assert.NotEqual(clientB.LocalPeer, clientA.LocalPeer);

        // Each client's id is one the server holds for it.
        Assert.True((server.Peers[0].Id == clientA.LocalPeer)
            || (server.Peers[1].Id == clientA.LocalPeer));
        Assert.True((server.Peers[0].Id == clientB.LocalPeer)
            || (server.Peers[1].Id == clientB.LocalPeer));

        // The server is no one's client.
        Assert.Equal(Peer.Invalid, server.LocalPeer);

        // No welcome reaches the game.
        NetEvent netEvent = new NetEvent();
        while (clientA.PollEvent(netEvent))
        {
            Assert.NotEqual(NetEventKind.Received, netEvent.Kind);
        }
    }

    [Fact]
    public void TheClientClockSyncsToTheServer()
    {
        Fixture fixture = new Fixture(40.0f);

        // Before anything is pumped: network time is local only until a server sync lands.
        Assert.False(fixture.ClientOne.HasClockSync);

        fixture.StartAndConnect();
        fixture.Pump(200);
        Drain(fixture.ClientOne);
        Assert.True(fixture.ClientOne.HasClockSync);

        // The client's network time tracks the server's, allowing for the trip it took to get
        // here. A generous window, because this is an estimate and not a measurement.
        double difference = fixture.ClientOne.NetworkTimeMs - fixture.Server.NetworkTimeMs;
        Assert.True((difference > -200.0) && (difference < 200.0));
    }

    [Fact]
    public void TheNetworkTickFollowsTheFixedStep()
    {
        Fixture fixture = new Fixture();
        fixture.Server.StartServer();
        fixture.Server.SetFixedStepMs(50.0f);
        fixture.Pump(20);

        // Two hundred milliseconds at a fifty millisecond step is tick four.
        Assert.Equal((ulong)(fixture.Server.NetworkTimeMs / 50.0), fixture.Server.NetworkTick);
    }

    /// Drains a session, collecting the first byte of each Received payload.
    private static void Drain(NetSession session, List<byte>? outFirstBytes = null)
    {
        NetEvent netEvent = new NetEvent();
        while (session.PollEvent(netEvent))
        {
            if ((outFirstBytes != null) && (netEvent.Kind == NetEventKind.Received)
                && (netEvent.Payload.Count > 0))
            {
                outFirstBytes.Add(netEvent.Payload[0]);
            }
        }
    }

    /// A server and two clients over one sim network.
    private sealed class Fixture
    {
        private readonly IDatagramSocket m_serverSocket;

        public Fixture(float latencyMs = 10.0f)
        {
            SimConditions sim = SimConditions.Create();
            sim.LatencyMs = latencyMs;
            Network = new SimDatagramNetwork(sim);

            m_serverSocket = Network.CreateSocket();
            Server = new NetSession(m_serverSocket);
            ClientOne = new NetSession(Network.CreateSocket());
            ClientTwo = new NetSession(Network.CreateSocket());
        }

        public SimDatagramNetwork Network { get; }

        public NetSession Server { get; }

        public NetSession ClientOne { get; }

        public NetSession ClientTwo { get; }

        public uint ClientOneServerPeer { get; private set; }

        public uint ClientTwoServerPeer { get; private set; }

        public IDatagramSocket ServerSocket => m_serverSocket;

        public void StartAndConnect()
        {
            Server.StartServer();
            ClientOneServerPeer = ClientOne.Connect(m_serverSocket.LocalEndpoint);
            ClientTwoServerPeer = ClientTwo.Connect(m_serverSocket.LocalEndpoint);
            Pump(40);
        }

        public void Step(float deltaMs = 10.0f)
        {
            Network.Advance(deltaMs);
            Server.Update(deltaMs);
            ClientOne.Update(deltaMs);
            ClientTwo.Update(deltaMs);
        }

        public void Pump(int steps, float deltaMs = 10.0f)
        {
            for (int i = 0; i < steps; i++)
            {
                Step(deltaMs);
            }
        }
    }
}
