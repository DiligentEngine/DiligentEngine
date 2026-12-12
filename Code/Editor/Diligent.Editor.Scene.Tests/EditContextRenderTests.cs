using System;
using Diligent.Editor.Core;
using Diligent.Engine.Render;
using Diligent.Materials;
using Diligent.Resource;
using Diligent.Scenes;
using Xunit;

namespace Diligent.Editor.Scene.Tests;

/// The edit context over the engine's render components: a destroy-undo keeps a light's values, and
/// a container edit through the inspector's mutate path is one undo step.
public class EditContextRenderTests
{
    [Fact]
    public void DestroyUndoRestoresLightComponentsAndTheirValues()
    {
        using Diligent.Scenes.Scene scene = new Diligent.Scenes.Scene();
        LightComponentManager lights = scene.AddSystem<LightComponentManager>();
        EditorCommandStack commands = new EditorCommandStack();
        SceneEditContext edit = new SceneEditContext(scene, commands);

        Guid id = edit.CreateEntity("Sun");
        ref LightComponent light = ref lights.Add(edit.Resolve(id));
        light.Type = LightType.Spot;
        light.Intensity = 3.5f;
        light.Range = 42.0f;
        light.CastsShadows = true;

        edit.DestroyEntity(id);
        Assert.False(edit.Resolve(id).IsAssigned);

        commands.Undo();

        EntityHandle restored = edit.Resolve(id);
        Assert.True(restored.IsAssigned);

        // The component came back...
        Assert.True(lights.HasComponent(restored));

        // ...with its exact values.
        ref LightComponent back = ref lights.Edit(restored);
        Assert.Equal(LightType.Spot, back.Type);
        Assert.True(System.Math.Abs(back.Intensity - 3.5f) < 1e-5f);
        Assert.True(System.Math.Abs(back.Range - 42.0f) < 1e-5f);
        Assert.True(back.CastsShadows);
    }

    [Fact]
    public void AContainerMutationPersistsAndUndoes()
    {
        using Diligent.Scenes.Scene scene = new Diligent.Scenes.Scene();
        MeshComponentManager meshes = scene.AddSystem<MeshComponentManager>();
        EditorCommandStack commands = new EditorCommandStack();
        SceneEditContext edit = new SceneEditContext(scene, commands);
        Guid a = edit.CreateEntity("Mesh");

        // Empty materials.
        _ = meshes.Add(edit.Resolve(a));
        int before = commands.Count;

        // The inspector's list rows edit through the target's mutate: snapshot, change, restore,
        // paste, so the change lands as ONE undo step.
        ComponentTarget target = new ComponentTarget(edit, a, typeof(MeshComponent));
        target.Mutate(instance =>
        {
            MeshComponent component = (MeshComponent)instance;
            component.Materials ??= [];
            component.Materials.Add(new Ref<Material>(Guid.Empty));
        });

        Assert.Equal(1, MaterialCount(meshes, edit.Resolve(a)));
        Assert.Equal(before + 1, commands.Count);

        commands.Undo();
        Assert.Equal(0, MaterialCount(meshes, edit.Resolve(a)));
        commands.Redo();
        Assert.Equal(1, MaterialCount(meshes, edit.Resolve(a)));

        // A non serializable component has nothing to snapshot, so a mutate is refused.
        WidgetManager widgets = scene.AddSystem<WidgetManager>();
        _ = widgets.Add(edit.Resolve(a));

        ComponentTarget plain = new ComponentTarget(edit, a, typeof(Widget));
        int count = commands.Count;
        plain.Mutate(instance =>
        {
            Widget widget = (Widget)instance;
            widget.Speed = 9.0f;
        });

        Assert.Equal(count, commands.Count);
    }

    private static int MaterialCount(MeshComponentManager meshes, EntityHandle entity)
    {
        ref MeshComponent component = ref meshes.Edit(entity);
        return component.Materials?.Count ?? 0;
    }
}
