using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Editor.Core;
using Diligent.Scenes;
using Diligent.Scenes.Resource;
using Xunit;

namespace Diligent.Editor.Scene.Tests;

/// Prefab instances through the edit context: spawn, replace, and revert to baseline.
public class EditContextPrefabTests
{
    [Fact]
    public void SpawnPrefabInstanceIsUndoableAndRedoRecreatesTheSameGuids()
    {
        using Diligent.Scenes.Scene scene = new Diligent.Scenes.Scene("level");
        HealthManager health = scene.AddSystem<HealthManager>();
        EditorCommandStack commands = new EditorCommandStack();
        SceneEditContext edit = new SceneEditContext(scene, commands);

        Guid prefabId = new Guid(0xAB, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0xCD);
        Guid rootId = edit.SpawnPrefabInstance(prefabId, Payload("Barrel", 12));
        Assert.NotEqual(Guid.Empty, rootId);

        EntityHandle live = edit.Resolve(rootId);
        Assert.True(live.IsAssigned);
        Assert.True(health.HasComponent(live));
        Assert.Equal(12, health.Get(live).Amount);
        Assert.Equal(1, scene.PrefabInstanceCount);
        Assert.True(edit.EntitySelection.Contains(rootId));

        commands.Undo();
        Assert.False(edit.Resolve(rootId).IsAssigned);
        Assert.Equal(0, scene.PrefabInstanceCount);

        commands.Redo();

        // The SAME guid.
        EntityHandle back = edit.Resolve(rootId);
        Assert.True(back.IsAssigned);
        Assert.True(health.HasComponent(back));
        Assert.Equal(1, scene.PrefabInstanceCount);
    }

    [Fact]
    public void ReplaceEntityWithPrefabInstanceIsOneUndoStep()
    {
        using Diligent.Scenes.Scene scene = new Diligent.Scenes.Scene("level");
        _ = scene.AddSystem<HealthManager>();
        EditorCommandStack commands = new EditorCommandStack();
        SceneEditContext edit = new SceneEditContext(scene, commands);

        Guid parent = edit.CreateEntity("Props");
        Guid before = edit.CreateEntity("Before", parent);
        Guid original = edit.CreateEntity("OldCrate", parent);
        Guid after = edit.CreateEntity("After", parent);

        EntityHandle originalHandle = edit.Resolve(original);
        Transform t = scene.GetLocalTransform(originalHandle);
        t.Position = new Float3(4, 5, 6);
        scene.SetLocalTransform(originalHandle, t);

        Guid prefabId = new Guid(0x99, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0x11);
        Guid instanceRoot = edit.ReplaceWithPrefabInstance(original, prefabId,
            Payload("Crate", null));
        Assert.NotEqual(Guid.Empty, instanceRoot);

        // The original is replaced, in the same parent, placement and slot.
        Assert.False(edit.Resolve(original).IsAssigned);

        EntityHandle inst = edit.Resolve(instanceRoot);
        Assert.True(inst.IsAssigned);
        Assert.Equal(edit.Resolve(parent), scene.GetParent(inst));
        Assert.True(System.Math.Abs(scene.GetLocalTransform(inst).Position.X - 4.0f) < 1e-4f);

        EntityHandle first = scene.GetFirstChild(edit.Resolve(parent));
        Assert.Equal(edit.Resolve(before), first);
        Assert.Equal(inst, scene.GetNextSibling(first));
        Assert.Equal(edit.Resolve(after), scene.GetNextSibling(inst));

        // ONE step: the instance is gone, the original is back.
        commands.Undo();
        Assert.False(edit.Resolve(instanceRoot).IsAssigned);
        Assert.True(edit.Resolve(original).IsAssigned);
        Assert.Equal(0, scene.PrefabInstanceCount);
    }

    [Fact]
    public void RevertComponentToPrefabBaselineIsUndoable()
    {
        using Diligent.Scenes.Scene scene = new Diligent.Scenes.Scene("level");
        HealthManager health = scene.AddSystem<HealthManager>();
        EditorCommandStack commands = new EditorCommandStack();
        SceneEditContext edit = new SceneEditContext(scene, commands);
        Guid rootId = edit.SpawnPrefabInstance(new Guid(5, 0, 0, 0, 0, 0, 0, 0, 0, 0, 6),
            Payload("Guard", 30));
        Assert.NotEqual(Guid.Empty, rootId);

        EntityHandle live = edit.Resolve(rootId);
        health.Edit(live).Amount = 31;

        Type type = scene.FindManagerBySerializationId("test.health")!.ComponentType;
        Assert.True(edit.RevertComponentToBaseline(rootId, type));

        // Back to the baseline, then the override restored.
        Assert.Equal(30, health.Get(live).Amount);
        commands.Undo();
        Assert.Equal(31, health.Get(live).Amount);

        // A non member.
        EntityHandle plain = scene.CreateEntity("NotAMember");
        Assert.False(edit.RevertComponentToBaseline(scene.GetEntityId(plain), type));
    }

    /// A one entity template with an optional health amount as prefab bytes.
    private static List<byte> Payload(string name, int? amount)
    {
        using Diligent.Scenes.Scene author = new Diligent.Scenes.Scene("author");
        HealthManager health = author.AddSystem<HealthManager>();
        EntityHandle root = author.CreateEntity(name);
        if (amount.HasValue)
        {
            health.Add(root).Amount = amount.Value;
        }

        MemoryStream payload = new MemoryStream();
        Assert.True(PrefabCapture.Capture(author, root, payload, SceneStreamEncoding.Binary)
            .IsOk);

        List<byte> bytes = [];
        bytes.AddRange(payload.Bytes);
        return bytes;
    }
}
