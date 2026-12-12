using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Editor.Core;
using Xunit;

namespace Diligent.Editor.Scene.Tests;

/// The component and settings verbs: add, remove, property edits by value, and the scene setting
/// edits.
///
/// THE BEEF HAD A RAW INTEGER FACE for an enum row (SetComponentPropertyRaw), which wrote a
/// field's bytes through its address. The port writes the enum's own value instead, so the enum
/// case here goes through the same verb as every other field.
public class EditContextComponentTests
{
    [Fact]
    public void ComponentPropertyCommandsMergeAndUndo()
    {
        using Diligent.Scenes.Scene scene = new Diligent.Scenes.Scene();
        WidgetManager widgets = scene.AddSystem<WidgetManager>();
        EditorCommandStack commands = new EditorCommandStack();
        SceneEditContext edit = new SceneEditContext(scene, commands);
        Guid id = edit.CreateEntity("E");
        Type type = widgets.ComponentType;

        edit.AddComponent(id, type);
        Assert.True(widgets.HasComponent(edit.Resolve(id)));
        commands.Undo();
        Assert.False(widgets.HasComponent(edit.Resolve(id)));
        commands.Redo();
        Assert.True(widgets.HasComponent(edit.Resolve(id)));

        // Already present: dropped.
        edit.AddComponent(id, type);
        int afterAdd = commands.Count;

        edit.SetComponentProperty(id, type, "Speed", 2.0f);
        edit.SetComponentProperty(id, type, "Speed", 3.5f);

        // Merged.
        Assert.Equal(afterAdd + 1, commands.Count);
        Assert.True(Near(widgets.Get(edit.Resolve(id)).Speed, 3.5f));
        commands.Undo();
        Assert.True(Near(widgets.Get(edit.Resolve(id)).Speed, 1.0f));
        commands.Redo();

        // A different field: a new step.
        edit.SetComponentProperty(id, type, "Offset", new Float3(1, 2, 3));
        Assert.Equal(afterAdd + 2, commands.Count);
        Assert.True(Near(widgets.Get(edit.Resolve(id)).Offset.Y, 2.0f));

        edit.SetComponentProperty(id, type, "Mode", TestMode.Fast);
        Assert.Equal(TestMode.Fast, widgets.Get(edit.Resolve(id)).Mode);
        commands.Undo();
        Assert.Equal(TestMode.Off, widgets.Get(edit.Resolve(id)).Mode);

        // A remove of a NON serializable component comes back through the field snapshot.
        widgets.Edit(edit.Resolve(id)).Spin = true;
        edit.RemoveComponent(id, type);
        Assert.False(widgets.HasComponent(edit.Resolve(id)));
        commands.Undo();
        Assert.True(widgets.HasComponent(edit.Resolve(id)));
        Assert.True(Near(widgets.Get(edit.Resolve(id)).Speed, 3.5f));
        Assert.True(widgets.Get(edit.Resolve(id)).Spin);
        Assert.True(Near(widgets.Get(edit.Resolve(id)).Offset.Z, 3.0f));
    }

    [Fact]
    public void APropertyOfTheWrongTypeIsRefused()
    {
        using Diligent.Scenes.Scene scene = new Diligent.Scenes.Scene();
        WidgetManager widgets = scene.AddSystem<WidgetManager>();
        EditorCommandStack commands = new EditorCommandStack();
        SceneEditContext edit = new SceneEditContext(scene, commands);
        Guid id = edit.CreateEntity("E");
        edit.AddComponent(id, widgets.ComponentType);
        int before = commands.Count;

        // Not a float, and no such field.
        edit.SetComponentProperty(id, widgets.ComponentType, "Speed", 4);
        Assert.Equal(before, commands.Count);
        edit.SetComponentProperty(id, widgets.ComponentType, "NoSuchField", 4.0f);
        Assert.Equal(before, commands.Count);
        Assert.True(Near(widgets.Get(edit.Resolve(id)).Speed, 1.0f));
    }

    [Fact]
    public void RemoveComponentUndoViaTheSerializationBlob()
    {
        using Diligent.Scenes.Scene scene = new Diligent.Scenes.Scene();
        HealthManager health = scene.AddSystem<HealthManager>();
        EditorCommandStack commands = new EditorCommandStack();
        SceneEditContext edit = new SceneEditContext(scene, commands);
        Guid id = edit.CreateEntity("E");

        health.Add(edit.Resolve(id)).Amount = 42;
        edit.RemoveComponent(id, health.ComponentType);
        Assert.False(health.HasComponent(edit.Resolve(id)));
        commands.Undo();
        Assert.True(health.HasComponent(edit.Resolve(id)));

        // Full fidelity via the blob.
        Assert.Equal(42, health.Get(edit.Resolve(id)).Amount);
    }

    [Fact]
    public void SceneSettingEditsAreUndoableCommandsAndMergeLikeScrubs()
    {
        using Diligent.Scenes.Scene scene = new Diligent.Scenes.Scene("s");
        WindSystem wind = scene.AddSystem<WindSystem>();
        EditorCommandStack commands = new EditorCommandStack();
        SceneEditContext edit = new SceneEditContext(scene, commands);
        Type type = typeof(WindSettings);

        edit.SetSceneSettingProperty(type, "Speed", 2.0f);
        edit.SetSceneSettingProperty(type, "Speed", 3.0f);
        Assert.Equal(1, commands.Count);
        Assert.Equal(3.0f, wind.Block.Speed);

        commands.Undo();
        Assert.Equal(1.0f, wind.Block.Speed);
        commands.Redo();
        Assert.Equal(3.0f, wind.Block.Speed);

        // No such system.
        edit.SetSceneSettingProperty(typeof(Widget), "Speed", 9.0f);
        Assert.Equal(1, commands.Count);
    }

    [Fact]
    public void ASettingsBlockAppliesWholeAndUndoesToTheCapturedBytes()
    {
        using Diligent.Scenes.Scene scene = new Diligent.Scenes.Scene("s");
        WindSystem wind = scene.AddSystem<WindSystem>();
        EditorCommandStack commands = new EditorCommandStack();
        SceneEditContext edit = new SceneEditContext(scene, commands);

        // A block captured at one value, applied after the live value moved on.
        wind.Block.Speed = 7.0f;
        List<byte> blob = [];
        SceneSettingsBlock.Capture(wind, blob);
        wind.Block.Speed = 1.0f;

        Assert.True(edit.ApplySceneSettingsBlock(typeof(WindSettings), blob));
        Assert.Equal(7.0f, wind.Block.Speed);
        commands.Undo();
        Assert.Equal(1.0f, wind.Block.Speed);
        commands.Redo();
        Assert.Equal(7.0f, wind.Block.Speed);
    }

    private static bool Near(float a, float b) => System.Math.Abs(a - b) < 1e-3f;
}
