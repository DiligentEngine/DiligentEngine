using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text;
using Diligent.Core.Serialization;
using Diligent.Xml;
using Diligent.Xml.Serialization;
using Xunit;

namespace Diligent.Scenes.Resource.Tests;

/// An instance override of a component type this build has no manager for.
///
/// The failure this guards against is the quiet one: a designer customises an instance, a
/// build without that plugin opens and saves the scene, and the customisation is gone with
/// nothing to say so. The op is kept verbatim and re-emitted instead, and applied the
/// moment the manager turns up.
public class PrefabUnresolvedOpTests
{
    private static Guid PrefabId => new Guid(0xABCD, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1);

    private static void CapturePayload(Core.IO.MemoryStream payload)
    {
        using Scene template = new Scene();
        HealthManager manager = template.AddSystem<HealthManager>();
        EntityHandle root = template.CreateEntity("Turret");
        manager.Add(root).Value = 200.0f;
        Assert.True(PrefabCapture.Capture(template, root, payload, SceneStreamEncoding.Binary)
            .IsOk);
        _ = payload.Seek(0, System.IO.SeekOrigin.Begin);
    }

    /// A delta carrying one override of <paramref name="typeId"/> on the instance's first member.
    private static PendingPrefabInstance DeltaWithOp(PrefabInstanceState state, string typeId,
        ReadOnlySpan<byte> blob)
    {
        PendingPrefabInstance delta = new PendingPrefabInstance { PrefabId = PrefabId };
        delta.SourceIds.AddRange(state.SourceIds);
        delta.LiveIds.AddRange(state.LiveIds);
        PendingPrefabComponentOp op = new PendingPrefabComponentOp
        {
            SourceEntity = state.SourceIds[0],
            TypeId = typeId,
            Op = PendingPrefabComponentOp.Kind.Modify,
        };
        op.Blob.AddRange(blob);
        delta.ComponentOps.Add(op);
        return delta;
    }

    /// An op whose manager is absent is PARKED on the instance rather than dropped.
    [Fact]
    public void AnOpOfAnAbsentTypeIsParkedOnTheInstance()
    {
        Core.IO.MemoryStream payload = new Core.IO.MemoryStream();
        CapturePayload(payload);

        using Scene scene = new Scene();
        _ = scene.AddSystem<HealthManager>();
        EntityHandle spawned = PrefabSpawn.Spawn(scene, payload, PrefabId);
        PrefabInstanceState? state =
            scene.FindPrefabInstanceByRoot(scene.GetEntityId(spawned));
        Assert.NotNull(state);

        // A delta carrying an override of a type nothing here can decode.
        PendingPrefabInstance delta = DeltaWithOp(state, "plugin.Shield", [7, 7, 7]);

        PrefabDeltas.Apply(scene, state, delta);

        Assert.Single(state.UnresolvedComponentOps);
        Assert.Equal("plugin.Shield", state.UnresolvedComponentOps[0].TypeId);
        Assert.Equal(3, state.UnresolvedComponentOps[0].Blob.Count);
    }

    /// And it comes back out on save, so a build without the plugin round trips the scene
    /// without losing what somebody customised.
    [Fact]
    public void AParkedOpIsWrittenBackBySaving()
    {
        Core.IO.MemoryStream payload = new Core.IO.MemoryStream();
        CapturePayload(payload);

        using Scene scene = new Scene();
        _ = scene.AddSystem<HealthManager>();
        EntityHandle spawned = PrefabSpawn.Spawn(scene, payload, PrefabId);
        PrefabInstanceState? state =
            scene.FindPrefabInstanceByRoot(scene.GetEntityId(spawned));
        Assert.NotNull(state);

        PrefabDeltas.Apply(scene, state, DeltaWithOp(state, "plugin.Shield", [7, 7, 7]));

        // Save and load in a build that still has no such plugin.
        Core.IO.MemoryStream buffer = new Core.IO.MemoryStream();
        Save(scene, buffer, SceneStreamEncoding.Binary);

        using Scene loaded = new Scene();
        _ = loaded.AddSystem<HealthManager>();
        Load(buffer, loaded, SceneStreamEncoding.Binary);

        Assert.Equal(1, loaded.PendingPrefabInstanceCount);

        bool sawOp = false;
        loaded.ForEachPendingPrefabInstance(descriptor =>
        {
            foreach (PendingPrefabComponentOp saved in descriptor.ComponentOps)
            {
                if (!string.Equals(saved.TypeId, "plugin.Shield", StringComparison.Ordinal))
                {
                    continue;
                }

                sawOp = true;
                Assert.Equal(PendingPrefabComponentOp.Kind.Modify, saved.Op);
                Assert.Equal(3, saved.Blob.Count);
                Assert.Equal(7, saved.Blob[0]);
            }
        });

        Assert.True(sawOp, "the override of the absent type survived the save");
    }

