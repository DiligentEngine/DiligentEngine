using System;
using Diligent.Core;
using Diligent.Net.Replication;
using Diligent.Scenes;
using Xunit;

namespace Diligent.Net.Manager.Tests;

/// StateReplication driven END TO END through NetworkManager over the sim transport: a server
/// assigned entity's replicated state reaching a connected client's scene, with no manual
/// wiring in between.
public class ReplicationWiringTests
{
    private const float Epsilon = 0.0001f;

    [Fact]
    public void StateReplicatesFromServerToClientThroughTheManagerAndTransport()
    {
        SimConditions conditions = SimConditions.Create();
        conditions.LatencyMs = 15.0f;
        conditions.LossPct = 0.1f;
        conditions.Seed = 7;

        SimDatagramNetwork network = new SimDatagramNetwork(conditions);
        IDatagramSocket serverSocket = network.CreateSocket();
        using NetworkManager server = new NetworkManager(serverSocket);
        using NetworkManager client = new NetworkManager(network.CreateSocket());

        using Scene serverScene = new Scene("server");
        _ = serverScene.AddSystem<NetworkComponentManager>();
        RepMoverManager serverMovers = serverScene.AddSystem<RepMoverManager>();
        server.SetReplicatedScene(serverScene);

        using Scene clientScene = new Scene("client");
        _ = clientScene.AddSystem<NetworkComponentManager>();
        _ = clientScene.AddSystem<RepMoverManager>();
        client.SetReplicatedScene(clientScene);

        server.StartServer(true);
        _ = client.ConnectTo(serverSocket.LocalEndpoint);

        for (int i = 0; (i < 60) && (server.Session.PeerCount == 0); i++)
        {
            Pump(network, server, client);
        }

        Assert.Equal(1, server.Session.PeerCount);

        // The server spawns a networked entity with replicated state.
        EntityHandle entity = serverScene.CreateEntity("Unit");
        ref RepMover moving = ref serverMovers.Add(entity);
        moving.Position = new Float3(3, 0, -2);
        moving.Health = 42;
        NetworkId id = server.Replication.AssignNetworkId(serverScene, entity);
        Assert.True(id.IsValid);

        // Reliable ordered delivery means this CONVERGES rather than merely probably arrives.
        RepMoverManager clientMovers = clientScene.GetSystem<RepMoverManager>()!;
        EntityHandle mirror = EntityHandle.Invalid;
        for (int i = 0; i < 400; i++)
        {
            Pump(network, server, client);
            mirror = client.Replication.FindEntity(id);
            if (clientScene.IsValid(mirror) && clientMovers.Has(mirror))
            {
                break;
            }
        }

        Assert.True(clientScene.IsValid(mirror));
        Assert.True(clientMovers.Has(mirror));
        Assert.Equal(42, clientMovers.Get(mirror).Health);
        Assert.True(Near(clientMovers.Get(mirror).Position, new Float3(3, 0, -2)));

        // A server side change propagates on the next ticks, with nothing re-sent that did not
        // change.
        serverMovers.Edit(entity).Health = 99;
        for (int i = 0; (i < 200) && (clientMovers.Get(mirror).Health != 99); i++)
        {
            Pump(network, server, client);
        }

        Assert.Equal(99, clientMovers.Get(mirror).Health);
    }

    [Fact]
    public void ANetworkedTransformReplicatesAnEntitysMovement()
    {
        SimConditions conditions = SimConditions.Create();
        conditions.LatencyMs = 15.0f;
        conditions.Seed = 11;

        SimDatagramNetwork network = new SimDatagramNetwork(conditions);
        IDatagramSocket serverSocket = network.CreateSocket();
        using NetworkManager server = new NetworkManager(serverSocket);
        using NetworkManager client = new NetworkManager(network.CreateSocket());

        // Sample the latest state, which is deterministic once movement stops.
        client.SetInterpolationDelayMs(0.0);

        // An AUTHORED networked entity with no id yet: SetReplicatedScene on the server assigns
        // one. This is the path a designer actually walks, with no manual AssignNetworkId.
        using Scene serverScene = new Scene("server");
        ReplicationScene.AddNetworkSceneManagers(serverScene);
        EntityHandle entity = serverScene.CreateEntity("Mover");
        _ = serverScene.GetSystem<NetworkComponentManager>()!.Add(entity);
        _ = serverScene.GetSystem<NetworkedTransformComponentManager>()!.Add(entity);
        serverScene.SetLocalTransform(entity,
            new Transform(new Float3(1, 0, 0), Quaternion.Identity, Float3.One));

        using Scene clientScene = new Scene("client");
        ReplicationScene.AddNetworkSceneManagers(clientScene);

        server.StartServer(true);
        server.SetReplicatedScene(serverScene);
        client.SetReplicatedScene(clientScene);
        _ = client.ConnectTo(serverSocket.LocalEndpoint);

        NetworkId id = serverScene.GetSystem<NetworkComponentManager>()!.Get(entity).Id;
        Assert.True(id.IsValid);

        EntityHandle mirror = EntityHandle.Invalid;
        for (int i = 0; (i < 400) && !clientScene.IsValid(mirror); i++)
        {
            Pump(network, server, client);
            mirror = client.Replication.FindEntity(id);
        }

        Assert.True(clientScene.IsValid(mirror));

        // Move the server entity's LOCAL transform. The client's follows through the capture,
        // wire and apply bridge, with no synchronising code of its own.
        serverScene.SetLocalTransform(entity,
            new Transform(new Float3(9, 3, -5), Quaternion.Identity, Float3.One));
        for (int i = 0; i < 300; i++)
        {
            Pump(network, server, client);
        }

        Assert.True(Near(clientScene.GetLocalTransform(mirror).Position,
            new Float3(9, 3, -5)));
    }

