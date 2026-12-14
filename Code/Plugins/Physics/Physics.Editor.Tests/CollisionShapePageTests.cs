using System;
using System.Collections.Generic;
using Diligent.Content;
using Diligent.Core.IO;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Editor.Project;
using Diligent.GUI;
using Diligent.Geometry;
using Diligent.Physics.Pipeline;
using Diligent.VFS;
using Xunit;
using CorePath = Diligent.Core.IO.Path;
using PropertyInfo = Diligent.GUI.PropertyInfo;

namespace Diligent.Editor.Physics.Tests;

/// The collision shape page from the preview pages' markup (Data/Editor/PreviewPage.xml), no host
/// (so no preview): its source mesh a slot for what a mesh cooks to, each edit one undo step, no
/// mesh a notice, no collider said in the preview's place.
public class CollisionShapePageTests
{
    [Fact]
    public void ItsSourceMeshASlotForWhatAMeshCooksToEachEditOneUndoStepNoMeshANoticeNoColliderSaid()
    {
        PhysicsPipeline.RegisterAll();
        const string Dir = "scratch_collision_page_project";
        _ = FileSystem.RemoveDirectoryRecursive(Dir);
        Assert.True(EditorProject.Create(Dir, "P").IsOk);

        EditorProject? project = EditorProject.Open(Dir);
        Assert.NotNull(project);
        EditorContext context = new EditorContext();
        context.SetProject(project);
        try
        {
            Instance? shape = project.SourceDb.RootGroup.CreateInstance("Hull",
                typeof(CollisionShapeAsset).FullName!);
            Assert.NotNull(shape);
            Assert.True(shape.WriteObject(new CollisionShapeAsset()).IsOk);

            CollisionShapeEditorPage page = new CollisionShapeEditorPage(context,
                new AssetPageServices { LoadMarkup = LoadMarkup }, shape);
            Assert.False(page.LoadFailed);

            List<PropertyInfo> rows = [];
            page.Properties!.GetProperties(string.Empty, rows);
            PropertyInfo? mesh = rows.Find(row => row.Name == "SourceMesh");
            Assert.NotNull(mesh);
            Assert.Equal(PropertyKind.Reference, mesh.Kind);
            Assert.Equal(typeof(StaticMeshSource), mesh.ReferenceType);
            Assert.NotEqual(string.Empty, page.Notice("mesh"));
            Assert.Equal("None: no source mesh", page.Fact("Collider"));
            Assert.False(page.Pane!.Showing);

            Guid crate = new Guid(0x77, 0x1, 0, 0, 0, 0, 0, 0, 0, 0, 0);
            page.Edit("SourceMesh", new PropertyWrite(new Variant(crate.ToString())));

            CollisionShapeAsset? edited = page.AssetObject as CollisionShapeAsset;
            Assert.NotNull(edited);
            Assert.Equal(crate, edited.SourceMesh);
            Assert.Equal(string.Empty, page.Notice("mesh"));
            Assert.True(page.IsDirty);

            page.Commands.Undo();
            Assert.Equal(Guid.Empty, edited.SourceMesh);
            Assert.NotEqual(string.Empty, page.Notice("mesh"));
            page.OnClose();
        }
        finally
        {
            context.SetProject(null);
            project.Dispose();
            _ = FileSystem.RemoveDirectoryRecursive(Dir);
        }
    }

    /// A collider cooked before its mesh was cleared is not shown.
    [Fact]
    public void AColliderCookedBeforeItsMeshWasClearedIsNotShown()
    {
        Diligent.Physics.Resource.CollisionShape cooked = new();
        cooked.Outline.Add(new Diligent.Core.Float3(0, 0, 0));
        cooked.Outline.Add(new Diligent.Core.Float3(1, 0, 0));
        cooked.Outline.Add(new Diligent.Core.Float3(0, 1, 0));

        Guid mesh = Guid.NewGuid();
        Assert.True(CollisionShapeEditorPage.ShowsCollider(mesh, cooked));

        // Cleared: the last cook's is not its.
        Assert.False(CollisionShapeEditorPage.ShowsCollider(Guid.Empty, cooked));

        // Named, not cooked yet.
        Assert.False(CollisionShapeEditorPage.ShowsCollider(mesh, null));
    }

    /// Markup under the data root, with the elements the editor's window registers.
    private static Node? LoadMarkup(string relative)
    {
        string data = DataRoot.FindDataRoot();
        Assert.NotEqual(string.Empty, data);

        List<byte> bytes = [];
        Assert.True(FileSystem.ReadFile(CorePath.Join(data, relative), bytes).IsOk);

        ElementTypes.RegisterGuiElements();
        Toolkit.RegisterToolkitElements();
        MarkupLoader loader = new MarkupLoader(ElementSet.All());
        return loader.LoadFromString(System.Text.Encoding.UTF8.GetString([.. bytes]));
    }
}
