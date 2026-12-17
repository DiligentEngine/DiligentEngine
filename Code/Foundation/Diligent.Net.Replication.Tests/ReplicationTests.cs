using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Diligent.Core;
using Diligent.Scenes;
using Xunit;

namespace Diligent.Net.Replication.Tests;

/// NetworkId, the replicated field layout harvest, and the reflection driven codec.
///
/// The central bet is that a component MARKS fields and the wire format is generated from
/// reflection, with no hand written per component net code. These tests are what hold that bet
/// honest.
///
/// Where the Beef passed a component's ADDRESS, these pass a BOX and store it back: see open
/// question 6, which the property animation port settled the same way.
public class ReplicationTests
{
    private const float Epsilon = 0.0001f;

    [Fact]
    public void ANetworkIdIsValidWhenItIsNotNought()
    {
        Assert.False(NetworkId.Invalid.IsValid);
        Assert.True(new NetworkId(7).IsValid);
        Assert.True(new NetworkId(7) == new NetworkId(7));
        Assert.True(new NetworkId(7) != new NetworkId(8));
    }

    [Fact]
    public void TheLayoutTakesMarkedAndSupportedFieldsOnly()
    {
        ReadOnlySpan<Diligent.Core.Reflection.FieldAccessor> layout = ReplicatedLayout.Fields(typeof(Mover));

        // position, rotation, speed, grounded, health. LocalOnly is unmarked and Tag is of an
        // unsupported type, so both are out.
        Assert.Equal(5, layout.Length);
        Assert.Equal("Position", layout[0].Name);
        Assert.Equal("Health", layout[4].Name);

        // Excluding an unsupported MARKED field is the point: both peers harvest the same type, so
        // both drop it, and the field sets still match.
        Assert.False(ReplicatedLayout.IsFieldTypeSupported(typeof(Guid)));
        Assert.True(ReplicatedLayout.IsFieldTypeSupported(typeof(Float3)));
    }

    [Fact]
    public void AComponentRoundTripsItsReplicatedFieldsThroughTheWire()
    {
        Mover source = new Mover
        {
            Position = new Float3(1.5f, -2.0f, 3.25f),
            Rotation = new Quaternion(0.1f, 0.2f, 0.3f, 0.9f),
            Speed = 12.5f,
            Grounded = true,
            Health = 77,
            LocalOnly = 999.0f,
            Tag = MakeGuid(5),
        };

        BitWriter writer = new BitWriter();
        Assert.Equal(5, FieldCodec.WriteState(writer, typeof(Mover), source));

        object box = new Mover();
        BitReader reader = new BitReader(writer.Data.ToArray());
        Assert.Equal(5, FieldCodec.ReadState(reader, typeof(Mover), box));
        Assert.True(reader.Ok);

        Mover destination = (Mover)box;
        Assert.True(Near(destination.Position, source.Position));
        Assert.True(Near(destination.Rotation.X, 0.1f));
        Assert.True(Near(destination.Rotation.W, 0.9f));
        Assert.True(Near(destination.Speed, 12.5f));
        Assert.True(destination.Grounded);
        Assert.Equal(77, destination.Health);

        // The local field is untouched, and the unsupported one never crossed.
        Assert.True(Near(destination.LocalOnly, 0.0f));
        Assert.Equal(default, destination.Tag);
    }

    [Fact]
    public void TheFieldCodecRoundTripsSupportedScalarsAndRejectsUnsupported()
    {
        double pi = 3.141592653589793;
        Float3 vector = new Float3(4.0f, 5.0f, 6.0f);
        int negative = -42;

        BitWriter writer = new BitWriter();
        Assert.True(FieldCodec.WriteValue(writer, typeof(double), pi));
        Assert.True(FieldCodec.WriteValue(writer, typeof(Float3), vector));
        Assert.True(FieldCodec.WriteValue(writer, typeof(int), negative));

        // No codec support, so nothing is written and the stream stays where it was.
        Assert.False(FieldCodec.WriteValue(writer, typeof(Guid), MakeGuid(1)));

        BitReader reader = new BitReader(writer.Data.ToArray());
        object? readPi = FieldCodec.ReadValue(reader, typeof(double));
        object? readVector = FieldCodec.ReadValue(reader, typeof(Float3));
        object? readNegative = FieldCodec.ReadValue(reader, typeof(int));

        // Reading an unsupported type consumes nothing and says so, which is a null value here
        // where the Beef answered false.
        Assert.Null(FieldCodec.ReadValue(reader, typeof(Guid)));

        Assert.Equal(pi, readPi);
        Assert.True(Near((Float3)readVector!, vector));
        Assert.Equal(-42, readNegative);
    }

