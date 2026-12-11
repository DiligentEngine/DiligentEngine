using System;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Engine.Net;
using Diligent.Net.Replication;
using Diligent.Resource;
using Diligent.Scenes;
using Diligent.Scenes.Resource;
using Diligent.VFS;
using Xunit;

using static Diligent.Core.IO.FileSystem;

namespace Diligent.Engine.Run.Tests;

/// The host putting a prefab into the replicated scene with a network id carrying the prefab, so
/// every client builds its own copy; a client's or an offline call spawns nothing.
///
/// These were the Beef's `NetFacade` cases. The facade is gone (decision 35) and its half lives on
/// the controller, which is the object that outlives endpoints, so the cases read against the
/// controller and measure the same behaviour.
[Collection("RunNetworking")]
public sealed class NetworkSpawnTests
{
    [Fact]
    public void TheHostSpawnsANetworkedPrefabAndAClientSpawnsNothing()
    {
        const string Root = "scratch_net_spawn";
        _ = RemoveDirectoryRecursive(Root);
        _ = CreateDirectory(Root);
        try
        {
            SerializableRegistry serializables = new SerializableRegistry();
            SceneResources.RegisterAll(serializables);
            NativeFileSystem mount = new NativeFileSystem(Root);
            SerializerFactory factory =
                (stream, mode) => new BinarySerializerContext(stream, mode);
            ContentDatabase database = new ContentDatabase(mount, factory, "asset", serializables);
            using Scene template = new Scene("Guest");
            _ = template.CreateEntity("Guest");
            Instance instance = database.RootGroup.CreateInstance("Guest",
                "Diligent.Scenes.Resource.PrefabDocument")!;
            Assert.True(SceneStorage.SavePrefab(template, instance).IsOk);
            Guid guest = instance.Id;

            // What the scenes' spawns load their prefabs through.
            using ResourceManager resources = new ResourceManager(database);
            resources.AddFactory(new PrefabFactory());

            using Scene scene = new Scene("Palace");
            NetworkScene.AddNetworkSceneManagers(scene);
            scene.AddSystem<PrefabSpawnSystem>().SetSource(resources);
            using NetworkController controller = new NetworkController();
            controller.SetReplicatedScene(scene);

            Assert.True(!scene.IsValid(controller.Spawn(guest, new Float3(1, 2, 3))),
                "offline: nothing");

            Assert.True(controller.StartServer(0, true));
            EntityHandle spawned = controller.Spawn(guest, new Float3(1, 2, 3));
            Assert.True(scene.IsValid(spawned), "the host spawns it");
            Assert.Equal("Guest", scene.GetEntityName(spawned));
            Assert.True(
                System.Math.Abs(scene.GetLocalTransform(spawned).Position.Y - 2.0f) < 1e-4f);
            NetworkComponentManager networked = scene.GetSystem<NetworkComponentManager>()!;
            Assert.True(networked.Has(spawned), "networked");
            Assert.True(networked.Get(spawned).Id.IsValid);
            Assert.True(networked.Get(spawned).Prefab == guest,
                "with its prefab, so a client can build its own");
            Assert.True(!scene.IsValid(controller.Spawn(Guid.NewGuid(), new Float3(0, 0, 0))),
                "a prefab the scene cannot spawn: nothing");

            // The host's own spawn is its; one spawned for a client is that client's.
            Assert.Equal(0u, networked.Get(spawned).Owner);
            Assert.True(controller.IsMine(spawned), "the host's own");
            EntityHandle theirs = controller.SpawnFor(7, guest, new Float3(0, 0, 0));
            Assert.Equal(7u, networked.Get(theirs).Owner);
            Assert.True(!controller.IsMine(theirs), "player 7's, not the host's");
            Assert.True(!controller.IsMine(scene.CreateEntity("plain")),
                "not networked: no one's");

            using Scene clientScene = new Scene("Palace");
            NetworkScene.AddNetworkSceneManagers(clientScene);
            clientScene.AddSystem<PrefabSpawnSystem>().SetSource(resources);
            using NetworkController clientController = new NetworkController();
            clientController.SetReplicatedScene(clientScene);
            Assert.True(clientController.Connect("127.0.0.1",
                controller.NetEndpoint!.BoundPort));
            Assert.True(!clientScene.IsValid(clientController.Spawn(guest, new Float3(4, 5, 6))),
                "only the host spawns");
            clientController.SetReplicatedScene(null);
            controller.SetReplicatedScene(null);
        }
        finally
        {
            _ = RemoveDirectoryRecursive(Root);
        }
    }

    /// The relevance radius reaches the host's replication, and is kept for an endpoint the
    /// controller opens later.
    [Fact]
    public void SetRelevanceRadiusReachesTheHostAndAnEndpointOpenedLater()
    {
        using Scene scene = new Scene("Field");
        NetworkScene.AddNetworkSceneManagers(scene);
        using NetworkController controller = new NetworkController();
        controller.SetReplicatedScene(scene);

        // Before hosting: kept.
        controller.SetRelevanceRadius(40.0f);
        Assert.True(controller.StartServer(0, true));
        Assert.True(controller.NetEndpoint!.Replication!.RelevanceRadius == 40.0f,
            "the endpoint opened later has it");
        controller.SetRelevanceRadius(25.0f);
        Assert.True(controller.NetEndpoint.Replication.RelevanceRadius == 25.0f,
            "and a later call reaches it");
        controller.StopNetworking();
    }
}
