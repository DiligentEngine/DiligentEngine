using Xunit;

namespace Diligent.Net.Tests;

/// The RPC table: name hashing, dispatch, broadcast and the pump.
public class RpcTests
{
    [Fact]
    public void NameHashingIsStableAndDistinguishesNames()
    {
        Assert.Equal(RpcTable.Hash("Fire"), RpcTable.Hash("Fire"));
        Assert.NotEqual(RpcTable.Hash("Move"), RpcTable.Hash("Fire"));
        Assert.Equal(2166136261u, RpcTable.Hash(""));
    }

    [Fact]
    public void AClientCallReachesTheServerHandlerWithItsArguments()
    {
        Fixture fixture = new Fixture();
        RpcTable table = new RpcTable();

        int receivedX = 0;
        bool receivedFlag = false;
        uint senderSeen = Peer.Invalid;
        table.On("Order", (sender, args) =>
        {
            senderSeen = sender;
            receivedX = args.ReadI32();
            receivedFlag = args.ReadBool();
        });

        table.Call(fixture.Client, fixture.ServerPeer, "Order", args =>
        {
            args.WriteI32(-77);
            args.WriteBool(true);
        });

        fixture.Pump(30);

        table.Pump(fixture.Server);
        Assert.Equal(-77, receivedX);
        Assert.True(receivedFlag);
        Assert.NotEqual(Peer.Invalid, senderSeen);
    }

    [Fact]
    public void AnUnregisteredCallIsIgnoredRatherThanFatal()
    {
        Fixture fixture = new Fixture();
        RpcTable table = new RpcTable();

        bool handled = false;
        table.On("Known", (sender, args) => handled = true);

        // A peer calling something this build does not have.
        table.Call(fixture.Client, fixture.ServerPeer, "Unknown");
        fixture.Pump(30);
        table.Pump(fixture.Server);
        Assert.False(handled);

        table.Call(fixture.Client, fixture.ServerPeer, "Known");
        fixture.Pump(30);
        table.Pump(fixture.Server);
        Assert.True(handled);
    }

    [Fact]
    public void CallAllReachesEveryPeer()
    {
        Fixture fixture = new Fixture();
        RpcTable table = new RpcTable();

        int count = 0;
        table.On("Tick", (sender, args) => count++);

        table.CallAll(fixture.Server, "Tick");
        fixture.Pump(30);
        table.Pump(fixture.Client);
        Assert.Equal(1, count);
    }

    [Fact]
    public void RegisteringTwiceReplacesTheHandler()
    {
        Fixture fixture = new Fixture();
        RpcTable table = new RpcTable();

        int first = 0;
        int second = 0;
        table.On("Once", (sender, args) => first++);
        table.On("Once", (sender, args) => second++);

        table.Call(fixture.Client, fixture.ServerPeer, "Once");
        fixture.Pump(30);
        table.Pump(fixture.Server);
        Assert.Equal(0, first);
        Assert.Equal(1, second);
    }

    [Fact]
    public void PumpForwardsWhatIsNotAnRpc()
    {
        Fixture fixture = new Fixture();
        RpcTable table = new RpcTable();

        int others = 0;
        fixture.Client.Send(fixture.ServerPeer, 0, [9], Reliability.ReliableOrdered);
        fixture.Pump(30);

        table.Pump(fixture.Server, netEvent =>
        {
            if (netEvent.Kind == NetEventKind.Received)
            {
                others++;
            }
        });

        Assert.Equal(1, others);
    }

    private sealed class Fixture
    {
        private readonly IDatagramSocket m_serverSocket;

        public Fixture()
        {
            SimConditions sim = SimConditions.Create();
            sim.LatencyMs = 10.0f;
            Network = new SimDatagramNetwork(sim);
            m_serverSocket = Network.CreateSocket();
            Server = new NetSession(m_serverSocket);
            Client = new NetSession(Network.CreateSocket());

            Server.StartServer();
            ServerPeer = Client.Connect(m_serverSocket.LocalEndpoint);
            Pump(40);
        }

        public SimDatagramNetwork Network { get; }

        public NetSession Server { get; }

        public NetSession Client { get; }

        public uint ServerPeer { get; }

        public void Pump(int steps, float deltaMs = 10.0f)
        {
            for (int i = 0; i < steps; i++)
            {
                Network.Advance(deltaMs);
                Server.Update(deltaMs);
                Client.Update(deltaMs);
            }
        }
    }
}
