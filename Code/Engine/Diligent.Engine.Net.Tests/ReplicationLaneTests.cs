using System;
using Diligent.Core;
using Diligent.Net;
using Diligent.Net.Manager;
using Diligent.Net.Replication;
using Diligent.Scenes;
using Xunit;

namespace Diligent.Engine.Net.Tests;

/// Replication rides the per scene FIXED lane while the transport half pumps per frame.
///
/// The two are deliberately separate, and these prove it both ways: a round trip driven by the
/// fixed lane, and a live connection that carries nothing while that lane is paused.
public sealed class ReplicationLaneTests
{
    private const float Step = 1.0f / 60.0f;

    [Fact]
    public void ReplicationRidesTheSceneFixedLane()
    {
        SimConditions conditions = new SimConditions
        {
            LatencyMs = 15.0f,
            Seed = 11,
        };
        SimDatagramNetwork network = new SimDatagramNetwork(conditions);
        IDatagramSocket serverSocket = network.CreateSocket();
        using NetworkManager server = new NetworkManager(serverSocket);
        using NetworkManager client = new NetworkManager(network.CreateSocket());

        // The latest state, which is deterministic once the movement stops.
        client.SetInterpolationDelayMs(0.0);

        using Scene serverScene = new Scene("server");
        Bind(server, serverScene);
        using Scene clientScene = new Scene("client");
        Bind(client, clientScene);

        EntityHandle entity = serverScene.CreateEntity("Mover");
        _ = serverScene.GetSystem<NetworkComponentManager>()!.Add(entity);
        _ = serverScene.GetSystem<NetworkedTransformComponentManager>()!.Add(entity);
        serverScene.SetLocalTransform(entity, new Transform { Position = new Float3(1, 0, 0) });

        // Author then assign, the way the demo does: the id pass runs again now it exists.
        server.SetReplicatedScene(serverScene);
        NetworkId id = serverScene.GetSystem<NetworkComponentManager>()!.Get(entity).Id;
        Assert.True(id.IsValid);

        // The handshake is TRANSPORT only: a connection does not need a scene.
        server.StartServer(true);
        _ = client.ConnectTo(serverSocket.LocalEndpoint);
        for (int i = 0; i < 60; i++)
        {
            if (server.Session.PeerCount != 0)
            {
                break;
            }

            network.Advance(10.0f);
            server.UpdateTransport(10.0f);
            client.UpdateTransport(10.0f);
        }

        Assert.Equal(1, server.Session.PeerCount);

        serverScene.SetLocalTransform(entity, new Transform { Position = new Float3(9, 3, -5) });

        EntityHandle mirrored = default;
        for (int i = 0; i < 400; i++)
        {
            // The driver captures and sends.
            serverScene.FixedUpdate(Step);
            server.UpdateTransport(10.0f);
            network.Advance(10.0f);
            client.UpdateTransport(10.0f);

            // The driver samples and applies.
            clientScene.FixedUpdate(Step);
            mirrored = client.Replication!.FindEntity(id);
        }

        Assert.True(clientScene.IsValid(mirrored));
        Transform arrived = clientScene.GetLocalTransform(mirrored);
        Assert.True(MathF.Abs(arrived.Position.X - 9.0f) < 0.01f);
        Assert.True(MathF.Abs(arrived.Position.Y - 3.0f) < 0.01f);
        Assert.True(MathF.Abs(arrived.Position.Z + 5.0f) < 0.01f);
    }

    /// A paused scene sends nothing even though its connection is live, because capture is gated on
    /// the fixed lane and transport is not.
    [Fact]
    public void APausedSceneSendsNoDeltasWhileTheTransportStillPumps()
    {
        SimConditions conditions = new SimConditions { Seed = 5 };
        SimDatagramNetwork network = new SimDatagramNetwork(conditions);
        IDatagramSocket serverSocket = network.CreateSocket();
        using NetworkManager server = new NetworkManager(serverSocket);
        using NetworkManager client = new NetworkManager(network.CreateSocket());
        client.SetInterpolationDelayMs(0.0);

        using Scene serverScene = new Scene("server");
        Bind(server, serverScene);
        using Scene clientScene = new Scene("client");
        Bind(client, clientScene);

        EntityHandle entity = serverScene.CreateEntity("Mover");
        _ = serverScene.GetSystem<NetworkComponentManager>()!.Add(entity);
        _ = serverScene.GetSystem<NetworkedTransformComponentManager>()!.Add(entity);
        server.SetReplicatedScene(serverScene);
        NetworkId id = serverScene.GetSystem<NetworkComponentManager>()!.Get(entity).Id;

        server.StartServer(true);
        _ = client.ConnectTo(serverSocket.LocalEndpoint);

        // The server's lane NEVER runs here, and only the client's does.
        for (int i = 0; i < 200; i++)
        {
            network.Advance(10.0f);
            server.UpdateTransport(10.0f);
            client.UpdateTransport(10.0f);
            clientScene.FixedUpdate(Step);
        }

        Assert.True(server.Session.PeerCount == 1, "the connection is live");
        Assert.True(!clientScene.IsValid(client.Replication!.FindEntity(id)),
            "and carried nothing");

        EntityHandle mirrored = default;
        for (int i = 0; i < 400; i++)
        {
            if (clientScene.IsValid(mirrored))
            {
                break;
            }

            serverScene.FixedUpdate(Step);
            server.UpdateTransport(10.0f);
            network.Advance(10.0f);
            client.UpdateTransport(10.0f);
            clientScene.FixedUpdate(Step);
            mirrored = client.Replication.FindEntity(id);
        }

        Assert.True(clientScene.IsValid(mirrored), "the server's lane is what gates it");
    }

    [Fact]
    public void ADriverWithNoEndpointIsInert()
    {
        using Scene scene = new Scene("bare");
        NetworkScene.AddNetworkSceneManagers(scene);

        NetworkSceneSystem? system = scene.GetSystem<NetworkSceneSystem>();
        Assert.NotNull(system);
        Assert.Null(system.Endpoint);

        // Nothing to drive, and nothing to fault on.
        scene.FixedUpdate(Step);
        Assert.Null(system.Endpoint);
    }

    /// Installs the managers and the driver, points the endpoint at the scene and the scene's
    /// driver back at the endpoint, which is what the run's controller does at its edges.
    private static void Bind(NetworkManager endpoint, Scene scene)
    {
        NetworkScene.AddNetworkSceneManagers(scene);
        endpoint.SetReplicatedScene(scene);
        scene.GetSystem<NetworkSceneSystem>()!.Endpoint = endpoint;
    }
}
