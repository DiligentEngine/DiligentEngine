using System.Threading;
using Diligent.Engine.Net;
using Diligent.Net.Manager;
using Diligent.Scenes;
using Xunit;

namespace Diligent.Engine.Run.Tests;

/// A run's networking: the role lifecycle, which scene a fresh endpoint replicates, and the edges
/// at which the replicated scene's fixed lane is wired to the endpoint and unwired from it.
public sealed class NetworkControllerTests
{
    [Fact]
    public void TheRoleLifecycleStartsStopsAndReconnects()
    {
        // The injected spawn resolver is applied to EVERY endpoint the controller opens, a
        // reconnect included: the controller owns the factory rather than spending it.
        using NetworkController controller = new NetworkController();
        controller.SetSpawnResolverFactory(
            () => (scene, prefab, id) => EntityHandle.Invalid);

        Assert.Null(controller.NetEndpoint);

        Assert.True(controller.StartServer(0, true));
        Assert.NotNull(controller.NetEndpoint);
        Assert.True(controller.NetEndpoint.Session.IsServer);
        Assert.NotEqual(0, controller.NetEndpoint.BoundPort);
        Assert.True(controller.NetEndpoint.Replication!.HasSpawnHandler);

        controller.StopNetworking();
        Assert.Null(controller.NetEndpoint);

        // A fresh endpoint, and the resolver applied AGAIN.
        Assert.True(controller.StartServer(0, true));
        Assert.NotNull(controller.NetEndpoint);
        Assert.True(controller.NetEndpoint.Replication!.HasSpawnHandler);

        // And it is disposed here holding a live endpoint, which is the teardown path.
    }

    /// A game's handlers go when its run stops (StopRunBehavior forgets them), and with them what
    /// they captured: a stopped game's ball, say, which held its code loaded.
    [Fact]
    public void TheGamesHandlersAreForgottenAndLetGoOfWhatTheyHeld()
    {
        using NetworkController controller = new NetworkController();
        System.WeakReference held = RegisterHolding(controller);
        Assert.Equal(2, controller.HandlerCount);

        controller.ForgetGameHandlers();
        Assert.Equal(0, controller.HandlerCount);
        for (int i = 0; (i < 4) && held.IsAlive; i++)
        {
            System.GC.Collect();
            System.GC.WaitForPendingFinalizers();
        }

        Assert.False(held.IsAlive, "a forgotten handler still holds what it captured");
    }

