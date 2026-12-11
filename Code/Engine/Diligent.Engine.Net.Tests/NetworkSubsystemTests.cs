using Diligent.Net;
using Diligent.Net.Manager;
using Diligent.Net.Replication;
using Diligent.Run;
using Diligent.Runtime;
using Diligent.Scenes;
using Xunit;

namespace Diligent.Engine.Net.Tests;

/// The once per context half: what the module installs, and the transport pump.
public sealed class NetworkSubsystemTests
{
    /// The ENGINE module carries the fixed lane driver as well as foundation's managers, so the two
    /// cannot be installed apart.
    [Fact]
    public void TheSceneModuleInjectsTheManagersAndTheDriver()
    {
        using Scene scene = new Scene("level");

        // A bare scene is not networked.
        Assert.Null(scene.GetSystem<NetworkComponentManager>());
        Assert.Null(scene.GetSystem<NetworkedTransformComponentManager>());
        Assert.Null(scene.GetSystem<NetworkSceneSystem>());

        NetworkScene.AddNetworkSceneManagers(scene);

        // Identity, replicated movement and the driver that sends them all have a home now.
        Assert.NotNull(scene.GetSystem<NetworkComponentManager>());
        Assert.NotNull(scene.GetSystem<NetworkedTransformComponentManager>());
        Assert.NotNull(scene.GetSystem<NetworkSceneSystem>());
    }

    /// The pump alone connects a peer: no fan out from the app, and no scene involved. It pumps
    /// every run's endpoint, found through the runs on its subsystem manager.
    [Fact]
    public void TheTransportPumpDrivesEveryRunsEndpoint()
    {
        SimDatagramNetwork network = new SimDatagramNetwork(new SimConditions());
        IDatagramSocket serverSocket = network.CreateSocket();
        using NetworkManager server = new NetworkManager(serverSocket);
        using NetworkManager client = new NetworkManager(network.CreateSocket());
        server.StartServer(true);
        _ = client.ConnectTo(serverSocket.LocalEndpoint);

        // Two runs, each with a network controller holding its endpoint.
        using TestRun serverRun = new TestRun();
        using TestRun clientRun = new TestRun();
        _ = serverRun.Register<INetworkController>(new Controller(server));
        _ = clientRun.Register<INetworkController>(new Controller(client));
        using RunRegistry runs = new RunRegistry();
        runs.Add(serverRun);
        runs.Add(clientRun);

        using SubsystemManager context = new SubsystemManager();
        _ = context.AddSubsystem<NetworkSubsystem>();
        context.SetRunManager(runs);
        context.Startup();

        for (int i = 0; i < 200; i++)
        {
            if (server.Session.PeerCount != 0)
            {
                break;
            }

            network.Advance(10.0f);

            // Ten milliseconds, which the pump converts.
            context.PostUpdate(0.010f);
        }

        Assert.True(server.Session.PeerCount == 1, "the pump alone connected the peer");
        context.Shutdown();
    }

    /// A network controller holding an endpoint, as an application run's does.
    private sealed class Controller : INetworkController
    {
        private readonly NetworkManager m_endpoint;

        public Controller(NetworkManager endpoint) => m_endpoint = endpoint;

        public NetworkManager? NetEndpoint => m_endpoint;
    }

    /// A run of its own (an application's run is the real one).
    private sealed class TestRun : RunBase
    {
        public TestRun()
            : base("test")
        {
        }
    }
}