    [Fact]
    public void AFullSnapshotRoundTripsNetworkedEntitiesFromServerToClient()
    {
        using Scene server = new Scene("server");
        AddManagers(server);
        MoverManager serverMovers = server.GetSystem<MoverManager>()!;
        StateReplication serverReplication = new StateReplication();

        EntityHandle a = server.CreateEntity("A");
        ref Mover movingA = ref serverMovers.Add(a);
        movingA.Position = new Float3(1.0f, 2.0f, 3.0f);
        movingA.Speed = 10.0f;
        movingA.Health = 100;
        movingA.Grounded = true;
        NetworkId idA = serverReplication.AssignNetworkId(server, a);

        EntityHandle b = server.CreateEntity("B");
        ref Mover movingB = ref serverMovers.Add(b);
        movingB.Position = new Float3(-4.0f, 0.0f, 9.0f);
        movingB.Speed = 2.5f;
        movingB.Health = 42;
        NetworkId idB = serverReplication.AssignNetworkId(server, b);

        Assert.True(idA.IsValid && idB.IsValid && (idA != idB));
        Assert.Equal(2, serverReplication.NetworkedCount);

        BitWriter writer = new BitWriter();
        serverReplication.CaptureSnapshot(server, writer);

        using Scene client = new Scene("client");
        AddManagers(client);
        MoverManager clientMovers = client.GetSystem<MoverManager>()!;
        StateReplication clientReplication = new StateReplication();

        BitReader reader = new BitReader(writer.Data.ToArray());
        clientReplication.ApplySnapshot(client, reader);
        Assert.True(reader.Ok);
        Assert.Equal(2, clientReplication.NetworkedCount);

        ref readonly Mover mirrorA = ref clientMovers.Get(clientReplication.FindEntity(idA));
        ref readonly Mover mirrorB = ref clientMovers.Get(clientReplication.FindEntity(idB));
        Assert.False(Unsafe.IsNullRef(in mirrorA));
        Assert.False(Unsafe.IsNullRef(in mirrorB));
        Assert.True(Near(mirrorA.Position, new Float3(1.0f, 2.0f, 3.0f)));
        Assert.True(Near(mirrorA.Speed, 10.0f));
        Assert.Equal(100, mirrorA.Health);
        Assert.True(mirrorA.Grounded);
        Assert.True(Near(mirrorB.Position, new Float3(-4.0f, 0.0f, 9.0f)));
        Assert.Equal(42, mirrorB.Health);

        // Re-applying an updated snapshot mutates IN PLACE: the same entities, no duplicates.
        serverMovers.Edit(a).Health = 55;
        BitWriter writer2 = new BitWriter();
        serverReplication.CaptureSnapshot(server, writer2);
        BitReader reader2 = new BitReader(writer2.Data.ToArray());
        clientReplication.ApplySnapshot(client, reader2);
        Assert.Equal(2, clientReplication.NetworkedCount);
        Assert.Equal(55, clientMovers.Get(clientReplication.FindEntity(idA)).Health);
    }

    [Fact]
    public void NetworkedTransformBridgesTheEntityTransformThroughTheWire()
    {
        using Scene server = new Scene("server");
        ReplicationScene.AddNetworkSceneManagers(server);
        StateReplication serverReplication = new StateReplication();

        EntityHandle entity = server.CreateEntity("E");
        _ = server.GetSystem<NetworkedTransformComponentManager>()!.Add(entity);
        server.SetLocalTransform(entity, new Transform(new Float3(5.0f, 6.0f, 7.0f),
            Quaternion.Identity, new Float3(2.0f, 2.0f, 2.0f)));
        NetworkId id = serverReplication.AssignNetworkId(server, entity);
        Assert.True(id.IsValid);

        // Server: pull the entity's transform INTO the component, then snapshot.
        ReplicationScene.CaptureEntityTransforms(server);
        Assert.True(Near(
            server.GetSystem<NetworkedTransformComponentManager>()!.Get(entity).Position,
            new Float3(5.0f, 6.0f, 7.0f)));

        BitWriter writer = new BitWriter();
        serverReplication.CaptureSnapshot(server, writer);

        using Scene client = new Scene("client");
        ReplicationScene.AddNetworkSceneManagers(client);
        StateReplication clientReplication = new StateReplication();
        BitReader reader = new BitReader(writer.Data.ToArray());
        clientReplication.ApplySnapshot(client, reader);
        Assert.True(reader.Ok);

        // Client: the snapshot filled the component; pushing it back moves the entity.
        EntityHandle mirror = clientReplication.FindEntity(id);
        Assert.True(client.IsValid(mirror));
        ReplicationScene.ApplyEntityTransforms(client);
        Transform transform = client.GetLocalTransform(mirror);
        Assert.True(Near(transform.Position, new Float3(5.0f, 6.0f, 7.0f)));
        Assert.True(Near(transform.Scale, new Float3(2.0f, 2.0f, 2.0f)));
    }

    [Fact]
    public void AssignSceneNetworkIdsCoversAuthoredEntitiesAndIsIdempotent()
    {
        using Scene scene = new Scene("authored");
        NetworkComponentManager manager = scene.AddSystem<NetworkComponentManager>();
        StateReplication replication = new StateReplication();

        EntityHandle a = scene.CreateEntity("A");
        _ = manager.Add(a);
        EntityHandle b = scene.CreateEntity("B");
        _ = manager.Add(b);

        // No NetworkComponent, so it is never assigned.
        _ = scene.CreateEntity("plain");

        Assert.False(manager.Get(a).Id.IsValid);
        replication.AssignSceneNetworkIds(scene);
        Assert.True(manager.Get(a).Id.IsValid);
        Assert.True(manager.Get(b).Id.IsValid);
        Assert.True(manager.Get(a).Id != manager.Get(b).Id);

        // Idempotent: a second pass leaves an already assigned entity alone, which is what lets
        // both peers derive the same ids from the same authored scene.
        NetworkId idA = manager.Get(a).Id;
        replication.AssignSceneNetworkIds(scene);
        Assert.True(manager.Get(a).Id == idA);
    }

