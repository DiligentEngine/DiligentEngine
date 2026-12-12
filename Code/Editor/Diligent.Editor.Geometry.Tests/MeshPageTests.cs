using System;
using System.Collections.Generic;
using Diligent.Content;
using Diligent.Core.IO;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Editor.Project;
using Diligent.Geometry.Pipeline;
using Diligent.GUI;
using Diligent.VFS;
using Xunit;
using CorePath = Diligent.Core.IO.Path;
using SettingsStore = Diligent.Settings.Settings;

namespace Diligent.Editor.Geometry.Tests;

/// The mesh page over the preview pages' markup (Data/Editor/PreviewPage.xml) and a scratch
/// project, without a host (no preview): a mesh that has not cooked said so in the preview's place,
/// the material and the LOD choice on the preview's bar, the material kept with the project, and
/// both mesh factories making their pages with the one source's services.
public class MeshPageTests
{
    [Fact]
    public void NotCookedSaidInThePreviewsPlaceItsChoicesOnItsBarItsMaterialKeptWithTheProject()
    {
        using Bed bed = new Bed();
        Assert.NotNull(bed.Context.Pages.FindFactory(typeof(StaticMeshAsset)));
        Assert.NotNull(bed.Context.Pages.FindFactory(typeof(SkinnedMeshAsset)));

        MeshEditorPage page = bed.Open();
        Assert.False(page.LoadFailed);
        Assert.NotNull(page.Pane);

        // No host here.
        Assert.Null(page.Pane.Viewport);
        Assert.False(page.Pane.Showing);
        Assert.True(page.Content.FindElement("preview-empty")!.Displayed);
        Assert.Equal("Not cooked yet",
            (page.Content.FindElement("preview-empty-title") as Label)!.Text);
        Assert.Equal("Not cooked yet", page.Fact("Status"));

        // The material slot and the LOD choice follow the bar's own separator, the LOD hidden for a
        // mesh with no chain.
        Assert.NotNull(page.MaterialSlot);

        Node? own = page.Content.FindElement("preview-own");
        Assert.NotNull(own);

        Node bar = own.Parent!;
        Assert.Equal(bar.GetChildIndex(own) + 1, bar.GetChildIndex(page.MaterialSlot));
        Assert.Equal(bar.GetChildIndex(own) + 2, bar.GetChildIndex(page.LodChoice!));
        Assert.False(page.LodChoice!.Displayed);

        Guid wood = new Guid(0x12, 0x34, 0, 0, 0, 0, 0, 0, 0, 0, 0);
        page.SetPreviewMaterial(wood);
        Assert.Equal(wood, page.PreviewMaterial);
        page.OnClose();

        // Kept for this mesh.
        MeshEditorPage again = bed.Open();
        Assert.Equal(wood, again.PreviewMaterial);
        again.OnClose();
    }

    /// Both mesh factories, the static and the skinned, make their pages with the one source's
    /// services (the markup here): the skinned one no longer asks the static one's.
    [Fact]
    public void BothFactoriesMakeTheirPagesWithTheOneSourcesServices()
    {
        using Bed bed = new Bed();
        foreach (Type type in (Type[])[typeof(StaticMeshAsset), typeof(SkinnedMeshAsset)])
        {
            IEditorPageFactory? factory = bed.Context.Pages.FindFactory(type);
            Assert.NotNull(factory);
            Assert.Equal(type, factory.PrimaryType);

            MeshEditorPage? page = factory.CreatePage(bed.Context, bed.Crate) as MeshEditorPage;
            Assert.NotNull(page);

            // Made with the source's markup.
            Assert.NotNull(page.Content);
            page.OnClose();
        }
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

    /// A project holding a static mesh ("Crate"), never cooked.
    private sealed class Bed : IDisposable
    {
        private const string Dir = "scratch_mesh_page_project";

        internal Bed()
        {
            // Read back by its type, as the editor registers it, and the preferences' section.
            GeometryPipeline.RegisterAll();
            MeshEditor.Register(Context, Services);

            _ = FileSystem.RemoveDirectoryRecursive(Dir);
            Assert.True(EditorProject.Create(Dir, "P").IsOk);

            EditorProject? project = EditorProject.Open(Dir);
            Assert.NotNull(project);
            Project = project;
            Context.SetProject(Project);
            Context.ProjectEditorSettings = Store;

            Instance? crate = Project.SourceDb.RootGroup.CreateInstance("Crate",
                typeof(StaticMeshAsset).FullName!);
            Assert.NotNull(crate);
            Crate = crate;
            Assert.True(Crate.WriteObject(new StaticMeshAsset()).IsOk);
        }

        internal EditorProject Project { get; }

        internal SettingsStore Store { get; } = new SettingsStore();

        /// What the registered factories make pages with: the markup.
        internal AssetPageServicesSource Services { get; } = new AssetPageServicesSource(
            () => new AssetPageServices { LoadMarkup = LoadMarkup });

        internal EditorContext Context { get; } = new EditorContext();

        internal Instance Crate { get; }

        /// The page over the mesh.
        internal MeshEditorPage Open() =>
            new MeshEditorPage(Context, new AssetPageServices { LoadMarkup = LoadMarkup }, Crate,
                typeof(StaticMeshAsset));

        public void Dispose()
        {
            Context.ProjectEditorSettings = null;
            Context.SetProject(null);
            Project.Dispose();
            _ = FileSystem.RemoveDirectoryRecursive(Dir);
        }
    }
}
