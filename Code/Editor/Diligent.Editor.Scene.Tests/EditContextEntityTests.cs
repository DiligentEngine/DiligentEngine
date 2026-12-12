using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Editor.Core;
using Diligent.Scenes;
using Xunit;

namespace Diligent.Editor.Scene.Tests;

/// The entity verbs of SceneEditContext: create, rename, reparent, reorder, destroy, the transform
/// and active edits, and what each does under undo and redo.
public class EditContextEntityTests
{
    [Fact]
    public void CreateEntityUndoRedoKeepsTheSameGuidAndParentsApply()
    {
        using Diligent.Scenes.Scene scene = new Diligent.Scenes.Scene("t");
        EditorCommandStack commands = new EditorCommandStack();
        SceneEditContext edit = new SceneEditContext(scene, commands);

        Guid parent = edit.CreateEntity("Parent");
        Assert.NotEqual(Guid.Empty, parent);
        Assert.Equal(1u, scene.EntityCount);

        // The created entity is selected.
        Assert.True(edit.EntitySelection.Contains(parent));

        Guid child = edit.CreateEntity("Child", parent);
        Assert.NotEqual(Guid.Empty, child);
        Assert.Equal(edit.Resolve(parent), scene.GetParent(edit.Resolve(child)));

        // Child gone.
        commands.Undo();
        Assert.Equal(1u, scene.EntityCount);
        Assert.False(edit.Resolve(child).IsAssigned);

        // Child back with the SAME guid and parent.
        commands.Redo();
        Assert.Equal(2u, scene.EntityCount);
        Assert.True(edit.Resolve(child).IsAssigned);
        Assert.Equal(edit.Resolve(parent), scene.GetParent(edit.Resolve(child)));
    }

    [Fact]
    public void RenameMergesAndUndoesToTheOriginal()
    {
        using Diligent.Scenes.Scene scene = new Diligent.Scenes.Scene();
        EditorCommandStack commands = new EditorCommandStack();
        SceneEditContext edit = new SceneEditContext(scene, commands);

        Guid id = edit.CreateEntity("Original");
        edit.RenameEntity(id, "First");

        // Merges into the previous rename.
        edit.RenameEntity(id, "Second");
        Assert.Equal("Second", scene.GetEntityName(edit.Resolve(id)));

        // ONE undo reverts both.
        commands.Undo();
        Assert.Equal("Original", scene.GetEntityName(edit.Resolve(id)));
        commands.Redo();
        Assert.Equal("Second", scene.GetEntityName(edit.Resolve(id)));
    }

    [Fact]
    public void ReparentUndoRestoresAndCyclesAndNoOpsAreRefused()
    {
        using Diligent.Scenes.Scene scene = new Diligent.Scenes.Scene();
        EditorCommandStack commands = new EditorCommandStack();
        SceneEditContext edit = new SceneEditContext(scene, commands);

        Guid a = edit.CreateEntity("A");
        Guid b = edit.CreateEntity("B", a);
        Guid c = edit.CreateEntity("C");

        // A/B becomes C/B.
        edit.ReparentEntity(b, c);
        Assert.Equal(edit.Resolve(c), scene.GetParent(edit.Resolve(b)));

        commands.Undo();
        Assert.Equal(edit.Resolve(a), scene.GetParent(edit.Resolve(b)));

        // Back to C/B; b is no longer under a, so this is legal.
        commands.Redo();
        edit.ReparentEntity(a, b);
        Assert.Equal(edit.Resolve(b), scene.GetParent(edit.Resolve(a)));

        // a is under b under c: a cycle, refused.
        edit.ReparentEntity(c, a);
        Assert.Equal(EntityHandle.Invalid, scene.GetParent(edit.Resolve(c)));

        // Self: refused.
        edit.ReparentEntity(b, b);
        Assert.Equal(edit.Resolve(c), scene.GetParent(edit.Resolve(b)));

        // Already C's child: dropped, no undo pollution.
        int before = commands.Count;
        edit.ReparentEntity(b, c);
        Assert.Equal(before, commands.Count);
    }