    [Fact]
    public void APerPeerDeltaSendsOnlyWhatChangedSinceThatPeersLastDelta()
    {
        using Scene server = new Scene("server");
        AddManagers(server);
        MoverManager movers = server.GetSystem<MoverManager>()!;
        StateReplication replication = new StateReplication();

        EntityHandle a = server.CreateEntity("A");
        ref Mover movingA = ref movers.Add(a);
        movingA.Position = new Float3(1.0f, 0.0f, 0.0f);
        movingA.Health = 10;
        NetworkId idA = replication.AssignNetworkId(server, a);

        EntityHandle b = server.CreateEntity("B");
        ref Mover movingB = ref movers.Add(b);
        movingB.Position = new Float3(0.0f, 1.0f, 0.0f);
        movingB.Health = 20;
        NetworkId idB = replication.AssignNetworkId(server, b);

        const uint Peer = 1;
        using Scene client = new Scene("client");
        AddManagers(client);
        MoverManager clientMovers = client.GetSystem<MoverManager>()!;
        StateReplication clientReplication = new StateReplication();

        // First delta: everything is new to this peer.
        {
            BitWriter writer = new BitWriter();
            Assert.Equal(2, replication.CaptureDelta(server, Peer, writer));
            BitReader reader = new BitReader(writer.Data.ToArray());
            clientReplication.ApplyDelta(client, reader);
            Assert.True(reader.Ok);
        }

        Assert.Equal(2, clientReplication.NetworkedCount);
        Assert.Equal(10, clientMovers.Get(clientReplication.FindEntity(idA)).Health);
        Assert.Equal(20, clientMovers.Get(clientReplication.FindEntity(idB)).Health);

        // Nothing changed, so nothing is sent. This is the whole point of a baseline.
        {
            BitWriter writer = new BitWriter();
            Assert.Equal(0, replication.CaptureDelta(server, Peer, writer));
        }

        // Change only A.
        movers.Edit(a).Health = 99;
        {
            BitWriter writer = new BitWriter();
            Assert.Equal(1, replication.CaptureDelta(server, Peer, writer));
            BitReader reader = new BitReader(writer.Data.ToArray());
            clientReplication.ApplyDelta(client, reader);
        }

        Assert.Equal(99, clientMovers.Get(clientReplication.FindEntity(idA)).Health);

        // B is untouched by A's delta.
        Assert.Equal(20, clientMovers.Get(clientReplication.FindEntity(idB)).Health);

        // Despawn B: the delta marks it removed and the client destroys it.
        EntityHandle localB = clientReplication.FindEntity(idB);
        server.DestroyEntity(b);
        {
            BitWriter writer = new BitWriter();
            Assert.Equal(1, replication.CaptureDelta(server, Peer, writer));
            BitReader reader = new BitReader(writer.Data.ToArray());
            clientReplication.ApplyDelta(client, reader);
        }

        Assert.False(client.IsValid(localB));

        // Forgetting the peer re-sends everything, because the baseline was what the peer had.
        replication.ForgetPeer(Peer);
        {
            BitWriter writer = new BitWriter();
            Assert.Equal(1, replication.CaptureDelta(server, Peer, writer));
        }
    }

    [Fact]
    public void ALateJoinSnapshotSpawnsPrefabsThroughTheHandler()
    {
        using Scene server = new Scene("server");
        AddManagers(server);
        MoverManager movers = server.GetSystem<MoverManager>()!;
        StateReplication replication = new StateReplication();

        Guid prefabA = MakeGuid(0xAAAA);
        Guid prefabB = MakeGuid(0xBBBB);
        EntityHandle a = server.CreateEntity("A");
        movers.Add(a).Health = 7;
        NetworkId idA = replication.AssignNetworkId(server, a, prefabA);
        EntityHandle b = server.CreateEntity("B");
        movers.Add(b).Health = 8;
        NetworkId idB = replication.AssignNetworkId(server, b, prefabB);

        using Scene client = new Scene("client");
        AddManagers(client);
        MoverManager clientMovers = client.GetSystem<MoverManager>()!;
        StateReplication clientReplication = new StateReplication();

        // Stands in for the host's SpawnPrefab: records the id and produces a Mover bearing
        // entity, as a real prefab would.
        List<Guid> spawned = [];
        clientReplication.SetSpawnHandler(MoverSpawner(spawned));

        BitWriter writer = new BitWriter();
        replication.CaptureSnapshot(server, writer);
        BitReader reader = new BitReader(writer.Data.ToArray());
        clientReplication.ApplySnapshot(client, reader);
        Assert.True(reader.Ok);

        Assert.Equal(2, spawned.Count);
        Assert.Contains(prefabA, spawned);
        Assert.Contains(prefabB, spawned);
        Assert.Equal(7, clientMovers.Get(clientReplication.FindEntity(idA)).Health);
        Assert.Equal(8, clientMovers.Get(clientReplication.FindEntity(idB)).Health);

        // The source prefab is recorded on the tag, which host migration and re-spawn need.
        NetworkComponentManager tags = client.GetSystem<NetworkComponentManager>()!;
        Assert.Equal(prefabA, tags.Get(clientReplication.FindEntity(idA)).Prefab);
    }

