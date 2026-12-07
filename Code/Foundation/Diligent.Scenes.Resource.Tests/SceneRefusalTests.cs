using System;
using System.Runtime.CompilerServices;
using System.Text;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Xunit;

using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Scenes.Resource.Tests;

/// What the reader REFUSES, and what it recovers from.
///
/// A serializer's refusals are worth as much as its successes: every one of these is a
/// stream that would otherwise be read as though it were ours, turning a count into an
/// allocation or a field into the wrong field.
public class SceneRefusalTests
{
    private static Guid PrefabId => new Guid(0xABCD, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1);

    /// A scene stream's three empty sections, written by hand so a test can put one thing wrong.
    private static void WriteEmptySections(BinarySerializer writer, bool settings = true)
    {
        uint zero = 0;
        writer.Key("components");
        writer.BeginArray(ref zero);
        writer.EndArray();
        if (settings)
        {
            zero = 0;
            writer.Key("systemSettings");
            writer.BeginArray(ref zero);
            writer.EndArray();
        }
    }

    /// A prefab section tagged with a retired layout is refused rather than parsed. The
    /// counts after the tag mean something different in the old layouts, so a misparse
    /// there allocates whatever number happened to be in the stream.
    [Fact]
    public void ARetiredPrefabSectionTagIsRefused()
    {
        Core.IO.MemoryStream buffer = new Core.IO.MemoryStream();
        BinarySerializer writer = new BinarySerializer(buffer, SerializeMode.Write);
        SceneStreamFormat.WriteHeader(writer);
        string name = "world";
        Serialize(writer, "name", ref name);

        uint zero = 0;
        writer.Key("entities");
        writer.BeginArray(ref zero);
        writer.EndArray();
        WriteEmptySections(writer);

        // One of the layouts that was retired.
        byte retiredTag = 2;
        SerializeValue(writer, "prefabMode", ref retiredTag);

        _ = buffer.Seek(0, System.IO.SeekOrigin.Begin);

        using Scene scene = new Scene();
        BinarySerializer reader = new BinarySerializer(buffer, SerializeMode.Read);
        SceneSerializer.SerializeScene(reader, scene, ScenePrefabMode.Referenced, true,
            SceneStreamEncoding.Binary);

        Assert.False(reader.IsOk, "the retired tag was refused");
        Assert.True(reader.Status.IsError);
        Assert.Equal(ErrorCode.NotSupported, reader.Status.Error);
    }

    /// A component payload of a version the manager refuses is not read into the component:
    /// it is in another layout, and reading it as this one walked garbage into the fields.
    [Fact]
    public void ARefusedComponentPayloadIsLeftUnread()
    {
        Core.IO.MemoryStream buffer = new Core.IO.MemoryStream();
        BinarySerializer writer = new BinarySerializer(buffer, SerializeMode.Write);
        VersionedPayload.Begin(writer, TypeId.Of("test.Health"), 2); // the manager is at 1
        float value = 5.0f;
        int armour = 7;
        SerializeValue(writer, "value", ref value);
        SerializeValue(writer, "armour", ref armour);
        VersionedPayload.End(writer);

        _ = buffer.Seek(0, System.IO.SeekOrigin.Begin);

        using Scene scene = new Scene();
        HealthManager manager = scene.AddSystem<HealthManager>();
        EntityHandle entity = scene.CreateEntity("A");
        BinarySerializer reader = new BinarySerializer(buffer, SerializeMode.Read);
        manager.ReadComponent(reader, entity);

        Assert.True(reader.Status.IsError);
        Assert.Equal(ErrorCode.NotSupported, reader.Status.Error);
        Assert.False(Unsafe.IsNullRef(ref manager.Get(entity)));
        Assert.Equal(100.0f, manager.Get(entity).Value);
    }