    [Fact]
    public void DestroyUndoRestoresTheFullSubtreeWithComponents()
    {
        using Diligent.Scenes.Scene scene = new Diligent.Scenes.Scene();
        HealthManager health = scene.AddSystem<HealthManager>();
        EditorCommandStack commands = new EditorCommandStack();
        SceneEditContext edit = new SceneEditContext(scene, commands);

        Guid root = edit.CreateEntity("Root");
        Guid childA = edit.CreateEntity("ChildA", root);
        Guid grand = edit.CreateEntity("Grandchild", childA);
        Guid childB = edit.CreateEntity("ChildB", root);

        Transform t = new Transform
        {
            Position = new Float3(1, 2, 3),
        };

        scene.SetLocalTransform(edit.Resolve(childA), t);
        scene.SetActive(edit.Resolve(childB), false);
        health.Add(edit.Resolve(grand)).Amount = 77;
        health.Add(edit.Resolve(root)).Amount = 5;

        edit.EntitySelection.Set(grand);
        edit.DestroyEntity(root);

        Assert.Equal(0u, scene.EntityCount);
        Assert.Equal(0u, health.ComponentCount);

        // The doomed subtree is deselected.
        Assert.True(edit.EntitySelection.IsEmpty);

        commands.Undo();

        Assert.Equal(4u, scene.EntityCount);
        Assert.True(edit.Resolve(root).IsAssigned);
        Assert.True(edit.Resolve(childA).IsAssigned);
        Assert.True(edit.Resolve(grand).IsAssigned);
        Assert.True(edit.Resolve(childB).IsAssigned);

        Assert.Equal(edit.Resolve(root), scene.GetParent(edit.Resolve(childA)));
        Assert.Equal(edit.Resolve(childA), scene.GetParent(edit.Resolve(grand)));
        Assert.Equal(edit.Resolve(root), scene.GetParent(edit.Resolve(childB)));

        Assert.Equal("Grandchild", scene.GetEntityName(edit.Resolve(grand)));
        Assert.True(Near(scene.GetLocalTransform(edit.Resolve(childA)).Position.Y, 2.0f));
        Assert.False(scene.IsActive(edit.Resolve(childB)));

        Assert.True(health.HasComponent(edit.Resolve(grand)));
        Assert.Equal(77, health.Get(edit.Resolve(grand)).Amount);
        Assert.True(health.HasComponent(edit.Resolve(root)));
        Assert.Equal(5, health.Get(edit.Resolve(root)).Amount);

        commands.Redo();
        Assert.Equal(0u, scene.EntityCount);
        Assert.Equal(0u, health.ComponentCount);
    }

    [Fact]
    public void DestroyingAMissingEntityIsASafeNoOp()
    {
        using Diligent.Scenes.Scene scene = new Diligent.Scenes.Scene();
        EditorCommandStack commands = new EditorCommandStack();
        SceneEditContext edit = new SceneEditContext(scene, commands);

        Guid missing = new Guid(1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 2);
        edit.DestroyEntity(missing);
        Assert.Equal(0, commands.Count);

        // A failed execute is dropped.
        edit.RenameEntity(missing, "nope");
        Assert.Equal(0, commands.Count);
    }

    [Fact]
    public void SiblingReorderCommandWithUndoRedo()
    {
        using Diligent.Scenes.Scene scene = new Diligent.Scenes.Scene();
        EditorCommandStack commands = new EditorCommandStack();
        SceneEditContext edit = new SceneEditContext(scene, commands);

        Guid a = edit.CreateEntity("A");
        Guid b = edit.CreateEntity("B");
        Guid c = edit.CreateEntity("C");

        edit.MoveEntityBefore(c, a);
        Assert.Equal(edit.Resolve(c), scene.FirstRoot);

        commands.Undo();
        Assert.Equal(edit.Resolve(a), scene.FirstRoot);
        Assert.Equal(edit.Resolve(c), scene.GetNextSibling(edit.Resolve(b)));
        commands.Redo();
        Assert.Equal(edit.Resolve(c), scene.FirstRoot);

        // Nil sibling: to the end.
        edit.MoveEntityBefore(a, Guid.Empty);
        Assert.Equal(edit.Resolve(a), scene.GetNextSibling(edit.Resolve(b)));

        // Back to c, a, b.
        commands.Undo();
        Assert.Equal(edit.Resolve(a), scene.GetNextSibling(edit.Resolve(c)));
        Assert.Equal(edit.Resolve(b), scene.GetNextSibling(edit.Resolve(a)));

        // Already before b: dropped.
        int size = commands.Count;
        edit.MoveEntityBefore(a, b);
        Assert.Equal(size, commands.Count);

        // b under a; the slot's parent b is inside a's subtree: refused.
        edit.ReparentEntity(b, a);
        Guid d = edit.CreateEntity("D", b);
        int size2 = commands.Count;
        edit.MoveEntityBefore(a, d);
        Assert.Equal(size2, commands.Count);
    }