    /// When the manager joins (a plugin loading into a live scene), a parked op is applied:
    /// the override lands on the instance's member, and its references to the prefab's own
    /// members (source ids, as a generator writes them) name the instance's copies.
    [Fact]
    public void AParkedOpIsAppliedWhenItsManagerJoins()
    {
        Core.IO.MemoryStream payload = new Core.IO.MemoryStream();
        CapturePayload(payload);

        // The plugin is absent when the instance spawns.
        using Scene scene = new Scene();
        EntityHandle spawned = PrefabSpawn.Spawn(scene, payload, PrefabId);
        PrefabInstanceState? state =
            scene.FindPrefabInstanceByRoot(scene.GetEntityId(spawned));
        Assert.NotNull(state);

        // The override: a health of 50 aimed at the prefab's own root, by its source id.
        List<byte> blob = [];
        string typeId;
        using (Scene scratch = new Scene())
        {
            HealthManager manager = scratch.AddSystem<HealthManager>();
            EntityHandle entity = scratch.CreateEntity("x");
            ref Health health = ref manager.Add(entity);
            health.Value = 50.0f;
            health.Target = new EntityRef(state.SourceIds[0]);
            SceneStreamFormat.ComponentToBlob(manager, entity, blob);
            typeId = manager.SerializationTypeId;
        }

        PrefabDeltas.Apply(scene, state, DeltaWithOp(state, typeId, blob.ToArray()));
        Assert.Single(state.UnresolvedComponentOps);

        // The manager joins, as a plugin's does, and the scene resolves what was parked.
        HealthManager healthManager = scene.AddSystem<HealthManager>();
        SceneResolve.ResolveAllUnresolvedRecords(scene);
        Assert.Empty(state.UnresolvedComponentOps);
        Assert.False(Unsafe.IsNullRef(ref healthManager.Get(spawned)));
        Assert.Equal(50.0f, healthManager.Get(spawned).Value);
        Assert.Equal(state.LiveIds[0], healthManager.Get(spawned).Target.Id);
    }

    /// A scene saved in <paramref name="encoding"/> with the instance's root overridden to a
    /// health of 50, its prefab's own 200 underneath.
    private static void SaveOverridden(Core.IO.MemoryStream payload,
        Core.IO.MemoryStream outBuffer, SceneStreamEncoding encoding)
    {
        using Scene scene = new Scene();
        HealthManager manager = scene.AddSystem<HealthManager>();
        EntityHandle spawned = PrefabSpawn.Spawn(scene, payload, PrefabId);
        manager.Get(spawned).Value = 50.0f;
        Save(scene, outBuffer, encoding);
    }

    /// The scene in <paramref name="encoding"/> into <paramref name="outBuffer"/>: text as a
    /// source scene is stored, its XML.
    private static void Save(Scene scene, Core.IO.MemoryStream outBuffer,
        SceneStreamEncoding encoding)
    {
        if (encoding == SceneStreamEncoding.Text)
        {
            XmlSerializer serializer = new XmlSerializer();
            SceneSerializer.SerializeScene(serializer, scene, ScenePrefabMode.Referenced, true,
                SceneStreamEncoding.Text);
            Assert.True(serializer.IsOk);
            _ = outBuffer.Write(Encoding.UTF8.GetBytes(serializer.GetOutput()));
        }
        else
        {
            BinarySerializer writer = new BinarySerializer(outBuffer, SerializeMode.Write);
            SceneSerializer.SerializeScene(writer, scene, ScenePrefabMode.Referenced, true,
                encoding);
        }

        _ = outBuffer.Seek(0, System.IO.SeekOrigin.Begin);
    }