    [Fact]
    public void ADeltaSpawnsANewlyAddedNetworkedEntityViaItsPrefab()
    {
        using Scene server = new Scene("server");
        AddManagers(server);
        MoverManager movers = server.GetSystem<MoverManager>()!;
        StateReplication replication = new StateReplication();
        const uint Peer = 1;

        using Scene client = new Scene("client");
        AddManagers(client);
        StateReplication clientReplication = new StateReplication();
        List<Guid> spawned = [];
        clientReplication.SetSpawnHandler(MoverSpawner(spawned));

        Guid prefab1 = MakeGuid(1);
        EntityHandle a = server.CreateEntity();
        movers.Add(a).Health = 1;
        _ = replication.AssignNetworkId(server, a, prefab1);
        {
            BitWriter writer = new BitWriter();
            _ = replication.CaptureDelta(server, Peer, writer);
            BitReader reader = new BitReader(writer.Data.ToArray());
            clientReplication.ApplyDelta(client, reader);
        }

        Assert.Single(spawned);
        Assert.Equal(prefab1, spawned[0]);

        // A second entity added later: the next delta carries just its spawn.
        Guid prefab2 = MakeGuid(2);
        EntityHandle b = server.CreateEntity();
        movers.Add(b).Health = 2;
        _ = replication.AssignNetworkId(server, b, prefab2);
        {
            BitWriter writer = new BitWriter();
            Assert.Equal(1, replication.CaptureDelta(server, Peer, writer));
            BitReader reader = new BitReader(writer.Data.ToArray());
            clientReplication.ApplyDelta(client, reader);
        }

        Assert.Equal(2, spawned.Count);
        Assert.Equal(prefab2, spawned[1]);
        Assert.Equal(2, clientReplication.NetworkedCount);
    }

    /// Whose an entity is reaches a client in the delta and in a late joiner's snapshot.
    [Fact]
    public void AnEntitysOwnerReachesAClientInTheDeltaAndALateJoinsSnapshot()
    {
        using Scene server = new Scene("server");
        AddManagers(server);
        StateReplication replication = new StateReplication();
        EntityHandle hosts = server.CreateEntity();
        EntityHandle players = server.CreateEntity();

        // The host's: owner nought. Then client 7's.
        _ = replication.AssignNetworkId(server, hosts, MakeGuid(1));
        _ = replication.AssignNetworkId(server, players, MakeGuid(2), 7);
        Assert.Equal(7u, server.GetSystem<NetworkComponentManager>()!.Get(players).Owner);

        {
            using Scene client = new Scene("client");
            AddManagers(client);
            StateReplication clientReplication = new StateReplication();
            BitWriter writer = new BitWriter();
            _ = replication.CaptureDelta(server, 1, writer);
            BitReader reader = new BitReader(writer.Data.ToArray());
            clientReplication.ApplyDelta(client, reader);
            List<uint> owners = OwnersOn(client);
            Assert.Equal(2, owners.Count);
            Assert.True(owners.Contains(0u) && owners.Contains(7u), "in the delta");
        }

        {
            using Scene late = new Scene("late");
            AddManagers(late);
            StateReplication lateReplication = new StateReplication();
            BitWriter writer = new BitWriter();
            replication.CaptureSnapshot(server, writer);
            BitReader reader = new BitReader(writer.Data.ToArray());
            lateReplication.ApplySnapshot(late, reader);
            List<uint> owners = OwnersOn(late);
            Assert.Equal(2, owners.Count);
            Assert.True(owners.Contains(0u) && owners.Contains(7u), "in the snapshot");
        }
    }

    /// A manager's own state (IReplicatedStateSource) travels in the delta and the late joiner's
    /// snapshot, sent only when it changes, and applied by the manager on every peer.
    [Fact]
    public void AManagersOwnStateTravelsInTheDeltaAndTheSnapshotSentWhenItChanges()
    {
        using Scene server = new Scene("server");
        _ = server.AddSystem<NetworkComponentManager>();
        MoodManager moods = server.AddSystem<MoodManager>();
        StateReplication replication = new StateReplication();
        EntityHandle guest = server.CreateEntity();
        moods.Add(guest).Value = 3;

        // Networked, no Mood: nothing of it.
        EntityHandle plain = server.CreateEntity();
        _ = replication.AssignNetworkId(server, guest, MakeGuid(1));
        _ = replication.AssignNetworkId(server, plain, MakeGuid(2));

        using Scene client = new Scene("client");
        _ = client.AddSystem<NetworkComponentManager>();
        MoodManager clientMoods = client.AddSystem<MoodManager>();
        StateReplication clientReplication = new StateReplication();
        clientReplication.SetSpawnHandler(MoodSpawner());

        int Send()
        {
            BitWriter writer = new BitWriter();
            int count = replication.CaptureDelta(server, 1, writer);
            BitReader reader = new BitReader(writer.Data.ToArray());
            clientReplication.ApplyDelta(client, reader);
            return count;
        }

        Assert.True(Send() == 2, "both spawn");
        Assert.True(FirstMood(clientMoods, out Mood held));
        Assert.Equal(3, held.Value);
        Assert.Equal(1, held.Reads);
        Assert.True(Send() == 0, "nothing changed: nothing sent");
        moods.Edit(guest).Value = 9;
        Assert.Equal(1, Send());
        Assert.True(FirstMood(clientMoods, out held));
        Assert.Equal(9, held.Value);
        Assert.Equal(2, held.Reads);

        // A late joiner gets it in the snapshot.
        using Scene late = new Scene("late");
        _ = late.AddSystem<NetworkComponentManager>();
        MoodManager lateMoods = late.AddSystem<MoodManager>();
        StateReplication lateReplication = new StateReplication();
        lateReplication.SetSpawnHandler(MoodSpawner());
        BitWriter snapshot = new BitWriter();
        replication.CaptureSnapshot(server, snapshot);
        BitReader snapshotReader = new BitReader(snapshot.Data.ToArray());
        lateReplication.ApplySnapshot(late, snapshotReader);
        Assert.True(FirstMood(lateMoods, out Mood lateMood));
        Assert.Equal(9, lateMood.Value);

        // A manager with nothing to send for an entity sends nothing of it.
        moods.Edit(guest).Value = -1;
        _ = Send();
        Assert.True(FirstMood(clientMoods, out held));
        Assert.True(held.Value == 9, "nothing sent, nothing applied");
    }