    [Fact]
    public void ASharedAuthoredSceneMatchesByStableIdWithoutDuplicating()
    {
        SimConditions conditions = SimConditions.Create();
        conditions.Seed = 21;

        SimDatagramNetwork network = new SimDatagramNetwork(conditions);
        IDatagramSocket serverSocket = network.CreateSocket();
        using NetworkManager server = new NetworkManager(serverSocket);
        using NetworkManager client = new NetworkManager(network.CreateSocket());
        client.SetInterpolationDelayMs(0.0);

        // Both peers author the SAME entity with the SAME Guid, as two clients loading one
        // scene from disk do. No hand authored network id: it is derived on both sides.
        Guid shared = new Guid(0x01234567, 0x89AB, 0xCDEF, 0xFE, 0xDC, 0xBA, 0x98, 0x76, 0x54,
            0x32, 0x10);

        using Scene serverScene = new Scene("server");
        ReplicationScene.AddNetworkSceneManagers(serverScene);
        EntityHandle serverEntity = serverScene.CreateEntity(shared, "Shared");
        _ = serverScene.GetSystem<NetworkComponentManager>()!.Add(serverEntity);
        _ = serverScene.GetSystem<NetworkedTransformComponentManager>()!.Add(serverEntity);

        using Scene clientScene = new Scene("client");
        ReplicationScene.AddNetworkSceneManagers(clientScene);
        EntityHandle clientEntity = clientScene.CreateEntity(shared, "Shared");
        _ = clientScene.GetSystem<NetworkComponentManager>()!.Add(clientEntity);
        _ = clientScene.GetSystem<NetworkedTransformComponentManager>()!.Add(clientEntity);

        server.StartServer(true);
        server.SetReplicatedScene(serverScene);
        client.SetReplicatedScene(clientScene);
        _ = client.ConnectTo(serverSocket.LocalEndpoint);

        NetworkId id = serverScene.GetSystem<NetworkComponentManager>()!.Get(serverEntity).Id;
        Assert.True(id.IsValid);

        // Both agree without anyone authoring the number.
        Assert.Equal(id, clientScene.GetSystem<NetworkComponentManager>()!.Get(clientEntity).Id);

        serverScene.SetLocalTransform(serverEntity,
            new Transform(new Float3(4, 5, 6), Quaternion.Identity, Float3.One));
        for (int i = 0; i < 400; i++)
        {
            Pump(network, server, client);
        }

        // The incoming state matched the client's OWN authored entity rather than minting a
        // second one beside it, which is the whole point of deriving the id.
        Assert.Equal(clientEntity, client.Replication.FindEntity(id));
        Assert.Equal(1,
            clientScene.GetSystem<NetworkComponentManager>()!.OwnerHandles.Length);
        Assert.True(Near(clientScene.GetLocalTransform(clientEntity).Position,
            new Float3(4, 5, 6)));
    }