    private static void Load(Core.IO.MemoryStream buffer, Scene scene,
        SceneStreamEncoding encoding)
    {
        if (encoding == SceneStreamEncoding.Text)
        {
            XmlDocument document = new XmlDocument();
            Assert.Equal(XmlResult.Ok, document.Parse(Encoding.UTF8.GetString(buffer.Bytes)));
            XmlSerializer reader = new XmlSerializer(document);
            SceneSerializer.SerializeScene(reader, scene, ScenePrefabMode.Referenced, true,
                SceneStreamEncoding.Text);
            return;
        }

        BinarySerializer binary = new BinarySerializer(buffer, SerializeMode.Read);
        SceneSerializer.SerializeScene(binary, scene, ScenePrefabMode.Referenced, true, encoding);
    }

    private static int OpsOf(Scene scene, string typeId)
    {
        int count = 0;
        scene.ForEachPendingPrefabInstance(descriptor =>
        {
            foreach (PendingPrefabComponentOp op in descriptor.ComponentOps)
            {
                if (string.Equals(op.TypeId, typeId, StringComparison.Ordinal))
                {
                    count++;
                }
            }
        });

        return count;
    }

    /// A resolver over one payload's bytes, handing out a fresh stream per call as the content
    /// database's would.
    private static ScenePrefabs.PayloadResolver ResolverOver(Core.IO.MemoryStream payload) =>
        prefabId =>
        {
            if (prefabId != PrefabId)
            {
                return null;
            }

            Core.IO.MemoryStream copy = new Core.IO.MemoryStream();
            _ = copy.Write(payload.Bytes);
            _ = copy.Seek(0, System.IO.SeekOrigin.Begin);
            return copy;
        };

    private static string HealthTypeId()
    {
        using Scene probe = new Scene();
        return probe.AddSystem<HealthManager>().SerializationTypeId;
    }

    /// An override of a type whose plugin is absent, saved and read back in
    /// <paramref name="encoding"/> by a build without it, then read by a build with it: the
    /// override still lands. Text keeps the override's fields inline, which only the manager can
    /// decode, so a build without it keeps the element verbatim instead.
    private static void CheckOverridePreservation(SceneStreamEncoding encoding)
    {
        Core.IO.MemoryStream payload = new Core.IO.MemoryStream();
        CapturePayload(payload);
        string typeId = HealthTypeId();

        Core.IO.MemoryStream first = new Core.IO.MemoryStream();
        SaveOverridden(payload, first, encoding);

        // A build without the plugin opens the scene and saves it again.
        using Scene bare = new Scene();
        Load(first, bare, encoding);
        Assert.Equal(1, OpsOf(bare, typeId));
        Core.IO.MemoryStream second = new Core.IO.MemoryStream();
        Save(bare, second, encoding);

        // A build with the plugin: the override is still there, and lands on the instance.
        using Scene full = new Scene();
        HealthManager manager = full.AddSystem<HealthManager>();
        Load(second, full, encoding);
        Assert.Equal(1, OpsOf(full, typeId));

        ScenePrefabs.ResolveScenePrefabs(full, ResolverOver(payload));
        Assert.Equal(1, full.PrefabInstanceCount);
        EntityHandle root = EntityHandle.Invalid;
        foreach (PrefabInstanceState state in full.PrefabInstances)
        {
            root = full.FindEntity(state.LiveIds[0]);
        }

        Assert.True(root.IsAssigned);
        Assert.Equal(50.0f, manager.Get(root).Value);
    }

    [Fact]
    public void AnOverrideOfAnAbsentTypeSurvivesASaveWithoutItInBinary() =>
        CheckOverridePreservation(SceneStreamEncoding.Binary);

    [Fact]
    public void AnOverrideOfAnAbsentTypeSurvivesASaveWithoutItInText() =>
        CheckOverridePreservation(SceneStreamEncoding.Text);