    [Fact]
    public void ReparentPreservesTheWorldTransformAndUndoRestoresTheExactLocal()
    {
        using Diligent.Scenes.Scene scene = new Diligent.Scenes.Scene();
        EditorCommandStack commands = new EditorCommandStack();
        SceneEditContext edit = new SceneEditContext(scene, commands);

        Guid parent = edit.CreateEntity("Parent");
        Guid child = edit.CreateEntity("Child");

        Transform tp = new Transform
        {
            Position = new Float3(5, 0, 0),
            Rotation = Quaternion.FromAxisAngle(new Float3(0, 1, 0), 0.5f),
        };

        scene.SetLocalTransform(edit.Resolve(parent), tp);

        Transform tc = new Transform
        {
            Position = new Float3(1, 2, 3),
        };

        scene.SetLocalTransform(edit.Resolve(child), tc);

        Float4x4 worldBefore = scene.ComposeWorldMatrix(edit.Resolve(child));

        edit.ReparentEntity(child, parent);
        Float4x4 worldAfter = scene.ComposeWorldMatrix(edit.Resolve(child));
        Same(worldAfter, worldBefore);

        commands.Undo();
        Assert.Equal(1.0f, scene.GetLocalTransform(edit.Resolve(child)).Position.X);
        Assert.Equal(2.0f, scene.GetLocalTransform(edit.Resolve(child)).Position.Y);
        Assert.Equal(EntityHandle.Invalid, scene.GetParent(edit.Resolve(child)));

        commands.Redo();
        Same(scene.ComposeWorldMatrix(edit.Resolve(child)), worldBefore);

        // A reorder within one parent leaves the local alone.
        Guid s1 = edit.CreateEntity("S1", parent);
        Transform ts = new Transform
        {
            Position = new Float3(0.25f, 0.5f, 0.75f),
        };

        scene.SetLocalTransform(edit.Resolve(s1), ts);
        edit.MoveEntityBefore(s1, child);
        Assert.Equal(0.25f, scene.GetLocalTransform(edit.Resolve(s1)).Position.X);
        Assert.Equal(0.75f, scene.GetLocalTransform(edit.Resolve(s1)).Position.Z);
    }

    [Fact]
    public void TransformAndActiveCommandsMergeAndUndo()
    {
        using Diligent.Scenes.Scene scene = new Diligent.Scenes.Scene();
        EditorCommandStack commands = new EditorCommandStack();
        SceneEditContext edit = new SceneEditContext(scene, commands);
        Guid id = edit.CreateEntity("E");
        int baseline = commands.Count;

        Transform t = new Transform();
        for (int i = 1; i <= 5; i++)
        {
            t.Position = new Float3(i, 0, 0);
            edit.SetLocalTransform(id, t);
        }

        // Five sets, one step.
        Assert.Equal(baseline + 1, commands.Count);
        Assert.True(Near(scene.GetLocalTransform(edit.Resolve(id)).Position.X, 5.0f));
        commands.Undo();
        Assert.True(Near(scene.GetLocalTransform(edit.Resolve(id)).Position.X, 0.0f));

        edit.SetEntityActive(id, false);
        Assert.False(scene.IsActive(edit.Resolve(id)));
        commands.Undo();
        Assert.True(scene.IsActive(edit.Resolve(id)));

        // Already active: dropped.
        edit.SetEntityActive(id, true);
        Assert.Equal(baseline + 1, commands.Count);
    }

    /// Both acted on the primary alone.
    [Fact]
    public void DeleteAndDuplicateTakeTheWholeSelectionOneUndoStepEach()
    {
        using Diligent.Scenes.Scene scene = new Diligent.Scenes.Scene();
        EditorCommandStack commands = new EditorCommandStack();
        SceneEditContext edit = new SceneEditContext(scene, commands);
        Guid a = edit.CreateEntity("A");
        Guid b = edit.CreateEntity("B");
        Guid child = edit.CreateEntity("Child", b);

        // The child goes with B, not on its own.
        Guid[] picked = [a, b, child];
        edit.EntitySelection.Set(picked);
        commands.Clear();

        List<Guid> roots = [];
        edit.SelectionRoots(roots);
        Assert.Equal(2, roots.Count);

        // A, B and Child copied once each.
        edit.DuplicateSelection();
        Assert.Equal(6u, scene.EntityCount);

        // The copies.
        Assert.Equal(2, edit.EntitySelection.Count);
        commands.Undo();
        Assert.Equal(3u, scene.EntityCount);
        Assert.False(commands.CanUndo);

        edit.EntitySelection.Set(picked);
        edit.DestroySelection();
        Assert.Equal(0u, scene.EntityCount);
        commands.Undo();
        Assert.Equal(3u, scene.EntityCount);
        Assert.Equal(edit.Resolve(b), scene.GetParent(edit.Resolve(child)));
        Assert.False(commands.CanUndo);
    }

    private static bool Near(float a, float b) => System.Math.Abs(a - b) < 1e-3f;

    private static void Same(Float4x4 a, Float4x4 b)
    {
        for (int r = 0; r < 4; r++)
        {
            for (int c = 0; c < 4; c++)
            {
                Assert.True(Near(a.M[r][c], b.M[r][c]));
            }
        }
    }
}