    [Fact]
    public void LerpSmoothsFloatsAndVectorsAndSnapsDiscreteTypes()
    {
        Assert.True(Near((float)FieldInterpolation.Lerp(typeof(float), 0.0f, 10.0f, 0.5f), 5.0f));

        Float3 vectorResult = (Float3)FieldInterpolation.Lerp(typeof(Float3),
            new Float3(0, 0, 0), new Float3(2, 4, 6), 0.25f);
        Assert.True(Near(vectorResult, new Float3(0.5f, 1.0f, 1.5f)));

        // A bool is discrete, so it SNAPS to the earlier sample even at t = 0.9: a half true is a
        // value the server never sent.
        Assert.False((bool)FieldInterpolation.Lerp(typeof(bool), false, true, 0.9f));

        Assert.True(FieldInterpolation.IsInterpolatableType(typeof(Float3)));
        Assert.True(FieldInterpolation.IsInterpolatableType(typeof(Quaternion)));
        Assert.False(FieldInterpolation.IsInterpolatableType(typeof(int)));
    }

    [Fact]
    public void TheInterpolationBufferLerpsAndSnapsAtARenderTime()
    {
        InterpolationBuffer buffer = new InterpolationBuffer();
        NetworkId id = new NetworkId(1);
        const uint TypeHash = 0xABCD;

        // Two states a hundred milliseconds apart.
        Mover first = new Mover
        {
            Position = new Float3(0, 0, 0),
            Speed = 0.0f,
            Health = 10,
        };
        buffer.Record(id, TypeHash, 0.0, first);

        Mover second = new Mover
        {
            Position = new Float3(10, 0, 0),
            Speed = 5.0f,
            Health = 20,
        };
        buffer.Record(id, TypeHash, 100.0, second);
        Assert.Equal(1, buffer.TrackedEntities);

        // Midway: position and speed lerp, while health holds the earlier bracket's value.
        object box = new Mover();
        Assert.True(buffer.Sample(id, TypeHash, 50.0, typeof(Mover), box));
        Mover sampled = (Mover)box;
        Assert.True(Near(sampled.Position.X, 5.0f));
        Assert.True(Near(sampled.Speed, 2.5f));
        Assert.Equal(10, sampled.Health);

        _ = buffer.Sample(id, TypeHash, 100.0, typeof(Mover), box);
        Assert.True(Near(((Mover)box).Position.X, 10.0f));

        // Before the window it CLAMPS to the earliest rather than extrapolating backwards.
        _ = buffer.Sample(id, TypeHash, -30.0, typeof(Mover), box);
        Assert.True(Near(((Mover)box).Position.X, 0.0f));

        buffer.Forget(id);
        Assert.False(buffer.Sample(id, TypeHash, 50.0, typeof(Mover), box));
        Assert.Equal(0, buffer.TrackedEntities);
    }