    /// Two message handlers and the join and leave ones, each capturing one object; that object,
    /// weakly. In a method of its own, so no local outlives it.
    [System.Runtime.CompilerServices.MethodImpl(
        System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static System.WeakReference RegisterHolding(NetworkController controller)
    {
        object captured = new object();
        controller.On("tag", _ => System.GC.KeepAlive(captured));
        controller.OnNumber("score", (_, _) => System.GC.KeepAlive(captured));
        controller.OnJoin(_ => System.GC.KeepAlive(captured));
        controller.OnLeave(_ => System.GC.KeepAlive(captured));
        return new System.WeakReference(captured);
    }

    [Fact]
    public void AFreshEndpointReplicatesTheCachedScene()
    {
        // A scene cached while offline is applied to the endpoint the moment one opens, since a
        // server assigns network ids from it; a live change is forwarded to a running one.
        using NetworkController controller = new NetworkController();
        using SceneManager scenes = new SceneManager();

        Scene level = scenes.CreateScene("Level");
        Assert.NotNull(level);
        controller.SetReplicatedScene(level);

        Assert.True(controller.StartServer(0, true));
        Assert.NotNull(controller.NetEndpoint);

        controller.SetReplicatedScene(null);
        controller.StopNetworking();
        Assert.Null(controller.NetEndpoint);
    }

    [Fact]
    public void OnlyTheReplicatedScenesLaneDrivesTheEndpoint()
    {
        // The endpoint is wired into ONLY the replicated scene's network system, at the
        // controller's own edges. Stopping detaches the system BEFORE the endpoint goes, and
        // reconnecting against a live scene re-wires it.
        using NetworkController controller = new NetworkController();
        using Scene scene = new Scene();
        NetworkScene.AddNetworkSceneManagers(scene);

        NetworkSceneSystem? system = scene.GetSystem<NetworkSceneSystem>();
        Assert.NotNull(system);

        controller.SetReplicatedScene(scene);

        // Attached while offline, and so inert: there is no endpoint yet.
        Assert.Null(system.Endpoint);

        Assert.True(controller.StartServer(0, true));
        Assert.Same(controller.NetEndpoint, system.Endpoint);

        controller.StopNetworking();
        Assert.Null(system.Endpoint);
        Assert.Null(controller.NetEndpoint);

        Assert.True(controller.StartServer(0, true));
        Assert.Same(controller.NetEndpoint, system.Endpoint);

        // Unwired before the scene goes, so nothing is left pointing at a dead one.
        controller.SetReplicatedScene(null);
    }

    [Fact]
    public void EachInstanceOwnsAnIndependentEndpoint()
    {
        using ApplicationRun server = new ApplicationRun();
        using ApplicationRun client = new ApplicationRun();
        Assert.Null(server.NetEndpoint);

        Assert.True(server.StartServer(0, true));
        Assert.NotNull(server.NetEndpoint);
        Assert.True(server.NetEndpoint.Session.IsServer);

        ushort port = server.NetEndpoint.BoundPort;
        Assert.NotEqual(0, port);

        Assert.True(client.Connect("127.0.0.1", port));
        Assert.NotNull(client.NetEndpoint);
        Assert.True(client.NetEndpoint.Session.IsClient);
        Assert.NotSame(client.NetEndpoint, server.NetEndpoint);

        for (int i = 0; i < 400; i++)
        {
            if (server.NetEndpoint.Session.PeerCount != 0)
            {
                break;
            }

            server.NetEndpoint.UpdateTransport(16.0f);
            client.NetEndpoint.UpdateTransport(16.0f);
            Thread.Sleep(1);
        }

        Assert.Equal(1, server.NetEndpoint.Session.PeerCount);

        client.StopNetworking();
        Assert.Null(client.NetEndpoint);

        // The server is untouched by it, which is the isolation.
        Assert.NotNull(server.NetEndpoint);
    }

    [Fact]
    public void DestroyingTheReplicatedSceneClearsTheEndpointsScene()
    {
        // Destroying the CURRENT scene clears the pairing first, so the endpoint's own scene and
        // the controller's cache are both empty BEFORE the scene goes. A later pump or reconnect
        // then never reaches a dead one.
        using ApplicationRun instance = new ApplicationRun();

        Scene level = instance.CreateScene("Level");
        Assert.NotNull(level);
        instance.SetScene(level);

        Assert.True(instance.StartServer(0, true));
        Assert.NotNull(instance.NetEndpoint);

        instance.DestroyScene(level);
        Assert.Null(instance.GetScene());

        // Still online: the endpoint outlives the scene.
        Assert.NotNull(instance.NetEndpoint);

        instance.NetEndpoint.UpdateTransport(16.0f);

        // And reconnecting with no current scene is safe.
        Assert.True(instance.StartServer(0, true));
        instance.StopNetworking();
    }

    /// A message's handler that stops the networking and opens a new role at once, as a game's
    /// disconnect and host inside a message handler do: the run is offline at once and the new role
    /// opens, while the old endpoint, whose pump delivered the message, delivers nothing more and
    /// is disposed once the pump has returned.
    [Fact]
    public void NetworkingStoppedFromInsideThePumpIsDeletedAfterIt()
    {
        using ApplicationRun server = new ApplicationRun();
        using ApplicationRun client = new ApplicationRun();
        Assert.True(server.StartServer(0, true));
        Assert.True(client.Connect("127.0.0.1", server.NetEndpoint!.BoundPort));
        bool offlineInHandler = false;
        int heard = 0;
        server.NetEndpoint.Rpc.On("leave", (sender, args) =>
        {
            heard++;
            server.StopNetworking();
            offlineInHandler = server.NetEndpoint == null;

            // A new role, at once.
            _ = server.StartServer(0, true);
        });

        for (int i = 0; i < 400; i++)
        {
            if (server.NetEndpoint!.Session.PeerCount != 0)
            {
                break;
            }

            Pump(server);
            Pump(client);
            Thread.Sleep(1);
        }

        Assert.Equal(1, server.NetEndpoint!.Session.PeerCount);

        NetworkManager first = server.NetEndpoint;
        NetworkManager joined = client.NetEndpoint!;
        joined.Rpc.Call(joined.Session, joined.Session.ServerPeer, "leave");
        joined.Rpc.Call(joined.Session, joined.Session.ServerPeer, "leave");
        for (int i = 0; i < 400; i++)
        {
            if (offlineInHandler)
            {
                break;
            }

            Pump(client);

            // The handler disposes nothing under the pump.
            Pump(server);
            Thread.Sleep(1);
        }

        Assert.True(offlineInHandler, "offline inside the handler");
        Assert.True(heard == 1, "the closed endpoint delivered nothing more");
        Assert.NotNull(server.NetEndpoint);
        Assert.True(!ReferenceEquals(server.NetEndpoint, first), "the new role's endpoint");
        Assert.Equal(0, server.NetEndpoint.Session.PeerCount);
        Assert.True(server.Mutations.PendingCount == 0,
            "the old one disposed at the flush");
    }

    /// As the network subsystem pumps a run: its mutations deferred, flushed after.
    private static void Pump(ApplicationRun instance)
    {
        NetworkManager? endpoint = instance.NetEndpoint;
        if (endpoint != null)
        {
            instance.Mutations.Enter();
            endpoint.UpdateTransport(16.0f);
            instance.Mutations.Leave();
            instance.Mutations.Flush();
        }
    }
}