    /// A stream that stops mid record fails the read rather than inventing the rest.
    [Fact]
    public void ATruncatedStreamFailsTheRead()
    {
        Core.IO.MemoryStream full = new Core.IO.MemoryStream();
        using (Scene source = new Scene())
        {
            _ = source.AddSystem<HealthManager>();
            _ = source.CreateEntity("A");
            source.SetParent(source.CreateEntity("B"), source.FindEntityByName("A"));
            BinarySerializer writer = new BinarySerializer(full, SerializeMode.Write);
            SceneSerializer.SerializeScene(writer, source, ScenePrefabMode.Referenced, true,
                SceneStreamEncoding.Binary);
        }

        // Cut it off part way through.
        byte[] bytes = full.Bytes.ToArray();
        Core.IO.MemoryStream truncated = new Core.IO.MemoryStream();
        _ = truncated.Write(bytes.AsSpan(0, bytes.Length / 2));
        _ = truncated.Seek(0, System.IO.SeekOrigin.Begin);

        using Scene scene = new Scene();
        _ = scene.AddSystem<HealthManager>();
        BinarySerializer reader = new BinarySerializer(truncated, SerializeMode.Read);
        SceneSerializer.SerializeScene(reader, scene, ScenePrefabMode.Referenced, true,
            SceneStreamEncoding.Binary);

        Assert.False(reader.IsOk, "the read failed rather than completing on invented bytes");
    }

    /// A prefab payload with more than one root is refused. Parenting the extras under the
    /// first would invent a hierarchy nobody authored, and the deltas keyed on it would
    /// then describe a shape the template never had.
    [Fact]
    public void AMultiRootPrefabPayloadIsRefusedOnSpawn()
    {
        // A payload written by hand with two nil-parent entities.
        Core.IO.MemoryStream payload = new Core.IO.MemoryStream();
        BinarySerializer writer = new BinarySerializer(payload, SerializeMode.Write);
        SceneStreamFormat.WriteHeader(writer);
        string name = "TwoRoots";
        Serialize(writer, "name", ref name);

        uint entityCount = 2;
        writer.Key("entities");
        writer.BeginArray(ref entityCount);
        for (uint i = 0; i < entityCount; i++)
        {
            Guid id = new Guid(i + 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1);
            string entityName = "Root";
            byte active = 1;
            Guid parentId = default;
            Transform transform = new Transform();
            SerializeValue(writer, "id", ref id);
            Serialize(writer, "name", ref entityName);
            SerializeValue(writer, "active", ref active);
            SerializeValue(writer, "parent", ref parentId);
            SceneStreamFormat.SerializeTransform(writer, ref transform);
        }

        writer.EndArray();

        WriteEmptySections(writer);
        byte tag = SceneStreamFormat.PrefabWireReferenced;
        SerializeValue(writer, "prefabMode", ref tag);
        uint zero = 0;
        writer.Key("prefabInstances");
        writer.BeginArray(ref zero);
        writer.EndArray();

        _ = payload.Seek(0, System.IO.SeekOrigin.Begin);

        using Scene scene = new Scene();
        _ = scene.AddSystem<HealthManager>();
        EntityHandle spawned = PrefabSpawn.Spawn(scene, payload, PrefabId);

        Assert.False(spawned.IsAssigned, "the multi root payload was refused");
        Assert.Equal(0, scene.PrefabInstanceCount);
    }

    /// A save carrying the SAME entity guid twice gets the duplicate a fresh id, so every
    /// entity stays uniquely addressable. Records addressed to the shared guid route to its
    /// first holder, which is the recoverable answer.
    [Fact]
    public void ADuplicateEntityGuidIsRecoveredWithAFreshId()
    {
        Guid shared = new Guid(0x5EED, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1);

        Core.IO.MemoryStream buffer = new Core.IO.MemoryStream();
        BinarySerializer writer = new BinarySerializer(buffer, SerializeMode.Write);
        SceneStreamFormat.WriteHeader(writer);
        string name = "dup";
        Serialize(writer, "name", ref name);

        uint entityCount = 2;
        writer.Key("entities");
        writer.BeginArray(ref entityCount);
        for (uint i = 0; i < entityCount; i++)
        {
            Guid id = shared; // the same guid, twice
            string entityName = (i == 0) ? "First" : "Second";
            byte active = 1;
            Guid parentId = default;
            Transform transform = new Transform();
            SerializeValue(writer, "id", ref id);
            Serialize(writer, "name", ref entityName);
            SerializeValue(writer, "active", ref active);
            SerializeValue(writer, "parent", ref parentId);
            SceneStreamFormat.SerializeTransform(writer, ref transform);
        }

        writer.EndArray();

        WriteEmptySections(writer);
        byte tag = SceneStreamFormat.PrefabWireReferenced;
        SerializeValue(writer, "prefabMode", ref tag);
        uint zero = 0;
        writer.Key("prefabInstances");
        writer.BeginArray(ref zero);
        writer.EndArray();

        _ = buffer.Seek(0, System.IO.SeekOrigin.Begin);

        using Scene scene = new Scene();
        BinarySerializer reader = new BinarySerializer(buffer, SerializeMode.Read);
        SceneSerializer.SerializeScene(reader, scene, ScenePrefabMode.Referenced, true,
            SceneStreamEncoding.Binary);

        Assert.Equal(2u, scene.EntityCount);
        EntityHandle first = scene.FindEntityByName("First");
        EntityHandle second = scene.FindEntityByName("Second");
        Assert.True(first.IsAssigned && second.IsAssigned);
        Assert.NotEqual(scene.GetEntityId(first), scene.GetEntityId(second));
        Assert.Equal(first, scene.FindEntity(shared));
    }