    [Fact]
    public void RelevancyHidesEntitiesAndRemovesThemWhenTheyLeaveIt()
    {
        using Scene server = new Scene("server");
        AddManagers(server);
        MoverManager movers = server.GetSystem<MoverManager>()!;
        StateReplication replication = new StateReplication();

        EntityHandle a = server.CreateEntity("A");
        movers.Add(a).Health = 1;
        NetworkId idA = replication.AssignNetworkId(server, a);
        EntityHandle b = server.CreateEntity("B");
        movers.Add(b).Health = 2;
        NetworkId idB = replication.AssignNetworkId(server, b);

        bool peerOneSeesA = true;

        // The closure reads the LIVE local, as the Beef's by reference capture did: the test flips
        // it after the hook is installed and the hook has to see the new value.
        replication.SetRelevance((peerId, id, entity) =>
            (peerId != 1) || ((id == idA) && peerOneSeesA));

        using Scene clientOne = new Scene("one");
        AddManagers(clientOne);
        StateReplication replicationOne = new StateReplication();
        using Scene clientTwo = new Scene("two");
        AddManagers(clientTwo);
        StateReplication replicationTwo = new StateReplication();

        // Peer one's delta: only A crosses.
        {
            BitWriter writer = new BitWriter();
            Assert.Equal(1, replication.CaptureDelta(server, 1, writer));
            BitReader reader = new BitReader(writer.Data.ToArray());
            replicationOne.ApplyDelta(clientOne, reader);
        }

        Assert.Equal(1, replicationOne.NetworkedCount);
        Assert.True(clientOne.IsValid(replicationOne.FindEntity(idA)));

        // B was never sent to peer one at all.
        Assert.False(clientOne.IsValid(replicationOne.FindEntity(idB)));

        {
            BitWriter writer = new BitWriter();
            Assert.Equal(2, replication.CaptureDelta(server, 2, writer));
            BitReader reader = new BitReader(writer.Data.ToArray());
            replicationTwo.ApplyDelta(clientTwo, reader);
        }

        Assert.Equal(2, replicationTwo.NetworkedCount);

        // A leaves peer one's relevance: its next delta REMOVES A, so the hidden state is not
        // merely unsent but actively destroyed on that client.
        EntityHandle localA = replicationOne.FindEntity(idA);
        Assert.True(clientOne.IsValid(localA));
        peerOneSeesA = false;
        {
            BitWriter writer = new BitWriter();
            Assert.Equal(1, replication.CaptureDelta(server, 1, writer));
            BitReader reader = new BitReader(writer.Data.ToArray());
            replicationOne.ApplyDelta(clientOne, reader);
        }

        Assert.False(clientOne.IsValid(localA));
        Assert.Equal(0, replicationOne.NetworkedCount);

        // Peer two is unaffected by peer one's relevance and sees no change.
        {
            BitWriter writer = new BitWriter();
            Assert.Equal(0, replication.CaptureDelta(server, 2, writer));
        }

        // A re-enters peer one's relevance and comes back as a fresh spawn.
        peerOneSeesA = true;
        {
            BitWriter writer = new BitWriter();
            Assert.Equal(1, replication.CaptureDelta(server, 1, writer));
            BitReader reader = new BitReader(writer.Data.ToArray());
            replicationOne.ApplyDelta(clientOne, reader);
        }

        Assert.Equal(1, replicationOne.NetworkedCount);
        Assert.Equal(1, clientOne.GetSystem<MoverManager>()!
            .Get(replicationOne.FindEntity(idA)).Health);
    }

    [Fact]
    public void ApplyDeltaRecordsInterpolatableStateAndSamplingSmoothsIt()
    {
        using Scene server = new Scene("server");
        AddManagers(server);
        MoverManager movers = server.GetSystem<MoverManager>()!;
        StateReplication serverReplication = new StateReplication();

        EntityHandle a = server.CreateEntity();
        ref Mover moving = ref movers.Add(a);
        moving.Position = new Float3(0, 0, 0);
        moving.Health = 5;
        NetworkId id = serverReplication.AssignNetworkId(server, a);

        using Scene client = new Scene("client");
        AddManagers(client);
        MoverManager clientMovers = client.GetSystem<MoverManager>()!;
        StateReplication clientReplication = new StateReplication();
        InterpolationBuffer buffer = new InterpolationBuffer();
        const uint Peer = 1;

        // Delta one, recorded at server time nought.
        {
            BitWriter writer = new BitWriter();
            _ = serverReplication.CaptureDelta(server, Peer, writer);
            BitReader reader = new BitReader(writer.Data.ToArray());
            clientReplication.ApplyDelta(client, reader, buffer, 0.0);
        }

        // Move, then delta two at server time one hundred.
        movers.Edit(a).Position = new Float3(10, 0, 0);
        {
            BitWriter writer = new BitWriter();
            _ = serverReplication.CaptureDelta(server, Peer, writer);
            BitReader reader = new BitReader(writer.Data.ToArray());
            clientReplication.ApplyDelta(client, reader, buffer, 100.0);
        }

        EntityHandle mirror = clientReplication.FindEntity(id);
        Assert.True(client.IsValid(mirror));

        // The direct apply left the LATEST value on the component.
        Assert.True(Near(clientMovers.Get(mirror).Position.X, 10.0f));

        // Rendering halfway between the samples walks it back to the midpoint, which is what makes
        // a ten hertz update stream look continuous.
        StateReplication.SampleInterpolation(client, buffer, 50.0);
        Assert.True(Near(clientMovers.Get(mirror).Position.X, 5.0f));

        StateReplication.SampleInterpolation(client, buffer, 0.0);
        Assert.True(Near(clientMovers.Get(mirror).Position.X, 0.0f));
    }

    [Fact]
    public void AnInactiveEntitysTransformFreezesButItStaysInSnapshots()
    {
        using Scene server = new Scene("server");
        ReplicationScene.AddNetworkSceneManagers(server);
        NetworkedTransformComponentManager transforms =
            server.GetSystem<NetworkedTransformComponentManager>()!;
        StateReplication serverReplication = new StateReplication();

        EntityHandle entity = server.CreateEntity("E");
        _ = transforms.Add(entity);
        server.SetLocalTransform(entity, new Transform(new Float3(1.0f, 0.0f, 0.0f),
            Quaternion.Identity, Float3.One));
        NetworkId id = serverReplication.AssignNetworkId(server, entity);
        Assert.True(id.IsValid);
        ReplicationScene.CaptureEntityTransforms(server);

        // Deactivate, then move it. The replicated component keeps the LAST captured value: an
        // inactive entity is not simulating, so its state is not news.
        server.SetActive(entity, false);
        server.SetLocalTransform(entity, new Transform(new Float3(9.0f, 0.0f, 0.0f),
            Quaternion.Identity, Float3.One));
        ReplicationScene.CaptureEntityTransforms(server);
        Assert.True(Near(transforms.Get(entity).Position, new Float3(1.0f, 0.0f, 0.0f)));

        // It is still IN the snapshot, because existence and identity are scene data rather than
        // simulation, and a client has to spawn it either way.
        BitWriter writer = new BitWriter();
        serverReplication.CaptureSnapshot(server, writer);

        using Scene client = new Scene("client");
        ReplicationScene.AddNetworkSceneManagers(client);
        StateReplication clientReplication = new StateReplication();
        BitReader reader = new BitReader(writer.Data.ToArray());
        clientReplication.ApplySnapshot(client, reader);
        Assert.True(reader.Ok);
        Assert.True(client.IsValid(clientReplication.FindEntity(id)));

        // Reactivating resumes capture from the live transform.
        server.SetActive(entity, true);
        ReplicationScene.CaptureEntityTransforms(server);
        Assert.True(Near(transforms.Get(entity).Position, new Float3(9.0f, 0.0f, 0.0f)));
    }