    /// A joiner that loads the host's map after connecting (Masquerade: the host's map comes in
    /// its welcome): with the host waiting for ready, the joiner hears RPCs but no state until
    /// it says it is ready, and then gets everything from a full snapshot, an entity made
    /// before its ready included.
    [Fact]
    public void AHeldJoinerHearsNoStateUntilItsReadyThenAllOfIt()
    {
        SimConditions conditions = SimConditions.Create();
        conditions.LatencyMs = 15.0f;
        conditions.Seed = 11;

        SimDatagramNetwork network = new SimDatagramNetwork(conditions);
        IDatagramSocket serverSocket = network.CreateSocket();
        using NetworkManager server = new NetworkManager(serverSocket);
        using NetworkManager client = new NetworkManager(network.CreateSocket());
        server.SetWaitForReady(true);

        using Scene serverScene = new Scene("server");
        _ = serverScene.AddSystem<NetworkComponentManager>();
        RepMoverManager serverMovers = serverScene.AddSystem<RepMoverManager>();
        server.SetReplicatedScene(serverScene);

        using Scene clientScene = new Scene("client");
        _ = clientScene.AddSystem<NetworkComponentManager>();
        RepMoverManager clientMovers = clientScene.AddSystem<RepMoverManager>();
        client.SetReplicatedScene(clientScene);

        bool welcomed = false;
        client.Rpc.On("map", (sender, args) => welcomed = true);
        server.StartServer(true);
        _ = client.ConnectTo(serverSocket.LocalEndpoint);
        for (int i = 0; (i < 60) && (server.Session.PeerCount == 0); i++)
        {
            Pump(network, server, client);
        }

        Assert.Equal(1, server.Session.PeerCount);
        uint joiner = server.Session.Peers[0].Id;
        Assert.True(server.IsHeld(joiner));

        // State on the host while the joiner is held: none of it reaches the joiner, an RPC
        // does.
        EntityHandle entity = serverScene.CreateEntity("Unit");
        serverMovers.Add(entity).Health = 42;
        NetworkId id = server.Replication.AssignNetworkId(serverScene, entity);
        Assert.True(id.IsValid);
        server.Rpc.Call(server.Session, joiner, "map");
        for (int i = 0; i < 60; i++)
        {
            Pump(network, server, client);
        }

        Assert.True(welcomed);
        Assert.False(clientScene.IsValid(client.Replication.FindEntity(id)));

        // Ready: the host lets it go, and the next state is the whole of it.
        client.SendReady();
        EntityHandle mirror = EntityHandle.Invalid;
        for (int i = 0; (i < 200) && !clientScene.IsValid(mirror); i++)
        {
            Pump(network, server, client);
            mirror = client.Replication.FindEntity(id);
        }

        Assert.False(server.IsHeld(joiner));
        Assert.True(clientScene.IsValid(mirror));
        Assert.True(clientMovers.Has(mirror));
        Assert.Equal(42, clientMovers.Get(mirror).Health);
    }

    /// The default: a host that does not wait sends state at once, as before.
    [Fact]
    public void AHostThatDoesNotWaitForReadyHoldsNoJoiner()
    {
        SimDatagramNetwork network = new SimDatagramNetwork(SimConditions.Create());
        IDatagramSocket serverSocket = network.CreateSocket();
        using NetworkManager server = new NetworkManager(serverSocket);
        using NetworkManager client = new NetworkManager(network.CreateSocket());
        Assert.False(server.WaitsForReady);
        server.StartServer(true);
        _ = client.ConnectTo(serverSocket.LocalEndpoint);
        for (int i = 0; (i < 60) && (server.Session.PeerCount == 0); i++)
        {
            Pump(network, server, client);
        }

        Assert.Equal(1, server.Session.PeerCount);
        Assert.False(server.IsHeld(server.Session.Peers[0].Id));
    }

    /// The id map and the peers' baselines outlived a scene change, so an old id found a handle
    /// in the destroyed scene and a peer's baseline still held the old scene's entities.
    [Fact]
    public void AnotherReplicatedSceneForgetsTheLastOnesIds()
    {
        SimDatagramNetwork network = new SimDatagramNetwork(SimConditions.Create());
        using NetworkManager server = new NetworkManager(network.CreateSocket());
        server.StartServer(true);

        NetworkId oldId;
        using (Scene first = new Scene("first"))
        {
            _ = first.AddSystem<NetworkComponentManager>();
            EntityHandle entity = first.CreateEntity("Old");
            _ = first.GetSystem<NetworkComponentManager>()!.Add(entity);
            server.SetReplicatedScene(first);
            oldId = first.GetSystem<NetworkComponentManager>()!.Get(entity).Id;
            Assert.True(server.Replication.FindEntity(oldId).IsAssigned);
            server.SetReplicatedScene(null);
        }

        using Scene second = new Scene("second");
        _ = second.AddSystem<NetworkComponentManager>();
        server.SetReplicatedScene(second);
        Assert.False(server.Replication.FindEntity(oldId).IsAssigned);
        Assert.Equal(0, server.Replication.NetworkedCount);
    }

    /// The join went ahead with an empty endpoint, so it read as started and the caller waited
    /// out the connect timeout for a server that was never asked.
    [Fact]
    public void JoiningANameThatDoesNotResolveFailsAtOnce()
    {
        Assert.Null(NetworkManager.JoinServer("no-such-host.invalid", 7777));

        using NetworkManager? local = NetworkManager.JoinServer("127.0.0.1", 7777);
        Assert.NotNull(local);
    }

    private static bool Near(float a, float b) => System.Math.Abs(a - b) < Epsilon;

    private static bool Near(Float3 a, Float3 b) =>
        Near(a.X, b.X) && Near(a.Y, b.Y) && Near(a.Z, b.Z);

    private static void Pump(SimDatagramNetwork network, NetworkManager server,
        NetworkManager client)
    {
        network.Advance(10.0f);
        server.Update(10.0f);
        client.Update(10.0f);
    }
}