    /// A guid minted AFTER a load never collides with one the load brought in. The
    /// generator is deterministic and loading does not advance it, so a fresh id can land
    /// on one already present unless the mint re-rolls.
    [Fact]
    public void AFreshGuidNeverCollidesWithALoadedOne()
    {
        // Take the ids a fresh scene would mint first.
        using Scene reference = new Scene();
        System.Collections.Generic.List<Guid> taken = [];
        for (int i = 0; i < 4; i++)
        {
            taken.Add(reference.GetEntityId(reference.CreateEntity("x")));
        }

        // A scene loaded with exactly those ids: the next mint must not repeat one.
        using Scene scene = new Scene();
        foreach (Guid id in taken)
        {
            _ = scene.CreateEntity(id, "loaded");
        }

        for (int i = 0; i < 8; i++)
        {
            EntityHandle minted = scene.CreateEntity("minted");
            Guid mintedId = scene.GetEntityId(minted);
            foreach (Guid existing in taken)
            {
                Assert.NotEqual(existing, mintedId);
            }
        }

        Assert.Equal(12u, scene.EntityCount);
    }

    /// LoadScene reports the reader's verdict: a component record re-stamped to a data version
    /// this build never wrote is a failed load, not a partial scene with a good status.
    [Fact]
    public void LoadSceneReportsAStaleComponentPayloadAsAFailedLoad()
    {
        using PrefabDatabaseFixture fixture =
            new PrefabDatabaseFixture("scratch_scene_load_verdict");
        Instance? instance = fixture.Database.RootGroup.CreateInstance("level",
            "Diligent.Scenes.Resource.SceneDocument");
        Assert.NotNull(instance);
        using (Scene scene = new Scene("arena"))
        {
            scene.AddSystem<HealthManager>().Add(scene.CreateEntity("hero")).Value = 5.0f;
            Assert.True(SceneStorage.SaveScene(scene, instance).IsOk);
        }

        // Re-stamp the Health record's data version in the TEXT stream to one this build never
        // wrote: what a source saved by a later build looks like.
        {
            IStream? stream = instance.ReadData(SceneStorage.StreamName);
            Assert.NotNull(stream);
            byte[] bytes = new byte[stream.Size()];
            _ = stream.Read(bytes);
            (stream as IDisposable)?.Dispose();

            string text = Encoding.UTF8.GetString(bytes);
            int chain = text.IndexOf("name=\"dataVersions\"", StringComparison.Ordinal);
            Assert.True(chain >= 0, "the component record carries its version chain");
            const string Stamp = "<u32 name=\"version\">";
            int at = text.IndexOf(Stamp, chain, StringComparison.Ordinal);
            Assert.True(at >= 0);
            int digits = at + Stamp.Length;
            int end = text.IndexOf('<', digits);
            text = string.Concat(text.AsSpan(0, digits), "99", text.AsSpan(end));
            Assert.True(instance.WriteData(SceneStorage.StreamName,
                Encoding.UTF8.GetBytes(text), StreamEncoding.Text).IsOk);
        }

        using Scene loadedInto = new Scene();
        _ = loadedInto.AddSystem<HealthManager>();
        Result loaded = SceneStorage.LoadScene(instance, loadedInto);
        Assert.True(loaded.IsError, "the refused payload is the load's verdict");
        Assert.Equal(ErrorCode.NotSupported, loaded.Error);
    }
}