    /// A component record whose length passes the packet is neither applied nor allocated. The
    /// record's blob length was read and allocated before anything checked the packet held it: a
    /// few bytes made a client allocate 4 GB.
    [Fact]
    public void AComponentRecordWhoseLengthPassesThePacketIsRefused()
    {
        BitWriter writer = new BitWriter();

        // One entry, its network id, neither a spawn nor a removal, one component record, a one
        // byte type id, then a blob length far past the packet.
        writer.WriteVarU32(1);
        writer.WriteU32(5);
        writer.WriteU8(0);
        writer.WriteVarU32(1);
        writer.WriteVarU32(1);
        writer.WriteU8((byte)'x');
        writer.WriteVarU32(0xFFFFFFF0);
        writer.WriteU8(0);

        using Scene client = new Scene("client");
        AddManagers(client);
        StateReplication clientReplication = new StateReplication();
        BitReader reader = new BitReader(writer.Data.ToArray());
        clientReplication.ApplySnapshot(client, reader);

        // Refused as truncated.
        Assert.False(reader.Ok);
    }

    /// A joining peer's baseline started empty, so an entity it had from its own load of the scene
    /// was never in it, and the server never told it that one was gone: it stayed on the client.
    [Fact]
    public void AnAuthoredEntityDestroyedBeforeAPeerJoinsIsRemovedOnThatPeer()
    {
        Guid guidA = MakeGuid(0xA001);
        Guid guidB = MakeGuid(0xB002);

        using Scene server = new Scene("server");
        AddManagers(server);
        EntityHandle serverA = server.CreateEntity(guidA, "A");
        server.GetSystem<MoverManager>()!.Add(serverA).Health = 3;
        _ = server.GetSystem<NetworkComponentManager>()!.Add(serverA);
        EntityHandle serverB = server.CreateEntity(guidB, "B");
        _ = server.GetSystem<NetworkComponentManager>()!.Add(serverB);
        StateReplication replication = new StateReplication();
        replication.AssignSceneNetworkIds(server);

        // Gone before anyone joins.
        server.DestroyEntity(serverB);

        using Scene client = new Scene("client");
        AddManagers(client);
        MoverManager clientMovers = client.GetSystem<MoverManager>()!;
        EntityHandle clientA = client.CreateEntity(guidA, "A");
        _ = clientMovers.Add(clientA);
        _ = client.GetSystem<NetworkComponentManager>()!.Add(clientA);
        EntityHandle clientB = client.CreateEntity(guidB, "B");
        _ = client.GetSystem<NetworkComponentManager>()!.Add(clientB);
        StateReplication clientReplication = new StateReplication();
        clientReplication.RegisterAuthoredEntities(client);

        BitWriter writer = new BitWriter();
        _ = replication.CaptureDelta(server, 1, writer);
        BitReader reader = new BitReader(writer.Data.ToArray());
        clientReplication.ApplyDelta(client, reader);
        Assert.True(reader.Ok);
        Assert.False(client.IsValid(clientB), "the destroyed one goes");
        Assert.True(client.IsValid(clientA), "the one still there stays");
        Assert.True(clientMovers.Get(clientA).Health == 3, "with its state, sent in full");
        Assert.True(client.EntityCount == 1,
            $"{client.EntityCount} entities: no duplicate of it");
    }

    /// The 32-bit id hashed from a Guid had no collision check: the second entity took the first's
    /// id, and replication drove one of them from the other's state.
    [Fact]
    public void TwoAuthoredEntitiesWhoseGuidsHashToOneIdGetTwoIdsTheSameOnBothPeers()
    {
        Guid first = new Guid(1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);
        Guid second = new Guid(0, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0);
        Assert.True(ReplicationWire.DeterministicNetworkId(first)
            == ReplicationWire.DeterministicNetworkId(second), "the two Guids collide");

        using Scene server = new Scene("server");
        AddManagers(server);
        EntityHandle serverFirst = server.CreateEntity(first, "First");
        EntityHandle serverSecond = server.CreateEntity(second, "Second");
        NetworkComponentManager serverTags = server.GetSystem<NetworkComponentManager>()!;
        _ = serverTags.Add(serverFirst);
        _ = serverTags.Add(serverSecond);
        StateReplication replication = new StateReplication();
        replication.AssignSceneNetworkIds(server);
        NetworkId a = serverTags.Get(serverFirst).Id;
        NetworkId b = serverTags.Get(serverSecond).Id;
        Assert.True(a != b, "two ids");
        Assert.Equal(serverFirst, replication.FindEntity(a));
        Assert.Equal(serverSecond, replication.FindEntity(b));

        using Scene client = new Scene("client");
        AddManagers(client);
        EntityHandle clientFirst = client.CreateEntity(first, "First");
        EntityHandle clientSecond = client.CreateEntity(second, "Second");
        NetworkComponentManager clientTags = client.GetSystem<NetworkComponentManager>()!;
        _ = clientTags.Add(clientFirst);
        _ = clientTags.Add(clientSecond);
        StateReplication clientReplication = new StateReplication();
        clientReplication.RegisterAuthoredEntities(client);
        Assert.True(clientTags.Get(clientFirst).Id == a, "the same on the client");
        Assert.True(clientTags.Get(clientSecond).Id == b);
    }

