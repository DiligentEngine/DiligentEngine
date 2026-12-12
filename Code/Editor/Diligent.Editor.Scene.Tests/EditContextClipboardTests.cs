using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Editor.Core;
using Diligent.Scenes;
using Xunit;

namespace Diligent.Editor.Scene.Tests;

/// Duplicate, copy and paste of entities and components: fresh identities, exact values, one undo
/// step each.
public class EditContextClipboardTests
{
    [Fact]
    public void DuplicateEntityGivesFreshGuidsSubtreeAndComponentsInOneUndo()
    {
        using Diligent.Scenes.Scene scene = new Diligent.Scenes.Scene();
        HealthManager health = scene.AddSystem<HealthManager>();
        EditorCommandStack commands = new EditorCommandStack();
        SceneEditContext edit = new SceneEditContext(scene, commands);

        Guid parent = edit.CreateEntity("Rig");
        Guid child = edit.CreateEntity("Lamp", parent);
        scene.SetLocalPosition(edit.Resolve(parent), new Float3(3, 0, 0));
        health.Add(edit.Resolve(child)).Amount = 7;

        Guid copy = edit.DuplicateEntity(parent);
        Assert.NotEqual(Guid.Empty, copy);

        // A fresh identity.
        Assert.NotEqual(parent, copy);

        EntityHandle copyRoot = edit.Resolve(copy);
        Assert.True(copyRoot.IsAssigned);

        // Copies are distinguishable, placed as a sibling of the original.
        Assert.Equal("Rig (2)", scene.GetEntityName(copyRoot));
        Assert.True(System.Math.Abs(scene.GetLocalTransform(copyRoot).Position.X - 3.0f) < 1e-4f);
        Assert.False(scene.GetParent(copyRoot).IsAssigned);
        Assert.Equal(1, edit.EntitySelection.Count);

        // The copy is the selection.
        Assert.Equal(copy, edit.EntitySelection.Primary);

        Assert.Equal(1u, scene.GetChildCount(copyRoot));

        EntityHandle copyChild = scene.GetFirstChild(copyRoot);
        Assert.Equal("Lamp", scene.GetEntityName(copyChild));
        Assert.NotEqual(child, scene.GetEntityId(copyChild));
        Assert.True(health.HasComponent(copyChild));
        Assert.Equal(7, health.Get(copyChild).Amount);

        // A copy of a copy counts on, rather than stacking suffixes.
        Guid third = edit.DuplicateEntity(copy);
        Assert.Equal("Rig (3)", scene.GetEntityName(edit.Resolve(third)));
        commands.Undo();

        commands.Undo();
        Assert.False(edit.Resolve(copy).IsAssigned);

        // The original is untouched.
        Assert.True(edit.Resolve(parent).IsAssigned);
        commands.Redo();
        Assert.True(edit.Resolve(copy).IsAssigned);
        Assert.True(health.HasComponent(scene.GetFirstChild(edit.Resolve(copy))));
    }

    [Fact]
    public void CopyPasteEntitiesAcrossScenesWithFreshGuids()
    {
        using Diligent.Scenes.Scene sceneA = new Diligent.Scenes.Scene();
        HealthManager healthA = sceneA.AddSystem<HealthManager>();
        EditorCommandStack commandsA = new EditorCommandStack();
        SceneEditContext editA = new SceneEditContext(sceneA, commandsA);

        Guid src = editA.CreateEntity("Prop");
        Guid srcChild = editA.CreateEntity("Bulb", src);
        healthA.Add(editA.Resolve(srcChild)).Amount = 12;

        List<byte> blob = [];
        editA.CopyEntity(src, blob);
        Assert.NotEmpty(blob);

        using Diligent.Scenes.Scene sceneB = new Diligent.Scenes.Scene();
        HealthManager healthB = sceneB.AddSystem<HealthManager>();
        EditorCommandStack commandsB = new EditorCommandStack();
        SceneEditContext editB = new SceneEditContext(sceneB, commandsB);
        Guid target = editB.CreateEntity("Holder");

        Guid pasted = editB.PasteEntities([.. blob], target);
        Assert.NotEqual(Guid.Empty, pasted);

        EntityHandle root = editB.Resolve(pasted);
        Assert.True(root.IsAssigned);
        Assert.Equal("Prop", sceneB.GetEntityName(root));
        Assert.Equal(target, sceneB.GetEntityId(sceneB.GetParent(root)));
        Assert.Equal(1u, sceneB.GetChildCount(root));
        Assert.True(healthB.HasComponent(sceneB.GetFirstChild(root)));
        Assert.Equal(12, healthB.Get(sceneB.GetFirstChild(root)).Amount);

        // The same blob pastes again as another fresh subtree, and the source is untouched.
        Guid pasted2 = editB.PasteEntities([.. blob]);
        Assert.NotEqual(Guid.Empty, pasted2);
        Assert.NotEqual(pasted, pasted2);
        Assert.True(editA.Resolve(src).IsAssigned);

        commandsB.Undo();
        Assert.False(editB.Resolve(pasted2).IsAssigned);
        Assert.True(editB.Resolve(pasted).IsAssigned);

        // Garbage is refused rather than half pasted.
        Assert.Equal(Guid.Empty, editB.PasteEntities([0xFF]));
    }

    [Fact]
    public void CopyPasteComponentAddsOverwritesAndUndoesExactly()
    {
        using Diligent.Scenes.Scene scene = new Diligent.Scenes.Scene();
        HealthManager health = scene.AddSystem<HealthManager>();
        EditorCommandStack commands = new EditorCommandStack();
        SceneEditContext edit = new SceneEditContext(scene, commands);

        Guid a = edit.CreateEntity("A");
        Guid b = edit.CreateEntity("B");
        health.Add(edit.Resolve(a)).Amount = 9;

        List<byte> blob = [];
        edit.CopyComponent(a, typeof(Health), blob);
        Assert.NotEmpty(blob);
        Assert.Equal("test.health", SceneEditContext.PeekComponentTypeId([.. blob]));

        // Add.
        Assert.True(edit.PasteComponent(b, [.. blob]));
        Assert.True(health.HasComponent(edit.Resolve(b)));
        Assert.Equal(9, health.Get(edit.Resolve(b)).Amount);
        commands.Undo();
        Assert.False(health.HasComponent(edit.Resolve(b)));
        commands.Redo();
        Assert.True(health.HasComponent(edit.Resolve(b)));

        // Overwrite, undone to the prior bytes.
        health.Edit(edit.Resolve(b)).Amount = 1;
        Assert.True(edit.PasteComponent(b, [.. blob]));
        Assert.Equal(9, health.Get(edit.Resolve(b)).Amount);
        commands.Undo();
        Assert.True(health.HasComponent(edit.Resolve(b)));
        Assert.Equal(1, health.Get(edit.Resolve(b)).Amount);

        // A component the scene has no manager for is refused.
        List<byte> none = [];
        edit.CopyComponent(a, typeof(Widget), none);
        Assert.Empty(none);
    }
}