    /// Kept as text while its plugin is absent, the override is applied when the plugin's
    /// manager joins the live scene; a binary save cannot re-encode it meanwhile, and drops it
    /// as it does a whole record of an absent type.
    [Fact]
    public void AnOverrideKeptAsTextIsAppliedWhenItsManagerJoinsAndDroppedFromABinarySave()
    {
        Core.IO.MemoryStream payload = new Core.IO.MemoryStream();
        CapturePayload(payload);
        string typeId = HealthTypeId();

        Core.IO.MemoryStream saved = new Core.IO.MemoryStream();
        SaveOverridden(payload, saved, SceneStreamEncoding.Text);

        using Scene bare = new Scene();
        Load(saved, bare, SceneStreamEncoding.Text);
        bool kept = false;
        bare.ForEachPendingPrefabInstance(descriptor =>
        {
            foreach (PendingPrefabComponentOp op in descriptor.ComponentOps)
            {
                kept = kept
                    || (string.Equals(op.TypeId, typeId, StringComparison.Ordinal) && op.Text);
            }
        });

        Assert.True(kept, "kept as its text");

        // Saved as binary while the plugin is still absent: the override cannot be encoded.
        Core.IO.MemoryStream asBinary = new Core.IO.MemoryStream();
        Save(bare, asBinary, SceneStreamEncoding.Binary);
        using Scene reread = new Scene();
        Load(asBinary, reread, SceneStreamEncoding.Binary);
        Assert.Equal(0, OpsOf(reread, typeId));

        // Its plugin arrives before the instance spawns: a binary save re-encodes what was kept
        // as text.
        using Scene late = new Scene();
        _ = saved.Seek(0, System.IO.SeekOrigin.Begin);
        Load(saved, late, SceneStreamEncoding.Text);
        _ = late.AddSystem<HealthManager>();
        Core.IO.MemoryStream lateBinary = new Core.IO.MemoryStream();
        Save(late, lateBinary, SceneStreamEncoding.Binary);
        using Scene lateRead = new Scene();
        HealthManager lateManager = lateRead.AddSystem<HealthManager>();
        Load(lateBinary, lateRead, SceneStreamEncoding.Binary);
        Assert.Equal(1, OpsOf(lateRead, typeId));

        ScenePrefabs.ResolveScenePrefabs(lateRead, ResolverOver(payload));
        EntityHandle lateRoot = EntityHandle.Invalid;
        foreach (PrefabInstanceState instance in lateRead.PrefabInstances)
        {
            lateRoot = lateRead.FindEntity(instance.LiveIds[0]);
        }

        Assert.Equal(50.0f, lateManager.Get(lateRoot).Value);

        // Spawned without the plugin: parked on the instance. Its manager joins: applied.
        ScenePrefabs.ResolveScenePrefabs(bare, ResolverOver(payload));
        Assert.Equal(1, bare.PrefabInstanceCount);
        PrefabInstanceState? state = null;
        foreach (PrefabInstanceState instance in bare.PrefabInstances)
        {
            state = instance;
        }

        Assert.NotNull(state);
        Assert.Single(state.UnresolvedComponentOps);
        Assert.True(state.UnresolvedComponentOps[0].Text);
        HealthManager manager = bare.AddSystem<HealthManager>();
        SceneResolve.ResolveAllUnresolvedRecords(bare);
        Assert.Empty(state.UnresolvedComponentOps);
        EntityHandle root = bare.FindEntity(state.LiveIds[0]);
        Assert.Equal(50.0f, manager.Get(root).Value);

        // The manager here now, a binary save re-encodes what was kept as text.
        Core.IO.MemoryStream live = new Core.IO.MemoryStream();
        Save(bare, live, SceneStreamEncoding.Binary);
        using Scene again = new Scene();
        HealthManager againManager = again.AddSystem<HealthManager>();
        Load(live, again, SceneStreamEncoding.Binary);
        ScenePrefabs.ResolveScenePrefabs(again, ResolverOver(payload));
        EntityHandle againRoot = EntityHandle.Invalid;
        foreach (PrefabInstanceState instance in again.PrefabInstances)
        {
            againRoot = again.FindEntity(instance.LiveIds[0]);
        }

        Assert.Equal(50.0f, againManager.Get(againRoot).Value);
    }
}