    /// SetRelevance had no caller, so every networked entity went to every peer. The built-in
    /// distance relevance is off by default and sends a player what is near its own entity.
    [Fact]
    public void TheBuiltInRelevanceRadiusSendsAPlayerWhatIsNearItsOwnEntity()
    {
        using Scene server = new Scene("server");
        AddManagers(server);
        StateReplication replication = new StateReplication();

        NetworkId Place(string name, float x, uint owner)
        {
            EntityHandle entity = server.CreateEntity(name);
            _ = server.GetSystem<MoverManager>()!.Add(entity);
            server.SetLocalPosition(entity, new Float3(x, 0, 0));
            return replication.AssignNetworkId(server, entity, default, owner);
        }

        // Peer 1's own, far from the rest.
        NetworkId mine = Place("Mine", 100.0f, 1);
        NetworkId near = Place("Near", 105.0f, 0);
        NetworkId far = Place("Far", 0.0f, 0);
        server.UpdateTransforms();

        Assert.True(replication.RelevanceRadius == 0.0f, "off by default");
        Assert.True(Received(replication, server, 1, far), "off: everything to everyone");

        replication.SetRelevanceRadius(10.0f);
        Assert.True(Received(replication, server, 1, mine), "its own, always");
        Assert.True(Received(replication, server, 1, near), "what is near it");
        Assert.False(Received(replication, server, 1, far), "not what is far");
        Assert.True(Received(replication, server, 2, far),
            "a peer that owns nothing sees everything");

        // A hook replaces it.
        replication.SetRelevance((peer, id, entity) => true);
        Assert.True(Received(replication, server, 1, far), "the game's hook decides");
    }

    private static bool Near(float a, float b) => System.Math.Abs(a - b) < Epsilon;

    private static bool Near(Float3 a, Float3 b) =>
        Near(a.X, b.X) && Near(a.Y, b.Y) && Near(a.Z, b.Z);

    /// A distinguishable Guid without a generator.
    private static Guid MakeGuid(uint seed) =>
        new Guid(unchecked((int)seed), 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);

    /// A scene with the network managers and a Mover pool: what both ends of every exchange below
    /// needs.
    private static void AddManagers(Scene scene)
    {
        _ = scene.AddSystem<NetworkComponentManager>();
        _ = scene.AddSystem<MoverManager>();
    }

    /// A spawn handler producing a Mover bearing entity, recording each prefab it was asked for.
    private static Func<Scene, Guid, NetworkId, EntityHandle> MoverSpawner(List<Guid> spawned) =>
        (scene, prefab, id) =>
        {
            spawned.Add(prefab);
            EntityHandle entity = scene.CreateEntity();
            _ = scene.GetSystem<MoverManager>()!.Add(entity);
            return entity;
        };

    /// The prefab brings the component, as a behaviour's prefab does.
    private static Func<Scene, Guid, NetworkId, EntityHandle> MoodSpawner() =>
        (scene, prefab, id) =>
        {
            EntityHandle entity = scene.CreateEntity();
            if (prefab == MakeGuid(1))
            {
                _ = scene.GetSystem<MoodManager>()!.Add(entity);
            }

            return entity;
        };

    private static List<uint> OwnersOn(Scene client)
    {
        List<uint> owners = [];
        client.GetSystem<NetworkComponentManager>()!
            .ForEach((in NetworkComponent component, EntityHandle entity) =>
                owners.Add(component.Owner));
        return owners;
    }

    /// The first Mood in a pool, copied out: the Beef kept a `Mood*` across the walk, which a C#
    /// `ref` cannot be.
    private static bool FirstMood(MoodManager moods, out Mood found)
    {
        Mood seen = default;
        bool any = false;
        moods.ForEach((in Mood mood, EntityHandle entity) =>
        {
            seen = mood;
            any = true;
        });
        found = seen;
        return any;
    }

    /// Whether a peer's client ends up with id after one delta from replication.
    private static bool Received(StateReplication replication, Scene server, uint peer,
        NetworkId id)
    {
        using Scene client = new Scene("client");
        AddManagers(client);
        StateReplication clientReplication = new StateReplication();
        BitWriter writer = new BitWriter();
        replication.ForgetPeer(peer);
        _ = replication.CaptureDelta(server, peer, writer);
        BitReader reader = new BitReader(writer.Data.ToArray());
        clientReplication.ApplyDelta(client, reader);
        return clientReplication.FindEntity(id).IsAssigned;
    }
}
