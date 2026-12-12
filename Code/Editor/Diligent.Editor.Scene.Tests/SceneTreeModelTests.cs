using System;
using Diligent.Editor.Core;
using Diligent.GUI;
using Xunit;

namespace Diligent.Editor.Scene.Tests;

/// The scene's tree as the hierarchy and the entity picker share it: the scene's row on top, the
/// roots in list order and each one's children under it; an inactive entity marked, an unnamed one
/// so called, a plain one by the generic icon; ids from the guids, found back; and a search keeping
/// a match with what holds it.
public class SceneTreeModelTests
{
    [Fact]
    public void TheScenesRowOnTopItsEntitiesUnderItEachFoundBack()
    {
        using Diligent.Scenes.Scene scene = new Diligent.Scenes.Scene();
        EditorCommandStack commands = new EditorCommandStack();
        SceneEditContext edit = new SceneEditContext(scene, commands);
        Guid town = edit.CreateEntity("Town");
        Guid barrel = edit.CreateEntity("Barrel", town);
        Guid bell = edit.CreateEntity("Bell", town);
        Guid crate = edit.CreateEntity("Crate");
        Guid nameless = edit.CreateEntity(string.Empty);
        scene.SetActive(edit.Resolve(bell), false);

        EditorIcons icons = new EditorIcons(path => false);

        SceneTreeModel model = new SceneTreeModel();
        model.Build(scene, "Level", "Editor/Icons/scene.svg", icons, string.Empty);
        Assert.Equal(6, model.Rows.Count);

        // One top row: the scene's.
        Assert.Equal(1, model.RowCount(new ModelIndex()));

        ModelIndex top = model.Index(0, 0, new ModelIndex());
        Assert.Equal("Level", model.Data(top).AsString);
        Assert.Equal("Editor/Icons/scene.svg", model.Data(top, ModelRole.Icon).AsString);
        Assert.Equal(SceneTreeModel.SceneRowId, model.IdOf(top));
        Assert.Equal(Guid.Empty, model.EntityOfNode(top.InternalId));

        // The roots: Town, Crate and the unnamed one.
        Assert.Equal(3, model.RowCount(top));

        ModelIndex townAt = model.Index(0, 0, top);
        Assert.Equal("Town", model.Data(townAt).AsString);

        // A plain entity: the generic icon.
        Assert.Equal("Editor/Icons/cube.svg", model.Data(townAt, ModelRole.Icon).AsString);
        Assert.Equal("Crate", model.Data(model.Index(1, 0, top)).AsString);
        Assert.Equal("(unnamed)", model.Data(model.Index(2, 0, top)).AsString);
        Assert.Equal(2, model.RowCount(townAt));

        ModelIndex bellAt = model.Index(1, 0, townAt);
        Assert.Equal("Bell", model.Data(bellAt).AsString);
        Assert.Equal("inactive", model.Data(bellAt, ModelRole.RowClass).AsString);

        // Active, no member: no class.
        Assert.True(model.Data(model.Index(0, 0, townAt), ModelRole.RowClass).IsEmpty);
        Assert.Equal(townAt.InternalId, model.ParentIndex(bellAt).InternalId);
        Assert.False(model.ParentIndex(top).IsValid);

        // An id from the guid, the entity found back by it and by its node; its index by its guid.
        ulong id = model.IdOf(bellAt);
        Assert.Equal(SceneTreeModel.IdOfEntity(bell), id);
        Assert.NotEqual(SceneTreeModel.SceneRowId, id);
        Assert.Equal(bell, model.EntityOfId(id));
        Assert.Equal(bell, model.EntityOfNode(bellAt.InternalId));
        Assert.Equal(bellAt.InternalId, model.IndexOf(bell).InternalId);
        Assert.Equal(1, model.IndexOf(crate).Row);

        // Not shown.
        Assert.False(model.IndexOf(new Guid(1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11)).IsValid);
        Assert.Equal(Guid.Empty, model.EntityOfId(12345));
        Assert.NotEqual(Guid.Empty, nameless);

        // No icons: none asked.
        model.Build(scene, "Level", string.Empty, null, string.Empty);
        Assert.True(model.Data(model.IndexOf(barrel), ModelRole.Icon).IsEmpty);
    }

    [Fact]
    public void ASearchKeepsAMatchWithWhatHoldsIt()
    {
        using Diligent.Scenes.Scene scene = new Diligent.Scenes.Scene();
        EditorCommandStack commands = new EditorCommandStack();
        SceneEditContext edit = new SceneEditContext(scene, commands);
        Guid town = edit.CreateEntity("Town");
        Guid barrel = edit.CreateEntity("Barrel", town);
        _ = edit.CreateEntity("Bell", town);
        _ = edit.CreateEntity("Crate");

        SceneTreeModel model = new SceneTreeModel();
        model.Build(scene, "Level", string.Empty, null, "bar");

        // The scene, Town for what it holds, Barrel.
        Assert.Equal(3, model.Rows.Count);
        Assert.Equal(town, model.Rows[1].Entity);
        Assert.Equal(barrel, model.Rows[2].Entity);
        Assert.Equal(1, model.Rows[2].Parent);

        // The search cleared: every entity again.
        model.Build(scene, "Level", string.Empty, null, string.Empty);
        Assert.Equal(5, model.Rows.Count);
    }
}
